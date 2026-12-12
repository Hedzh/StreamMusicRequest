using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Stream.MusicRequest.Audio.Players;
using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.Core.Diagnostics;
using Stream.MusicRequest.Core.Events;
using Stream.MusicRequest.Core.Infrastructure.Storage;
using Stream.MusicRequest.Core.Presentation;
using Stream.MusicRequest.Core.Services;
using Stream.MusicRequest.Core.Sources;
using Stream.MusicRequest.Infrastructure.Storage;
using Stream.MusicRequest.Twitch.Configuration;
using Stream.MusicRequest.Twitch.Models;
using Stream.MusicRequest.Twitch.Services;
using Stream.MusicRequest.Twitch.Storage;
using Stream.MusicRequest.Yandex.Services;
using Stream.MusicRequest.Yandex.Sources;
using Stream.MusicRequest.Yandex.Storage;
using YandexMusic;

namespace Stream.MusicRequest.App;

public partial class MainWindow : Window
{
    private readonly AppServices _appServices;
    private readonly MusicQueueService _queue;
    private readonly MusicRequestService _requestService;
    private readonly MusicPlaybackService _playbackService;
    private readonly MainMusicService _mainMusicService;
    private readonly MusicPlaybackController _playbackController;
    private readonly GlobalPlaybackHotkeyService _globalPlaybackHotkeyService;
    private readonly PlaybackHotkeySettingsStorage _playbackHotkeySettingsStorage;

    private readonly YandexMusicClient _yandexClient;
    private readonly YandexAuthService _yandexAuthService;

    private readonly TwitchAuthService _twitchAuthService;
    private readonly TwitchApiClient _twitchApiClient;

    private readonly YandexMusicSource _yandexMusicSource;
    private readonly YandexMyWaveMusicSource _myWaveSource;
    private readonly NAudioMusicPlayer _musicPlayer;
    private readonly ObsWidgetServer _obsWidgetServer;
    private readonly PlaybackSettingsStorage _playbackSettingsStorage;
    private readonly HttpClient _coverHttpClient = new();
    private PlaybackSettings _playbackSettings = new();
    private readonly SemaphoreSlim _playbackSettingsApplyGate = new(1, 1);

    private CancellationTokenSource? _coverLoadCts;
    private string? _loadedCoverUrl;
    private string? _failedCoverUrl;

    private DeviceAuthorizationWindow? _twitchAuthorizationWindow;

    private readonly DispatcherTimer _playbackUiTimer;

    private bool _isSeeking;

    private bool _seekInProgress;

    private bool _seekGestureHandled;

    private bool _isMainMusicLoading;

    private bool _shutdownInProgress;

    private bool _shutdownCompleted;

    public MainWindow()
    {
        InitializeComponent();

        _queue =
            new MusicQueueService();

        _queue.QueueChanged +=
            Queue_QueueChanged;

        _yandexClient =
            new YandexMusicClient();

        var storageDirectory =
            StoragePaths.AuthDirectory;

        var protectedStorage =
            new DpapiProtectedStorage(
                storageDirectory);

        var authStorage =
            new YandexAuthStorage(
                protectedStorage);

        _yandexAuthService =
            new YandexAuthService(
                _yandexClient,
                authStorage);

        _yandexAuthService.AuthenticationStateChanged +=
            YandexAuthService_AuthenticationStateChanged;

        _yandexMusicSource =
            new YandexMusicSource(
                _yandexClient);

        _myWaveSource =
            new YandexMyWaveMusicSource(
                _yandexClient);

        var sourceResolver =
            new MusicSourceResolver(
                new IMusicSource[]
                {
                    _yandexMusicSource
                });

        var settingsDirectory =
            StoragePaths.SettingsDirectory;

        var banStorage =
            new BanStorage(
                settingsDirectory);

        var banService =
            new BanService(
                banStorage);

        _requestService =
            new MusicRequestService(
                _queue,
                sourceResolver,
                banService);

        var obsSettingsStorage =
            new ObsSettingsStorage(
                StoragePaths.SettingsDirectory);

        _playbackSettingsStorage =
            new PlaybackSettingsStorage(
                StoragePaths.SettingsDirectory);

        var obsSettings =
            obsSettingsStorage.Load();

        _playbackSettings =
            _playbackSettingsStorage.Load();

        _musicPlayer =
            CreateAudioPlayer(
                obsSettings.BindAddress,
                obsSettings.AudioPort);

        _obsWidgetServer =
            CreateObsWidgetServer(
                obsSettings);

        _mainMusicService =
            new MainMusicService(
                _musicPlayer);

        _playbackService =
            new MusicPlaybackService(
                _queue,
                _musicPlayer);

        _playbackController =
            new MusicPlaybackController(
                _mainMusicService,
                _playbackService,
                _queue,
                banService);

        _playbackHotkeySettingsStorage =
            new PlaybackHotkeySettingsStorage(
                settingsDirectory);

        _globalPlaybackHotkeyService =
            new GlobalPlaybackHotkeyService(
                this,
                HandleGlobalPlaybackHotkey);

        SourceInitialized +=
            MainWindow_SourceInitialized;

        var twitchSettings =
            new TwitchSettings();

        var twitchAuthStorage =
            new TwitchAuthStorage(
                protectedStorage);

        var twitchHttpClient =
            new HttpClient();

        _twitchAuthService =
            new TwitchAuthService(
                twitchHttpClient,
                twitchSettings,
                twitchAuthStorage);

        _twitchApiClient =
            new TwitchApiClient(
                twitchHttpClient,
                twitchSettings.ClientId);

        _twitchAuthService.AuthenticationStateChanged +=
            TwitchAuthService_AuthenticationStateChanged;

        var twitchRewardSettingsDirectory =
            settingsDirectory;

        var twitchRewardSettingsStorage =
            new TwitchRewardSettingsStorage(
                twitchRewardSettingsDirectory);

        _appServices =
            new AppServices(
                _yandexAuthService,
                _twitchAuthService,
                _twitchApiClient,
                twitchRewardSettingsStorage,
                _playbackController,
                _requestService,
                _yandexMusicSource,
                banService);

        _ = _appServices.LoadTwitchChatSettingsAsync();

        _appServices.TwitchService.RewardActionReceived +=
            TwitchService_RewardActionReceived;

        _appServices.TwitchService.ConnectionStateChanged +=
            TwitchService_ConnectionStateChanged;

        _appServices.TwitchService.AuthenticationRequired +=
            TwitchService_AuthenticationRequired;

        _appServices.DonationAlertsMusicService.ConnectionStateChanged +=
            DonationAlertsMusicService_ConnectionStateChanged;

        _playbackUiTimer =
            new DispatcherTimer
            {
                Interval =
                    TimeSpan.FromMilliseconds(250)
            };

        _playbackUiTimer.Tick +=
            PlaybackUiTimer_Tick;

        UpdateQueueStatus();
        RefreshQueueUi();
        UpdatePlaybackModeUi();
        UpdateMainMusicUi();
        UpdatePlaybackUi();
        UpdateObsWidgetState();

        Loaded +=
            MainWindow_Loaded;

        Closing +=
            MainWindow_Closing;

        UpdateConnectionStatus(
            yandexAuthenticated: false,
            twitchAuthenticated: false);

        UpdateDonationAlertsStatusUi();

        Loaded +=
            MainWindow_ControlsLoaded;
    }

    private static NAudioMusicPlayer CreateAudioPlayer(
        string bindAddress,
        int audioPort)
    {
        try
        {
            return new NAudioMusicPlayer(
                bindAddress,
                audioPort);
        }
        catch (Exception ex) when (IsPortInUse(ex))
        {
            throw new LocalServerStartupException(
                $"Не удалось запустить локальный аудиопоток: порт {audioPort} уже занят.\n\n" +
                "Вероятно, Stream Music Request уже запущен или этот порт использует другая программа.\n" +
                "Закройте лишнее приложение или измените порт аудио в настройках OBS.",
                ex);
        }
    }

    private ObsWidgetServer CreateObsWidgetServer(
        ObsSettings obsSettings)
    {
        ObsWidgetServer server;

        try
        {
            server =
                new ObsWidgetServer(
                    obsSettings.BindAddress,
                    obsSettings.WidgetPort,
                    obsSettings.ScrollSpeed,
                    obsSettings.DisplayMode);

            server.Start();
        }
        catch (Exception ex) when (IsPortInUse(ex))
        {
            // Аудиопоток уже создан — освобождаем его, чтобы не оставлять порт занятым.
            _musicPlayer.Dispose();

            throw new LocalServerStartupException(
                $"Не удалось запустить виджет OBS: порт {obsSettings.WidgetPort} уже занят.\n\n" +
                "Вероятно, Stream Music Request уже запущен или этот порт использует другая программа.\n" +
                "Закройте лишнее приложение или измените порт виджета в настройках OBS.",
                ex);
        }

        return server;
    }

