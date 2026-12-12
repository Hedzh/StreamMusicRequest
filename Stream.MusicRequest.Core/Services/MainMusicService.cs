using Stream.MusicRequest.Core.Diagnostics;
using Stream.MusicRequest.Core.Models;
using Stream.MusicRequest.Core.Player;
using Stream.MusicRequest.Core.Sources;

namespace Stream.MusicRequest.Core.Services;

public class MainMusicService
{
    private readonly IMusicPlayer _player;

    private MusicAlbum? _currentAlbum;
    private int _currentTrackIndex = -1;
    private bool _isMainMusicActive;
    private bool _handlingPlaybackFinished;
    private bool _shuffleEnabled;
    private long _playbackGeneration;

    public bool AutoAdvanceEnabled { get; set; } = true;

    public event Func<Task>? PlaybackFinishedAsync;

    private readonly Random _shuffleRandom = new();
    private readonly List<int> _shuffleOrder = new();
    private int _shufflePosition;
    private readonly List<int> _shuffleHistory = new();

    public MainMusicService(IMusicPlayer player)
    {
        _player = player;

        _player.PlaybackFinished +=
            Player_PlaybackFinished;

        FileLogger.Info(
            "MainMusicService создан.");
    }

    public MusicAlbum? CurrentAlbum => _currentAlbum;

    public Track? CurrentTrack =>
        _currentAlbum == null ||
        _currentTrackIndex < 0 ||
        _currentTrackIndex >= _currentAlbum.Tracks.Count
            ? null
            : _currentAlbum.Tracks[_currentTrackIndex];

    public int CurrentTrackIndex => _currentTrackIndex;

    public bool IsMainMusicActive => _isMainMusicActive;

    public bool IsShuffleEnabled => _shuffleEnabled;

    public void SetShuffleEnabled(bool enabled)
    {
        if (_shuffleEnabled == enabled)
        {
            return;
        }

        _shuffleEnabled = enabled;
        _shuffleOrder.Clear();
        _shuffleHistory.Clear();
        _shufflePosition = 0;

        if (_shuffleEnabled &&
            _currentAlbum != null &&
            _currentAlbum.Tracks.Count > 1)
        {
            BuildShuffleOrder(_currentTrackIndex);
        }

        FileLogger.Info(
            $"Случайный порядок основной музыки: " +
            $"{(_shuffleEnabled ? "включён" : "выключен")}");
    }

    public void SetAlbum(MusicAlbum album)
    {
        if (album == null)
        {
            throw new ArgumentNullException(nameof(album));
        }

        if (album.Tracks.Count == 0)
        {
            throw new InvalidOperationException(
                "Нельзя установить пустой альбом.");
        }

        // Инвалидируем асинхронные операции старого источника.
        _playbackGeneration++;
        _isMainMusicActive = false;
        _currentAlbum = album;
        _currentTrackIndex = 0;

        _shuffleOrder.Clear();
        _shuffleHistory.Clear();
        _shufflePosition = 0;

        if (_shuffleEnabled &&
            album.Tracks.Count > 1)
        {
            BuildShuffleOrder(0);
        }

        FileLogger.Info(
            $"Основной источник установлен: " +
            $"{album.Title}. Треков: {album.Tracks.Count}");
    }

