using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.Core.Models;
using Stream.MusicRequest.Core.Queue;
using Stream.MusicRequest.Core.Requests;
using Stream.MusicRequest.Core.Results;
using Stream.MusicRequest.Core.Services;
using MusicRequestModel = Stream.MusicRequest.Core.Requests.MusicRequest;

namespace Stream.MusicRequest.Tests;

internal static class QueueAndRequestTests
{
    public static IEnumerable<TestCase> All()
    {
        // ---- Очередь ----

        yield return Case("Очередь: порядок FIFO", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a"));
            queue.Enqueue(Item("b"));
            queue.Enqueue(Item("c"));

            Assert.Equal(3, queue.Count, "Количество элементов");
            Assert.Equal("a", queue.Dequeue()?.Id, "Первый элемент");
            Assert.Equal("b", queue.Dequeue()?.Id, "Второй элемент");
            Assert.Equal("c", queue.Dequeue()?.Id, "Третий элемент");
            Assert.Null(queue.Dequeue(), "Очередь опустела");
        });

        yield return Case("Очередь: приоритетный элемент поднимается перед обычными", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("normal-1"));
            queue.Enqueue(Item("super", priority: 100));
            queue.Enqueue(Item("normal-2"));

            // Приоритет применяется явно: так же поступает контроллер
            // воспроизведения после постановки доната в очередь.
            Assert.True(queue.PromoteByPriority("super"), "Элемент найден");

            var snapshot = queue.GetSnapshot();

