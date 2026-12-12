using Stream.MusicRequest.Core.Diagnostics;
using Stream.MusicRequest.Core.Net;

namespace Stream.MusicRequest.Tests;

internal static class HttpAndLogTests
{
    public static IEnumerable<TestCase> All()
    {
        // ---- Нормализация пути (SMR-044 / N-08) ----

        yield return Case("HTTP: путь без параметров", () =>
        {
            Assert.Equal("/widget", HttpRequestLine.NormalizePath("/widget"), "Путь");
            Assert.Equal("/state", HttpRequestLine.NormalizePath("/state"), "Путь состояния");
            Assert.Equal("/pcm", HttpRequestLine.NormalizePath("/pcm"), "Путь аудио");
        });

        yield return Case("HTTP: query-string отбрасывается", () =>
        {
            Assert.Equal("/widget", HttpRequestLine.NormalizePath("/widget?x=1"), "Параметр у виджета");
            Assert.Equal("/widget", HttpRequestLine.NormalizePath("/widget?v=2"), "Версия в параметре");
            Assert.Equal("/state", HttpRequestLine.NormalizePath("/state?x=1&y=2"), "Несколько параметров");
            Assert.Equal("/pcm", HttpRequestLine.NormalizePath("/pcm?x=1"), "Параметр у аудио");
            Assert.Equal("/cover", HttpRequestLine.NormalizePath("/cover?x=1"), "Параметр у обложки");
        });

        yield return Case("HTTP: fragment отбрасывается", () =>
        {
            Assert.Equal("/state", HttpRequestLine.NormalizePath("/state#section"), "Fragment");
        });

        yield return Case("HTTP: пустой или относительный путь", () =>
        {
            Assert.Equal("/", HttpRequestLine.NormalizePath(null), "null");
            Assert.Equal("/", HttpRequestLine.NormalizePath(string.Empty), "Пустая строка");
            Assert.Equal("/", HttpRequestLine.NormalizePath("?x=1"), "Только параметры");
            Assert.Equal("/pcm", HttpRequestLine.NormalizePath("pcm"), "Путь без слеша");
        });

        yield return Case("HTTP: абсолютная форма запроса", () =>
        {
            Assert.Equal(
                "/cover",
                HttpRequestLine.NormalizePath("http://127.0.0.1:8765/cover?x=1"),
                "Абсолютный URL");
        });

        yield return Case("HTTP: метод GET и HEAD разрешены", () =>
        {
            Assert.True(HttpMethodPolicy.IsReadOnlyMethod("GET"), "GET");
            Assert.True(HttpMethodPolicy.IsReadOnlyMethod("get"), "get");
            Assert.True(HttpMethodPolicy.IsReadOnlyMethod("HEAD"), "HEAD");
            Assert.True(HttpMethodPolicy.IsHead("head"), "head");
        });

        yield return Case("HTTP: изменяющие методы запрещены", () =>
        {
            Assert.False(HttpMethodPolicy.IsReadOnlyMethod("POST"), "POST");
            Assert.False(HttpMethodPolicy.IsReadOnlyMethod("PUT"), "PUT");
            Assert.False(HttpMethodPolicy.IsReadOnlyMethod("DELETE"), "DELETE");
            Assert.False(HttpMethodPolicy.IsReadOnlyMethod(null), "null");
        });

        // ---- Уровни журналирования (SMR-043 / SMR-060) ----

        yield return Case("Журнал: Debug по умолчанию выключен", () =>
        {
            var previous =
                Environment.GetEnvironmentVariable("SMR_DEBUG_LOG");

            try
            {
                Environment.SetEnvironmentVariable("SMR_DEBUG_LOG", null);
                Assert.False(FileLogger.IsDebugEnabled, "Без переменной окружения");

                Environment.SetEnvironmentVariable("SMR_DEBUG_LOG", "1");
                Assert.True(FileLogger.IsDebugEnabled, "С SMR_DEBUG_LOG=1");

                Environment.SetEnvironmentVariable("SMR_DEBUG_LOG", "0");
                Assert.False(FileLogger.IsDebugEnabled, "Со значением 0");
            }
            finally
            {
                Environment.SetEnvironmentVariable("SMR_DEBUG_LOG", previous);
            }
        });
    }

    private static TestCase Case(string name, Action action) => new(name, action);
}
