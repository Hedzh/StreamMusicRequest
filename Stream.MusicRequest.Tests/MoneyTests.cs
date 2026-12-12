using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.DonationAlerts.Models;
using Stream.MusicRequest.DonationAlerts.Services;

namespace Stream.MusicRequest.Tests;

internal static class MoneyTests
{
    public static IEnumerable<TestCase> All()
    {
        // ---- Разбор сумм (SMR-013) ----

        yield return Case("Сумма: целое число", () =>
        {
            Assert.True(DonationAmountParser.TryParse("1", out var value, out _), "1 должно разбираться");
            Assert.Equal(1m, value, "Значение «1»");
        });

        yield return Case("Сумма: 1,5 не превращается в 15", () =>
        {
            Assert.True(DonationAmountParser.TryParse("1,5", out var value, out _), "1,5 должно разбираться");
            Assert.Equal(1.5m, value, "Значение «1,5»");
            Assert.NotEqual(15m, value, "Запятая — десятичный разделитель, а не тысячи");
        });

        yield return Case("Сумма: 1.5", () =>
        {
            Assert.True(DonationAmountParser.TryParse("1.5", out var value, out _), "1.5 должно разбираться");
            Assert.Equal(1.5m, value, "Значение «1.5»");
        });

        yield return Case("Сумма: 10,25", () =>
        {
            Assert.True(DonationAmountParser.TryParse("10,25", out var value, out _), "10,25 должно разбираться");
            Assert.Equal(10.25m, value, "Значение «10,25»");
        });

        yield return Case("Сумма: 10.25", () =>
        {
            Assert.True(DonationAmountParser.TryParse("10.25", out var value, out _), "10.25 должно разбираться");
            Assert.Equal(10.25m, value, "Значение «10.25»");
        });

        yield return Case("Сумма: ноль отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("0", out _, out var error), "0 недопустим");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Сумма: пустая строка отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("   ", out _, out var error), "Пустая строка недопустима");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Сумма: отрицательное значение отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("-5", out _, out var error), "-5 недопустимо");
            Assert.Contains("больше нуля", error, "Причина для отрицательного значения");
        });

        yield return Case("Сумма: буквы отклоняются", () =>
        {
            Assert.False(DonationAmountParser.TryParse("abc", out _, out var error), "abc недопустимо");
            Assert.Contains("числом", error, "Причина для букв");
        });

