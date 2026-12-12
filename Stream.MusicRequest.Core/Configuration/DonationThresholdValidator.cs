namespace Stream.MusicRequest.Core.Configuration;

/// <summary>
/// Проверка трёх сумм Donation Alerts для одной валюты:
/// все суммы положительные, различаются и не превышают максимум.
/// Выделено из окна настроек, чтобы правило было покрыто тестами.
/// </summary>
public static class DonationThresholdValidator
{
    public static bool TryValidate(
        decimal normal,
        decimal superPriority,
        decimal skipTrack,
        out string? error)
    {
        error = null;

        if (!IsValidAmount(normal) ||
            !IsValidAmount(superPriority) ||
            !IsValidAmount(skipTrack))
        {
            error =
                $"Суммы должны быть больше нуля и не больше {DonationAmountParser.MaximumAmount:0}.";
            return false;
        }

        if (normal == superPriority ||
            normal == skipTrack ||
            superPriority == skipTrack)
        {
            error =
                "Суммы обычного заказа, приоритетного заказа и пропуска трека должны быть разными.";
            return false;
        }

        return true;
    }

    private static bool IsValidAmount(decimal amount)
    {
        return amount > 0m &&
               amount <= DonationAmountParser.MaximumAmount;
    }
}
