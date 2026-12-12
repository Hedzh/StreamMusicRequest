using Stream.MusicRequest.Core.Infrastructure.Storage;
using Stream.MusicRequest.Core.Models;

namespace Stream.MusicRequest.Infrastructure.Storage;

public class BanStorage : IBanStorage
{
    private const string FileName =
        "bans.json";

    private readonly JsonFileStore _store;

    public BanStorage(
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
                "список блокировок",
                clearReadOnlyAttribute: false);
    }

    public BanStorageModel Load()
    {
        return _store.Load(
            static () => new BanStorageModel());
    }

    public Task SaveAsync(
        BanStorageModel data)
    {
        if (data == null)
        {
            throw new ArgumentNullException(
                nameof(data));
        }

        return _store.SaveAsync(
            data);
    }
}
