using Stream.MusicRequest.Core.Models;

namespace Stream.MusicRequest.Core.Services;

/// <summary>
/// Решает, нужно ли начинать воспроизведение основной музыки при запуске приложения.
/// Если пользователь закрыл приложение на паузе, музыка не должна
/// включаться автоматически (N-02).
/// </summary>
public static class PlaybackStartPolicy
{
    /// <summary>
    /// <paramref name="wasPlayingOnExit"/>: null — состояние неизвестно
    /// (старый файл настроек или приложение было в режиме зрительских заявок),
    /// true — играло, false — стояло на паузе.
    /// </summary>
    public static bool ShouldStartPaused(
        bool? wasPlayingOnExit)
    {
        return wasPlayingOnExit == false;
    }

    public static bool? CaptureMainMusicWasPlaying(
        bool mainMusicActive,
        bool isPlaying)
    {
        // Если основная музыка не была активна (играли заявки зрителей),
        // состояние паузы не сохраняем: при следующем запуске музыка
        // должна вести себя как обычно.
        if (!mainMusicActive)
        {
            return null;
        }

        return isPlaying;
    }
}