        yield return Case("Сумма: несколько запятых отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("1,2,3", out _, out var error), "1,2,3 недопустимо");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Сумма: несколько точек отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("1.2.3", out _, out var error), "1.2.3 недопустимо");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Сумма: запятая и точка одновременно отклоняются", () =>
        {
            Assert.False(DonationAmountParser.TryParse("1,234.56", out _, out var error), "Смешанные разделители недопустимы");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Сумма: внутренние пробелы отклоняются", () =>
        {
            Assert.False(DonationAmountParser.TryParse("1 000", out _, out var error), "Пробелы внутри числа недопустимы");
            Assert.Contains("пробелы", error, "Причина для пробелов");
        });

        yield return Case("Сумма: обрамляющие пробелы допускаются", () =>
        {
            Assert.True(DonationAmountParser.TryParse(" 1,5 ", out var value, out _), "Пробелы по краям допустимы");
            Assert.Equal(1.5m, value, "Значение с пробелами по краям");
        });

        yield return Case("Сумма: больше двух знаков после запятой отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("1,234", out _, out var error), "Три знака после запятой недопустимы");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Сумма: граница 1 000 000 допустима", () =>
        {
            Assert.True(DonationAmountParser.TryParse("1000000", out var value, out _), "Максимум допустим");
            Assert.Equal(1_000_000m, value, "Граничное значение");
        });

        yield return Case("Сумма: 1 000 001 отклоняется", () =>
        {
            Assert.False(DonationAmountParser.TryParse("1000001", out _, out var error), "Больше максимума недопустимо");
            Assert.Contains("превышать", error, "Причина для превышения");
        });

        yield return Case("Сумма: «,5» и «5,» отклоняются", () =>
        {
            Assert.False(DonationAmountParser.TryParse(",5", out _, out _), "Пустая целая часть недопустима");
            Assert.False(DonationAmountParser.TryParse("5,", out _, out _), "Пустая дробная часть недопустима");
        });

        // ---- Проверка трёх сумм одной валюты ----

        yield return Case("Пороги: одинаковые суммы отклоняются", () =>
        {
            Assert.False(
                DonationThresholdValidator.TryValidate(100m, 100m, 250m, out var error),
                "Одинаковые суммы недопустимы");
            Assert.Contains("разными", error, "Причина для одинаковых сумм");
        });

        yield return Case("Пороги: нулевая сумма отклоняется", () =>
        {
            Assert.False(
                DonationThresholdValidator.TryValidate(100m, 0m, 250m, out var error),
                "Ноль недопустим");
            Assert.NotNull(error, "Должна быть причина отказа");
        });

        yield return Case("Пороги: корректный набор принимается", () =>
        {
            Assert.True(
                DonationThresholdValidator.TryValidate(100m, 200m, 250m, out var error),
                "100/200/250 допустимы");
            Assert.Null(error, "Ошибки быть не должно");
        });

        // ---- Классификатор (SMR-013, SMR-004) ----

        yield return Case("Классификатор: обычный заказ", () =>
        {
            var classifier = CreateClassifier();
            Assert.Equal(
                DonationOrderType.Normal,
                classifier.Classify(Donation(1.5m, "EUR")),
                "Сумма 1.5 EUR — обычный заказ");
        });

        yield return Case("Классификатор: приоритетный заказ", () =>
        {
            var classifier = CreateClassifier();
            Assert.Equal(
                DonationOrderType.SuperPriority,
                classifier.Classify(Donation(2m, "EUR")),
                "Сумма 2 EUR — SUPER-PRIORITY");
        });

        yield return Case("Классификатор: пропуск трека", () =>
        {
            var classifier = CreateClassifier();
            Assert.Equal(
                DonationOrderType.SkipTrack,
                classifier.Classify(Donation(3m, "EUR")),
                "Сумма 3 EUR — пропуск трека");
        });

        yield return Case("Классификатор: сумма вне порогов игнорируется", () =>
        {
            var classifier = CreateClassifier();
            Assert.Equal(
                DonationOrderType.Ignore,
                classifier.Classify(Donation(7m, "EUR")),
                "Сумма 7 EUR не должна выполнять действие");
        });

        yield return Case("Классификатор: нулевая сумма игнорируется", () =>
        {
            var classifier = CreateClassifier();
            Assert.Equal(
                DonationOrderType.Ignore,
                classifier.Classify(Donation(0m, "EUR")),
                "Нулевой донат не должен выполнять действие");
        });

        yield return Case("Классификатор: неизвестная валюта игнорируется", () =>
        {
            var classifier = CreateClassifier();
            Assert.Equal(
                DonationOrderType.Ignore,
                classifier.Classify(Donation(100m, "GBP")),
                "Валюта вне настроек не должна выполнять действие");
        });

        yield return Case("Классификатор: нулевой порог отключает валюту (SMR-004)", () =>
        {
            var classifier = new DonationOrderClassifier(
                new Dictionary<string, DonationThresholdSettings>(StringComparer.OrdinalIgnoreCase)
                {
                    ["RUB"] = new()
                    {
                        Normal = 0m,
                        SuperPriority = 200m,
                        SkipTrack = 250m
                    }
                });

            Assert.Equal(
                DonationOrderType.Ignore,
                classifier.Classify(Donation(100m, "RUB")),
                "При нулевом пороге валюта не должна срабатывать");
        });
    }

    private static DonationOrderClassifier CreateClassifier()
    {
        return new DonationOrderClassifier(
            new Dictionary<string, DonationThresholdSettings>(StringComparer.OrdinalIgnoreCase)
            {
                ["RUB"] = new() { Normal = 100m, SuperPriority = 200m, SkipTrack = 250m },
                ["EUR"] = new() { Normal = 1.5m, SuperPriority = 2m, SkipTrack = 3m },
                ["USD"] = new() { Normal = 1.5m, SuperPriority = 3m, SkipTrack = 4m }
            });
    }

    private static DonationEvent Donation(decimal amount, string currency)
    {
        return new DonationEvent
        {
            Id = 1,
            Username = "viewer",
            Amount = amount,
            Currency = currency,
            Message = "https://music.yandex.ru/album/1/track/2"
        };
    }

    private static TestCase Case(string name, Action action) => new(name, action);
}
