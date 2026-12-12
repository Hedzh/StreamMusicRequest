namespace Stream.MusicRequest.Core.Net;

/// <summary>
/// Разбор строки запроса локальных HTTP-серверов.
/// Выделено отдельно, чтобы маршрутизация (SMR-044) была покрыта тестами.
/// </summary>
public static class HttpRequestLine
{
    public const string RootPath = "/";

    /// <summary>
    /// Возвращает путь без query-string и fragment.
    /// Абсолютная форма запроса (http://host/path?query) тоже поддерживается.
    /// </summary>
    public static string NormalizePath(
        string? rawTarget)
    {
        if (string.IsNullOrWhiteSpace(rawTarget))
        {
            return RootPath;
        }

        var target = rawTarget.Trim();

        if (Uri.TryCreate(
                target,
                UriKind.Absolute,
                out var absolute) &&
            (string.Equals(absolute.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(absolute.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            target = absolute.PathAndQuery;
        }

        var separatorIndex =
            target.IndexOfAny(['?', '#']);

        if (separatorIndex >= 0)
        {
            target = target[..separatorIndex];
        }

        if (target.Length == 0)
        {
            return RootPath;
        }

        return target.StartsWith('/')
            ? target
            : "/" + target;
    }
}

/// <summary>
/// Разрешённые HTTP-методы локальных серверов: только чтение.
/// </summary>
public static class HttpMethodPolicy
{
    public const string Get = "GET";

    public const string Head = "HEAD";

    public static bool IsReadOnlyMethod(
        string? method)
    {
        return string.Equals(method, Get, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(method, Head, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsHead(
        string? method)
    {
        return string.Equals(method, Head, StringComparison.OrdinalIgnoreCase);
    }
}
