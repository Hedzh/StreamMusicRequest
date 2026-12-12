using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.Infrastructure.Storage;

namespace Stream.MusicRequest.Tests;

internal static class SettingsTests
{
    public static IEnumerable<TestCase> All()
    {
        // ---- OBS: значения по умолчанию и сброс (SMR-036) ----

        yield return Case("OBS: значения по умолчанию", () =>
        {
            var settings = ObsSettings.CreateDefault();

            Assert.Equal("127.0.0.1", settings.BindAddress, "Адрес по умолчанию");
            Assert.Equal(8765, settings.WidgetPort, "Порт виджета");
            Assert.Equal(8766, settings.AudioPort, "Порт аудио");
            Assert.Equal(60.0, settings.ScrollSpeed, "Скорость текста");
            Assert.Equal("CoverLeft", settings.DisplayMode, "Режим отображения");
        });

        yield return Case("OBS: сохранение и загрузка настроек", () =>
        {
            using var directory = new TempDirectory();
            var storage = new ObsSettingsStorage(directory.Path);

            storage.SaveAsync(new ObsSettings
            {
                BindAddress = "0.0.0.0",
                WidgetPort = 9001,
                AudioPort = 9002,
                ScrollSpeed = 120,
                DisplayMode = "CoverBottom"
            }).GetAwaiter().GetResult();

            var loaded = storage.Load();

            Assert.Equal("0.0.0.0", loaded.BindAddress, "Адрес");
            Assert.Equal(9001, loaded.WidgetPort, "Порт виджета");
            Assert.Equal(9002, loaded.AudioPort, "Порт аудио");
            Assert.Equal(120.0, loaded.ScrollSpeed, "Скорость");
            Assert.Equal("CoverBottom", loaded.DisplayMode, "Режим");
        });

        yield return Case("OBS: повреждённый файл даёт значения по умолчанию", () =>
        {
            using var directory = new TempDirectory();
            File.WriteAllText(
                Path.Combine(directory.Path, "obs.json"),
                "{ not a json");

            var loaded = new ObsSettingsStorage(directory.Path).Load();

            Assert.Equal("127.0.0.1", loaded.BindAddress, "Адрес после сбоя");
            Assert.Equal("CoverLeft", loaded.DisplayMode, "Режим после сбоя");
        });

        // ---- Воспроизведение: сохранение состояния (N-02) ----

        yield return Case("Воспроизведение: новые настройки по умолчанию", () =>
        {
            using var directory = new TempDirectory();
            var storage = new PlaybackSettingsStorage(directory.Path);

            var settings = storage.Load();

            Assert.Equal(0.75f, settings.Volume, "Громкость по умолчанию");
            Assert.Equal("Playlist", settings.MainMusicSource, "Источник по умолчанию");
            Assert.Null(settings.MainMusicWasPlayingOnExit, "Состояние паузы неизвестно");
            Assert.False(settings.LoadDefaultPlaylistOnStartup, "Автозагрузка выключена");
        });

        yield return Case("Воспроизведение: состояние паузы сохраняется", () =>
        {
            using var directory = new TempDirectory();
            var storage = new PlaybackSettingsStorage(directory.Path);

            storage.SaveAsync(new PlaybackSettings
            {
                Volume = 0.5f,
                DefaultPlaylistUrl = "  https://music.yandex.ru/playlists/abc  ",
                LoadDefaultPlaylistOnStartup = true,
                MainMusicSource = "MyWave",
                MainMusicWasPlayingOnExit = false
            }).GetAwaiter().GetResult();

            var loaded = storage.Load();

            Assert.Equal(0.5f, loaded.Volume, "Громкость");
            Assert.Equal("https://music.yandex.ru/playlists/abc", loaded.DefaultPlaylistUrl, "Ссылка обрезана");
            Assert.True(loaded.LoadDefaultPlaylistOnStartup, "Автозагрузка");
            Assert.Equal("MyWave", loaded.MainMusicSource, "Источник");
            Assert.True(loaded.MainMusicWasPlayingOnExit == false, "Музыка стояла на паузе");
        });

        yield return Case("Воспроизведение: громкость ограничивается диапазоном", () =>
        {
            using var directory = new TempDirectory();
            var storage = new PlaybackSettingsStorage(directory.Path);

            storage.SaveAsync(new PlaybackSettings { Volume = 5f }).GetAwaiter().GetResult();
            Assert.Equal(1f, storage.Load().Volume, "Максимум громкости");

            storage.SaveAsync(new PlaybackSettings { Volume = -3f }).GetAwaiter().GetResult();
            Assert.Equal(0f, storage.Load().Volume, "Минимум громкости");
        });

        yield return Case("Воспроизведение: старый файл без флага паузы совместим", () =>
        {
            using var directory = new TempDirectory();

            File.WriteAllText(
                Path.Combine(directory.Path, "playback.json"),
                """
                {
                  "Volume": 0.4,
                  "DefaultPlaylistUrl": "",
                  "LoadDefaultPlaylistOnStartup": false,
                  "MainMusicSource": "MyWave"
                }
                """);

            var loaded = new PlaybackSettingsStorage(directory.Path).Load();

            Assert.Equal("MyWave", loaded.MainMusicSource, "Старый источник");
            Assert.Null(loaded.MainMusicWasPlayingOnExit, "Старый файл не содержит состояние паузы");
        });

        // ---- Константы источников ----

        yield return Case("Источники: стабильные строки интерфейса", () =>
        {
            Assert.Equal("Twitch", RequestSources.Twitch, "Twitch");
            Assert.Equal("Donation Alerts", RequestSources.DonationAlerts, "Donation Alerts");
            Assert.Equal("Ручное добавление", RequestSources.Manual, "Ручное добавление");
        });
    }

    private static TestCase Case(string name, Action action) => new(name, action);
}