    private static bool IsPortInUse(
        Exception exception)
    {
        for (var current = exception;
             current != null;
             current = current.InnerException)
        {
            if (current is SocketException socket &&
                socket.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                return true;
            }
        }

        return false;
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        SourceInitialized -= MainWindow_SourceInitialized;

        var settings = _playbackHotkeySettingsStorage.Load();
        if (!_globalPlaybackHotkeyService.TryApply(settings.Bindings, out var error))
        {
            FileLogger.Info($"Не удалось включить глобальные горячие клавиши: {error}");
        }
    }

    private void HandleGlobalPlaybackHotkey(PlaybackHotkeyAction action)
    {
        switch (action)
        {
            case PlaybackHotkeyAction.NextTrack:
                NextTrackButton_Click(this, new RoutedEventArgs());
                break;
            case PlaybackHotkeyAction.PreviousTrack:
                PreviousTrackButton_Click(this, new RoutedEventArgs());
                break;
            case PlaybackHotkeyAction.PlayPause:
                PlaybackToggleButton_Click(this, new RoutedEventArgs());
                break;
        }
    }

    private void MainWindow_ControlsLoaded(
        object sender,
        RoutedEventArgs e)
    {
        ConnectPlaybackControls();

        _playbackUiTimer.Start();

        Loaded -=
            MainWindow_ControlsLoaded;
    }

    private void ConnectPlaybackControls()
    {
        var buttons =
            FindVisualChildren<Button>(
                this);

        foreach (var button in buttons)
        {
            if (button.ToolTip is not string toolTip)
            {
                continue;
            }

            switch (toolTip)
            {
                case "Воспроизвести / пауза":
                    button.Click +=
                        PlaybackToggleButton_Click;
                    break;

                case "Предыдущий трек":
                case "Предыдущий":
                    button.Click +=
                        PreviousTrackButton_Click;
                    break;

                case "Следующий трек":
                case "Следующий":
                    button.Click +=
                        NextTrackButton_Click;
                    break;
            }
        }

        SetMainMusicButton.Click +=
            SetMainMusicButton_Click;

        ShuffleMainMusicButton.Click +=
            ShuffleMainMusicButton_Click;

        PlaybackSlider.PreviewMouseLeftButtonDown +=
            PlaybackSlider_PreviewMouseLeftButtonDown;

        // Slider/Thumb may mark MouseLeftButtonUp as handled.
        // Listen even when handled so a seek is not silently skipped.
        PlaybackSlider.AddHandler(
            System.Windows.UIElement.MouseLeftButtonUpEvent,
            new System.Windows.Input.MouseButtonEventHandler(
                PlaybackSlider_MouseLeftButtonUp),
            true);

        // Отпускание мыши вне ползунка и потеря захвата тоже должны
        // завершать перемотку (SMR-034).
        AddHandler(
            System.Windows.UIElement.PreviewMouseLeftButtonUpEvent,
            new System.Windows.Input.MouseButtonEventHandler(
                MainWindow_PreviewMouseLeftButtonUp),
            true);

        PlaybackSlider.LostMouseCapture +=
            PlaybackSlider_LostMouseCapture;

        Deactivated +=
            MainWindow_Deactivated;

        PlaybackSlider.ValueChanged +=
            PlaybackSlider_ValueChanged;

        VolumeSlider.ValueChanged +=
            VolumeSlider_ValueChanged;

        VolumeSlider.PreviewMouseLeftButtonUp +=
            VolumeSlider_PreviewMouseLeftButtonUp;

        VolumeSlider.PreviewKeyUp +=
            VolumeSlider_PreviewKeyUp;

        VolumeSlider.Value =
            _playbackSettings.Volume * 100.0;

        _musicPlayer.SetVolume(
            _playbackSettings.Volume);
    }

    private static IEnumerable<T> FindVisualChildren<T>(
        DependencyObject dependencyObject)
        where T : DependencyObject
    {
        if (dependencyObject == null)
        {
            yield break;
        }

        for (var i = 0;
             i < VisualTreeHelper.GetChildrenCount(
                     dependencyObject);
             i++)
        {
            var child =
                VisualTreeHelper.GetChild(
                    dependencyObject,
                    i);

            if (child is T typedChild)
            {
                yield return typedChild;
            }

            foreach (var descendant in
                     FindVisualChildren<T>(
                         child))
            {
                yield return descendant;
            }
        }
    }

    private void SupportAuthorButton_Click(object sender, RoutedEventArgs e)
    {
        var window = new SupportAuthorWindow
        {
            Owner = this
        };

        window.ShowDialog();
    }

    private async void PlaybackToggleButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            if (_playbackController.IsViewerModeActive)
            {
                if (_musicPlayer.IsPlaying)
                {
                    await _playbackController
                        .PauseViewerMusicAsync();

                    SetPlaybackButtonText(
                        "▶");
                }
                else
                {
                    await _playbackController
                        .ResumeViewerMusicAsync();

                    SetPlaybackButtonText(
                        "Ⅱ");
                }

                return;
            }

            if (!_playbackController.HasMainMusic)
            {
                return;
            }

            if (_musicPlayer.IsPlaying)
            {
                await _playbackController
                    .PauseMainMusicAsync();

                SetPlaybackButtonText(
                    "▶");
            }
            else
            {
                await _playbackController
                    .ResumeMainMusicAsync();

                SetPlaybackButtonText(
                    "Ⅱ");
            }

            UpdatePlaybackModeUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                $"Не удалось изменить состояние воспроизведения.\n\n{ex.Message}",
                "Ошибка плеера",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void PreviousTrackButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await _playbackController
                .PreviousAsync();

            UpdatePlaybackUi();
            UpdatePlaybackModeUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                $"Не удалось переключить на предыдущий трек.\n\n{ex.Message}",
                "Ошибка плеера",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void NextTrackButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await _playbackController
                .NextAsync();

