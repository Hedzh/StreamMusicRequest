namespace Stream.MusicRequest.Core.Configuration;

/// <summary>
/// Источники музыкальных заявок и основной музыки.
/// Значения используются в интерфейсе, поэтому они заданы по-русски
/// (кроме названий сервисов, которые пишутся латиницей).
/// </summary>
public static class RequestSources
{
    public const string Twitch = "Twitch";

    public const string DonationAlerts = "Donation Alerts";

    public const string Manual = "Ручное добавление";

    public const string Album = "Альбом";

    public const string Playlist = "Плейлист";

    public const string MyWave = "Моя волна";
}

public static class RequestModes
{
    public const string Normal = "Обычный";

    public const string SuperPriority = "SUPER-PRIORITY";

    public const string Radio = "Радио";

    public const string Empty = "";
}