            Assert.Equal("super", snapshot[0].Id, "Приоритетный элемент первый");
            Assert.Equal("normal-1", snapshot[1].Id, "Обычный элемент сохраняет порядок");
            Assert.Equal("normal-2", snapshot[2].Id, "Второй обычный элемент");
        });

        yield return Case("Очередь: PromoteByPriority не ломает порядок равных", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a", priority: 10));
            queue.Enqueue(Item("b", priority: 0));
            queue.Enqueue(Item("c", priority: 10));

            Assert.True(queue.PromoteByPriority("c"), "Элемент найден");
            Assert.Equal("a|c|b", string.Join("|", queue.GetSnapshot().Select(item => item.Id)), "Порядок после повышения");
        });

        yield return Case("Очередь: PromoteToFront перемещает элемент в начало", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a"));
            queue.Enqueue(Item("b"));
            queue.Enqueue(Item("c"));

            Assert.True(queue.PromoteToFront("c"), "Элемент найден");
            Assert.Equal("c|a|b", string.Join("|", queue.GetSnapshot().Select(item => item.Id)), "Порядок");
        });

        yield return Case("Очередь: EnqueueFront помещает элемент в начало", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a"));
            queue.EnqueueFront(Item("first"));

            Assert.Equal("first|a", string.Join("|", queue.GetSnapshot().Select(item => item.Id)), "Порядок");
        });

        yield return Case("Очередь: RemoveWhere удаляет совпадения и возвращает количество", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a"));
            queue.Enqueue(Item("b"));
            queue.Enqueue(Item("c"));

            var removed = queue.RemoveWhere(item => item.Id != "b");

            Assert.Equal(2, removed, "Удалено элементов");
            Assert.Equal("b", queue.Peek()?.Id, "Остался только b");
        });

        yield return Case("Очередь: Remove отсутствующего элемента возвращает false", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a"));

            Assert.False(queue.Remove("missing"), "Элемента нет");
            Assert.Equal(1, queue.Count, "Очередь не изменилась");
        });

        yield return Case("Очередь: снимок не изменяет очередь", () =>
        {
            var queue = new MusicQueueService();
            queue.Enqueue(Item("a"));

            var snapshot = queue.GetSnapshot();
            snapshot.ToList().Clear();

            Assert.Equal(1, queue.Count, "Очередь не зависит от снимка");
        });

        yield return Case("Очередь: событие QueueChanged сообщает длину", () =>
        {
            var queue = new MusicQueueService();
            var lengths = new List<int>();
            queue.QueueChanged += (_, args) => lengths.Add(args.QueueLength);

            queue.Enqueue(Item("a"));
            queue.Enqueue(Item("b"));
            queue.Dequeue();

            Assert.Equal("1|2|1", string.Join("|", lengths), "Длины в событиях");
        });

        // ---- Заявки ----

        yield return Case("Заявка: ручное добавление без заказчика и без Twitch", () =>
        {
            var service = CreateService(out var queue, out _);

            var result = AddRequest(
                service,
                new MusicRequestModel {
                    SourceUrl = "https://fake/track/1",
                    ViewerName = string.Empty,
                    Source = RequestSources.Manual,
                    Mode = RequestModes.Empty
                });

            Assert.True(result.Success, "Заявка должна приниматься");
            Assert.Equal(1, queue.Count, "Заявка попала в очередь");
            Assert.Equal("Ручное добавление", result.Item?.Track?.RequestSource, "Источник ручной заявки");
            Assert.Equal(string.Empty, result.Item?.Track?.RequestedBy, "Заказчика нет");
            Assert.Equal(string.Empty, result.Item?.Track?.RequestMode, "Режим не указан");
        });

        yield return Case("Заявка: источник по умолчанию — Twitch", () =>
        {
            var service = CreateService(out _, out _);

            var result = AddRequest(
                service,
                new MusicRequestModel {
                    SourceUrl = "https://fake/track/1",
                    ViewerName = "viewer"
                });

            Assert.Equal("Twitch", result.Item?.Track?.RequestSource, "Источник по умолчанию");
            Assert.Equal("Обычный", result.Item?.Track?.RequestMode, "Режим по умолчанию");
            Assert.Equal("viewer", result.Item?.Track?.RequestedBy, "Заказчик");
        });

        yield return Case("Заявка: пустая ссылка отклоняется", () =>
        {
            var service = CreateService(out _, out _);

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "  ", ViewerName = "viewer" });

            Assert.False(result.Success, "Пустая ссылка недопустима");
            Assert.Contains("не указана", result.Error, "Причина отказа");
        });

        yield return Case("Заявка: неизвестный источник отклоняется", () =>
        {
            var service = CreateService(out _, out _);

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "https://unknown/x", ViewerName = "viewer" });

            Assert.False(result.Success, "Неизвестная ссылка недопустима");
            Assert.Contains("не распознана", result.Error, "Причина отказа");
        });

        yield return Case("Заявка: альбом от зрителя отклоняется", () =>
        {
            var service = CreateService(out _, out _);

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "https://fake/album/1", ViewerName = "viewer" });

            Assert.False(result.Success, "Альбомы зрителям недоступны");
            Assert.Contains("альбомы", result.Error, "Причина отказа");
        });

        yield return Case("Заявка: плейлист от зрителя отклоняется", () =>
        {
            var service = CreateService(out _, out _);

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "https://fake/playlist/1", ViewerName = "viewer" });

            Assert.False(result.Success, "Плейлисты зрителям недоступны");
            Assert.Contains("плейлисты", result.Error, "Причина отказа");
        });

        yield return Case("Заявка: заблокированный пользователь отклоняется", () =>
        {
            var service = CreateService(out _, out var banService);
            banService.BannedUsers.Add("viewer");

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "https://fake/track/1", ViewerName = "viewer" });

            Assert.False(result.Success, "Бан пользователя");
            Assert.Contains("заблокирован", result.Error, "Причина отказа");
        });

        yield return Case("Заявка: заблокированный трек отклоняется", () =>
        {
            var service = CreateService(out _, out var banService);
            banService.BannedTracks.Add("Fake Music|track-1");

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "https://fake/track/1", ViewerName = "viewer" });

            Assert.False(result.Success, "Бан трека");
            Assert.Contains("заблокирован", result.Error, "Причина отказа");
        });

        yield return Case("Заявка: трек не найден", () =>
        {
            var source = new FakeMusicSource { TrackToResolve = null };
            var queue = new MusicQueueService();
            var service = new MusicRequestService(
                queue,
                new FakeSourceResolver(source),
                new FakeBanService());

            var result = AddRequest(
                service,
                new MusicRequestModel { SourceUrl = "https://fake/track/1", ViewerName = "viewer" });

            Assert.False(result.Success, "Трек не найден");
            Assert.Contains("не найден", result.Error, "Причина отказа");
        });
    }

    private static MusicRequestService CreateService(
        out MusicQueueService queue,
        out FakeBanService banService)
    {
        queue = new MusicQueueService();
        banService = new FakeBanService();

        var source = new FakeMusicSource();

        return new MusicRequestService(
            queue,
            new FakeSourceResolver(source),
            banService);
    }

    private static MusicRequestResult AddRequest(
        MusicRequestService service,
        MusicRequestModel request)
    {
        return service
            .AddRequestAsync(request)
            .GetAwaiter()
            .GetResult();
    }

    private static QueueItem Item(string id, int priority = 0)
    {
        return new QueueItem
        {
            Id = id,
            QueuePriority = priority,
            Track = new Track
            {
                Id = id,
                Title = id,
                Artist = "artist"
            }
        };
    }

    private static TestCase Case(string name, Action action) => new(name, action);
}
