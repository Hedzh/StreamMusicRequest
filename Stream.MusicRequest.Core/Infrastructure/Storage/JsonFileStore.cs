using System.Collections.Concurrent;
using System.Text.Json;
using Stream.MusicRequest.Core.Diagnostics;

namespace Stream.MusicRequest.Core.Infrastructure.Storage;

/// <summary>
/// Общий механизм чтения и сохранения JSON-настроек.
/// Гарантирует: каталог существует, запись атомарна, одновременные
/// сохранения одного файла выполняются по очереди, а ошибки содержат путь
/// и понятную причину.
/// </summary>
public sealed class JsonFileStore
{
    private static readonly ConcurrentDictionary<
        string,
        SemaphoreSlim> PathLocks =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions IndentedOptions =
        new()
        {
            WriteIndented = true
        };

    private static readonly TimeSpan[] ReadRetryDelays =
    {
        TimeSpan.FromMilliseconds(40),
        TimeSpan.FromMilliseconds(120)
    };

    private readonly string _filePath;

    private readonly string _operation;

    private readonly bool _clearReadOnlyAttribute;

    public JsonFileStore(
        string filePath,
        string operation,
        bool clearReadOnlyAttribute = false)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException(
                "Путь к файлу настроек не указан.",
                nameof(filePath));
        }

        _filePath = filePath;
        _operation = operation;
        _clearReadOnlyAttribute = clearReadOnlyAttribute;
    }

    public string FilePath =>
        _filePath;

    public T Load<T>(
        Func<T> createDefault,
        JsonSerializerOptions? options = null)
    {
        if (createDefault == null)
        {
            throw new ArgumentNullException(
                nameof(createDefault));
        }

        try
        {
            if (!File.Exists(_filePath))
            {
                return createDefault();
            }

            var json =
                ReadAllTextWithRetry(
                    _filePath);

            var value =
                JsonSerializer.Deserialize<T>(
                    json,
                    options);

            if (value == null)
            {
                FileLogger.Error(
                    $"Файл {_filePath} пуст или содержит null. Используются значения по умолчанию.");

                return createDefault();
            }

            return value;
        }
        catch (JsonException exception)
        {
            FileLogger.Error(
                $"Файл {_filePath} повреждён и будет заменён при следующем сохранении. Используются значения по умолчанию.",
                exception);

            return createDefault();
        }
        catch (Exception exception)
            when (exception is IOException or
                  UnauthorizedAccessException)
        {
            FileLogger.Error(
                $"Не удалось прочитать {_operation} из {_filePath}.",
                exception);

            throw new SettingsStorageException(
                _operation,
                _filePath,
                exception,
                "прочитать");
        }
    }

    public async Task SaveAsync<T>(
        T value,
        JsonSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (value == null)
        {
            throw new ArgumentNullException(
                nameof(value));
        }

        var json =
            JsonSerializer.Serialize(
                value,
                options ?? IndentedOptions);

        var total = System.Diagnostics.Stopwatch.StartNew();

        var semaphore =
            PathLocks.GetOrAdd(
                _filePath,
                _ => new SemaphoreSlim(1, 1));

        await semaphore.WaitAsync(
            cancellationToken);

        var lockWaitMs =
            total.ElapsedMilliseconds;

        try
        {
            Directory.CreateDirectory(
                Path.GetDirectoryName(_filePath)!);

            await AtomicFile.WriteAllTextAsync(
                _filePath,
                json,
                cancellationToken,
                _clearReadOnlyAttribute);

            var totalMs =
                total.ElapsedMilliseconds;

            FileLogger.Debug(
                $"Сохранение {_operation}: ожидание блокировки={lockWaitMs} мс, " +
                $"всего={totalMs} мс.");

            if (lockWaitMs >= 100 ||
                totalMs >= 300)
            {
                FileLogger.Info(
                    $"Сохранение {_operation} заняло {totalMs} мс " +
                    $"(ожидание блокировки: {lockWaitMs} мс).");
            }
        }
        catch (Exception exception)
        {
            var storageException =
                new SettingsStorageException(
                    _operation,
                    _filePath,
                    exception);

            FileLogger.Error(
                $"Не удалось сохранить {_operation} в {_filePath}: {exception.Message}",
                exception);

            throw storageException;
        }
        finally
        {
            semaphore.Release();
        }
    }

    private static string ReadAllTextWithRetry(
        string path)
    {
        Exception? lastException = null;

        for (var attempt = 0;
             attempt <= ReadRetryDelays.Length;
             attempt++)
        {
            if (attempt > 0)
            {
                System.Threading.Thread.Sleep(
                    ReadRetryDelays[attempt - 1]);
            }

            try
            {
                return File.ReadAllText(
                    path);
            }
            catch (Exception exception)
                when (exception is IOException ||
                      exception is UnauthorizedAccessException)
            {
                lastException = exception;
            }
        }

        throw lastException ??
            new IOException(
                $"Не удалось прочитать файл {path}.");
    }
}
