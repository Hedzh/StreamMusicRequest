using Stream.MusicRequest.Core.Models;

namespace Stream.MusicRequest.Core.Presentation;

/// <summary>
/// Формирует подпись под текущим треком в главном окне.
/// Выделено в отдельный класс, чтобы правило «не показывать заказчика
/// у основной музыки» можно было проверить автоматическими тестами.
/// </summary>
public static class TrackSubtitleFormatter
{
    public static string Format(Track? track)
    {
        if (track == null)
        {
            return "—";
        }

        var parts = new List<string>();

        parts.Add(
            string.IsNullOrWhiteSpace(track.Album)
                ? "Без альбома"
                : track.Album.Trim());

        var source = track.RequestSource?.Trim() ?? string.Empty;
        var mode = track.RequestMode?.Trim() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(source))
        {
            parts.Add(
                string.IsNullOrWhiteSpace(mode)
                    ? source
                    : $"{source} • {mode}");
        }
        else if (!string.IsNullOrWhiteSpace(mode))
        {
            parts.Add(mode);
        }

        var requestedBy = track.RequestedBy?.Trim();

        if (!string.IsNullOrWhiteSpace(requestedBy))
        {
            parts.Add($"Заказал: {requestedBy}");
        }

        return string.Join(" • ", parts);
    }
}
