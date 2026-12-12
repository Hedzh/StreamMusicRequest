using System.Diagnostics;
using System.Text;
using Stream.MusicRequest.Core.Infrastructure.Storage;

namespace Stream.MusicRequest.Core.Diagnostics;

public static class FileLogger
{
    private static readonly object SyncRoot = new();

    private static readonly TimeSpan[] RetryDelays =
    {
        TimeSpan.FromMilliseconds(40),
        TimeSpan.FromMilliseconds(120)
    };

    private static long _writeCount;
    private static long _slowWriteCount;
    private static long _maxWriteMs;

    /// <summary>
    /// Статистика записи журнала: помогает отличить задержки файловой
    /// системы или антивируса от задержек самого приложения.
    /// </summary>
    public static string GetDiagnostics()
    {
        lock (SyncRoot)
        {
            return
                $"Журнал: записей={_writeCount}, " +
                $"медленных (>=80 мс)={_slowWriteCount}, " +
                $"максимум={_maxWriteMs} мс.";
        }
    }

    private static string PrimaryLogDirectory =>
        StoragePaths.LogsDirectory;

    public static void Info(
        string message)
    {
        Write(
            "INFO",
            message);
    }

    /// <summary>
    /// Подробная диагностика (движение ползунков, промежуточные шаги перемотки).
    /// По умолчанию отключена, включается переменной окружения SMR_DEBUG_LOG=1.
    /// </summary>
    public static bool IsDebugEnabled =>
        string.Equals(
            Environment.GetEnvironmentVariable("SMR_DEBUG_LOG"),
            "1",
            StringComparison.Ordinal);

    public static void Debug(
        string message)
    {
        if (!IsDebugEnabled)
        {
            return;
        }

        Write(
            "DEBUG",
            message);
    }

    public static void Error(
        string message,
        Exception? exception = null)
    {
        if (exception != null)
        {
            message +=
                Environment.NewLine +
                exception;
        }

        Write(
            "ERROR",
            message);
    }

    private static void Write(
        string level,
        string message)
    {
        var now = DateTime.Now;

        var text =
            $"[{now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}" +
            Environment.NewLine;

        lock (SyncRoot)
        {
            var stopwatch = Stopwatch.StartNew();

            var written =
                TryAppend(
                    PrimaryLogDirectory,
                    now,
                    text,
                    out var error);

            var elapsedMs =
                stopwatch.ElapsedMilliseconds;

            _writeCount++;

            if (elapsedMs > _maxWriteMs)
            {
                _maxWriteMs = elapsedMs;
            }

            if (elapsedMs >= 80)
            {
                _slowWriteCount++;
            }

            if (!written)
            {
                Trace.WriteLine(
                    $"SMR не удалось записать журнал в '{PrimaryLogDirectory}': {error}");

                return;
            }
        }
    }

    private static bool TryAppend(
        string directory,
        DateTime now,
        string text,
        out string? error)
    {
        error = null;

        var logFilePath =
            Path.Combine(
                directory,
                $"app-{now:yyyy-MM-dd}.log");

        for (var attempt = 0;
             attempt <= RetryDelays.Length;
             attempt++)
        {
            if (attempt > 0)
            {
                System.Threading.Thread.Sleep(
                    RetryDelays[attempt - 1]);
            }

            try
            {
                Directory.CreateDirectory(
                    directory);

                File.AppendAllText(
                    logFilePath,
                    text,
                    Encoding.UTF8);

                return true;
            }
            catch (UnauthorizedAccessException exception)
            {
                // Постоянный отказ доступа не лечится повторами.
                error = exception.Message;

                return false;
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }
        }

        return false;
    }
}
