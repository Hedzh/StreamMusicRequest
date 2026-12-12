using Stream.MusicRequest.Core.Infrastructure.Storage;

namespace Stream.MusicRequest.App;

/// <summary>
/// Единое форматирование ошибок для диалогов: ошибки хранилища содержат
/// путь к файлу, причину и подсказку, остальные — исходный текст.
/// </summary>
internal static class ErrorMessages
{
    public static string Describe(
        Exception exception)
    {
        return exception is SettingsStorageException storageException
            ? storageException.UserMessage
            : exception.Message;
    }
}
