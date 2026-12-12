using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.Core.Models;
using Stream.MusicRequest.Core.Presentation;
using Stream.MusicRequest.Core.Services;

namespace Stream.MusicRequest.Tests;

internal static class PresentationTests
{
    public static IEnumerable<TestCase> All()
    {
        // ---- Подпись текущего трека (N-05) ----

        yield return Case("Подпись: основная музыка без заказчика", () =>
        {
            var text = TrackSubtitleFormatter.Format(
                new Track
                {
                    Album = "Chuck",
                    RequestSource = RequestSources.MyWave,
                    RequestMode = RequestModes.Radio,
                    RequestedBy = string.Empty
                });

            Assert.Contains("Chuck", text, "Название альбома");
            Assert.Contains("Моя волна", text, "Источник");
            Assert.Contains("Радио", text, "Режим");
            Assert.DoesNotContain("Заказал", text, "У основной музыки не должно быть заказчика");
            Assert.DoesNotContain("неизвестно", text, "Не должно быть «неизвестно»");
        });

        yield return Case("Подпись: заявка зрителя с заказчиком", () =>
        {
            var text = TrackSubtitleFormatter.Format(
                new Track
                {
                    Album = "Album",
                    RequestSource = RequestSources.Twitch,
                    RequestMode = RequestModes.Normal,
                    RequestedBy = "viewer"
                });

            Assert.Contains("Twitch", text, "Источник заявки");
            Assert.Contains("Обычный", text, "Режим заказа");
            Assert.Contains("Заказал: viewer", text, "Имя заказчика");
        });

        yield return Case("Подпись: ручное добавление без заказчика", () =>
        {
            var text = TrackSubtitleFormatter.Format(
                new Track
                {
                    Album = "Album",
                    RequestSource = RequestSources.Manual,
                    RequestMode = RequestModes.Empty,
                    RequestedBy = string.Empty
                });

            Assert.Contains("Ручное добавление", text, "Источник ручной заявки");
            Assert.DoesNotContain("Заказал", text, "Заказчика нет");
            Assert.DoesNotContain("Twitch", text, "Ручная заявка не должна быть Twitch");
        });

        yield return Case("Подпись: пустой альбом", () =>
        {
            var text = TrackSubtitleFormatter.Format(
                new Track
                {
                    Album = null,
                    RequestSource = RequestSources.MyWave,
                    RequestMode = RequestModes.Radio
                });

            Assert.Contains("Без альбома", text, "Заглушка для пустого альбома");
        });

        yield return Case("Подпись: отсутствующий трек", () =>
        {
            Assert.Equal("—", TrackSubtitleFormatter.Format(null), "Для null трека");
        });

        // ---- Политика запуска на паузе (N-02) ----

        yield return Case("Пауза: неизвестное состояние — играем", () =>
        {
            Assert.False(PlaybackStartPolicy.ShouldStartPaused(null), "Старый файл настроек");
        });

        yield return Case("Пауза: играло — играем", () =>
        {
            Assert.False(PlaybackStartPolicy.ShouldStartPaused(true), "Музыка играла при закрытии");
        });

        yield return Case("Пауза: стояло на паузе — не играем", () =>
        {
            Assert.True(PlaybackStartPolicy.ShouldStartPaused(false), "Музыка была на паузе");
        });

        yield return Case("Пауза: состояние фиксируется только для основной музыки", () =>
        {
            Assert.True(
                PlaybackStartPolicy.CaptureMainMusicWasPlaying(true, true) == true,
                "Основная музыка играла");

            Assert.True(
                PlaybackStartPolicy.CaptureMainMusicWasPlaying(true, false) == false,
                "Основная музыка на паузе");

            Assert.Null(
                PlaybackStartPolicy.CaptureMainMusicWasPlaying(false, true),
                "Режим зрительских заявок не сохраняет паузу основной музыки");
        });
    }

    private static TestCase Case(string name, Action action) => new(name, action);
}
