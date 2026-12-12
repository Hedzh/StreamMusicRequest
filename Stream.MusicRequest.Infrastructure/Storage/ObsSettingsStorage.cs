using System.Text.Json;
using Stream.MusicRequest.Core.Infrastructure.Storage;

namespace Stream.MusicRequest.Infrastructure.Storage;

public class ObsSettingsStorage
{
    private const string FileName =
        "obs.json";

    private readonly JsonFileStore _store;

    public ObsSettingsStorage(
        string storageDirectory)
    {
        if (string.IsNullOrWhiteSpace(
                storageDirectory))
        {
            throw new ArgumentException(
                "Путь к каталогу настроек не указан.",
                nameof(storageDirectory));
        }

        _store =
            new JsonFileStore(
                Path.Combine(
                    storageDirectory,
                    FileName),
                "настройки OBS",
                clearReadOnlyAttribute: true);
    }

    public ObsSettings Load()
    {
        return _store.Load(
            static () => new ObsSettings());
    }

    public Task SaveAsync(
        ObsSettings settings)
    {
        if (settings == null)
        {
            throw new ArgumentNullException(
                nameof(settings));
        }

        return _store.SaveAsync(
            settings);
    }
}

public class ObsSettings
{
    public string BindAddress { get; set; } =
        "127.0.0.1";

    public int WidgetPort { get; set; } =
        8765;

    public int AudioPort { get; set; } =
        8766;

    public double ScrollSpeed { get; set; } =
        60.0;

    public string DisplayMode { get; set; } =
        "CoverLeft";

    /// <summary>
    /// Настройки по умолчанию для кнопки «Сбросить» (SMR-036).
    /// </summary>
    public static ObsSettings CreateDefault()
    {
        return new ObsSettings();
    }
}

public class PlaybackSettingsStorage
{
    private const string FileName =
        "playback.json";

    private static readonly JsonSerializerOptions SerializerOptions =
        new()
        {
            WriteIndented = true
        };

    private readonly JsonFileStore _store;

    public PlaybackSettingsStorage(
        string storageDirectory)
    {
        if (string.IsNullOrWhiteSpace(
                storageDirectory))
        {
            throw new ArgumentException(
                "Путь к каталогу настроек не указан.",
                nameof(storageDirectory));
        }

        _store =
            new JsonFileStore(
                Path.Combine(
                    storageDirectory,
                    FileName),
                "настройки воспроизведения",
                clearReadOnlyAttribute: true);
    }

    public PlaybackSettings Load()
    {
        return _store.Load(
            static () => new PlaybackSettings());
    }

    public Task SaveAsync(
        PlaybackSettings settings)
    {
        if (settings == null)
        {
            throw new ArgumentNullException(
                nameof(settings));
        }

        settings.Volume =
            Math.Clamp(
                settings.Volume,
                0.0f,
                1.0f);

        settings.DefaultPlaylistUrl =
            settings.DefaultPlaylistUrl?.Trim()
            ?? string.Empty;

        return _store.SaveAsync(
            settings,
            SerializerOptions);
    }
}

public class PlaybackSettings
{
    public float Volume { get; set; } =
        0.75f;

    public string DefaultPlaylistUrl { get; set; } =
        string.Empty;

    public bool LoadDefaultPlaylistOnStartup { get; set; } =
        false;

    // "Playlist" is the backward-compatible default for existing playback.json files.
    public string MainMusicSource { get; set; } =
        "Playlist";

    /// <summary>
    /// Играла ли основная музыка на момент закрытия приложения.
    /// null — состояние неизвестно (старый файл настроек или активный режим
    /// зрительских заявок). false — пользователь оставил музыку на паузе,
    /// поэтому при следующем запуске она не должна включаться сама (N-02).
    /// </summary>
    public bool? MainMusicWasPlayingOnExit { get; set; }
}
