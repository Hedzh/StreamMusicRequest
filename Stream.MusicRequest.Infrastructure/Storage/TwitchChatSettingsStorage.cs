using Stream.MusicRequest.Core.Infrastructure.Storage;
using Stream.MusicRequest.Infrastructure.Models;

namespace Stream.MusicRequest.Infrastructure.Storage;

public class TwitchChatSettingsStorage
{
    private const string FileName = "twitch-chat-settings.json";

    private readonly JsonFileStore _store;

    public TwitchChatSettingsStorage(string storageDirectory)
    {
        if (string.IsNullOrWhiteSpace(storageDirectory))
        {
            throw new ArgumentException(
                "Путь к каталогу настроек не указан.",
                nameof(storageDirectory));
        }

        _store = new JsonFileStore(
            Path.Combine(storageDirectory, FileName),
            "настройки сообщений Twitch",
            clearReadOnlyAttribute: true);
    }

    public Task<TwitchChatSettings> LoadAsync()
    {
        return Task.FromResult(
            _store.Load(
                static () => new TwitchChatSettings()));
    }

    public Task SaveAsync(TwitchChatSettings settings)
    {
        if (settings == null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        return _store.SaveAsync(settings);
    }
}
