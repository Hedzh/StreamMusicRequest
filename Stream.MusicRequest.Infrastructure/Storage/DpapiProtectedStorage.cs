using System.Security.Cryptography;
using System.Text;
using Stream.MusicRequest.Core.Diagnostics;
using Stream.MusicRequest.Core.Infrastructure.Storage;

namespace Stream.MusicRequest.Infrastructure.Storage;

public class DpapiProtectedStorage : IProtectedStorage
{
    private readonly string _storageDirectory;

    public DpapiProtectedStorage(
        string storageDirectory)
    {
        if (string.IsNullOrWhiteSpace(
                storageDirectory))
        {
            throw new ArgumentException(
                "Путь к каталогу авторизации не указан.",
                nameof(storageDirectory));
        }

        _storageDirectory = storageDirectory;

        Directory.CreateDirectory(
            _storageDirectory);
    }

    public async Task SaveAsync(
        string key,
        string value)
    {
        var filePath = GetFilePath(key);

        var plainBytes =
            Encoding.UTF8.GetBytes(value);

        var encryptedBytes =
            ProtectedData.Protect(
                plainBytes,
                null,
                DataProtectionScope.CurrentUser);

        try
        {
            await AtomicFile.WriteAllBytesAsync(
                filePath,
                encryptedBytes);
        }
        catch (Exception exception)
        {
            FileLogger.Error(
                $"Не удалось сохранить токен авторизации в {filePath}: {exception.Message}",
                exception);

            throw new SettingsStorageException(
                "токен авторизации",
                filePath,
                exception);
        }
    }

    public async Task<string?> LoadAsync(
        string key)
    {
        var filePath = GetFilePath(key);

        if (!File.Exists(filePath))
        {
            return null;
        }

        var encryptedBytes =
            await File.ReadAllBytesAsync(
                filePath);

        var plainBytes =
            ProtectedData.Unprotect(
                encryptedBytes,
                null,
                DataProtectionScope.CurrentUser);

        return Encoding.UTF8.GetString(
            plainBytes);
    }

    public Task DeleteAsync(
        string key)
    {
        var filePath = GetFilePath(key);

        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
        catch (Exception exception)
        {
            FileLogger.Error(
                $"Не удалось удалить файл токена {filePath}: {exception.Message}",
                exception);
        }

        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(
        string key)
    {
        var filePath = GetFilePath(key);

        return Task.FromResult(
            File.Exists(filePath));
    }

    private string GetFilePath(
        string key)
    {
        var safeKey =
            Convert.ToHexString(
                Encoding.UTF8.GetBytes(key));

        return Path.Combine(
            _storageDirectory,
            $"{safeKey}.dat");
    }
}
