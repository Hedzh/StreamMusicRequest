using System.Globalization;

namespace Stream.MusicRequest.Core.Configuration;

/// <summary>
/// Разбор денежных сумм для настроек Donation Alerts (SMR-013).
/// Поддерживает десятичную запятую и точку, но не допускает
/// неоднозначных форматов (несколько разделителей, пробелы внутри числа).
/// </summary>
public static class DonationAmountParser
{
    public const decimal MaximumAmount = 1_000_000m;

    private const NumberStyles AllowedStyles =
        NumberStyles.AllowLeadingSign |
        NumberStyles.AllowDecimalPoint;

    public static bool TryParse(
        string? text,
        out decimal value,
        out string? error)
    {
        value = 0m;
        error = null;

        var raw =
            (text ?? string.Empty).Trim();

        if (raw.Length == 0)
        {
            error = "Сумма не указана.";
            return false;
        }

        if (raw.Any(char.IsWhiteSpace))
        {
            error = "Сумма не должна содержать пробелы.";
            return false;
        }

        var commaCount =
            raw.Count(character => character == ',');

        var dotCount =
            raw.Count(character => character == '.');

        if (commaCount > 1 ||
            dotCount > 1 ||
            (commaCount == 1 && dotCount == 1))
        {
            error =
                "Используйте один разделитель дробной части: запятую или точку.";
            return false;
        }

        var separator =
            commaCount == 1
                ? ','
                : dotCount == 1
                    ? '.'
                    : '\0';

        var parts =
            separator == '\0'
                ? [raw]
                : raw.Split(separator);

        var integerPart =
            parts[0];

        var sign =
            integerPart.StartsWith('-')
                ? "-"
                : string.Empty;

        var integerDigits =
            sign.Length == 0
                ? integerPart
                : integerPart[1..];

        if (integerDigits.Length == 0 ||
            !integerDigits.All(char.IsAsciiDigit))
        {
            error = "Сумма должна быть числом.";
            return false;
        }

        if (parts.Length == 2)
        {
            if (parts[1].Length == 0 ||
                parts[1].Length > 2 ||
                !parts[1].All(char.IsAsciiDigit))
            {
                error =
                    "Сумма может содержать не более двух знаков после разделителя.";
                return false;
            }
        }

        var invariant =
            parts.Length == 2
                ? $"{sign}{integerDigits}.{parts[1]}"
                : $"{sign}{integerDigits}";

        if (!decimal.TryParse(
                invariant,
                AllowedStyles,
                CultureInfo.InvariantCulture,
                out var parsed))
        {
            error = "Сумма должна быть числом.";
            return false;
        }

        if (parsed <= 0m)
        {
            error = "Сумма должна быть больше нуля.";
            return false;
        }

        if (parsed > MaximumAmount)
        {
            error =
                $"Сумма не должна превышать {MaximumAmount:0}.";
            return false;
        }

        value = parsed;
        return true;
    }
}
