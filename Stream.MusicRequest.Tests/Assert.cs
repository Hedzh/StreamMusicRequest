namespace Stream.MusicRequest.Tests;

/// <summary>
/// Минимальный набор проверок без внешних пакетов: тестовый проект должен
/// собираться и запускаться в офлайн-окружении (xUnit/MSTest недоступны).
/// </summary>
public sealed class AssertionException : Exception
{
    public AssertionException(string message)
        : base(message)
    {
    }
}

public static class Assert
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new AssertionException(message);
        }
    }

    public static void False(bool condition, string message)
    {
        True(!condition, message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException(
                $"{message}. Ожидалось: «{expected}», получено: «{actual}».");
        }
    }

    public static void NotEqual<T>(T notExpected, T actual, string message)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
        {
            throw new AssertionException(
                $"{message}. Значение не должно быть «{actual}».");
        }
    }

    public static void Null(object? value, string message)
    {
        if (value != null)
        {
            throw new AssertionException(
                $"{message}. Ожидалось null, получено «{value}».");
        }
    }

    public static void NotNull(object? value, string message)
    {
        if (value == null)
        {
            throw new AssertionException(
                $"{message}. Ожидалось значение, получено null.");
        }
    }

    public static void Contains(string expectedSubstring, string? actual, string message)
    {
        if (actual == null ||
            !actual.Contains(expectedSubstring, StringComparison.OrdinalIgnoreCase))
        {
            throw new AssertionException(
                $"{message}. Строка «{actual}» не содержит «{expectedSubstring}».");
        }
    }

    public static void DoesNotContain(string unexpectedSubstring, string? actual, string message)
    {
        if (actual != null &&
            actual.Contains(unexpectedSubstring, StringComparison.OrdinalIgnoreCase))
        {
            throw new AssertionException(
                $"{message}. Строка «{actual}» не должна содержать «{unexpectedSubstring}».");
        }
    }

    public static TException Throws<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException exception)
        {
            return exception;
        }
        catch (Exception exception)
        {
            throw new AssertionException(
                $"{message}. Ожидалось {typeof(TException).Name}, получено {exception.GetType().Name}.");
        }

        throw new AssertionException(
            $"{message}. Ожидалось исключение {typeof(TException).Name}, но его не было.");
    }
}

public sealed record TestCase(string Name, Action Run);

public static class TestRunner
{
    public static int Run(IEnumerable<TestCase> cases)
    {
        var passed = 0;
        var failed = 0;

        foreach (var test in cases)
        {
            try
            {
                test.Run();
                passed++;
                Console.WriteLine($"[PASS] {test.Name}");
            }
            catch (Exception exception)
            {
                failed++;
                Console.WriteLine($"[FAIL] {test.Name}");
                Console.WriteLine($"       {exception.GetType().Name}: {exception.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine(
            $"Всего: {passed + failed}; успешно: {passed}; провалено: {failed}; пропущено: 0.");

        return failed == 0 ? 0 : 1;
    }
}
