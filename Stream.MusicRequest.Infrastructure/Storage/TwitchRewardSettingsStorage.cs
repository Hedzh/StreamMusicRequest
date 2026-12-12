using Stream.MusicRequest.Core.Infrastructure.Storage;

namespace Stream.MusicRequest.Infrastructure.Storage;

public class TwitchRewardSettingsStorage
{
    private const string FileName =
        "twitch-rewards.json";

    private readonly JsonFileStore _store;

    public TwitchRewardSettingsStorage(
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
                "настройки наград Twitch",
                clearReadOnlyAttribute: true);
    }

    public Task<TwitchRewardSettings> LoadAsync()
    {
        return Task.FromResult(
            _store.Load(
                static () => new TwitchRewardSettings()));
    }

    public Task SaveAsync(
        TwitchRewardSettings settings)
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

public class TwitchRewardSettings
{
    public string OrderMusicRewardId { get; set; } =
        string.Empty;

    public string SkipTrackRewardId { get; set; } =
        string.Empty;
}
