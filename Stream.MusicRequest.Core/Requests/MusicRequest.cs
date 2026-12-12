using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.Core.Models;

namespace Stream.MusicRequest.Core.Requests;

public class MusicRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString();

    public string ViewerName { get; set; } = string.Empty;

    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>
    /// Источник заявки: Twitch, Donation Alerts или ручное добавление.
    /// </summary>
    public string Source { get; set; } = RequestSources.Twitch;

    /// <summary>
    /// Режим заказа. Для ручного добавления режим не указывается.
    /// </summary>
    public string Mode { get; set; } = RequestModes.Normal;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
