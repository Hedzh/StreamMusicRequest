using System.Diagnostics;
using System.Text;
using Stream.MusicRequest.Core.Diagnostics;

namespace Stream.MusicRequest.Core.Infrastructure.Storage;

public static class AtomicFile
{
    private static readonly TimeSpan[] RetryDelays =
    {
        TimeSpan.FromMilliseconds(40),
        TimeSpan.FromMilliseconds(120),
        TimeSpan.FromMilliseconds(350)
    };

    private const long SlowWriteThresholdMs = 150;

    public static Task WriteAllTextAsync(
        string path,
        string content,
        CancellationToken cancellationToken = default,
        bool clearReadOnlyAttribute = false)
    {
        return WriteAllBytesAsync(
            path,
            new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false)
                .GetBytes(content),
            cancellationToken,
            clearReadOnlyAttribute);
    }

    public static async Task WriteAllBytesAsync(
        string path,
        byte[] bytes,
        CancellationToken cancellationToken = default,
        bool clearReadOnlyAttribute = false)
    {
        var total = Stopwatch.StartNew();
        var directory = Path.GetDirectoryName(path);

        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException(
                "Не удалось определить каталог для файла настроек.",
                nameof(path));
        }

        var stage = Stopwatch.StartNew();
        Directory.CreateDirectory(directory);
        var directoryMs = stage.ElapsedMilliseconds;

        var tempPath =
            path +
            ".tmp-" +
            Guid.NewGuid().ToString("N");
        var backupPath =
            path +
            ".backup-" +
            Guid.NewGuid().ToString("N");

        try
        {
            stage.Restart();

            long createMs;
            long writeMs;
            long flushMs;

            await using (var stream = new FileStream(
                             tempPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             bufferSize: 4096,
                             FileOptions.Asynchronous |
                             FileOptions.WriteThrough))
            {
                createMs = stage.ElapsedMilliseconds;

                stage.Restart();
                await stream.WriteAsync(bytes, cancellationToken);
                writeMs = stage.ElapsedMilliseconds;

                stage.Restart();
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
                flushMs = stage.ElapsedMilliseconds;
            }

            stage.Restart();
            var attempts = await ReplaceAsync(
                tempPath,
                path,
                backupPath,
                clearReadOnlyAttribute,
                cancellationToken);
            var replaceMs = stage.ElapsedMilliseconds;
            var totalMs = total.ElapsedMilliseconds;

            FileLogger.Debug(
                $"Запись {path}: каталог={directoryMs} мс, " +
                $"создание файла={createMs} мс, " +
                $"запись={writeMs} мс, " +
                $"сброс на диск={flushMs} мс, " +
                $"замена={replaceMs} мс, " +
                $"попыток={attempts}, " +
                $"всего={totalMs} мс.");

            if (totalMs >= SlowWriteThresholdMs ||
                attempts > 1)
            {
                FileLogger.Info(
                    $"Сохранение {Path.GetFileName(path)} заняло " +
                    $"{totalMs} мс (попыток замены: {attempts}; " +
                    $"сброс на диск: {flushMs} мс).");
            }
        }
        finally
        {
            TryDelete(tempPath);
        }
    }

    private static async Task<int> ReplaceAsync(
        string tempPath,
        string targetPath,
        string backupPath,
        bool clearReadOnlyAttribute,
        CancellationToken cancellationToken)
    {
        IOException? lastIOException = null;

        for (var attempt = 0;
             attempt <= RetryDelays.Length;
             attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(
                    RetryDelays[attempt - 1],
                    cancellationToken);
            }

            var targetWasReadOnly = false;
            var readOnlyAttributeCleared = false;

            try
            {
                if (File.Exists(targetPath))
                {
                    var attributes = File.GetAttributes(targetPath);
                    targetWasReadOnly =
                        (attributes & FileAttributes.ReadOnly) != 0;

                    if (targetWasReadOnly &&
                        !clearReadOnlyAttribute)
                    {
                        throw new UnauthorizedAccessException(
                            $"Файл «{targetPath}» имеет атрибут «Только чтение».");
                    }

                    using (new FileStream(
                               targetPath,
                               FileMode.Open,
                               FileAccess.Read,
                               FileShare.ReadWrite |
                               FileShare.Delete))
                    {
                        if (targetWasReadOnly)
                        {
                            try
                            {
                                File.SetAttributes(
                                    targetPath,
                                    attributes & ~FileAttributes.ReadOnly);
                                readOnlyAttributeCleared = true;
                            }
                            catch (Exception exception)
                                when (exception is IOException or
                                      UnauthorizedAccessException)
                            {
                                throw new UnauthorizedAccessException(
                                    $"Не удалось снять атрибут «Только чтение» с файла «{targetPath}»: " +
                                    exception.Message,
                                    exception);
                            }

                            FileLogger.Info(
                                $"Перед сохранением снят атрибут «Только чтение» только с файла: {targetPath}.");
                        }

                        File.Replace(
                            tempPath,
                            targetPath,
                            backupPath);
                    }

                    TryDelete(backupPath);
                }
                else
                {
                    File.Move(
                        tempPath,
                        targetPath);
                }

                return attempt + 1;
            }
            catch (Exception exception)
                when (exception is IOException or
                      UnauthorizedAccessException)
            {
                var restoreFailure = RestoreOriginalFile(
                    backupPath,
                    targetPath);

                if (restoreFailure == null &&
                    readOnlyAttributeCleared)
                {
                    restoreFailure = RestoreReadOnlyAttribute(
                        targetPath);
                }

                if (restoreFailure != null)
                {
                    var recoveryException = new IOException(
                        $"Не удалось безопасно восстановить исходный файл «{targetPath}». " +
                        $"Сохранённая копия: «{backupPath}».",
                        new AggregateException(exception, restoreFailure));

                    FileLogger.Error(
                        recoveryException.Message,
                        recoveryException);

                    throw recoveryException;
                }

                if (exception is UnauthorizedAccessException ||
                    attempt == RetryDelays.Length)
                {
                    throw;
                }

                lastIOException = exception as IOException;
            }
        }

        throw lastIOException ??
            new IOException(
                $"Не удалось атомарно заменить файл «{targetPath}».");
    }

    private static Exception? RestoreOriginalFile(
        string backupPath,
        string targetPath)
    {
        if (!File.Exists(backupPath))
        {
            return null;
        }

        try
        {
            if (File.Exists(targetPath))
            {
                File.Replace(
                    backupPath,
                    targetPath,
                    null);
            }
            else
            {
                File.Move(
                    backupPath,
                    targetPath);
            }

            return null;
        }
        catch (Exception exception)
            when (exception is IOException or
                  UnauthorizedAccessException)
        {
            return exception;
        }
    }

    private static Exception? RestoreReadOnlyAttribute(
        string targetPath)
    {
        if (!File.Exists(targetPath))
        {
            return null;
        }

        try
        {
            var attributes = File.GetAttributes(targetPath);

            if ((attributes & FileAttributes.ReadOnly) == 0)
            {
                File.SetAttributes(
                    targetPath,
                    attributes | FileAttributes.ReadOnly);
            }

            return null;
        }
        catch (Exception exception)
            when (exception is IOException or
                  UnauthorizedAccessException)
        {
            return exception;
        }
    }

    private static void TryDelete(
        string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception)
            when (exception is IOException or
                  UnauthorizedAccessException)
        {
            FileLogger.Error(
                $"Не удалось удалить временный файл «{path}»: {exception.Message}",
                exception);
        }
    }
}