            UpdatePlaybackUi();
            UpdatePlaybackModeUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                $"Не удалось переключить трек.\n\n{ex.Message}",
                "Ошибка плеера",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void BanTrackButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_playbackController.IsViewerModeActive ||
            _playbackController.CurrentViewerItem?.Track == null)
        {
            AppMessageBox.Show(
                "Сейчас не воспроизводится трек зрителя.",
                "Блокировка трека",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var track =
            _playbackController.CurrentViewerItem.Track;

        var result =
            AppMessageBox.Show(
                $"Заблокировать трек?\n\n" +
                $"{track.Artist} — {track.Title}\n\n" +
                "Текущий трек будет остановлен, а все его заявки будут удалены из очереди.",
                "Заблокировать трек",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            await _playbackController.BanCurrentTrackAsync();
            UpdatePlaybackUi();
            UpdatePlaybackModeUi();
            RefreshQueueUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                "Не удалось заблокировать трек.\n\n" + ErrorMessages.Describe(ex),
                "Ошибка блокировки",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void BanUserButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var item =
            _playbackController.CurrentViewerItem;

        if (!_playbackController.IsViewerModeActive ||
            item == null ||
            string.IsNullOrWhiteSpace(item.Request.ViewerName))
        {
            AppMessageBox.Show(
                "Сейчас не воспроизводится трек зрителя с определённым пользователем.",
                "Блокировка пользователя",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var username =
            item.Request.ViewerName.Trim();

        var result =
            AppMessageBox.Show(
                $"Заблокировать пользователя «{username}»?\n\n" +
                "Все его заявки будут удалены из очереди, а текущий трек остановится.",
                "Заблокировать пользователя",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            await _playbackController.BanUserAsync(username);
            UpdatePlaybackUi();
            UpdatePlaybackModeUi();
            RefreshQueueUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                "Не удалось заблокировать пользователя.\n\n" + ErrorMessages.Describe(ex),
                "Ошибка блокировки",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void SetPlaybackButtonText(
        string text)
    {
        var buttons =
            FindVisualChildren<Button>(
                this);

        foreach (var button in buttons)
        {
            if (button.ToolTip is string toolTip &&
                toolTip ==
                "Воспроизвести / пауза")
            {
                button.Content =
                    text;

                return;
            }
        }
    }

    private void TwitchService_ConnectionStateChanged(
        object? sender,
        bool isConnected)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    () => TwitchService_ConnectionStateChanged(
                        sender,
                        isConnected)));

            return;
        }

        if (isConnected)
        {
            var userName =
                _appServices.TwitchService.CurrentUser?.DisplayName;

            TwitchStatusText.Text =
                string.IsNullOrWhiteSpace(userName)
                    ? "Подключено"
                    : $"Подключено — {userName}";

            SetTwitchStatusVisual(true);
        }
        else
        {
            TwitchStatusText.Text =
                "Соединение потеряно";

            SetTwitchStatusVisual(false);
        }
    }

    private void DonationAlertsMusicService_ConnectionStateChanged(
        object? sender,
        bool isConnected)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    () => DonationAlertsMusicService_ConnectionStateChanged(
                        sender,
                        isConnected)));
            return;
        }

        UpdateDonationAlertsStatusUi();

        FileLogger.Info(
            $"Donation Alerts: состояние соединения изменено: {(isConnected ? "подключено" : "отключено")}.");
    }

    private void UpdateDonationAlertsStatusUi()
    {
        var service =
            _appServices.DonationAlertsMusicService;

        if (service.IsConnected && service.CurrentUser != null)
        {
            DonationAlertsStatusText.Text =
                $"Подключено — {service.CurrentUser.Name}";

            SetDonationAlertsStatusVisual(true);
            return;
        }

        if (service.CurrentUser != null)
        {
            DonationAlertsStatusText.Text =
                $"Авторизовано — {service.CurrentUser.Name}";

            SetDonationAlertsStatusVisual(true);
            return;
        }

        DonationAlertsStatusText.Text =
            "Не подключено";

        SetDonationAlertsStatusVisual(false);
    }

    private void SetDonationAlertsStatusVisual(bool isConnected)
    {
        DonationAlertsStatusText.Foreground =
            isConnected
                ? FindResource("SuccessBrush") as Brush
                : FindResource("TextMuted") as Brush;

        DonationAlertsStatusIndicator.Fill =
            isConnected
                ? FindResource("SuccessBrush") as Brush
                : FindResource("TextMuted") as Brush;
    }

    private void TwitchService_AuthenticationRequired(
        object? sender,
        EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    () => TwitchService_AuthenticationRequired(
                        sender,
                        e)));

            return;
        }

        SetTwitchDisconnectedUi();

        AppMessageBox.Show(
            "Соединение с Twitch было потеряно, а сохранённая OAuth-сессия больше не действительна.\n\n" +
            "Автоматически восстановить подключение не удалось. " +
            "Пожалуйста, войдите в Twitch заново через настройки.",
            "Twitch — требуется повторная авторизация",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void PlaybackUiTimer_Tick(
        object? sender,
        EventArgs e)
    {
        UpdatePlaybackUi();
        UpdateObsWidgetState();
    }

    private void UpdateObsWidgetState()
    {
        _obsWidgetServer.SetCurrentTrack(
            _musicPlayer.GetCurrentTrack());
    }

    private void UpdatePlaybackUi()
    {
        var track =
            _musicPlayer.GetCurrentTrack();

        UpdatePlaybackModeUi();
        UpdateMainMusicUi();

        if (track == null)
        {
            CurrentArtistText.Text =
                "Нет активного трека";

            CurrentTitleText.Text =
                "Ожидание воспроизведения";

            CurrentAlbumText.Text =
                "—";

            UpdatePlaybackCover(
                null);

            CurrentPositionText.Text =
                "00:00";

            DurationText.Text =
                "00:00";

            PlaybackSlider.Minimum =
                0;

            PlaybackSlider.Maximum =
                100;

            PlaybackSlider.Value =
                0;

            SetPlaybackButtonText(
                "▶");
            return;
        }

        if (!string.Equals(
                CurrentArtistText.Text,
                track.Artist,
                StringComparison.Ordinal))
        {
            CurrentArtistText.Text =
                track.Artist;
        }

        if (!string.Equals(
                CurrentTitleText.Text,
                track.Title,
                StringComparison.Ordinal))
        {
            CurrentTitleText.Text =
                track.Title;
        }

        UpdatePlaybackCover(
            track);

        CurrentAlbumText.Text =
            TrackSubtitleFormatter.Format(
                track);

        var duration =
            _musicPlayer.GetDuration();

        var position =
            _musicPlayer.GetPosition();

        SetPlaybackButtonText(
            _musicPlayer.IsPlaying
                ? "Ⅱ"
                : "▶");

        if (duration <= TimeSpan.Zero)
        {
            // Длительность может быть недоступна сразу после старта потока.
            // Глиф уже обновлён, а позицию показываем как есть.
            if (!_isSeeking)
            {
                CurrentPositionText.Text =
                    FormatTime(position);
            }

            return;
        }

        if (!_isSeeking)
        {
            PlaybackSlider.Minimum =
                0;

            PlaybackSlider.Maximum =
                duration.TotalSeconds;

            PlaybackSlider.Value =
                Math.Clamp(
                    position.TotalSeconds,
                    0,
                    duration.TotalSeconds);

            CurrentPositionText.Text =
                FormatTime(position);
        }

        DurationText.Text =
            FormatTime(duration);
    }

    private void UpdatePlaybackCover(
        Stream.MusicRequest.Core.Models.Track? track)
    {
        var coverUrl =
            track?.CoverUrl?.Trim();

        if (string.IsNullOrWhiteSpace(coverUrl))
        {
            _coverLoadCts?.Cancel();
            _coverLoadCts = null;
            _loadedCoverUrl = null;
            _failedCoverUrl = null;

            CurrentCoverImage.Source = null;
            CurrentCoverImage.Visibility =
                Visibility.Collapsed;

            CurrentCoverPlaceholder.Visibility =
                Visibility.Visible;

            return;
        }

        if (string.Equals(
                _loadedCoverUrl,
                coverUrl,
                StringComparison.Ordinal) ||
            string.Equals(
                _failedCoverUrl,
                coverUrl,
                StringComparison.Ordinal))
        {
            return;
        }

        _coverLoadCts?.Cancel();

        var cts =
            new CancellationTokenSource();

        _coverLoadCts =
            cts;

        _ = LoadPlaybackCoverAsync(
            coverUrl,
            cts);
    }

    private async Task LoadPlaybackCoverAsync(
        string coverUrl,
        CancellationTokenSource cts)
    {
        try
        {
            if (!Uri.TryCreate(
                    coverUrl,
                    UriKind.Absolute,
                    out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps &&
                 uri.Scheme != Uri.UriSchemeHttp))
            {
                throw new InvalidOperationException(
                    "Некорректный URL обложки.");
            }

            using var timeoutCts =
                CancellationTokenSource.CreateLinkedTokenSource(
                    cts.Token);

            timeoutCts.CancelAfter(
                TimeSpan.FromSeconds(5));

            var bytes =
                await _coverHttpClient
                    .GetByteArrayAsync(
                        uri,
                        timeoutCts.Token);

            cts.Token.ThrowIfCancellationRequested();

            await Dispatcher.InvokeAsync(
                () =>
                {
                    if (!ReferenceEquals(
                            _coverLoadCts,
                            cts))
                    {
                        return;
                    }

                    using var stream =
                        new MemoryStream(
                            bytes);

                    /*
                     * Do not use BitmapImage.EndInit() with
                     * StreamSource here. WPF's internal
                     * ImagingCache can throw ArgumentNullException
                     * ("key") for a stream-backed BitmapImage
                     * on some .NET/WPF environments.
                     *
                     * BitmapFrame.Create loads the image fully
                     * from the stream and gives us a detached
                     * frozen ImageSource.
                     */
                    var image =
                        BitmapFrame.Create(
                            stream,
                            BitmapCreateOptions.PreservePixelFormat,
                            BitmapCacheOption.OnLoad);

                    image.Freeze();

                    CurrentCoverImage.Source =
                        image;

                    CurrentCoverImage.Visibility =
                        Visibility.Visible;

                    CurrentCoverPlaceholder.Visibility =
                        Visibility.Collapsed;

                    _loadedCoverUrl =
                        coverUrl;

                    _failedCoverUrl = null;
                });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(
                    _coverLoadCts,
                    cts))
            {
                CurrentCoverImage.Source =
                    null;

                CurrentCoverImage.Visibility =
                    Visibility.Collapsed;

                CurrentCoverPlaceholder.Visibility =
                    Visibility.Visible;

                _loadedCoverUrl = null;
                _failedCoverUrl = coverUrl;

                FileLogger.Info(
                    $"Не удалось загрузить обложку трека. URL: {coverUrl}. " +
                    $"Исключение: {ex}");
            }
        }
        finally
        {
            if (ReferenceEquals(
                    _coverLoadCts,
                    cts))
            {
                _coverLoadCts = null;
            }

            cts.Dispose();
        }
    }

    private void ShuffleMainMusicButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (!_playbackController.HasMainMusic ||
            IsMyWaveSelected())
        {
            return;
        }

        _mainMusicService.SetShuffleEnabled(
            !_mainMusicService.IsShuffleEnabled);

        UpdateShuffleButtonUi();
    }

    private bool IsMyWaveSelected() =>
        string.Equals(
            _playbackController.CurrentMainMusic?.SourceUrl,
            "mywave://onyourwave",
            StringComparison.OrdinalIgnoreCase);

    private void UpdateShuffleButtonUi()
    {
        var isMyWave = IsMyWaveSelected();
        ShuffleMainMusicButton.Visibility =
            isMyWave ? Visibility.Collapsed : Visibility.Visible;

        ShuffleMainMusicButton.IsEnabled =
            !isMyWave && _playbackController.HasMainMusic;

        if (isMyWave)
        {
            ShuffleMainMusicButton.Foreground =
                (Brush)FindResource("TextPrimary");
            ShuffleMainMusicButton.ToolTip = null;
            return;
        }

        if (!_mainMusicService.IsShuffleEnabled)
        {
            ShuffleMainMusicButton.Foreground =
                (Brush)FindResource("TextPrimary");
            ShuffleMainMusicButton.ToolTip =
                "Включить случайный порядок";
            return;
        }

        ShuffleMainMusicButton.Foreground =
            (Brush)FindResource("AccentBrush");
        ShuffleMainMusicButton.ToolTip =
            "Выключить случайный порядок";
    }

    private void UpdatePlaybackModeUi()
    {
        var isViewerMusicActive =
            _playbackController.IsViewerModeActive;

        BanTrackButton.IsEnabled =
            isViewerMusicActive;

        BanUserButton.IsEnabled =
            isViewerMusicActive;

        if (isViewerMusicActive)
        {
            PlaybackModeText.Text =
                "Музыка зрителей";

            return;
        }

        if (_playbackController.HasMainMusic)
        {
            PlaybackModeText.Text =
                "Основная музыка";

            return;
        }

        PlaybackModeText.Text =
            "Воспроизведение не запущено";
    }

    private void UpdateMainMusicUi()
    {
        var album =
            _playbackController.CurrentMainMusic;

        UpdateShuffleButtonUi();

        if (album == null)
        {
            MainAlbumSectionTitleText.Text = "ОСНОВНОЙ АЛЬБОМ";
            MainAlbumTitleText.Text =
                "Не выбран";

            MainAlbumInfoText.Text =
                "Добавьте альбом или плейлист Yandex Music";

            return;
        }

        if (IsMyWaveSelected())
        {
            MainAlbumSectionTitleText.Text = "ОСНОВНОЙ ИСТОЧНИК";
            MainAlbumTitleText.Text = "Моя волна";
            MainAlbumInfoText.Text = "Персональная радиостанция Yandex Music";
            return;
        }

        MainAlbumSectionTitleText.Text = "ОСНОВНОЙ АЛЬБОМ";
        MainAlbumTitleText.Text =
            album.Title;

        var isPlaylist =
            album.SourceUrl?.Contains(
                "/playlists/",
                StringComparison.OrdinalIgnoreCase)
            == true;

        var sourceType =
            isPlaylist
                ? "Плейлист"
                : "Альбом";

        var trackCount =
            album.Tracks.Count;

        var trackWord =
            GetRussianTrackWord(
                trackCount);

        MainAlbumInfoText.Text =
            $"{sourceType} • {trackCount} {trackWord}";
    }

    private static string GetRussianTrackWord(
        int count)
    {
        var value =
            Math.Abs(count) % 100;

        if (value >= 11 &&
            value <= 19)
        {
            return "треков";
        }

        var lastDigit =
            value % 10;

        return lastDigit switch
        {
            1 => "трек",
            2 or 3 or 4 => "трека",
            _ => "треков"
        };
    }

    private void PlaybackSlider_PreviewMouseLeftButtonDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        _seekGestureHandled = false;

        // Convert track clicks directly through WPF Track so thumb-aware geometry is respected.
        // This avoids relying on Slider's built-in click-to-point event handling.
        if (PlaybackSlider.Template.FindName(
                "PART_Track",
                PlaybackSlider) is Track track &&
            track.Thumb?.IsMouseOver != true)
        {
            PlaybackSlider.Value =
                track.ValueFromPoint(
                    e.GetPosition(track));

            // Prevent the built-in Slider handler from competing with this explicit value.
            e.Handled = true;

            // Захватываем мышь, чтобы отпускание за пределами окна тоже
            // завершало перемотку (SMR-034).
            PlaybackSlider.CaptureMouse();
        }

        FileLogger.Debug(
            $"Перемотка UI: нажатие мыши. Slider={PlaybackSlider.Value:0.###} сек.; " +
            $"позиция плеера={_musicPlayer.GetPosition()}; " +
            $"режим зрителей={_playbackController.IsViewerModeActive}; " +
            $"кнопка={e.ChangedButton}; состояние _isSeeking={_isSeeking}.");

        _isSeeking = true;
    }

    private async void PlaybackSlider_MouseLeftButtonUp(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        await CompleteSeekAsync(
            "отпускание мыши над слайдером");
    }

    private async void MainWindow_PreviewMouseLeftButtonUp(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_isSeeking)
        {
            return;
        }

        // Отпускание мыши вне ползунка: завершаем перемотку, чтобы
        // _isSeeking не остался в положении true (SMR-034).
        await CompleteSeekAsync(
            "отпускание мыши вне слайдера");
    }

    private async void PlaybackSlider_LostMouseCapture(
        object sender,
        System.Windows.Input.MouseEventArgs e)
    {
        if (!_isSeeking)
        {
            return;
        }

        await CompleteSeekAsync(
            "потеря захвата мыши");
    }

    private async void MainWindow_Deactivated(
        object? sender,
        EventArgs e)
    {
        if (!_isSeeking)
        {
            return;
        }

        // Потеря активации во время перемотки: применяем текущую позицию,
        // чтобы ползунок не остался в состоянии _isSeeking.
        await CompleteSeekAsync(
            "окно потеряло активацию");
    }

    private async Task CompleteSeekAsync(
        string reason)
    {
        // Один жест мыши должен выполнить ровно одну перемотку:
        // событие может прийти и от слайдера, и от окна.
        if (_seekInProgress ||
            _seekGestureHandled)
        {
            return;
        }

        _seekGestureHandled = true;
        _seekInProgress = true;

        // Пока идёт запрос перемотки, ползунок не должен перерисовываться таймером.
        _isSeeking = true;

        var position =
            TimeSpan.FromSeconds(
                Math.Max(
                    0,
                    PlaybackSlider.Value));

        FileLogger.Info(
            $"Перемотка: {reason}; цель={position:hh\\:mm\\:ss}; " +
            $"режим зрителей={_playbackController.IsViewerModeActive}.");

        try
        {
            if (_playbackController.IsViewerModeActive)
            {
                await _playbackService.SeekAsync(
                    position);
            }
            else
            {
                await _mainMusicService
                    .SeekCurrentAsync(
                        position);
            }
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Не удалось выполнить перемотку.",
                ex);

            AppMessageBox.Show(
                $"Не удалось перемотать трек.\n\n{ex.Message}",
                "Ошибка перемотки",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _isSeeking = false;
            _seekInProgress = false;

            if (PlaybackSlider.IsMouseCaptured)
            {
                PlaybackSlider.ReleaseMouseCapture();
            }

            UpdatePlaybackUi();
        }
    }

    private void PlaybackSlider_ValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isSeeking)
        {
            return;
        }

        var previewPosition =
            TimeSpan.FromSeconds(
                Math.Max(
                    0,
                    PlaybackSlider.Value));

        CurrentPositionText.Text =
            FormatTime(previewPosition);
    }

    private void VolumeSlider_ValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        var volume =
            Math.Clamp(
                VolumeSlider.Value / 100.0,
                0.0,
                1.0);

        _musicPlayer.SetVolume(
            (float)volume);
    }

    private async void VolumeSlider_PreviewMouseLeftButtonUp(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        await SaveVolumeSettingAsync();
    }

    private async void VolumeSlider_PreviewKeyUp(
        object sender,
        System.Windows.Input.KeyEventArgs e)
    {
        await SaveVolumeSettingAsync();
    }

    private async Task SaveVolumeSettingAsync()
    {
        var volume =
            (float)Math.Clamp(
                VolumeSlider.Value / 100.0,
                0.0,
                1.0);

        try
        {
            // Settings may have changed in the modal settings window.
            // Reload them before changing Volume so unrelated values are preserved
            // (including MainMusicWasPlayingOnExit — иначе сохранение громкости
            // сбрасывало признак паузы).
            var settings =
                _playbackSettingsStorage.Load();

            settings.Volume = volume;

            await _playbackSettingsStorage.SaveAsync(settings);
            _playbackSettings = settings;
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                "Не удалось автоматически сохранить громкость. " +
                "Новое значение применяется до закрытия приложения." +
                "\n\n" +
                ErrorMessages.Describe(ex),
                "Громкость",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static string FormatTime(
        TimeSpan time)
    {
        if (time.TotalHours >= 1)
        {
            return time.ToString(
                @"h\:mm\:ss");
        }

        return time.ToString(
            @"mm\:ss");
    }

    private void OpenSettingsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var settingsWindow =
            new SettingsWindow(
                _appServices,
                _yandexMusicSource,
                (displayMode, scrollSpeed) =>
                {
                    _obsWidgetServer.SetDisplayMode(
                        displayMode);

                    _obsWidgetServer.SetScrollSpeed(
                        scrollSpeed);
                },
                ApplyPlaybackSettingsAsync,
                settings => _globalPlaybackHotkeyService.TryApply(
                    settings.Bindings,
                    out var error) ? null : error,
                suspended =>
                {
                    if (suspended)
                        _globalPlaybackHotkeyService.Suspend();
                    else
                        _globalPlaybackHotkeyService.Resume();
                })
            {
                Owner = this
            };

        settingsWindow.ShowDialog();

        UpdateConnectionStatus(
            _yandexAuthService.IsAuthenticated,
            _appServices.TwitchService.IsConnected);

        UpdateDonationAlertsStatusUi();
    }

    private async void MainWindow_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        await _appServices
            .LoadTwitchRewardSettingsAsync();

        await RestoreYandexAuthenticationAsync();

        await LoadDefaultPlaylistOnStartupAsync();

        await RestoreTwitchAuthenticationAsync();

        await _appServices
            .DonationAlertsMusicService
            .RestoreAuthorizationAsync();

        UpdateDonationAlertsStatusUi();
        UpdateMainMusicUi();
    }

    private async Task LoadDefaultPlaylistOnStartupAsync()
    {
        if (string.Equals(
                _playbackSettings.MainMusicSource,
                "MyWave",
                StringComparison.OrdinalIgnoreCase))
        {
            if (!_yandexAuthService.IsAuthenticated)
            {
                FileLogger.Info("Автозапуск «Моей волны» пропущен: Yandex Music не подключён.");
                return;
            }

            try
            {
                var waveAlbum = await _myWaveSource.CreateAlbumAsync();
                await _playbackController.SetMainMusicAsync(waveAlbum);

                var startPaused =
                    PlaybackStartPolicy.ShouldStartPaused(
                        _playbackSettings.MainMusicWasPlayingOnExit);

                var started = await _playbackController.StartMainMusicAsync(
                    startPaused);

                if (!started)
                    FileLogger.Info("«Моя волна» загружена, но первый трек не удалось запустить.");
                else if (startPaused)
                    FileLogger.Info("«Моя волна» загружена в состоянии паузы (как при закрытии).");

                UpdateMainMusicUi();
                UpdatePlaybackUi();
                UpdatePlaybackModeUi();
            }
            catch (Exception ex)
            {
                FileLogger.Error("Не удалось автоматически запустить «Мою волну».", ex);
            }

            return;
        }

        if (!_playbackSettings.LoadDefaultPlaylistOnStartup ||
            string.IsNullOrWhiteSpace(_playbackSettings.DefaultPlaylistUrl))
            return;

        if (!_yandexAuthService.IsAuthenticated)
        {
            FileLogger.Info("Автозагрузка плейлиста пропущена: Yandex Music не подключён.");
            return;
        }

        try
        {
            FileLogger.Info("Загрузка плейлиста по умолчанию при запуске.");
            var url = _playbackSettings.DefaultPlaylistUrl;
            var album = _yandexMusicSource.CanHandlePlaylistUrl(url)
                ? await _yandexMusicSource.ResolvePlaylistAsync(url)
                : await _yandexMusicSource.ResolveAlbumAsync(url);

            if (album == null || album.Tracks.Count == 0)
            {
                FileLogger.Info("Основной плейлист/альбом не удалось загрузить или он пуст.");
                return;
            }

            await _playbackController.SetMainMusicAsync(album);

            var startPaused =
                PlaybackStartPolicy.ShouldStartPaused(
                    _playbackSettings.MainMusicWasPlayingOnExit);

            var started = await _playbackController.StartMainMusicAsync(
                startPaused);

            if (!started)
            {
                FileLogger.Info("Основной плейлист загружен, но первый трек не удалось запустить.");
                return;
            }

            UpdatePlaybackUi();
            UpdatePlaybackModeUi();

            FileLogger.Info(
                (startPaused
                    ? "Основная музыка загружена в состоянии паузы: "
                    : "Основная музыка запущена: ") +
                $"{album.Title}. Треков: {album.Tracks.Count}");
        }
        catch (Exception ex)
        {
            FileLogger.Error("Не удалось автоматически загрузить основной источник.", ex);
        }
    }

    private async Task ApplyPlaybackSettingsAsync(PlaybackSettings settings)
    {
        var total = Stopwatch.StartNew();

        await _playbackSettingsApplyGate.WaitAsync();

        try
        {
            var requestedSourceIsMyWave =
                string.Equals(
                    settings.MainMusicSource,
                    "MyWave",
                    StringComparison.OrdinalIgnoreCase);

            var currentAlbum = _playbackController.CurrentMainMusic;
            var currentSourceIsMyWave =
                currentAlbum?.Source is YandexMyWaveMusicSource;

            var requestedPlaylistUrl = settings.DefaultPlaylistUrl?.Trim();
            var currentPlaylistUrl = currentAlbum?.SourceUrl?.Trim();

            // Повторное сохранение тех же настроек не должно создавать новую
            // Rotor-сессию или перезапускать уже работающий источник.
            var sameSourceAlreadyLoaded =
                _playbackController.HasMainMusic &&
                requestedSourceIsMyWave == currentSourceIsMyWave &&
                (requestedSourceIsMyWave ||
                 (!string.IsNullOrWhiteSpace(requestedPlaylistUrl) &&
                  string.Equals(
                      requestedPlaylistUrl,
                      currentPlaylistUrl,
                      StringComparison.OrdinalIgnoreCase)));

            // Применение режима воспроизведения не должно менять громкость:
            // её текущим значением управляет главный ползунок, а настройка
            // громкости по умолчанию сохраняется отдельной кнопкой.

            if (sameSourceAlreadyLoaded)
            {
                _playbackSettings = settings;
                UpdateMainMusicUi();
                UpdatePlaybackUi();
                UpdatePlaybackModeUi();
                FileLogger.Info("Настройки воспроизведения обновлены без пересоздания текущего источника.");
                return;
            }

            if (!_yandexAuthService.IsAuthenticated)
                throw new InvalidOperationException("Сначала подключите Yandex Music.");

            FileLogger.Info(
                $"Начато переключение основного источника на {(requestedSourceIsMyWave ? "Мою волну" : "плейлист")}.");

            // Сначала подготавливаем новый альбом. Если сетевой запрос завершится
            // ошибкой, текущий источник останется установленным.
            Stream.MusicRequest.Core.Models.MusicAlbum album;

            if (requestedSourceIsMyWave)
            {
                album = await _myWaveSource.CreateAlbumAsync();
            }
            else
            {
                var url = requestedPlaylistUrl;
                if (string.IsNullOrWhiteSpace(url))
                {
                    // Не сбрасываем текущую музыку, если URL не задан.
                    _playbackSettings = settings;
                    UpdateMainMusicUi();
                    UpdatePlaybackUi();
                    UpdatePlaybackModeUi();
                    return;
                }

                var resolvedAlbum = _yandexMusicSource.CanHandlePlaylistUrl(url)
                    ? await _yandexMusicSource.ResolvePlaylistAsync(url)
                    : await _yandexMusicSource.ResolveAlbumAsync(url);

                if (resolvedAlbum == null || resolvedAlbum.Tracks.Count == 0)
                    throw new InvalidOperationException("Не удалось загрузить указанный плейлист или альбом.");

                album = resolvedAlbum;
            }

            // Коммитим новые настройки только после успешной подготовки альбома.
            _playbackSettings = settings;
            await _playbackController.SetMainMusicAsync(album);

            if (!_playbackController.IsViewerModeActive)
            {
                var started = await _playbackController.StartMainMusicAsync();
                if (!started)
                    throw new InvalidOperationException("Источник загружен, но первый трек не удалось запустить.");
            }

            UpdateMainMusicUi();
            UpdatePlaybackUi();
            UpdatePlaybackModeUi();

            FileLogger.Info($"Переключение основного источника завершено: {album.Title}.");
        }
        catch (Exception ex)
        {
            FileLogger.Error("Не удалось применить настройки основного источника.", ex);
            throw;
        }
        finally
        {
            _playbackSettingsApplyGate.Release();

            var totalMs = total.ElapsedMilliseconds;

            FileLogger.Debug(
                $"Применение настроек воспроизведения: {totalMs} мс.");

            if (totalMs >= 1000)
            {
                FileLogger.Info(
                    $"Применение настроек воспроизведения заняло {totalMs} мс.");
            }
        }
    }

    private async Task RestoreYandexAuthenticationAsync()
    {
        try
        {
            var restored =
                await _yandexAuthService.TryRestoreAsync();

            if (restored)
            {
                YandexStatusText.Text =
                    "Подключено";

                SetYandexStatusVisual(
                    isConnected: true);
            }
            else
            {
                YandexStatusText.Text =
                    "Не подключено";

                SetYandexStatusVisual(
                    isConnected: false);
            }
        }
        catch (Exception ex)
        {
            YandexStatusText.Text =
                "Ошибка подключения";

            SetYandexStatusVisual(
                isConnected: false);

            AppMessageBox.Show(
                $"Не удалось восстановить авторизацию Yandex Music.\n\n{ex.Message}",
                "Ошибка восстановления",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task RestoreTwitchAuthenticationAsync()
    {
        try
        {
            var twitchToken =
                await _twitchAuthService.TryRestoreAsync();

            if (twitchToken == null)
            {
                await _appServices.TwitchService
                    .DisconnectAsync();

                SetTwitchDisconnectedUi();
                return;
            }

            TwitchStatusText.Text =
                "Проверка подключения...";

            SetTwitchStatusVisual(
                isConnected: false);

            var user =
                await _twitchApiClient.GetCurrentUserAsync(
                    twitchToken.AccessToken);

            TwitchStatusText.Text =
                $"Подключено — {user.DisplayName}";

            SetTwitchStatusVisual(
                isConnected: true);

            await ConnectTwitchServiceAsync();
        }
        catch (Exception ex)
        {
            TwitchStatusText.Text =
                "Ошибка подключения";

            SetTwitchStatusVisual(
                isConnected: false);

            AppMessageBox.Show(
                $"Не удалось проверить авторизацию Twitch через API.\n\n{ex.Message}",
                "Ошибка Twitch API",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void TwitchAuthService_AuthenticationStateChanged(
        object? sender,
        bool isAuthenticated)
    {
        if (!Dispatcher.CheckAccess())
        {
            await Dispatcher.InvokeAsync(
                () =>
                    TwitchAuthService_AuthenticationStateChanged(
                        sender,
                        isAuthenticated));

            return;
        }

        if (!isAuthenticated)
        {
            await DisconnectTwitchServiceAsync();

            SetTwitchDisconnectedUi();

            return;
        }

        try
        {
            TwitchStatusText.Text =
                "Проверка подключения...";

            SetTwitchStatusVisual(
                isConnected: false);

            var token =
                await _twitchAuthService.TryRestoreAsync();

            if (token == null ||
                string.IsNullOrWhiteSpace(
                    token.AccessToken))
            {
                await DisconnectTwitchServiceAsync();

                SetTwitchDisconnectedUi();

                return;
            }

            var user =
                await _twitchApiClient.GetCurrentUserAsync(
                    token.AccessToken);

            TwitchStatusText.Text =
                $"Подключено — {user.DisplayName}";

            SetTwitchStatusVisual(
                isConnected: true);

            await ConnectTwitchServiceAsync();
        }
        catch
        {
            await DisconnectTwitchServiceAsync();

            SetTwitchDisconnectedUi();
        }
    }

    private async Task ConnectTwitchServiceAsync()
    {
        try
        {
            await _appServices.TwitchService
                .ConnectAsync();
        }
        catch
        {
            SetTwitchDisconnectedUi();
        }
    }

    private async Task DisconnectTwitchServiceAsync()
    {
        try
        {
            await _appServices.TwitchService
                .DisconnectAsync();
        }
        catch
        {
            // Twitch already disconnected.
        }
    }

    private async void TwitchService_RewardActionReceived(
        object? sender,
        TwitchRewardActionReceivedEventArgs e)
    {
        try
        {
            switch (e.Action)
            {
                case TwitchRewardAction.OrderMusic:
                    await HandleOrderMusicRewardAsync(
                        e.Redemption);

                    break;

                case TwitchRewardAction.SkipTrack:
                    await HandleSkipTrackRewardAsync();

                    break;
            }
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Не удалось обработать Twitch-награду.",
                ex);

            await SendTwitchOrderResponseAsync(
                e.Redemption.UserName,
                "Не удалось обработать заказ: Yandex Music временно недоступен или произошла внутренняя ошибка. Попробуйте ещё раз.",
                isError: true);
        }
    }

    private async Task HandleOrderMusicRewardAsync(
        TwitchRewardRedemption redemption)
    {
        var sourceUrl =
            redemption.UserInput.Trim();

        if (string.IsNullOrWhiteSpace(sourceUrl))
        {
            await SendTwitchOrderResponseAsync(
                redemption.UserName,
                "Заказ не принят: не указана ссылка на трек Yandex Music.",
                isError: true);

            return;
        }

        var request =
            new Stream.MusicRequest.Core.Requests.MusicRequest
            {
                Id =
                    redemption.Id,

                ViewerName =
                    redemption.UserName,

                SourceUrl =
                    sourceUrl,

                CreatedAt =
                    redemption.RedeemedAt
            };

        var result =
            await _requestService.AddRequestAsync(
                request);

        if (!result.Success)
        {
            await SendTwitchOrderResponseAsync(
                redemption.UserName,
                $"Заказ не принят: {result.Error ?? "не удалось обработать ссылку."}",
                isError: true);

            return;
        }

        var item =
            result.Item;

        if (item == null ||
            item.Track == null)
        {
            await SendTwitchOrderResponseAsync(
                redemption.UserName,
                "Заказ не принят: не удалось получить данные трека.",
                isError: true);

            return;
        }

        try
        {
            await _playbackController
                .AddViewerRequestAsync(
                    item);
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                $"Не удалось добавить заказ зрителя {redemption.UserName} в очередь.",
                ex);

            await SendTwitchOrderResponseAsync(
                redemption.UserName,
                "Заказ не принят: не удалось добавить трек в очередь.",
                isError: true);

            return;
        }

        await SendTwitchOrderResponseAsync(
            redemption.UserName,
            $"Трек «{item.Track.Title}» добавлен в очередь.",
            isError: false);

        await Dispatcher.InvokeAsync(
            () =>
            {
                UpdatePlaybackUi();
                UpdatePlaybackModeUi();
                RefreshQueueUi();
            });
    }

    private async Task SendTwitchOrderResponseAsync(
        string viewerName,
        string message,
        bool isError)
    {
        if (string.IsNullOrWhiteSpace(viewerName) ||
            string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        if (isError && !_appServices.TwitchChatSettings.ErrorMessagesEnabled)
        {
            return;
        }

        if (!isError && !_appServices.TwitchChatSettings.SuccessMessagesEnabled)
        {
            return;
        }

        var cleanViewerName =
            viewerName.Trim()
                .TrimStart('@');

        var chatMessage =
            $"@{cleanViewerName} {message}";

        await _appServices.TwitchService
            .SendChatMessageAsync(
                chatMessage);
    }

    private async Task HandleSkipTrackRewardAsync()
    {
        await _playbackController
            .SkipFromTwitchAsync();

        await Dispatcher.InvokeAsync(
            () =>
            {
                UpdatePlaybackUi();
                UpdatePlaybackModeUi();
                RefreshQueueUi();
            });
    }

    private void SetTwitchDisconnectedUi()
    {
        TwitchStatusText.Text =
            "Не подключено";

        SetTwitchStatusVisual(
            isConnected: false);
    }

    private void YandexAuthService_AuthenticationStateChanged(
        object? sender,
        bool isAuthenticated)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    () =>
                        YandexAuthService_AuthenticationStateChanged(
                            sender,
                            isAuthenticated)));

            return;
        }

        YandexStatusText.Text =
            isAuthenticated
                ? "Подключено"
                : "Не подключено";

        SetYandexStatusVisual(
            isAuthenticated);
    }

    private void UpdateConnectionStatus(
        bool yandexAuthenticated,
        bool twitchAuthenticated)
    {
        YandexStatusText.Text =
            yandexAuthenticated
                ? "Подключено"
                : "Не подключено";

        TwitchStatusText.Text =
            twitchAuthenticated
                ? "Подключено"
                : "Не подключено";

        SetYandexStatusVisual(
            yandexAuthenticated);

        SetTwitchStatusVisual(
            twitchAuthenticated);
    }

    private void SetYandexStatusVisual(
        bool isConnected)
    {
        YandexStatusText.Foreground =
            isConnected
                ? FindResource("SuccessBrush")
                    as Brush
                : FindResource("TextMuted")
                    as Brush;
    }

    private void SetTwitchStatusVisual(
        bool isConnected)
    {
        TwitchStatusText.Foreground =
            isConnected
                ? FindResource("SuccessBrush")
                    as Brush
                : FindResource("TextMuted")
                    as Brush;
    }

    private async void AddRequestButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var url =
            TrackUrlTextBox.Text.Trim();

        var total = Stopwatch.StartNew();

        if (string.IsNullOrWhiteSpace(url))
        {
            AppMessageBox.Show(
                "Введите ссылку на музыкальный трек.",
                "Музыкальный запрос",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        try
        {
            var request =
                new Stream.MusicRequest.Core.Requests.MusicRequest
                {
                    // Ручное добавление не имеет зрителя и не должно
                    // маркироваться как заказ Twitch (N-07).
                    ViewerName =
                        string.Empty,

                    Source =
                        RequestSources.Manual,

                    Mode =
                        RequestModes.Empty,

                    SourceUrl =
                        url
                };

            var result =
                await _requestService.AddRequestAsync(
                    request);

            if (!result.Success)
            {
                AppMessageBox.Show(
                    result.Error ??
                    "Не удалось добавить музыкальный запрос.",
                    "Заявка отклонена",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            var item =
                result.Item;

            if (item == null ||
                item.Track == null)
            {
                AppMessageBox.Show(
                    "Запрос считается успешным, но данные трека отсутствуют.",
                    "Ошибка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            await _playbackController
                .AddViewerRequestAsync(
                    item);

            UpdatePlaybackUi();
            UpdatePlaybackModeUi();
            RefreshQueueUi();

            TrackUrlTextBox.Clear();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                $"Не удалось обработать музыкальный запрос.\n\n{ex.Message}",
                "Ошибка музыкального запроса",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            var totalMs = total.ElapsedMilliseconds;

            FileLogger.Debug(
                $"Ручная заявка: обработка {totalMs} мс.");

            if (totalMs >= 1500)
            {
                FileLogger.Info(
                    $"Обработка ручной заявки заняла {totalMs} мс.");
            }
        }
    }

    private async void SetMainMusicButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_isMainMusicLoading)
        {
            return;
        }

        var url =
            MainMusicUrlTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(url))
        {
            AppMessageBox.Show(
                "Введите ссылку на альбом или плейлист Yandex Music.",
                "Основная музыка",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        var viewerModeWasActive =
            _playbackController.IsViewerModeActive;

        _isMainMusicLoading = true;
        SetMainMusicButton.IsEnabled = false;

        Stream.MusicRequest.Core.Diagnostics.FileLogger.Info(
            $"Начата загрузка основной музыки: {url}");

        try
        {
            Stream.MusicRequest.Core.Models.MusicAlbum?
                album = null;

            if (_yandexMusicSource.CanHandleAlbumUrl(url))
            {
                album =
                    await _yandexMusicSource
                        .ResolveAlbumAsync(url);
            }
            else if (_yandexMusicSource.CanHandlePlaylistUrl(url))
            {
                album =
                    await _yandexMusicSource
                        .ResolvePlaylistAsync(url);
            }
            else
            {
                AppMessageBox.Show(
                    "Для основной музыки необходимо указать " +
                    "ссылку именно на альбом или плейлист Yandex Music.\n\n" +
                    "Ссылки на отдельные треки здесь не принимаются.",
                    "Основная музыка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            if (album == null)
            {
                AppMessageBox.Show(
                    "Не удалось загрузить альбом или плейлист.",
                    "Основная музыка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            if (album.Tracks.Count == 0)
            {
                AppMessageBox.Show(
                    "Источник загружен, но в нём нет доступных треков.",
                    "Основная музыка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            await _playbackController
                .SetMainMusicAsync(
                    album);

            UpdateMainMusicUi();

            Stream.MusicRequest.Core.Diagnostics.FileLogger.Info(
                $"Основная музыка загружена: {album.Title}; треков: {album.Tracks.Count}");

            if (viewerModeWasActive)
            {
                UpdatePlaybackUi();
                UpdatePlaybackModeUi();
                UpdateMainMusicUi();

                MainMusicUrlTextBox.Clear();

                AppMessageBox.Show(
                    $"Основная музыка загружена.\n\n" +
                    $"Название: {album.Title}\n" +
                    $"Треков: {album.Tracks.Count}\n\n" +
                    "Сейчас продолжает играть музыка зрителей.\n" +
                    "Выбранный источник запустится после окончания очереди.",
                    "Основная музыка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            var started =
                await _playbackController
                    .StartMainMusicAsync();

            if (!started)
            {
                AppMessageBox.Show(
                    "Основной источник загружен, " +
                    "но воспроизведение не удалось запустить.",
                    "Основная музыка",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                UpdatePlaybackModeUi();
                UpdateMainMusicUi();

                return;
            }

            UpdatePlaybackUi();
            UpdatePlaybackModeUi();
            UpdateMainMusicUi();

            MainMusicUrlTextBox.Clear();

            AppMessageBox.Show(
                $"Основная музыка загружена.\n\n" +
                $"Название: {album.Title}\n" +
                $"Треков: {album.Tracks.Count}\n\n" +
                "Воспроизведение первого трека запущено.",
                "Основная музыка",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Stream.MusicRequest.Core.Diagnostics.FileLogger.Error(
                "Не удалось загрузить основную музыку.",
                ex);

            AppMessageBox.Show(
                $"Не удалось загрузить основную музыку.\n\n{ex.Message}",
                "Ошибка основной музыки",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _isMainMusicLoading = false;
            SetMainMusicButton.IsEnabled = true;
        }
    }

    private void DequeueButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string itemId)
        {
            return;
        }

        _queue.Remove(
            itemId);
    }

    private void Queue_QueueChanged(
        object? sender,
        QueueChangedEvent e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    () =>
                        Queue_QueueChanged(
                            sender,
                            e)));

            return;
        }

        QueueStatusText.Text =
            $"В очереди: {e.QueueLength}";

        RefreshQueueUi();
    }

    private void UpdateQueueStatus()
    {
        QueueStatusText.Text =
            _playbackController.PriorityResumeViewerItem != null
                ? $"В очереди: {_queue.Count} • приостановлен: 1"
                : $"В очереди: {_queue.Count}";
    }

    private void RefreshQueueUi()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    RefreshQueueUi));

            return;
        }

        var items =
            _queue.GetSnapshot().ToList();

        var suspendedItem =
            _playbackController.PriorityResumeViewerItem;

        if (suspendedItem?.Track != null &&
            !items.Any(item => item.Id == suspendedItem.Id))
        {
            // Показываем приостановленный трек после всех ожидающих SUPER-PRIORITY,
            // но перед обычными заказами. В рабочую очередь его не добавляем.
            var lastPriorityIndex =
                items.FindLastIndex(item => item.QueuePriority >= 100);

            items.Insert(
                lastPriorityIndex + 1,
                suspendedItem);
        }

        QueueItemsPanel.Children.Clear();

        if (items.Count == 0)
        {
            // EmptyQueueState объявлен в XAML как ребёнок панели,
            // поэтому после Clear его нужно вернуть (SMR-051).
            EmptyQueueState.Visibility =
                Visibility.Visible;

            QueueItemsPanel.Children.Add(
                EmptyQueueState);
        }
        else
        {
            EmptyQueueState.Visibility =
                Visibility.Collapsed;
        }

        var queuePosition =
            1;

        foreach (var item in items)
        {
            var isSuspendedItem =
                suspendedItem != null &&
                string.Equals(
                    item.Id,
                    suspendedItem.Id,
                    StringComparison.Ordinal);

            if (item.Track == null)
            {
                continue;
            }

            var border =
                new Border
                {
                    Background =
                        (Brush)FindResource(
                            isSuspendedItem
                                ? "PanelBackground"
                                : "CardBackground"),

                    BorderBrush =
                        (Brush)FindResource(
                            isSuspendedItem
                                ? "WarningBrush"
                                : "BorderBrushDark"),

                    BorderThickness =
                        new Thickness(1),

                    CornerRadius =
                        new CornerRadius(8),

                    Padding =
                        new Thickness(12),

                    Margin =
                        new Thickness(0, 0, 0, 8)
                };

            var grid =
                new Grid();

            grid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width =
                        new GridLength(34)
                });

            grid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width =
                        new GridLength(
                            1,
                            GridUnitType.Star)
                });

            grid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width =
                        GridLength.Auto
                });

            var numberText =
                new TextBlock
                {
                    Text =
                        $"{queuePosition}",

                    FontSize =
                        13,

                    FontWeight =
                        FontWeights.Bold,

                    Foreground =
                        (Brush)FindResource(
                            "AccentBrush"),

                    VerticalAlignment =
                        VerticalAlignment.Center
                };

            Grid.SetColumn(
                numberText,
                0);

            grid.Children.Add(
                numberText);

            var infoPanel =
                new StackPanel();

            if (isSuspendedItem)
            {
                infoPanel.Children.Add(
                    new TextBlock
                    {
                        Text = "⏸ ПРИОСТАНОВЛЕН",
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        Foreground = (Brush)FindResource("WarningBrush"),
                        Margin = new Thickness(0, 0, 0, 4)
                    });
            }

            var trackText =
                new TextBlock
                {
                    Text =
                        $"{item.Track.Artist} — {item.Track.Title}",

                    FontSize =
                        13,

                    FontWeight =
                        FontWeights.SemiBold,

                    Foreground =
                        (Brush)FindResource(
                            "TextPrimary"),

                    TextWrapping =
                        TextWrapping.Wrap
                };

            infoPanel.Children.Add(
                trackText);

            var viewerName =
                item.Request.ViewerName?.Trim();

            if (!string.IsNullOrWhiteSpace(viewerName))
            {
                var viewerText =
                    new TextBlock
                    {
                        Text =
                            $"Заказал: {viewerName}",

                        FontSize =
                            11,

                        Foreground =
                            (Brush)FindResource(
                                "TextMuted"),

                        Margin =
                            new Thickness(
                                0,
                                4,
                                0,
                                0)
                    };

                infoPanel.Children.Add(
                    viewerText);
            }

            var sourceText =
                new TextBlock
                {
                    Text =
                        $"Источник: {item.Track.RequestSource}" +
                        (string.IsNullOrWhiteSpace(item.Track.RequestMode)
                            ? string.Empty
                            : $" • {item.Track.RequestMode}"),

                    FontSize =
                        11,

                    Foreground =
                        (Brush)FindResource(
                            item.Track.RequestMode ==
                            "SUPER-PRIORITY"
                                ? "WarningBrush"
                                : "TextSecondary"),

                    Margin =
                        new Thickness(
                            0,
                            3,
                            0,
                            0)
                };

            infoPanel.Children.Add(
                sourceText);

            if (isSuspendedItem)
            {
                var duration =
                    item.Track.Duration;

                var positionText =
                    duration > TimeSpan.Zero
                        ? $"Позиция: {FormatTime(item.ResumePosition)} / {FormatTime(duration)}"
                        : $"Позиция: {FormatTime(item.ResumePosition)}";

                infoPanel.Children.Add(
                    new TextBlock
                    {
                        Text =
                            positionText +
                            " • продолжится после приоритетных заказов",

                        FontSize = 11,
                        Foreground = (Brush)FindResource("WarningBrush"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
            }

            Grid.SetColumn(
                infoPanel,
                1);

            grid.Children.Add(
                infoPanel);

            if (isSuspendedItem)
            {
                var suspendedLabel =
                    new TextBlock
                    {
                        Text = "⏸",
                        FontSize = 16,
                        FontWeight = FontWeights.Bold,
                        Foreground = (Brush)FindResource("WarningBrush"),
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0),
                        ToolTip = "Трек приостановлен до завершения приоритетных заказов"
                    };

                Grid.SetColumn(
                    suspendedLabel,
                    2);

                grid.Children.Add(
                    suspendedLabel);
            }
            else
            {
                var removeButton =
                    new Button
                    {
                        Content = "×",
                        Style = (Style)FindResource("QueueActionButton"),
                        ToolTip = "Удалить",
                        Tag = item.Id
                    };

                removeButton.Click +=
                    DequeueButton_Click;

                Grid.SetColumn(
                    removeButton,
                    2);

                grid.Children.Add(
                    removeButton);
            }

            border.Child =
                grid;

            QueueItemsPanel.Children.Add(
                border);

            queuePosition++;
        }

        UpdateQueueStatus();
    }

    private void MainWindow_Closing(
        object? sender,
        CancelEventArgs e)
    {
        if (_shutdownCompleted)
        {
            return;
        }

        // Закрытие откладывается до завершения асинхронной очистки (SMR-007):
        // Application.ShutdownMode = OnExplicitShutdown, поэтому приложение
        // завершится только после ShutdownAsync.
        e.Cancel = true;

        if (_shutdownInProgress)
        {
            return;
        }

        _shutdownInProgress = true;
        _ = ShutdownAsync();
    }

    private async Task ShutdownAsync()
    {
        FileLogger.Info("Начато завершение приложения.");

        try
        {
            _playbackUiTimer.Stop();
            _globalPlaybackHotkeyService.Dispose();

            _coverLoadCts?.Cancel();
            _coverLoadCts = null;
            _coverHttpClient.Dispose();

            _yandexAuthService.AuthenticationStateChanged -=
                YandexAuthService_AuthenticationStateChanged;

            _twitchAuthService.AuthenticationStateChanged -=
                TwitchAuthService_AuthenticationStateChanged;

            _appServices.TwitchService.RewardActionReceived -=
                TwitchService_RewardActionReceived;

            _appServices.TwitchService.ConnectionStateChanged -=
                TwitchService_ConnectionStateChanged;

            _appServices.TwitchService.AuthenticationRequired -=
                TwitchService_AuthenticationRequired;

            _appServices.DonationAlertsMusicService.ConnectionStateChanged -=
                DonationAlertsMusicService_ConnectionStateChanged;

            CloseTwitchAuthorizationWindow();

            await SavePlaybackStateOnExitAsync();

            _obsWidgetServer.SetCurrentTrack(null);

            // Даём серверу виджета отдать последнее состояние перед закрытием.
            await Task.Delay(250);

            try
            {
                await _appServices.TwitchService
                    .DisconnectAsync()
                    .WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                FileLogger.Info($"Завершение Twitch с таймаутом: {ex.Message}");
            }

            try
            {
                await _appServices.DonationAlertsMusicService
                    .DisconnectAsync()
                    .WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                FileLogger.Info($"Завершение Donation Alerts с таймаутом: {ex.Message}");
            }

            try
            {
                await _obsWidgetServer
                    .DisposeAsync()
                    .AsTask()
                    .WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                FileLogger.Error(
                    "Ошибка остановки OBS виджета.",
                    ex);
            }

            try
            {
                await _musicPlayer
                    .DisposeAsync()
                    .AsTask()
                    .WaitAsync(TimeSpan.FromSeconds(3));

                FileLogger.Info("Аудиоплеер освобождён.");
            }
            catch (Exception ex)
            {
                FileLogger.Error(
                    "Ошибка освобождения аудиоплеера.",
                    ex);
            }

            try
            {
                _myWaveSource.Dispose();
            }
            catch (Exception ex)
            {
                FileLogger.Error(
                    "Ошибка освобождения источника «Моя волна».",
                    ex);
            }

            try
            {
                await _yandexClient
                    .DisposeAsync()
                    .AsTask()
                    .WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                FileLogger.Info($"Завершение Yandex клиента с таймаутом: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Ошибка при завершении приложения.",
                ex);
        }
        finally
        {
            _shutdownCompleted = true;

            FileLogger.Info(
                FileLogger.GetDiagnostics());

            FileLogger.Info("Завершение приложения выполнено.");

            Application.Current.Shutdown();
        }
    }

    private async Task SavePlaybackStateOnExitAsync()
    {
        try
        {
            var volume =
                (float)Math.Clamp(
                    VolumeSlider.Value / 100.0,
                    0.0,
                    1.0);

            var wasPlaying =
                PlaybackStartPolicy.CaptureMainMusicWasPlaying(
                    _mainMusicService.IsMainMusicActive,
                    _musicPlayer.IsPlaying);

            var settings =
                _playbackSettingsStorage.Load();

            settings.Volume = volume;
            settings.MainMusicWasPlayingOnExit = wasPlaying;

            await _playbackSettingsStorage.SaveAsync(settings);
            _playbackSettings = settings;

            FileLogger.Info(
                "Состояние воспроизведения сохранено. " +
                $"Основная музыка активна: {_mainMusicService.IsMainMusicActive}; " +
                $"играет: {_musicPlayer.IsPlaying}; " +
                $"сохранено: {wasPlaying?.ToString() ?? "неизвестно"}.");
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Не удалось сохранить состояние воспроизведения при закрытии.",
                ex);

            AppMessageBox.Show(
                "Не удалось сохранить состояние воспроизведения при закрытии.\n\n" +
                ErrorMessages.Describe(ex),
                "Ошибка сохранения настроек",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void CloseTwitchAuthorizationWindow()
    {
        var window =
            _twitchAuthorizationWindow;

        _twitchAuthorizationWindow = null;

        if (window != null)
        {
            window.Closed -=
                TwitchAuthorizationWindow_Closed;

            if (window.IsVisible)
            {
                window.Close();
            }
        }
    }

    private void TwitchAuthorizationWindow_Closed(
        object? sender,
        EventArgs e)
    {
        if (ReferenceEquals(
                sender,
                _twitchAuthorizationWindow))
        {
            _twitchAuthorizationWindow = null;
        }
    }
}