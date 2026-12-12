namespace Stream.MusicRequest.Core.Infrastructure.Storage;

/// <summary>
/// Ошибка сохранения пользовательских данных с точной причиной и путём.
/// Позволяет показать пользователю понятное сообщение вместо
/// универсального «отказано в доступе».
/// </summary>
public sealed class SettingsStorageException : IOException
{
    public SettingsStorageException(
        string operation,
        string filePath,
        Exception innerException,
        string action = "сохранить")
        : base(
            BuildMessage(
                operation,
                filePath,
                innerException,
                action),
            innerException)
    {
        Operation = operation;
        FilePath = filePath;
    }

    public string Operation { get; }

    public string FilePath { get; }

    /// <summary>
    /// Текст для пользователя: что не сохранено, где лежит файл,
    /// в чём причина и что можно сделать.
    /// </summary>
    public string UserMessage =>
        Message +
        Environment.NewLine +
        Environment.NewLine +
        "Файл: " +
        FilePath +
        Environment.NewLine +
        BuildHint(InnerException);

    private static string BuildMessage(
        string operation,
        string filePath,
        Exception? exception,
        string action)
    {
        var reason =
            DescribeReason(
                exception);

        return
            $"Не удалось {action} {operation}.{Environment.NewLine}" +
            $"Причина: {reason}";
    }

    private static string DescribeReason(
        Exception? exception)
    {
        for (var current = exception;
             current != null;
             current = current.InnerException)
        {
            if (current is UnauthorizedAccessException)
            {
                return
                    current.Message;
            }

            if (current is DirectoryNotFoundException)
            {
                return
                    "каталог настроек не найден.";
            }

            if (current is PathTooLongException)
            {
                return
                    "слишком длинный путь к файлу.";
            }

            if (current is IOException)
            {
                return
                    $"файл занят или недоступен ({current.Message})";
            }
        }

        return exception?.Message ??
            "неизвестная ошибка.";
    }

    private static string BuildHint(
        Exception? exception)
    {
        for (var current = exception;
             current != null;
             current = current.InnerException)
        {
            if (current is UnauthorizedAccessException)
            {
                return
                    "Проверьте, что Windows разрешает приложению изменить этот файл. " +
                    "Приложение не меняет ACL, владельца или права каталога.";
            }

            if (current is IOException)
            {
                return
                    "Закройте программу, которая может держать файл открытым " +
                    "(антивирус, синхронизация, другой экземпляр SMR), и повторите.";
            }
        }

        return
            "Проверьте свободное место и доступность файла и каталога данных SMR.";
    }
}