    public async Task<bool> PlayAsync(long? expectedGeneration = null, bool startPaused = false)
    {
        var generation = expectedGeneration ?? _playbackGeneration;
        if (generation != _playbackGeneration)
        {
            FileLogger.Info("Запуск основного трека отменён: запрос относится к предыдущему источнику.");
            return false;
        }
        var album = _currentAlbum;

        if (album == null)
        {
            FileLogger.Info(
                "PlayAsync основной музыки: " +
                "основной источник не установлен.");

            return false;
        }

        if (album.Tracks.Count == 0)
        {
            FileLogger.Info(
                "PlayAsync основной музыки: " +
                "основной источник пуст.");

            return false;
        }

        if (_currentTrackIndex < 0 ||
            _currentTrackIndex >= album.Tracks.Count)
        {
            _currentTrackIndex = 0;
        }

        var track = album.Tracks[_currentTrackIndex];

        FileLogger.Info(
            $"Подготовка основной музыки: " +
            $"{track.Artist} — {track.Title}");

        const int maxPlaybackAttempts = 3;

        for (var attempt = 1;
             attempt <= maxPlaybackAttempts;
             attempt++)
        {
            var playbackUrl = await GetPlaybackUrlAsync(track, album);

            if (generation != _playbackGeneration)
            {
                FileLogger.Info("Запуск основного трека отменён: источник изменился во время получения ссылки.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(playbackUrl))
            {
                FileLogger.Info(
                    "Не удалось получить прямую " +
                    "ссылку на основной трек.");

                return false;
            }

            track.SourceUrl = playbackUrl;

            FileLogger.Info(
                $"Прямая ссылка на основной трек получена. " +
                $"Попытка запуска {attempt}/{maxPlaybackAttempts}.");

            try
            {
                await _player.PlayAsync(
                    track,
                    TimeSpan.Zero,
                    startPaused);

                if (generation != _playbackGeneration)
                {
                    FileLogger.Info("Запуск основного трека устарел: источник изменился во время запуска.");
                    return false;
                }

                _isMainMusicActive = true;

                FileLogger.Info(
                    startPaused
                        ? $"Основная музыка подготовлена в состоянии паузы: " +
                          $"{track.Artist} — {track.Title}"
                        : $"Основная музыка запущена: " +
                          $"{track.Artist} — {track.Title}");

                // Пока текущий трек играет, заранее загружаем следующую sequence.
                // В состоянии паузы предзагрузка не нужна.
                if (!startPaused)
                {
                    await EnsureContinuousTracksAsync();
                }

                if (generation != _playbackGeneration)
                {
                    FileLogger.Info("Подготовка следующей sequence отменена: основной источник изменился.");
                    return false;
                }

                return true;
            }
            catch (Exception ex) when (
                attempt < maxPlaybackAttempts &&
                IsTransientPlaybackError(ex))
            {
                FileLogger.Info(
                    $"Не удалось открыть поток основной музыки. " +
                    $"Попытка {attempt}/{maxPlaybackAttempts}. " +
                    "Будет получена новая прямая ссылка.");

                await Task.Delay(
                    TimeSpan.FromMilliseconds(500));
            }
        }

        return false;
    }

    public async Task PauseAsync()
    {
        if (!_isMainMusicActive)
        {
            return;
        }

        FileLogger.Info(
            "Основная музыка поставлена на паузу.");

        await _player.PauseAsync();
    }

    public async Task ResumeAsync()
    {
        if (!_isMainMusicActive)
        {
            return;
        }

        FileLogger.Info(
            "Основная музыка возобновлена.");

        await _player.ResumeAsync();
    }

    public async Task StopAsync()
    {
        // Сбрасываем состояние до await, чтобы завершение старого потока
        // не могло запустить следующий трек во время остановки.
        _playbackGeneration++;
        _isMainMusicActive = false;

        FileLogger.Info(
            "Основная музыка остановлена.");

        await _player.StopAsync();
    }

    public async Task NextAsync()
    {
        var generation = _playbackGeneration;
        if (_currentAlbum == null ||
            _currentAlbum.Tracks.Count == 0)
        {
            return;
        }

        await EnsureContinuousTracksAsync();

        if (generation != _playbackGeneration)
        {
            FileLogger.Info("Переход к следующему треку отменён: основной источник изменился.");
            return;
        }

        var previousTrackIndex = _currentTrackIndex;

        if (_shuffleEnabled &&
            _currentAlbum.Tracks.Count > 1)
        {
            var nextTrackIndex = GetNextShuffleTrackIndex();

            if (nextTrackIndex != previousTrackIndex)
            {
                _shuffleHistory.Add(previousTrackIndex);
            }

            _currentTrackIndex = nextTrackIndex;
        }
        else
        {
            _currentTrackIndex++;

            if (_currentTrackIndex >= _currentAlbum.Tracks.Count)
            {
                _currentTrackIndex = 0;
            }
        }

        var trackCount = _currentAlbum.Tracks.Count;

        for (var attempt = 0; attempt < trackCount; attempt++)
        {
            if (generation != _playbackGeneration)
            {
                FileLogger.Info("Переход к следующему треку остановлен: основной источник изменился.");
                return;
            }

            FileLogger.Info(
                $"Переход на следующий трек " +
                $"основной музыки. Индекс: {_currentTrackIndex}");

            try
            {
                if (await PlayAsync(generation))
                {
                    return;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Error(
                    $"Ошибка запуска трека с индексом " +
                    $"{_currentTrackIndex}. Трек будет пропущен.",
                    ex);
            }

            FileLogger.Info(
                $"Не удалось запустить трек с индексом " +
                $"{_currentTrackIndex}. Переход к следующему.");

            if (_shuffleEnabled &&
                _currentAlbum.Tracks.Count > 1)
            {
                var nextTrackIndex = GetNextShuffleTrackIndex();

                if (nextTrackIndex != _currentTrackIndex)
                {
                    _shuffleHistory.Add(_currentTrackIndex);
                }

                _currentTrackIndex = nextTrackIndex;
            }
            else
            {
                _currentTrackIndex++;

                if (_currentTrackIndex >= _currentAlbum.Tracks.Count)
                {
                    _currentTrackIndex = 0;
                }
            }
        }

        FileLogger.Error(
            "Не удалось запустить ни один трек " +
            "основной музыки.");
    }

    public async Task PreviousAsync()
    {
        if (_currentAlbum == null ||
            _currentAlbum.Tracks.Count == 0)
        {
            return;
        }

        if (_shuffleEnabled &&
            _shuffleHistory.Count > 0)
        {
            _currentTrackIndex = _shuffleHistory[^1];

            _shuffleHistory.RemoveAt(
                _shuffleHistory.Count - 1);
        }
        else
        {
            _currentTrackIndex--;

            if (_currentTrackIndex < 0)
            {
                _currentTrackIndex =
                    _currentAlbum.Tracks.Count - 1;
            }
        }

        FileLogger.Info(
            $"Переход на предыдущий трек " +
            $"основной музыки. Индекс: {_currentTrackIndex}");

        await PlayAsync();
    }

    public async Task SeekCurrentAsync(TimeSpan position)
    {
        if (!_isMainMusicActive)
        {
            FileLogger.Info(
                "SeekCurrentAsync: " +
                "основная музыка сейчас не активна.");

            return;
        }

        var duration = _player.GetDuration();

        if (duration <= TimeSpan.Zero)
        {
            FileLogger.Info(
                "SeekCurrentAsync: " +
                "длительность текущего трека неизвестна.");

            return;
        }

        var clampedPosition =
            position < TimeSpan.Zero
                ? TimeSpan.Zero
                : position > duration
                    ? duration
                    : position;

        FileLogger.Info(
            $"Перемотка основной музыки: " +
            $"{clampedPosition} из {duration}");

        await _player.SeekAsync(clampedPosition);
    }

    public async Task SendSkipFeedbackAsync()
    {
        if (_currentAlbum?.Source is not IContinuousMusicSource continuousSource)
            return;

        var track = CurrentTrack;
        if (track == null)
            return;

        try
        {
            await continuousSource.TrackSkippedAsync(
                track,
                _player.GetPosition());
        }
        catch (Exception ex)
        {
            FileLogger.Info($"Не удалось отправить feedback skip: {ex.Message}");
        }
    }

    private async Task EnsureContinuousTracksAsync()
    {
        if (_currentAlbum?.Source is not IContinuousMusicSource continuousSource)
            return;

        // Загружаем следующую sequence заранее, чтобы не ждать сеть на границе пачки.
        if (_currentAlbum.Tracks.Count - _currentTrackIndex > 2)
            return;

        try
        {
            await continuousSource.AppendNextBatchAsync(_currentAlbum);
        }
        catch (Exception ex)
        {
            FileLogger.Error("Не удалось загрузить следующую sequence «Моей волны».", ex);
        }
    }

    public MainMusicPlaybackState CaptureState()
    {
        var state = new MainMusicPlaybackState
        {
            Album = _currentAlbum,
            TrackIndex = _currentTrackIndex,
            Position = _player.GetPosition(),
            WasPlaying =
                _isMainMusicActive &&
                _player.IsPlaying
        };

        FileLogger.Info(
            $"Состояние основной музыки сохранено. " +
            $"TrackIndex: {state.TrackIndex}, " +
            $"Position: {state.Position}, " +
            $"WasPlaying: {state.WasPlaying}");

        return state;
    }

    public async Task<bool> RestoreStateAsync(
        MainMusicPlaybackState? state)
    {
        if (state == null ||
            state.Album == null ||
            state.Album.Tracks.Count == 0)
        {
            return false;
        }

        _currentAlbum = state.Album;

        _currentTrackIndex = Math.Clamp(
            state.TrackIndex,
            0,
            state.Album.Tracks.Count - 1);

        _isMainMusicActive = false;

        _shuffleOrder.Clear();
        _shuffleHistory.Clear();
        _shufflePosition = 0;

        if (_shuffleEnabled &&
            state.Album.Tracks.Count > 1)
        {
            BuildShuffleOrder(_currentTrackIndex);
        }

        var track = _currentAlbum.Tracks[_currentTrackIndex];

        FileLogger.Info(
            $"Восстановление основной музыки: " +
            $"{track.Artist} — {track.Title}. " +
            $"Позиция: {state.Position}. " +
            $"WasPlaying: {state.WasPlaying}");

        var playbackUrl = await GetPlaybackUrlAsync(track);

        if (string.IsNullOrWhiteSpace(playbackUrl))
        {
            FileLogger.Info(
                "Не удалось получить прямую ссылку " +
                "при восстановлении основной музыки.");

            return false;
        }

        track.SourceUrl = playbackUrl;

        var duration = _player.GetDuration();

        if (state.Position < TimeSpan.Zero)
        {
            state.Position = TimeSpan.Zero;
        }

        if (duration > TimeSpan.Zero &&
            state.Position > duration)
        {
            state.Position = duration;
        }

        await _player.PlayAsync(
            track,
            state.Position);

        _isMainMusicActive = true;

        if (!state.WasPlaying)
        {
            await _player.PauseAsync();
        }

        FileLogger.Info(
            $"Основная музыка успешно восстановлена. " +
            $"Фактическая позиция после запуска: " +
            $"{_player.GetPosition()}");

        return true;
    }

    public void ClearAlbum()
    {
        FileLogger.Info(
            "Основной источник очищен.");

        _currentAlbum = null;
        _currentTrackIndex = -1;
        _isMainMusicActive = false;

        _shuffleOrder.Clear();
        _shuffleHistory.Clear();
        _shufflePosition = 0;
    }

    private int GetNextShuffleTrackIndex()
    {
        if (_currentAlbum == null ||
            _currentAlbum.Tracks.Count <= 1)
        {
            return _currentTrackIndex;
        }

        if (_shufflePosition >= _shuffleOrder.Count)
        {
            BuildShuffleOrder(_currentTrackIndex);
        }

        if (_shuffleOrder.Count == 0)
        {
            return _currentTrackIndex;
        }

        return _shuffleOrder[_shufflePosition++];
    }

    private void BuildShuffleOrder(int excludedTrackIndex)
    {
        _shuffleOrder.Clear();
        _shufflePosition = 0;

        if (_currentAlbum == null)
        {
            return;
        }

        for (var index = 0;
             index < _currentAlbum.Tracks.Count;
             index++)
        {
            if (index != excludedTrackIndex)
            {
                _shuffleOrder.Add(index);
            }
        }

        for (var index = _shuffleOrder.Count - 1;
             index > 0;
             index--)
        {
            var swapIndex = _shuffleRandom.Next(index + 1);

            (_shuffleOrder[index],
             _shuffleOrder[swapIndex]) =
                (_shuffleOrder[swapIndex],
                 _shuffleOrder[index]);
        }
    }

    private static bool IsTransientPlaybackError(Exception exception)
    {
        const int hresultNetworkTimeout =
            unchecked((int)0x80072EE2);

        for (var current = exception;
             current != null;
             current = current.InnerException)
        {
            if (current.HResult == hresultNetworkTimeout)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<string?> GetPlaybackUrlAsync(Track track, MusicAlbum? album = null)
    {
        var source = (album ?? _currentAlbum)?.Source;
        if (source is not IPlayableMusicSource playableSource)
        {
            FileLogger.Info(
                "Основной источник не поддерживает " +
                "получение прямой ссылки.");

            return null;
        }

        FileLogger.Info(
            $"Получение прямой ссылки через источник: " +
            $"{playableSource.Name}");

        return await playableSource.GetPlaybackUrlAsync(track);
    }

    private async Task RaisePlaybackFinishedAsync()
    {
        var handlers =
            PlaybackFinishedAsync?.GetInvocationList();

        if (handlers == null)
        {
            return;
        }

        foreach (var handler in handlers)
        {
            if (handler is Func<Task> callback)
            {
                await callback();
            }
        }
    }

    private async void Player_PlaybackFinished(
        object? sender,
        EventArgs e)
    {
        var generation = _playbackGeneration;
        var finishedAlbum = _currentAlbum;
        var finishedTrack = CurrentTrack;

        if (!_isMainMusicActive)
        {
            return;
        }

        if (_handlingPlaybackFinished)
        {
            return;
        }

        _handlingPlaybackFinished = true;

        try
        {
            FileLogger.Info(
                "Основной трек завершён. " +
                "Запуск следующего трека.");

            _isMainMusicActive = false;

            if (finishedAlbum?.Source is IContinuousMusicSource continuousSource &&
                finishedTrack is not null)
            {
                try
                {
                    await continuousSource.TrackFinishedAsync(
                        finishedTrack,
                        _player.GetDuration());

                    if (generation != _playbackGeneration)
                    {
                        FileLogger.Info("Обработка окончания трека отменена: основной источник изменился.");
                        return;
                    }
                }
                catch (Exception feedbackException)
                {
                    FileLogger.Info($"Не удалось отправить feedback trackFinished: {feedbackException.Message}");
                }
            }

            await RaisePlaybackFinishedAsync();

            if (generation != _playbackGeneration)
            {
                FileLogger.Info("Автопереход отменён: основной источник изменился во время обработки окончания трека.");
                return;
            }

            if (!AutoAdvanceEnabled)
            {
                FileLogger.Info(
                    "Автоматический переход основной музыки временно отключён контроллером.");

                return;
            }

            await NextAsync();
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Ошибка автоматического перехода " +
                "основной музыки.",
                ex);
        }
        finally
        {
            _handlingPlaybackFinished = false;
        }
    }
}