using System.Text;
using System.Text.Json;
using Stream.MusicRequest.App;
using Stream.MusicRequest.Core.Infrastructure.Storage;
using Stream.MusicRequest.Core.Models;
using Stream.MusicRequest.DonationAlerts.Storage;
using Stream.MusicRequest.Infrastructure.Storage;

namespace Stream.MusicRequest.Tests;

internal sealed class Sample
{
    public string Name { get; set; } = string.Empty;

    public int Value { get; set; }
}

internal static class StorageTests
{
    public static IEnumerable<TestCase> All()
    {
        yield return Case("Пути: данные всегда используют LocalAppData", () =>
        {
            using var directory = new TempDirectory();

            Assert.Equal(
                Path.Combine(directory.Path, StoragePaths.ProductDirectoryName),
                StoragePaths.ResolveRootDirectory(directory.Path),
                "Корень данных продукта");
        });

        yield return Case("Пути: единый корень и подкаталоги", () =>
        {
            Assert.Equal(
                Path.Combine(StoragePaths.RootDirectory, "Settings"),
                StoragePaths.SettingsDirectory,
                "Каталог настроек");
            Assert.Equal(
                Path.Combine(StoragePaths.RootDirectory, "Auth"),
                StoragePaths.AuthDirectory,
                "Каталог авторизации");
            Assert.Equal(
                Path.Combine(StoragePaths.RootDirectory, "Logs"),
                StoragePaths.LogsDirectory,
                "Каталог журналов");
            Assert.Equal(
                Path.Combine(StoragePaths.SettingsDirectory, "obs.json"),
                StoragePaths.SettingsFile("obs.json"),
                "Путь к файлу настроек");
        });

        yield return Case("Хранилище: сохранение и загрузка JSON", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "sample.json");
            var store = new JsonFileStore(path, "тестовые настройки");

            store.SaveAsync(new Sample { Name = "значение", Value = 42 })
                .GetAwaiter().GetResult();

            var loaded = store.Load(() => new Sample());

            Assert.Equal("значение", loaded.Name, "Поле Name");
            Assert.Equal(42, loaded.Value, "Поле Value");
        });

        yield return Case("Хранилище: успешная запись удаляет временные копии", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "sample.json");
            var store = new JsonFileStore(path, "тестовые настройки");

            store.SaveAsync(new Sample { Name = "a", Value = 1 })
                .GetAwaiter().GetResult();
            store.SaveAsync(new Sample { Name = "b", Value = 2 })
                .GetAwaiter().GetResult();

            Assert.Equal(
                "sample.json",
                Path.GetFileName(Directory.GetFiles(directory.Path).Single()),
                "После атомарной замены остаётся только целевой файл");
        });

        yield return Case("AtomicFile: отмена сохраняет исходный файл", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "sample.txt");
            File.WriteAllText(path, "исходное значение");

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Assert.Throws<OperationCanceledException>(
                () => AtomicFile.WriteAllTextAsync(
                        path,
                        "частичное значение",
                        cancellation.Token)
                    .GetAwaiter().GetResult(),
                "Отмена прерывает запись до замены файла");

            Assert.Equal(
                "исходное значение",
                File.ReadAllText(path),
                "Исходное содержимое не повреждено");
            Assert.Equal(
                1,
                Directory.GetFiles(directory.Path).Length,
                "Временный файл удалён");
        });

        yield return Case("Playback: ReadOnly читается, сохраняется и восстанавливается после повторного открытия", () =>
        {
            using var directory = new TempDirectory();
            var storage = new PlaybackSettingsStorage(directory.Path);

            storage.SaveAsync(new PlaybackSettings
            {
                Volume = 0.5f,
                MainMusicSource = "MyWave",
                MainMusicWasPlayingOnExit = false
            }).GetAwaiter().GetResult();

            var path = Path.Combine(directory.Path, "playback.json");
            MarkReadOnly(path);

            var settings = storage.Load();
            Assert.Equal(0.5f, settings.Volume, "ReadOnly не мешает чтению");
            Assert.True(
                File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly),
                "Чтение не снимает ReadOnly");

            settings.Volume = 0.25f;
            settings.MainMusicWasPlayingOnExit = true;
            storage.SaveAsync(settings).GetAwaiter().GetResult();

            Assert.False(
                File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly),
                "При сохранении снят атрибут только целевого файла");

            var restored = new PlaybackSettingsStorage(directory.Path).Load();
            Assert.Equal(0.25f, restored.Volume, "Громкость пережила повторное открытие");
            Assert.Equal("MyWave", restored.MainMusicSource, "Источник пережил повторное открытие");
            Assert.Equal(
                true,
                restored.MainMusicWasPlayingOnExit,
                "Состояние воспроизведения пережило повторное открытие");
        });

        yield return Case("Настройки OBS, Twitch, Donation Alerts и горячих клавиш сохраняют ReadOnly-файлы", () =>
        {
            using var directory = new TempDirectory();

            var obsStorage = new ObsSettingsStorage(directory.Path);
            obsStorage.SaveAsync(new ObsSettings { WidgetPort = 9010 })
                .GetAwaiter().GetResult();
            var obsPath = Path.Combine(directory.Path, "obs.json");
            MarkReadOnly(obsPath);
            var obs = obsStorage.Load();
            Assert.Equal(9010, obs.WidgetPort, "OBS читается с ReadOnly");
            obs.WidgetPort = 9011;
            obsStorage.SaveAsync(obs).GetAwaiter().GetResult();
            Assert.Equal(
                9011,
                new ObsSettingsStorage(directory.Path).Load().WidgetPort,
                "OBS восстановлен после повторного открытия");

            var chatStorage = new TwitchChatSettingsStorage(directory.Path);
            var chat = chatStorage.LoadAsync().GetAwaiter().GetResult();
            chat.SuccessMessagesEnabled = false;
            chatStorage.SaveAsync(chat).GetAwaiter().GetResult();
            var chatPath = Path.Combine(directory.Path, "twitch-chat-settings.json");
            MarkReadOnly(chatPath);
            chat = chatStorage.LoadAsync().GetAwaiter().GetResult();
            chat.ErrorMessagesEnabled = false;
            chatStorage.SaveAsync(chat).GetAwaiter().GetResult();
            Assert.False(
                new TwitchChatSettingsStorage(directory.Path)
                    .LoadAsync().GetAwaiter().GetResult()
                    .ErrorMessagesEnabled,
                "Настройки сообщений Twitch восстановлены");

            var rewardStorage = new TwitchRewardSettingsStorage(directory.Path);
            rewardStorage.SaveAsync(new TwitchRewardSettings
            {
                OrderMusicRewardId = "order-1"
            }).GetAwaiter().GetResult();
            var rewardPath = Path.Combine(directory.Path, "twitch-rewards.json");
            MarkReadOnly(rewardPath);
            var rewards = rewardStorage.LoadAsync().GetAwaiter().GetResult();
            rewards.SkipTrackRewardId = "skip-1";
            rewardStorage.SaveAsync(rewards).GetAwaiter().GetResult();
            Assert.Equal(
                "skip-1",
                new TwitchRewardSettingsStorage(directory.Path)
                    .LoadAsync().GetAwaiter().GetResult()
                    .SkipTrackRewardId,
                "Настройки наград Twitch восстановлены");

            var donationStorage = new DonationAlertsSettingsStorage(directory.Path);
            var donations = donationStorage.Load();
            donations.MusicOrdersEnabled = false;
            donationStorage.SaveAsync(donations).GetAwaiter().GetResult();
            var donationPath = Path.Combine(directory.Path, "donationalerts.json");
            MarkReadOnly(donationPath);
            donations = donationStorage.Load();
            donations.MusicOrdersEnabled = true;
            donationStorage.SaveAsync(donations).GetAwaiter().GetResult();
            Assert.True(
                new DonationAlertsSettingsStorage(directory.Path)
                    .Load().MusicOrdersEnabled,
                "Настройки Donation Alerts восстановлены");

            var hotkeyStorage = new PlaybackHotkeySettingsStorage(directory.Path);
            var hotkeys = new PlaybackHotkeySettings
            {
                Bindings =
                [
                    new PlaybackHotkeyBinding
                    {
                        Action = PlaybackHotkeyAction.PlayPause,
                        VirtualKey = 0x20,
                        Modifiers = 0x0002,
                        DisplayName = "Ctrl+Space"
                    }
                ]
            };
            hotkeyStorage.SaveAsync(hotkeys).GetAwaiter().GetResult();
            var hotkeyPath = Path.Combine(directory.Path, "hotkeys.json");
            MarkReadOnly(hotkeyPath);
            hotkeys = hotkeyStorage.Load();
            hotkeys.Bindings[0].DisplayName = "Ctrl+Space (обновлено)";
            hotkeyStorage.SaveAsync(hotkeys).GetAwaiter().GetResult();
            Assert.Equal(
                "Ctrl+Space (обновлено)",
                new PlaybackHotkeySettingsStorage(directory.Path)
                    .Load().Bindings.Single().DisplayName,
                "Настройки горячих клавиш восстановлены");

            foreach (var path in new[]
                     {
                         obsPath,
                         chatPath,
                         rewardPath,
                         donationPath,
                         hotkeyPath
                     })
            {
                Assert.False(
                    File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly),
                    $"После сохранения обновлён только целевой файл {Path.GetFileName(path)}");
            }
        });

        yield return Case("Хранилище настроек: ReadOnly снимается только с целевого файла", () =>
        {
            using var directory = new TempDirectory();
            var targetPath = Path.Combine(directory.Path, "playback.json");
            var siblingPath = Path.Combine(directory.Path, "notes.txt");
            var storage = new PlaybackSettingsStorage(directory.Path);

            storage.SaveAsync(new PlaybackSettings { Volume = 0.5f })
                .GetAwaiter().GetResult();
            File.WriteAllText(siblingPath, "user file");
            MarkReadOnly(targetPath);
            MarkReadOnly(siblingPath);

            var settings = storage.Load();
            settings.Volume = 0.75f;
            storage.SaveAsync(settings).GetAwaiter().GetResult();

            Assert.False(
                File.GetAttributes(targetPath).HasFlag(FileAttributes.ReadOnly),
                "ReadOnly снят с целевого файла настроек");
            Assert.True(
                File.GetAttributes(siblingPath).HasFlag(FileAttributes.ReadOnly),
                "Соседний пользовательский файл не изменён");
            Assert.Equal("user file", File.ReadAllText(siblingPath), "Соседний файл сохранён");
        });

        yield return Case("Нефайлы настроек: ReadOnly токена и списка блокировок не снимается", () =>
        {
            using var directory = new TempDirectory();
            var banStorage = new BanStorage(directory.Path);
            var banPath = Path.Combine(directory.Path, "bans.json");
            banStorage.SaveAsync(new BanStorageModel()).GetAwaiter().GetResult();
            MarkReadOnly(banPath);
            var banContent = File.ReadAllText(banPath);

            Assert.Throws<SettingsStorageException>(
                () => banStorage.SaveAsync(new BanStorageModel()).GetAwaiter().GetResult(),
                "Список блокировок не должен автоматически менять ReadOnly");
            Assert.Equal(banContent, File.ReadAllText(banPath), "Список блокировок не повреждён");
            Assert.True(
                File.GetAttributes(banPath).HasFlag(FileAttributes.ReadOnly),
                "ReadOnly списка блокировок сохранён");

            var tokenStorage = new DpapiProtectedStorage(directory.Path);
            tokenStorage.SaveAsync("test-key", "secret-value")
                .GetAwaiter().GetResult();
            var tokenPath = Directory.GetFiles(directory.Path, "*.dat").Single();
            MarkReadOnly(tokenPath);
            var tokenBytes = File.ReadAllBytes(tokenPath);

            Assert.Throws<SettingsStorageException>(
                () => tokenStorage.SaveAsync("test-key", "new-secret")
                    .GetAwaiter().GetResult(),
                "Хранилище токенов не должно автоматически менять ReadOnly");
            Assert.True(
                tokenBytes.SequenceEqual(File.ReadAllBytes(tokenPath)),
                "Исходный токен не повреждён");
            Assert.True(
                File.GetAttributes(tokenPath).HasFlag(FileAttributes.ReadOnly),
                "ReadOnly токена сохранён");
        });

        yield return Case("Хранилище: блокировка файла показывает ошибку без повреждения", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "playback.json");
            var storage = new PlaybackSettingsStorage(directory.Path);

            storage.SaveAsync(new PlaybackSettings { Volume = 0.4f })
                .GetAwaiter().GetResult();
            MarkReadOnly(path);
            var original = File.ReadAllText(path);

            using (new FileStream(
                       path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.None))
            {
                var exception = Assert.Throws<SettingsStorageException>(
                    () => storage.SaveAsync(new PlaybackSettings { Volume = 0.8f })
                        .GetAwaiter().GetResult(),
                    "Заблокированный файл должен дать ошибку сохранения");
                Assert.Contains(path, exception.UserMessage, "В ошибке указан файл");
            }

            Assert.Equal(original, File.ReadAllText(path), "Исходные настройки не повреждены");
            Assert.True(
                File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly),
                "При неудачной записи ReadOnly восстановлен");
            Assert.Equal(
                1,
                Directory.GetFiles(directory.Path).Length,
                "Временные файлы удалены после ошибки");
        });

        yield return Case("Хранилище: занятый файл без ReadOnly не перезаписывается", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "sample.json");
            var store = new JsonFileStore(
                path,
                "тестовые настройки",
                clearReadOnlyAttribute: true);

            store.SaveAsync(new Sample { Name = "исходное", Value = 1 })
                .GetAwaiter().GetResult();
            var original = File.ReadAllText(path);

            using (new FileStream(
                       path,
                       FileMode.Open,
                       FileAccess.Read,
                       FileShare.None))
            {
                Assert.Throws<SettingsStorageException>(
                    () => store.SaveAsync(new Sample { Name = "новое", Value = 2 })
                        .GetAwaiter().GetResult(),
                    "Заблокированный файл должен дать ошибку сохранения");
            }

            Assert.Equal(original, File.ReadAllText(path), "Исходное содержимое не повреждено");
            Assert.Equal(
                1,
                Directory.GetFiles(directory.Path).Length,
                "Временный файл удалён после неудачной замены");
        });

        yield return Case("Хранилище: отказ Windows в защищённом каталоге не меняет права", () =>
        {
            var protectedDirectory =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFiles);

            Assert.True(
                !string.IsNullOrWhiteSpace(protectedDirectory),
                "Путь Program Files доступен для проверки");

            var fileName =
                "SMR-access-test-" +
                Guid.NewGuid().ToString("N") +
                ".json";
            var targetPath =
                Path.Combine(protectedDirectory, fileName);
            var store = new JsonFileStore(
                targetPath,
                "тестовые настройки",
                clearReadOnlyAttribute: true);

            try
            {
                try
                {
                    store.SaveAsync(new Sample { Name = "test", Value = 1 })
                        .GetAwaiter().GetResult();

                    Assert.True(
                        File.Exists(targetPath),
                        "При разрешённой записи целевой файл создан");
                    Console.WriteLine(
                        "[INFO] Program Files разрешает запись; ветка отказа доступа не применяется.");
                }
                catch (SettingsStorageException exception)
                {
                    Console.WriteLine(
                        "[INFO] Windows отказала в записи в Program Files; ошибка сохранения обработана.");
                    Assert.Contains(
                        targetPath,
                        exception.UserMessage,
                        "Ошибка отказа доступа содержит путь");
                    Assert.False(
                        File.Exists(targetPath),
                        "При отказе целевой файл не создан");
                    Assert.Equal(
                        0,
                        Directory.GetFiles(
                            protectedDirectory,
                            fileName + "*").Length,
                        "При отказе временные файлы не остаются");
                }
            }
            finally
            {
                foreach (var file in Directory.GetFiles(
                             protectedDirectory,
                             fileName + "*"))
                {
                    File.Delete(file);
                }
            }
        });

        yield return Case("Хранилище: отказ записи показывает путь и сохраняет исходные данные", () =>
        {
            using var directory = new TempDirectory();
            var blockingFile = Path.Combine(directory.Path, "not-a-directory");
            File.WriteAllText(blockingFile, "неизменяемое содержимое");
            var targetPath = Path.Combine(blockingFile, "settings.json");
            var store = new JsonFileStore(
                targetPath,
                "настройки громкости",
                clearReadOnlyAttribute: true);

            var exception = Assert.Throws<SettingsStorageException>(
                () => store.SaveAsync(new Sample { Name = "x", Value = 1 })
                    .GetAwaiter().GetResult(),
                "Отказ записи должен быть показан");

            Assert.Contains(targetPath, exception.UserMessage, "В сообщении указан целевой файл");
            Assert.Contains("Причина:", exception.UserMessage, "В сообщении указана причина");
            Assert.Equal(
                "неизменяемое содержимое",
                File.ReadAllText(blockingFile),
                "Исходный файл не изменён");
        });

        yield return Case("Хранилище: повреждённый JSON возвращает значения по умолчанию", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "sample.json");
            File.WriteAllText(path, "{ это не json");
            var store = new JsonFileStore(path, "тестовые настройки");

            var loaded = store.Load(() => new Sample { Name = "default" });

            Assert.Equal("default", loaded.Name, "Значение по умолчанию");
        });

        yield return Case("Хранилище: параллельные сохранения не портят файл", () =>
        {
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "sample.json");
            var store = new JsonFileStore(path, "тестовые настройки");

            var tasks = Enumerable.Range(1, 25)
                .Select(value => Task.Run(() =>
                    store.SaveAsync(new Sample { Name = "n" + value, Value = value })))
                .ToArray();

            Task.WaitAll(tasks);

            var loaded = store.Load(() => new Sample());
            Assert.True(
                loaded.Value >= 1 && loaded.Value <= 25,
                "Сохранено одно из параллельных значений");

            store.SaveAsync(new Sample { Name = "final", Value = 42 })
                .GetAwaiter().GetResult();
            Assert.Equal(
                42,
                new JsonFileStore(path, "тестовые настройки")
                    .Load(() => new Sample()).Value,
                "Результат сохранён после повторного открытия");
        });

        yield return Case("Donation Alerts: нулевые пороги восстанавливаются", () =>
        {
            using var directory = new TempDirectory();
            File.WriteAllText(
                Path.Combine(directory.Path, "donationalerts.json"),
                """
                {
                  "MusicOrdersEnabled": true,
                  "DonationThresholds": {
                    "RUB": { "Normal": 0, "SuperPriority": 0, "SkipTrack": 0 },
                    "EUR": { "Normal": 1.5, "SuperPriority": 2, "SkipTrack": 3 },
                    "USD": { "Normal": 2, "SuperPriority": 4, "SkipTrack": 5 }
                  }
                }
                """);

            var settings = new DonationAlertsSettingsStorage(directory.Path).Load();

            Assert.Equal(100m, settings.DonationThresholds["RUB"].Normal, "RUB Normal");
            Assert.Equal(200m, settings.DonationThresholds["RUB"].SuperPriority, "RUB SuperPriority");
            Assert.Equal(250m, settings.DonationThresholds["RUB"].SkipTrack, "RUB SkipTrack");
            Assert.Equal(1.5m, settings.DonationThresholds["EUR"].Normal, "EUR сохранён");
            Assert.Equal(4m, settings.DonationThresholds["USD"].SuperPriority, "USD сохранён");
        });

        yield return Case("Токены: сохранение, чтение, удаление и шифрование", () =>
        {
            using var directory = new TempDirectory();
            var storage = new DpapiProtectedStorage(directory.Path);

            storage.SaveAsync("test-key", "secret-value")
                .GetAwaiter().GetResult();

            Assert.Equal(
                "secret-value",
                storage.LoadAsync("test-key").GetAwaiter().GetResult(),
                "Прочитанное значение");

            var file = Directory.GetFiles(directory.Path, "*.dat").Single();
            var text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
            Assert.False(
                text.Contains("secret-value", StringComparison.Ordinal),
                "Открытый текст не записан на диск");

            storage.DeleteAsync("test-key").GetAwaiter().GetResult();
            Assert.Null(
                storage.LoadAsync("test-key").GetAwaiter().GetResult(),
                "После удаления значения нет");
        });
    }

    private static void MarkReadOnly(string path)
    {
        File.SetAttributes(
            path,
            File.GetAttributes(path) | FileAttributes.ReadOnly);
    }

    private static TestCase Case(string name, Action action) =>
        new(name, action);
}
