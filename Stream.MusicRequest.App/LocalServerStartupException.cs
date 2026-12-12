namespace Stream.MusicRequest.App;

/// <summary>
/// Ошибка запуска локальных HTTP-серверов SMR (занятый порт, недоступный адрес).
/// Позволяет показать пользователю понятное сообщение вместо необработанного
/// исключения CLR (SMR-014).
/// </summary>
public sealed class LocalServerStartupException : Exception
{
    public LocalServerStartupException(
        string message,
        Exception? innerException = null)
        : base(
            message,
            innerException)
    {
    }
}
