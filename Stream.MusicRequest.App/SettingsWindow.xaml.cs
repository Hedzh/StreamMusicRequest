using Stream.MusicRequest.Infrastructure.Models;
using Stream.MusicRequest.Core.Diagnostics;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;
using Stream.MusicRequest.Core.Configuration;
using Stream.MusicRequest.Core.Infrastructure.Storage;
using Stream.MusicRequest.DonationAlerts.Models;
using Stream.MusicRequest.Infrastructure.Storage;
using Stream.MusicRequest.Twitch.Models;
using Stream.MusicRequest.Yandex.Sources;

namespace Stream.MusicRequest.App;

public partial class SettingsWindow : Window
{
    private readonly AppServices _appServices;
    private readonly YandexMusicSource _yandexMusicSource;
    private readonly Action<string, double>? _applyObsSettings;
    private readonly Func<PlaybackSettings, Task>? _applyPlaybackSettings;
    private readonly Func<PlaybackHotkeySettings, string?>? _applyHotkeys;
    private readonly Action<bool>? _setHotkeysSuspended;
    private readonly PlaybackHotkeySettingsStorage _playbackHotkeySettingsStorage;
    private PlaybackHotkeySettings _hotkeySettings = new();

    private readonly StackPanel[] _pages;

    private YandexAuthorizationWindow? _yandexAuthorizationWindow;

    private DeviceAuthorizationWindow? _twitchAuthorizationWindow;

    private bool _isInitialized;

    private readonly ObsSettingsStorage _obsSettingsStorage;

    private readonly PlaybackSettingsStorage _playbackSettingsStorage;

    private ObsSettings _obsSettings = new();

    private PlaybackSettings _playbackSettings = new();
    private bool _isLoadingPlaybackSettings;

    private bool _isApplyingObsSettings;

    public SettingsWindow(
        AppServices appServices,
        YandexMusicSource yandexMusicSource,
        Action<string, double>? applyObsSettings = null,
        Func<PlaybackSettings, Task>? applyPlaybackSettings = null,
        Func<PlaybackHotkeySettings, string?>? applyHotkeys = null,
        Action<bool>? setHotkeysSuspended = null)
    {
        InitializeComponent();

        _appServices =
            appServices
            ?? throw new ArgumentNullException(
                nameof(appServices));

        _yandexMusicSource =
            yandexMusicSource
            ?? throw new ArgumentNullException(
                nameof(yandexMusicSource));

        _applyObsSettings =
            applyObsSettings;

        _applyPlaybackSettings =
            applyPlaybackSettings;

        _applyHotkeys = applyHotkeys;
        _setHotkeysSuspended = setHotkeysSuspended;

        var settingsDirectory =
            StoragePaths.SettingsDirectory;

        _obsSettingsStorage =
            new ObsSettingsStorage(
                settingsDirectory);

        _playbackSettingsStorage =
            new PlaybackSettingsStorage(
                settingsDirectory);

        _playbackHotkeySettingsStorage =
            new PlaybackHotkeySettingsStorage(
                settingsDirectory);

        _hotkeySettings =
            _playbackHotkeySettingsStorage.Load();

        _pages =
        [
            GeneralPage,
            MusicSourcesPage,
            DonationAlertsPage,
            TwitchPage,
            TwitchRewardsPage,
            BansPage,
            PlaybackPage,
            HotkeysPage,
            ObsPage,
            ChangelogPage,
            AboutPage
        ];

        _appServices
            .TwitchAuthService
            .AuthenticationStateChanged +=
                TwitchAuthService_AuthenticationStateChanged;

        _appServices
            .TwitchService
            .ConnectionStateChanged +=
                TwitchService_ConnectionStateChanged;

        _appServices
            .DonationAlertsMusicService
            .ConnectionStateChanged +=
                DonationAlertsMusicService_ConnectionStateChanged;

        _appServices
            .YandexAuthService
            .AuthenticationStateChanged +=
                YandexAuthService_AuthenticationStateChanged;

        _isInitialized = true;

        ShowPage(
            NavigationList.SelectedIndex >= 0
                ? NavigationList.SelectedIndex
                : 0);

        UpdateYandexUi();
        LoadObsSettingsUi();
        LoadPlaybackSettingsUi();
        LoadHotkeysUi();
        LoadChangelogUi();

        _ = UpdateTwitchUiAsync();
        _ = LoadTwitchChatSettingsUiAsync();
        _ = LoadTwitchRewardSettingsUiAsync();
        LoadDonationAlertsSettingsUi();

        _appServices
            .BanService
            .BanChanged +=
                BanService_BanChanged;

        RefreshBansUi();

        Loaded += SettingsWindow_Loaded;

        Closed +=
            SettingsWindow_Closed;
    }

    private void SettingsWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _setHotkeysSuspended?.Invoke(true);
        Loaded -= SettingsWindow_Loaded;
    }

    private void LoadChangelogUi()
    {
        using var stream = GetType().Assembly.GetManifestResourceStream(
            "Stream.MusicRequest.App.CHANGELOG.md");

        if (stream == null)
        {
            ChangelogViewer.Document = new FlowDocument(
                new Paragraph(new Run("Не удалось загрузить историю изменений.")));
            return;
        }

        using var reader = new StreamReader(stream);
        var markdown = reader.ReadToEnd();
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 13
        };

        foreach (var rawLine in markdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line == "---")
                continue;

            if (line.StartsWith("# ", StringComparison.Ordinal))
                continue;

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                document.Blocks.Add(new Paragraph(new Run(StripMarkdown(line[3..]))
                {
                    Foreground = (Brush)FindResource("AccentBrush"),
                    FontWeight = FontWeights.SemiBold
                })
                {
                    FontSize = 20,
                    Margin = new Thickness(0, 18, 0, 10),
                    KeepWithNext = true
                });
                continue;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                document.Blocks.Add(new Paragraph(new Run(StripMarkdown(line[4..]))
                {
                    Foreground = (Brush)FindResource("TextPrimary"),
                    FontWeight = FontWeights.SemiBold
                })
                {
                    FontSize = 15,
                    Margin = new Thickness(0, 12, 0, 6),
                    KeepWithNext = true
                });
                continue;
            }

            var isBullet = line.StartsWith("- ", StringComparison.Ordinal);
            var text = StripMarkdown(isBullet ? line[2..] : line);
            var paragraph = new Paragraph
            {
                Margin = new Thickness(isBullet ? 12 : 0, 0, 0, 7),
                TextIndent = isBullet ? -12 : 0
            };

            if (isBullet)
            {
                paragraph.Inlines.Add(new Run("• ")
                {
                    Foreground = (Brush)FindResource("AccentBrush"),
                    FontWeight = FontWeights.SemiBold
                });
            }

            paragraph.Inlines.Add(new Run(text));
            document.Blocks.Add(paragraph);
        }

        ChangelogViewer.Document = document;
    }

    private static string StripMarkdown(string text) =>
        text.Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal);

    private void LoadHotkeysUi()
    {
        SetHotkeyText(NextTrackHotkeyTextBox, PlaybackHotkeyAction.NextTrack);
        SetHotkeyText(PreviousTrackHotkeyTextBox, PlaybackHotkeyAction.PreviousTrack);
        SetHotkeyText(PlayPauseHotkeyTextBox, PlaybackHotkeyAction.PlayPause);
    }

    private void SetHotkeyText(TextBox textBox, PlaybackHotkeyAction action)
    {
        var binding = _hotkeySettings.Bindings.FirstOrDefault(item => item.Action == action);
        textBox.Text = binding == null || binding.VirtualKey == 0
            ? "Не назначено — нажмите сюда"
            : binding.DisplayName;
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox textBox ||
            textBox.Tag is not string actionName ||
            !Enum.TryParse<PlaybackHotkeyAction>(actionName, out var action))
            return;

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            LoadHotkeysUi();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            textBox.Text = "Модификатор выбран; нажмите следующую клавишу…";
            return;
        }

        var modifiers = Keyboard.Modifiers;
        uint nativeModifiers = 0;
        if ((modifiers & ModifierKeys.Alt) != 0) nativeModifiers |= 0x0001;
        if ((modifiers & ModifierKeys.Control) != 0) nativeModifiers |= 0x0002;
        if ((modifiers & ModifierKeys.Shift) != 0) nativeModifiers |= 0x0004;
        if ((modifiers & ModifierKeys.Windows) != 0) nativeModifiers |= 0x0008;

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0)
        {
            textBox.Text = "Эта клавиша не поддерживается";
            return;
        }

        // Bare letters and digits can steal ordinary typing from every app.
        if (nativeModifiers == 0 && IsTypingKey(key))
        {
            var confirmation = AppMessageBox.Show(
                this,
                $"Клавиша «{key}» будет перехватываться во всех приложениях, пока работает SMR. Это может мешать набору текста. Назначить её?",
                "Одиночная горячая клавиша",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirmation != MessageBoxResult.Yes)
            {
                textBox.Text = "Нажмите клавишу или комбинацию…";
                return;
            }
        }

        var proposed = new PlaybackHotkeySettings
        {
            Bindings = _hotkeySettings.Bindings
                .Where(item => item.Action != action)
                .Select(CloneHotkeyBinding)
                .ToList()
        };
        proposed.Bindings.Add(new PlaybackHotkeyBinding
        {
            Action = action,
            VirtualKey = virtualKey,
            Modifiers = nativeModifiers,
            DisplayName = FormatHotkeyName(modifiers, key)
        });

        _setHotkeysSuspended?.Invoke(false);
        var error = _applyHotkeys?.Invoke(proposed);
        if (error == null)
        {
            _hotkeySettings = proposed;
            _ = SaveHotkeysAsync();
            LoadHotkeysUi();
        }
        else
        {
            AppMessageBox.Show(this, error, "Горячие клавиши",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            LoadHotkeysUi();
        }

        _setHotkeysSuspended?.Invoke(true);
    }

    private static bool IsTypingKey(Key key)
    {
        var value = (int)key;
        return (value >= (int)Key.A && value <= (int)Key.Z) ||
               (value >= (int)Key.D0 && value <= (int)Key.D9) ||
               (value >= (int)Key.NumPad0 && value <= (int)Key.NumPad9);
    }

    private void ClearHotkeyButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string actionName ||
            !Enum.TryParse<PlaybackHotkeyAction>(actionName, out var action))
            return;

        var proposed = new PlaybackHotkeySettings
        {
            Bindings = _hotkeySettings.Bindings
                .Where(item => item.Action != action)
                .Select(CloneHotkeyBinding)
                .ToList()
        };

        _setHotkeysSuspended?.Invoke(false);
        var error = _applyHotkeys?.Invoke(proposed);
        if (error == null)
        {
            _hotkeySettings = proposed;
            _ = SaveHotkeysAsync();
            LoadHotkeysUi();
        }
        else
        {
            AppMessageBox.Show(this, error, "Горячие клавиши",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        _setHotkeysSuspended?.Invoke(true);
    }

    private async Task SaveHotkeysAsync()
    {
        try
        {
            await _playbackHotkeySettingsStorage.SaveAsync(_hotkeySettings);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(this,
                "Не удалось сохранить горячие клавиши. Настройки действуют до закрытия приложения.\n\n" + ErrorMessages.Describe(ex),
                "Горячие клавиши", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static PlaybackHotkeyBinding CloneHotkeyBinding(PlaybackHotkeyBinding binding) =>
        new()
        {
            Action = binding.Action,
            VirtualKey = binding.VirtualKey,
            Modifiers = binding.Modifiers,
            DisplayName = binding.DisplayName
        };

    private static string FormatHotkeyName(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if ((modifiers & ModifierKeys.Control) != 0) parts.Add("Ctrl");
        if ((modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
        if ((modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
        if ((modifiers & ModifierKeys.Windows) != 0) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join(" + ", parts);
    }

    private void NavigationList_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_isInitialized)
            return;

        var selectedIndex =
            NavigationList.SelectedIndex;

        if (selectedIndex < 0 ||
            selectedIndex >= _pages.Length)
        {
            return;
        }

        ShowPage(selectedIndex);
    }

    private void ShowPage(
        int pageIndex)
    {
        if (pageIndex < 0 ||
            pageIndex >= _pages.Length)
        {
            return;
        }

        for (var i = 0;
             i < _pages.Length;
             i++)
        {
            _pages[i].Visibility =
                i == pageIndex
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
    }

    // ============================================================
    // YANDEX
    // ============================================================

    private void YandexAuthService_AuthenticationStateChanged(
        object? sender,
        bool isAuthenticated)
    {
        Dispatcher.Invoke(
            UpdateYandexUi);
    }

    private void UpdateYandexUi()
    {
        var isAuthenticated =
            _appServices
                .YandexAuthService
                .IsAuthenticated;

        if (isAuthenticated)
        {
            YandexStatusIndicator.Fill =
                FindResource("SuccessBrush")
                as Brush;

            YandexStatusText.Text =
                "Авторизован";

            YandexStatusText.Foreground =
                FindResource("SuccessBrush")
                as Brush;

            YandexAuthorizeButton.IsEnabled =
                false;

            YandexLogoutButton.IsEnabled =
                true;
        }
        else
        {
            YandexStatusIndicator.Fill =
                FindResource("TextMuted")
                as Brush;

            YandexStatusText.Text =
                "Не авторизован";

            YandexStatusText.Foreground =
                FindResource("TextMuted")
                as Brush;

            YandexAuthorizeButton.IsEnabled =
                true;

            YandexLogoutButton.IsEnabled =
                false;
        }
    }

    private async void YandexAuthorizeButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            YandexAuthorizeButton.IsEnabled =
                false;

            YandexLogoutButton.IsEnabled =
                false;

            YandexStatusText.Text =
                "Ожидание авторизации...";

            YandexStatusText.Foreground =
                FindResource("TextMuted")
                as Brush;

            await _appServices
                .YandexAuthService
                .AuthorizeAsync(
                    (verificationUrl, userCode) =>
                    {
                        Dispatcher.Invoke(
                            () =>
                            {
                                ShowYandexAuthorizationWindow(
                                    verificationUrl,
                                    userCode);
                            });
                    });

            CloseYandexAuthorizationWindow();

            UpdateYandexUi();
        }
        catch (Exception ex)
        {
            CloseYandexAuthorizationWindow();

            AppMessageBox.Show(
                this,
                $"Не удалось авторизоваться в Yandex Music.\n\n{ex.Message}",
                "Yandex Music",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            UpdateYandexUi();
        }
    }

    private void ShowYandexAuthorizationWindow(
        string verificationUrl,
        string userCode)
    {
        CloseYandexAuthorizationWindow();

        _yandexAuthorizationWindow =
            new YandexAuthorizationWindow(
                verificationUrl,
                userCode)
            {
                Owner = this
            };

        _yandexAuthorizationWindow.Closed +=
            YandexAuthorizationWindow_Closed;

        _yandexAuthorizationWindow.Show();

        _yandexAuthorizationWindow.Activate();
    }

    private void YandexAuthorizationWindow_Closed(
        object? sender,
        EventArgs e)
    {
        if (ReferenceEquals(
                sender,
                _yandexAuthorizationWindow))
        {
            _yandexAuthorizationWindow = null;
        }
    }

    private void CloseYandexAuthorizationWindow()
    {
        var window =
            _yandexAuthorizationWindow;

        _yandexAuthorizationWindow =
            null;

        if (window == null)
        {
            return;
        }

        window.Closed -=
            YandexAuthorizationWindow_Closed;

        if (window.IsVisible)
        {
            window.Close();
        }
    }

    private async void YandexLogoutButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await _appServices
                .YandexAuthService
                .SignOutAsync();

            UpdateYandexUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось выйти из аккаунта Yandex Music.\n\n{ex.Message}",
                "Yandex Music",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task LoadTwitchChatSettingsUiAsync()
    {
        try
        {
            await _appServices.LoadTwitchChatSettingsAsync();

            TwitchChatSuccessMessagesCheckBox.IsChecked =
                _appServices.TwitchChatSettings.SuccessMessagesEnabled;

            TwitchChatErrorMessagesCheckBox.IsChecked =
                _appServices.TwitchChatSettings.ErrorMessagesEnabled;
        }
        catch (Exception ex)
        {
            FileLogger.Info(
                $"Не удалось загрузить настройки ответов Twitch-чата: {ex.Message}");
        }
    }

    private async void TwitchChatSettingsSaveButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await _appServices.SaveTwitchChatSettingsAsync(
                TwitchChatSuccessMessagesCheckBox.IsChecked == true,
                TwitchChatErrorMessagesCheckBox.IsChecked == true);

            AppMessageBox.Show(
                this,
                "Настройки ответов в Twitch-чат сохранены.",
                "Twitch",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                "Не удалось сохранить настройки ответов в Twitch-чат.\n\n" + ErrorMessages.Describe(ex),
                "Twitch",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ============================================================
    // TWITCH
    // ============================================================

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

        UpdateDonationAlertsConnectionUi();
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
            TwitchStatusIndicator.Fill =
                FindResource("SuccessBrush")
                as Brush;

            TwitchStatusText.Text =
                "Подключен";

            TwitchStatusText.Foreground =
                FindResource("SuccessBrush")
                as Brush;
        }
        else
        {
            TwitchStatusIndicator.Fill =
                FindResource("TextMuted")
                as Brush;

            TwitchStatusText.Text =
                "Соединение потеряно";

            TwitchStatusText.Foreground =
                FindResource("TextMuted")
                as Brush;
        }
    }

    private void TwitchAuthService_AuthenticationStateChanged(
        object? sender,
        bool isAuthenticated)
    {
        Dispatcher.Invoke(
            async () =>
            {
                await UpdateTwitchUiAsync();
            });
    }

    private async Task UpdateTwitchUiAsync()
    {
        var token =
            await _appServices
                .TwitchAuthService
                .TryRestoreAsync();

        if (token == null ||
            string.IsNullOrWhiteSpace(
                token.AccessToken))
        {
            SetTwitchDisconnectedUi();
            return;
        }

        try
        {
            TwitchStatusIndicator.Fill =
                FindResource("SuccessBrush")
                as Brush;

            TwitchStatusText.Text =
                "Подключен";

            TwitchStatusText.Foreground =
                FindResource("SuccessBrush")
                as Brush;

            TwitchChannelText.Text =
                "Получение информации о канале...";

            TwitchAuthorizeButton.IsEnabled =
                false;

            TwitchLogoutButton.IsEnabled =
                true;

            var user =
                await _appServices
                    .TwitchApiClient
                    .GetCurrentUserAsync(
                        token.AccessToken);

            TwitchChannelText.Text =
                string.IsNullOrWhiteSpace(
                    user.DisplayName)
                    ? $"Канал: {user.Login}"
                    : $"Канал: {user.DisplayName}";
        }
        catch
        {
            SetTwitchDisconnectedUi();
        }
    }

    private void SetTwitchDisconnectedUi()
    {
        TwitchStatusIndicator.Fill =
            FindResource("TextMuted")
            as Brush;

        TwitchStatusText.Text =
            "Не авторизован";

        TwitchStatusText.Foreground =
            FindResource("TextMuted")
            as Brush;

        TwitchChannelText.Text =
            "Канал: —";

        TwitchAuthorizeButton.IsEnabled =
            true;

        TwitchLogoutButton.IsEnabled =
            false;
    }

    private async void TwitchAuthorizeButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            TwitchAuthorizeButton.IsEnabled =
                false;

            TwitchLogoutButton.IsEnabled =
                false;

            TwitchStatusIndicator.Fill =
                FindResource("TextMuted")
                as Brush;

            TwitchStatusText.Text =
                "Ожидание авторизации...";

            TwitchStatusText.Foreground =
                FindResource("TextMuted")
                as Brush;

            TwitchChannelText.Text =
                "Следуйте инструкции авторизации.";

            await _appServices
                .TwitchAuthService
                .AuthorizeAsync(
                    (verificationUrl, userCode) =>
                    {
                        Dispatcher.Invoke(
                            () =>
                            {
                                ShowTwitchAuthorizationWindow(
                                    verificationUrl,
                                    userCode);
                            });
                    });

            CloseTwitchAuthorizationWindow();

            await UpdateTwitchUiAsync();
        }
        catch (Exception ex)
        {
            CloseTwitchAuthorizationWindow();

            AppMessageBox.Show(
                this,
                $"Не удалось авторизоваться в Twitch.\n\n{ex.Message}",
                "Twitch",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            await UpdateTwitchUiAsync();
        }
    }

    private void ShowTwitchAuthorizationWindow(
        string verificationUrl,
        string userCode)
    {
        CloseTwitchAuthorizationWindow();

        _twitchAuthorizationWindow =
            new DeviceAuthorizationWindow(
                "Авторизация Twitch",
                verificationUrl,
                userCode)
            {
                Owner = this
            };

        _twitchAuthorizationWindow.Closed +=
            TwitchAuthorizationWindow_Closed;

        _twitchAuthorizationWindow.Show();

        _twitchAuthorizationWindow.Activate();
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

    private void CloseTwitchAuthorizationWindow()
    {
        var window =
            _twitchAuthorizationWindow;

        _twitchAuthorizationWindow =
            null;

        if (window == null)
        {
            return;
        }

        window.Closed -=
            TwitchAuthorizationWindow_Closed;

        if (window.IsVisible)
        {
            window.Close();
        }
    }

    private async void TwitchLogoutButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            TwitchLogoutButton.IsEnabled =
                false;

            await _appServices
                .TwitchAuthService
                .SignOutAsync();

            SetTwitchDisconnectedUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось выйти из Twitch.\n\n{ex.Message}",
                "Twitch",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            await UpdateTwitchUiAsync();
        }
    }

    // ============================================================
    // PLAYBACK
    // ============================================================

    private void LoadPlaybackSettingsUi()
    {
        _isLoadingPlaybackSettings = true;

        try
        {
            _playbackSettings =
                _playbackSettingsStorage.Load();

MainMusicSourcePlaylistRadioButton.IsChecked =
                !string.Equals(
                    _playbackSettings.MainMusicSource,
                    "MyWave",
                    StringComparison.OrdinalIgnoreCase);

            MainMusicSourceMyWaveRadioButton.IsChecked =
                string.Equals(
                    _playbackSettings.MainMusicSource,
                    "MyWave",
                    StringComparison.OrdinalIgnoreCase);

            UpdateMainMusicSourceUi();

            DefaultPlaylistUrlTextBox.Text =
                _playbackSettings.DefaultPlaylistUrl;

            LoadDefaultPlaylistOnStartupCheckBox.IsChecked =
                _playbackSettings.LoadDefaultPlaylistOnStartup;

            DefaultPlaylistStatusText.Text =
                string.IsNullOrWhiteSpace(
                    _playbackSettings.DefaultPlaylistUrl)
                    ? string.Empty
                    : "Сохранённая ссылка загружена из настроек.";
        }
        finally
        {
            _isLoadingPlaybackSettings = false;
        }
    }

    private void MainMusicSourceRadioButton_Checked(
        object sender,
        RoutedEventArgs e)
    {
        UpdateMainMusicSourceUi();

        // При выборе режима «Плейлист» автоматически включаем
        // автозагрузку. Пользователь по-прежнему может снять галочку вручную.
        if (!_isLoadingPlaybackSettings &&
            sender == MainMusicSourcePlaylistRadioButton &&
            MainMusicSourcePlaylistRadioButton.IsChecked == true)
        {
            LoadDefaultPlaylistOnStartupCheckBox.IsChecked = true;
        }
    }

    private void UpdateMainMusicSourceUi()
    {
        var isPlaylistSelected =
            MainMusicSourcePlaylistRadioButton.IsChecked == true;

        DefaultPlaylistSettingsPanel.Visibility =
            isPlaylistSelected
                ? Visibility.Visible
                : Visibility.Collapsed;

        MyWaveInfoText.Visibility =
            isPlaylistSelected
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    private void DefaultPlaylistClearButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        DefaultPlaylistUrlTextBox.Clear();
        LoadDefaultPlaylistOnStartupCheckBox.IsChecked = false;
        DefaultPlaylistStatusText.Text = string.Empty;
    }

    private void DefaultPlaylistCheckButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var url =
            DefaultPlaylistUrlTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(url))
        {
            DefaultPlaylistStatusText.Text =
                "Ссылка не указана.";
            return;
        }

        if (!_appServices.YandexAuthService.IsAuthenticated)
        {
            DefaultPlaylistStatusText.Text =
                "Сначала подключите Yandex Music.";
            return;
        }

        try
        {
            DefaultPlaylistStatusText.Text =
                "Проверка ссылки...";

            var isPlaylist =
                _yandexMusicSource.CanHandlePlaylistUrl(url);

            var isAlbum =
                _yandexMusicSource.CanHandleAlbumUrl(url);

            if (!isPlaylist &&
                !isAlbum)
            {
                DefaultPlaylistStatusText.Text =
                    "Это не ссылка на альбом или плейлист Yandex Music.";
                return;
            }

            DefaultPlaylistStatusText.Text =
                isPlaylist
                    ? "Ссылка распознана как плейлист Yandex Music."
                    : "Ссылка распознана как альбом Yandex Music.";
        }
        catch (Exception ex)
        {
            DefaultPlaylistStatusText.Text =
                $"Ошибка проверки: {ex.Message}";
        }
    }

    private async void PlaybackModeApplyButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var isMyWaveSelected =
            MainMusicSourceMyWaveRadioButton.IsChecked == true;

        var url = DefaultPlaylistUrlTextBox.Text.Trim();

        if (!isMyWaveSelected &&
            string.IsNullOrWhiteSpace(url) &&
            string.Equals(
                _playbackSettings.MainMusicSource,
                "MyWave",
                StringComparison.OrdinalIgnoreCase))
        {
            AppMessageBox.Show(
                this,
                "Перед переключением на плейлист укажите ссылку на альбом или плейлист Yandex Music.",
                "Воспроизведение",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!isMyWaveSelected &&
            !string.IsNullOrWhiteSpace(url) &&
            !_appServices.YandexAuthService.IsAuthenticated)
        {
            AppMessageBox.Show(
                this,
                "Для сохранения плейлиста по умолчанию сначала подключите Yandex Music.",
                "Воспроизведение",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!isMyWaveSelected &&
            !string.IsNullOrWhiteSpace(url) &&
            !_yandexMusicSource.CanHandlePlaylistUrl(url) &&
            !_yandexMusicSource.CanHandleAlbumUrl(url))
        {
            AppMessageBox.Show(
                this,
                "Указана некорректная ссылка на альбом или плейлист Yandex Music.",
                "Воспроизведение",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        // Кнопка режима не должна передавать временное значение ползунка
        // в основное окно: используем сохранённую громкость по умолчанию.
        var settingsForApply = new PlaybackSettings
        {
            Volume = _playbackSettings.Volume,
            DefaultPlaylistUrl = url,
            LoadDefaultPlaylistOnStartup =
                !isMyWaveSelected &&
                LoadDefaultPlaylistOnStartupCheckBox.IsChecked == true &&
                !string.IsNullOrWhiteSpace(url),
            MainMusicSource = isMyWaveSelected ? "MyWave" : "Playlist"
        };

        // Сохраняем поверх текущего файла, чтобы не потерять поля, которых
        // нет в этом окне (например, MainMusicWasPlayingOnExit).
        var settingsToSave =
            _playbackSettingsStorage.Load();

        settingsToSave.Volume = _playbackSettings.Volume;
        settingsToSave.DefaultPlaylistUrl = url;
        settingsToSave.LoadDefaultPlaylistOnStartup =
            settingsForApply.LoadDefaultPlaylistOnStartup;
        settingsToSave.MainMusicSource =
            settingsForApply.MainMusicSource;

        try
        {
            if (_applyPlaybackSettings != null)
                await _applyPlaybackSettings(settingsForApply);

            await _playbackSettingsStorage.SaveAsync(settingsToSave);
            _playbackSettings = settingsToSave;

            DefaultPlaylistStatusText.Text =
                isMyWaveSelected
                    ? "Режим «Моя волна» применён и сохранён."
                    : "Режим «Плейлист» применён и сохранён.";

            AppMessageBox.Show(
                this,
                "Режим воспроизведения применён и сохранён.",
                "Воспроизведение",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                "Не удалось применить режим воспроизведения.\n\n" + ErrorMessages.Describe(ex),
                "Воспроизведение",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// FlowDocumentScrollViewer перехватывает колесо мыши и не отдаёт его
    /// внешнему ScrollViewer, поэтому прокрутка истории работала только
    /// при наведении на полосу прокрутки. Прокручиваем внешний ScrollViewer
    /// вручную, сохраняя шаг системной настройки.
    /// </summary>
    private void ChangelogPage_PreviewMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
        if (e.Handled ||
            SettingsScrollViewer == null)
        {
            return;
        }

        e.Handled = true;

        var notches =
            Math.Max(
                1,
                Math.Abs(e.Delta) / 120);

        var scrollLines =
            SystemParameters.WheelScrollLines;

        for (var notch = 0;
             notch < notches;
             notch++)
        {
            if (scrollLines <= 0)
            {
                // Системная настройка «прокручивать на страницу».
                if (e.Delta > 0)
                {
                    SettingsScrollViewer.PageUp();
                }
                else
                {
                    SettingsScrollViewer.PageDown();
                }

                continue;
            }

            for (var line = 0;
                 line < scrollLines;
                 line++)
            {
                if (e.Delta > 0)
                {
                    SettingsScrollViewer.LineUp();
                }
                else
                {
                    SettingsScrollViewer.LineDown();
                }
            }
        }
    }

    private void OpenLogsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            var logsDirectory =
                StoragePaths.LogsDirectory;

            Directory.CreateDirectory(
                logsDirectory);

            Process.Start(
                new ProcessStartInfo
                {
                    FileName = logsDirectory,
                    UseShellExecute = true
                });
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось открыть папку логов.\n\n{ex.Message}",
                "Логи",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ============================================================
    // OBS
    // ============================================================

    private void LoadObsSettingsUi()
    {
        _obsSettings =
            _obsSettingsStorage.Load();

        ApplyObsSettingsToUi();
    }

    private void ApplyObsSettingsToUi()
    {
        ObsBindAddressTextBox.Text =
            _obsSettings.BindAddress;

        ObsWidgetPortTextBox.Text =
            _obsSettings.WidgetPort.ToString();

        ObsAudioPortTextBox.Text =
            _obsSettings.AudioPort.ToString();

        ObsScrollSpeedTextBox.Text =
            _obsSettings.ScrollSpeed.ToString("0.##");

        ObsDisplayModeTextRadioButton.IsChecked =
            _obsSettings.DisplayMode == "Text";

        ObsDisplayModeCoverLeftRadioButton.IsChecked =
            _obsSettings.DisplayMode == "CoverLeft";

        ObsDisplayModeCoverBottomRadioButton.IsChecked =
            _obsSettings.DisplayMode == "CoverBottom";

        UpdateObsUrlsUi();
    }

    private void UpdateObsUrlsUi()
    {
        ObsWidgetUrlTextBox.Text =
            $"http://{_obsSettings.BindAddress}:{_obsSettings.WidgetPort}/widget";

        ObsAudioUrlTextBox.Text =
            $"http://{_obsSettings.BindAddress}:{_obsSettings.AudioPort}/";
    }

    private async void ObsDisplayModeApplyButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        // Повторный вызов не должен создавать очередь модальных окон (N-04).
        if (_isApplyingObsSettings)
        {
            return;
        }

        _isApplyingObsSettings = true;

        try
        {
            var bindAddress =
                ObsBindAddressTextBox.Text.Trim();

            if (!System.Net.IPAddress.TryParse(
                    bindAddress,
                    out var address) ||
                address.AddressFamily !=
                System.Net.Sockets.AddressFamily.InterNetwork)
            {
                AppMessageBox.Show(
                    this,
                    "Адрес привязки должен быть корректным IPv4-адресом, например 127.0.0.1 или 0.0.0.0.",
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(
                    ObsWidgetPortTextBox.Text.Trim(),
                    out var widgetPort) ||
                widgetPort is < 1 or > 65535)
            {
                AppMessageBox.Show(
                    this,
                    "Порт виджета должен быть целым числом от 1 до 65535.",
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(
                    ObsAudioPortTextBox.Text.Trim(),
                    out var audioPort) ||
                audioPort is < 1 or > 65535)
            {
                AppMessageBox.Show(
                    this,
                    "Порт аудио должен быть целым числом от 1 до 65535.",
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (widgetPort == audioPort)
            {
                AppMessageBox.Show(
                    this,
                    "Порт виджета и порт аудио должны отличаться.",
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (!TryParseObsScrollSpeed(
                    ObsScrollSpeedTextBox.Text,
                    out var scrollSpeed))
            {
                AppMessageBox.Show(
                    this,
                    "Скорость текста должна быть числом от 10 до 300.",
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var displayMode =
                GetSelectedObsDisplayMode();

            var savedSettings =
                new ObsSettings
                {
                    BindAddress = bindAddress,
                    WidgetPort = widgetPort,
                    AudioPort = audioPort,
                    ScrollSpeed = scrollSpeed,
                    DisplayMode = displayMode
                };

            try
            {
                await _obsSettingsStorage
                    .SaveAsync(savedSettings);

                _obsSettings =
                    savedSettings;

                // Режим и скорость применяются к работающему виджету без перезапуска.
                _applyObsSettings?.Invoke(
                    displayMode,
                    scrollSpeed);

                ApplyObsSettingsToUi();

                AppMessageBox.Show(
                    this,
                    "Настройки OBS успешно сохранены.",
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AppMessageBox.Show(
                    this,
                    "Не удалось сохранить настройки OBS.\n\n" + ErrorMessages.Describe(ex),
                    "OBS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            _isApplyingObsSettings = false;
        }
    }

    private static bool TryParseObsScrollSpeed(
        string text,
        out double scrollSpeed)
    {
        var parsed =
            double.TryParse(
                text.Trim(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out scrollSpeed)
            ||
            double.TryParse(
                text.Trim(),
                out scrollSpeed);

        if (!parsed ||
            double.IsNaN(scrollSpeed) ||
            double.IsInfinity(scrollSpeed))
        {
            return false;
        }

        // Значение за пределами диапазона не «подрезаем» молча:
        // пользователь должен видеть, что настройка не принята.
        if (scrollSpeed is < 10.0 or > 300.0)
        {
            return false;
        }

        return true;
    }


    private string GetSelectedObsDisplayMode()
    {
        if (ObsDisplayModeTextRadioButton.IsChecked == true)
            return "Text";

        if (ObsDisplayModeCoverBottomRadioButton.IsChecked == true)
            return "CoverBottom";

        return "CoverLeft";
    }

    private async void ObsResetButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_isApplyingObsSettings)
        {
            return;
        }

        _isApplyingObsSettings = true;

        try
        {
            var defaults =
                ObsSettings.CreateDefault();

            await _obsSettingsStorage
                .SaveAsync(defaults);

            _obsSettings =
                defaults;

            ApplyObsSettingsToUi();

            // Режим и скорость применяются сразу, адрес и порты — после перезапуска.
            _applyObsSettings?.Invoke(
                defaults.DisplayMode,
                defaults.ScrollSpeed);

            AppMessageBox.Show(
                this,
                "Настройки OBS сброшены к значениям по умолчанию.\n\n" +
                "Новый адрес и порты вступят в силу после перезапуска приложения.",
                "OBS",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                "Не удалось сбросить настройки OBS.\n\n" + ErrorMessages.Describe(ex),
                "OBS",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            _isApplyingObsSettings = false;
        }
    }

    private void ObsOpenWidgetButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            Process.Start(
                new ProcessStartInfo
                {
                    FileName = ObsWidgetUrlTextBox.Text,
                    UseShellExecute = true
                });
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось открыть виджет.\\n\\n{ex.Message}",
                "OBS",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ============================================================
    // TWITCH REWARDS
    // ============================================================

    private bool _isLoadingTwitchRewardUi;

    private async Task LoadTwitchRewardSettingsUiAsync()
    {
        try
        {
            _isLoadingTwitchRewardUi = true;

            await _appServices.LoadTwitchRewardSettingsAsync();

            var orderMusicBinding =
                _appServices.TwitchRewardBindings
                    .FirstOrDefault(
                        binding =>
                            binding.FeatureKey ==
                            Stream.MusicRequest.Twitch.Services.TwitchRewardService.OrderMusicFeatureKey);

            var skipTrackBinding =
                _appServices.TwitchRewardBindings
                    .FirstOrDefault(
                        binding =>
                            binding.FeatureKey ==
                            Stream.MusicRequest.Twitch.Services.TwitchRewardService.SkipTrackFeatureKey);

            OrderMusicRewardIdTextBox.Text =
                orderMusicBinding?.RewardId ?? string.Empty;

            SkipTrackRewardIdTextBox.Text =
                skipTrackBinding?.RewardId ?? string.Empty;

            if (string.IsNullOrWhiteSpace(OrderMusicRewardIdTextBox.Text))
                ResetOrderMusicRewardDetails();
            else
                await CheckTwitchRewardAsync(
                    OrderMusicRewardIdTextBox.Text,
                    true);

            if (string.IsNullOrWhiteSpace(SkipTrackRewardIdTextBox.Text))
                ResetSkipTrackRewardDetails();
            else
                await CheckTwitchRewardAsync(
                    SkipTrackRewardIdTextBox.Text,
                    false);

            await RefreshTwitchRewardListAsync(true);
            await RefreshTwitchRewardListAsync(false);

            SelectRewardInComboBox(
                OrderMusicRewardComboBox,
                OrderMusicRewardIdTextBox.Text);

            SelectRewardInComboBox(
                SkipTrackRewardComboBox,
                SkipTrackRewardIdTextBox.Text);
        }
        catch
        {
            // Reward settings are optional and should not prevent the settings window from opening.
        }
        finally
        {
            _isLoadingTwitchRewardUi = false;
        }
    }

    private async void OrderMusicRewardRefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshTwitchRewardListAsync(true);
    }

    private async void SkipTrackRewardRefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshTwitchRewardListAsync(false);
    }

    private async Task RefreshTwitchRewardListAsync(
        bool isOrderMusic)
    {
        var comboBox =
            isOrderMusic
                ? OrderMusicRewardComboBox
                : SkipTrackRewardComboBox;

        try
        {
            comboBox.IsEnabled = false;

            using var timeoutCts =
                new CancellationTokenSource(
                    TimeSpan.FromSeconds(10));

            var rewards =
                await _appServices
                    .GetTwitchCustomRewardsAsync(
                        timeoutCts.Token);

            _isLoadingTwitchRewardUi = true;

            comboBox.ItemsSource =
                rewards
                    .Where(reward =>
                        !string.IsNullOrWhiteSpace(reward.Title))
                    .OrderBy(reward => reward.Title)
                    .ToList();

            var currentRewardId =
                isOrderMusic
                    ? OrderMusicRewardIdTextBox.Text.Trim()
                    : SkipTrackRewardIdTextBox.Text.Trim();

            SelectRewardInComboBox(
                comboBox,
                currentRewardId);
        }
        catch (OperationCanceledException)
        {
            SetRewardCheckError(
                isOrderMusic,
                "Не удалось обновить список наград за 10 секунд. Проверьте подключение к Twitch.");
        }
        catch (Exception ex)
        {
            SetRewardCheckError(
                isOrderMusic,
                $"Не удалось получить список наград Twitch: {ex.Message}");
        }
        finally
        {
            _isLoadingTwitchRewardUi = false;
            comboBox.IsEnabled = true;
        }
    }

    private void OrderMusicRewardComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_isLoadingTwitchRewardUi ||
            OrderMusicRewardComboBox.SelectedItem is not TwitchCustomReward reward)
        {
            return;
        }

        SetRewardIdFromSelection(
            OrderMusicRewardIdTextBox,
            reward);

        ResetOrderMusicRewardDetails();
    }

    private void SkipTrackRewardComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_isLoadingTwitchRewardUi ||
            SkipTrackRewardComboBox.SelectedItem is not TwitchCustomReward reward)
        {
            return;
        }

        SetRewardIdFromSelection(
            SkipTrackRewardIdTextBox,
            reward);

        ResetSkipTrackRewardDetails();
    }

    private static void SetRewardIdFromSelection(
        TextBox textBox,
        TwitchCustomReward reward)
    {
        textBox.Text = reward.Id;
    }

    private static void SelectRewardInComboBox(
        ComboBox comboBox,
        string rewardId)
    {
        if (string.IsNullOrWhiteSpace(rewardId) ||
            comboBox.ItemsSource is not IEnumerable<TwitchCustomReward> rewards)
        {
            comboBox.SelectedItem = null;
            return;
        }

        comboBox.SelectedItem =
            rewards.FirstOrDefault(
                reward =>
                    reward.Id.Equals(
                        rewardId,
                        StringComparison.OrdinalIgnoreCase));
    }

    private void OrderMusicRewardIdTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (_isLoadingTwitchRewardUi)
            return;

        ResetOrderMusicRewardDetails();
        SelectRewardInComboBox(
            OrderMusicRewardComboBox,
            OrderMusicRewardIdTextBox.Text.Trim());
    }

    private void SkipTrackRewardIdTextBox_TextChanged(
        object sender,
        TextChangedEventArgs e)
    {
        if (_isLoadingTwitchRewardUi)
            return;

        ResetSkipTrackRewardDetails();
        SelectRewardInComboBox(
            SkipTrackRewardComboBox,
            SkipTrackRewardIdTextBox.Text.Trim());
    }

    private async void OrderMusicRewardCheckButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await CheckTwitchRewardAsync(
            OrderMusicRewardIdTextBox.Text,
            true);
    }

    private async void SkipTrackRewardCheckButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await CheckTwitchRewardAsync(
            SkipTrackRewardIdTextBox.Text,
            false);
    }

    private async Task CheckTwitchRewardAsync(
        string rewardId,
        bool isOrderMusic)
    {
        rewardId = rewardId.Trim();

        if (string.IsNullOrWhiteSpace(rewardId))
        {
            SetRewardCheckError(
                isOrderMusic,
                "Укажите Reward ID.");
            return;
        }

        var checkButton =
            isOrderMusic
                ? OrderMusicRewardCheckButton
                : SkipTrackRewardCheckButton;

        try
        {
            checkButton.IsEnabled = false;

            using var timeoutCts =
                new CancellationTokenSource(
                    TimeSpan.FromSeconds(10));

            var featureKey =
                isOrderMusic
                    ? Stream.MusicRequest.Twitch.Services.TwitchRewardService.OrderMusicFeatureKey
                    : Stream.MusicRequest.Twitch.Services.TwitchRewardService.SkipTrackFeatureKey;

            var result =
                await _appServices
                    .ValidateTwitchRewardAsync(
                        featureKey,
                        rewardId,
                        timeoutCts.Token);

            ShowTwitchRewardDetails(
                result.Reward,
                isOrderMusic);

            if (result.IsValid)
            {
                SetRewardCheckSuccess(
                    isOrderMusic,
                    "Награда проверена и совместима с функцией.");
            }
            else
            {
                SetRewardCheckWarning(
                    isOrderMusic,
                    result.WarningMessage ??
                    "Награда несовместима с выбранной функцией.");
            }
        }
        catch (OperationCanceledException)
        {
            SetRewardCheckError(
                isOrderMusic,
                "Проверка не завершилась за 10 секунд. Проверьте подключение к Twitch.");
        }
        catch (Exception ex)
        {
            SetRewardCheckError(
                isOrderMusic,
                ex.Message);
        }
        finally
        {
            checkButton.IsEnabled = true;
        }
    }

    private void ShowTwitchRewardDetails(
        TwitchCustomReward reward,
        bool isOrderMusic)
    {
        if (isOrderMusic)
        {
            OrderMusicRewardNameText.Text = reward.Title;
            OrderMusicRewardCostText.Text =
                $"{reward.Cost} Channel Points";
            OrderMusicRewardInputText.Text =
                reward.IsUserInputRequired ? "Да" : "Нет";
            OrderMusicRewardEnabledText.Text =
                reward.IsEnabled ? "Да" : "Нет";
        }
        else
        {
            SkipTrackRewardNameText.Text = reward.Title;
            SkipTrackRewardCostText.Text =
                $"{reward.Cost} Channel Points";
            SkipTrackRewardInputText.Text =
                reward.IsUserInputRequired ? "Да" : "Нет";
            SkipTrackRewardEnabledText.Text =
                reward.IsEnabled ? "Да" : "Нет";
        }
    }

    private void SetRewardCheckSuccess(
        bool isOrderMusic,
        string message)
    {
        var statusText =
            isOrderMusic
                ? OrderMusicRewardStatusText
                : SkipTrackRewardStatusText;

        statusText.Text = message;
        statusText.Foreground =
            FindResource("SuccessBrush") as Brush;
    }

    private void SetRewardCheckWarning(
        bool isOrderMusic,
        string message)
    {
        var statusText =
            isOrderMusic
                ? OrderMusicRewardStatusText
                : SkipTrackRewardStatusText;

        statusText.Text = message;
        statusText.Foreground =
            FindResource("WarningBrush") as Brush;
    }

    private async void OrderMusicRewardSaveButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await SaveTwitchRewardAsync(
            Stream.MusicRequest.Twitch.Services.TwitchRewardService.OrderMusicFeatureKey,
            OrderMusicRewardIdTextBox.Text,
            true);
    }

    private async void SkipTrackRewardSaveButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await SaveTwitchRewardAsync(
            Stream.MusicRequest.Twitch.Services.TwitchRewardService.SkipTrackFeatureKey,
            SkipTrackRewardIdTextBox.Text,
            false);
    }

    private async Task SaveTwitchRewardAsync(
        string featureKey,
        string rewardId,
        bool isOrderMusic)
    {
        rewardId = rewardId.Trim();

        if (string.IsNullOrWhiteSpace(rewardId))
        {
            SetRewardCheckError(
                isOrderMusic,
                "Укажите Reward ID перед сохранением.");
            return;
        }

        try
        {
            using var timeoutCts =
                new CancellationTokenSource(
                    TimeSpan.FromSeconds(10));

            var result =
                await _appServices
                    .ValidateTwitchRewardAsync(
                        featureKey,
                        rewardId,
                        timeoutCts.Token);

            ShowTwitchRewardDetails(
                result.Reward,
                isOrderMusic);

            if (!result.IsValid)
            {
                var problem =
                    result.WarningMessage ??
                    "Награда не соответствует требованиям и не может быть сохранена.";

                SetRewardCheckWarning(
                    isOrderMusic,
                    problem);

                AppMessageBox.Show(
                    this,
                    $"Награда не сохранена.\\n\\n{problem}",
                    "Сохранение награды",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            await _appServices
                .SaveTwitchRewardSettingAsync(
                    featureKey,
                    rewardId);

            SetRewardCheckSuccess(
                isOrderMusic,
                "Награда сохранена.");
        }
        catch (OperationCanceledException)
        {
            SetRewardCheckError(
                isOrderMusic,
                "Сохранение не завершилось за 10 секунд. Проверьте подключение к Twitch.");
        }
        catch (Exception ex)
        {
            SetRewardCheckError(
                isOrderMusic,
                "Ошибка сохранения: " + ErrorMessages.Describe(ex));
        }
    }

    private async void OrderMusicRewardClearButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            _isLoadingTwitchRewardUi = true;
            OrderMusicRewardIdTextBox.Clear();
            OrderMusicRewardComboBox.SelectedItem = null;
            await _appServices
                .SaveTwitchRewardSettingAsync(
                    Stream.MusicRequest.Twitch.Services.TwitchRewardService.OrderMusicFeatureKey,
                    string.Empty);
        }
        catch (Exception ex)
        {
            SetRewardCheckError(
                true,
                $"Ошибка очистки: {ex.Message}");
        }
        finally
        {
            _isLoadingTwitchRewardUi = false;
            ResetOrderMusicRewardDetails();
        }
    }

    private async void SkipTrackRewardClearButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            _isLoadingTwitchRewardUi = true;
            SkipTrackRewardIdTextBox.Clear();
            SkipTrackRewardComboBox.SelectedItem = null;
            await _appServices
                .SaveTwitchRewardSettingAsync(
                    Stream.MusicRequest.Twitch.Services.TwitchRewardService.SkipTrackFeatureKey,
                    string.Empty);
        }
        catch (Exception ex)
        {
            SetRewardCheckError(
                false,
                $"Ошибка очистки: {ex.Message}");
        }
        finally
        {
            _isLoadingTwitchRewardUi = false;
            ResetSkipTrackRewardDetails();
        }
    }

    private void ResetOrderMusicRewardDetails()
    {
        OrderMusicRewardStatusText.Text = "Не проверена";
        OrderMusicRewardStatusText.Foreground =
            FindResource("TextSecondary") as Brush;
        OrderMusicRewardNameText.Text = "—";
        OrderMusicRewardCostText.Text = "—";
        OrderMusicRewardInputText.Text = "—";
        OrderMusicRewardEnabledText.Text = "—";
    }

    private void ResetSkipTrackRewardDetails()
    {
        SkipTrackRewardStatusText.Text = "Не проверена";
        SkipTrackRewardStatusText.Foreground =
            FindResource("TextSecondary") as Brush;
        SkipTrackRewardNameText.Text = "—";
        SkipTrackRewardCostText.Text = "—";
        SkipTrackRewardInputText.Text = "—";
        SkipTrackRewardEnabledText.Text = "—";
    }

    private void SetRewardCheckError(
        bool isOrderMusic,
        string message)
    {
        var statusText =
            isOrderMusic
                ? OrderMusicRewardStatusText
                : SkipTrackRewardStatusText;

        statusText.Text = message;
        statusText.Foreground =
            FindResource("WarningBrush") as Brush;
    }

    // ============================================================
    // DONATION ALERTS
    // ============================================================

    private void LoadDonationAlertsSettingsUi()
    {
        var settings =
            _appServices.DonationAlertsMusicService.Settings;

        DonationAlertsMusicOrdersCheckBox.IsChecked =
            settings.MusicOrdersEnabled;

        SetDonationThresholdUi(
            settings.DonationThresholds,
            "RUB",
            DonationAlertsRubNormalTextBox,
            DonationAlertsRubSuperTextBox,
            DonationAlertsRubSkipTextBox);

        SetDonationThresholdUi(
            settings.DonationThresholds,
            "EUR",
            DonationAlertsEurNormalTextBox,
            DonationAlertsEurSuperTextBox,
            DonationAlertsEurSkipTextBox);

        SetDonationThresholdUi(
            settings.DonationThresholds,
            "USD",
            DonationAlertsUsdNormalTextBox,
            DonationAlertsUsdSuperTextBox,
            DonationAlertsUsdSkipTextBox);

        UpdateDonationAlertsConnectionUi();
    }

    private static void SetDonationThresholdUi(
        IReadOnlyDictionary<string, DonationThresholdSettings> thresholds,
        string currency,
        TextBox normalTextBox,
        TextBox superTextBox,
        TextBox skipTextBox)
    {
        if (thresholds.TryGetValue(currency, out var threshold))
        {
            normalTextBox.Text =
                threshold.Normal.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

            superTextBox.Text =
                threshold.SuperPriority.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

            skipTextBox.Text =
                threshold.SkipTrack.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            normalTextBox.Clear();
            superTextBox.Clear();
            skipTextBox.Clear();
        }
    }

    private void UpdateDonationAlertsConnectionUi()
    {
        var service =
            _appServices.DonationAlertsMusicService;

        if (service.IsConnected &&
            service.CurrentUser != null)
        {
            DonationAlertsStatusIndicator.Fill =
                FindResource("SuccessBrush") as Brush;

            DonationAlertsStatusText.Text =
                "Подключен";

            DonationAlertsStatusText.Foreground =
                FindResource("SuccessBrush") as Brush;

            DonationAlertsUserText.Text =
                $"Аккаунт: {service.CurrentUser.Name} ({service.CurrentUser.Code})";

            DonationAlertsConnectButton.IsEnabled =
                false;

            DonationAlertsLogoutButton.IsEnabled =
                true;
        }
        else if (service.CurrentUser != null)
        {
            DonationAlertsStatusIndicator.Fill =
                FindResource("AccentBrush") as Brush;

            DonationAlertsStatusText.Text =
                "Авторизован";

            DonationAlertsStatusText.Foreground =
                FindResource("AccentBrush") as Brush;

            DonationAlertsUserText.Text =
                $"Аккаунт: {service.CurrentUser.Name} ({service.CurrentUser.Code})";

            DonationAlertsConnectButton.IsEnabled =
                true;

            DonationAlertsLogoutButton.IsEnabled =
                true;
        }
        else
        {
            DonationAlertsStatusIndicator.Fill =
                FindResource("TextMuted") as Brush;

            DonationAlertsStatusText.Text =
                "Не подключен";

            DonationAlertsStatusText.Foreground =
                FindResource("TextMuted") as Brush;

            DonationAlertsUserText.Text =
                "Авторизация Donation Alerts не выполнена.";

            DonationAlertsConnectButton.IsEnabled =
                true;

            DonationAlertsLogoutButton.IsEnabled =
                false;
        }
    }

    private void DonationAlertsSettingsChanged(
        object sender,
        RoutedEventArgs e)
    {
        // Значение сохраняется общей кнопкой.
    }

    private async void DonationAlertsConnectButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            DonationAlertsConnectButton.IsEnabled = false;
            DonationAlertsStatusText.Text = "Ожидание авторизации...";

            await _appServices
                .DonationAlertsMusicService
                .AuthorizeAndConnectAsync();

            UpdateDonationAlertsConnectionUi();
        }
        catch (Exception ex)
        {
            UpdateDonationAlertsConnectionUi();
            DonationAlertsConnectButton.IsEnabled = true;

            var message = ex.Message;
            if (HasSocketAddressInUseError(ex))
            {
                message =
                    "Не удалось открыть локальный порт авторизации Donation Alerts (127.0.0.1:17865), " +
                    "потому что он уже занят.\n\n" +
                    "Проверьте, не запущен ли второй экземпляр StreamMusicRequest, " +
                    "или закройте программу, которая использует этот порт. " +
                    "После этого нажмите «Подключить» ещё раз.\n\n" +
                    ex.Message;
                DonationAlertsStatusText.Text = "Ошибка авторизации — можно повторить";
                DonationAlertsStatusText.Foreground = Brushes.OrangeRed;
                DonationAlertsUserText.Text = "Авторизация не завершена. Освободите локальный порт и повторите попытку.";
            }
            else
            {
                DonationAlertsStatusText.Text = "Ошибка авторизации — можно повторить";
                DonationAlertsStatusText.Foreground = Brushes.OrangeRed;
                DonationAlertsUserText.Text = "Авторизация не завершена. Нажмите «Подключить», чтобы повторить попытку.";
                message =
                    "Не удалось авторизоваться или подключиться к Donation Alerts. " +
                    "Проверьте соединение и повторите попытку.\n\n" + ex.Message;
            }

            AppMessageBox.Show(
                this,
                message,
                "Donation Alerts",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static bool HasSocketAddressInUseError(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is System.Net.Sockets.SocketException socketException &&
                socketException.SocketErrorCode == System.Net.Sockets.SocketError.AddressAlreadyInUse)
            {
                return true;
            }

            if (current.Message.Contains("Обычно разрешается только одно использование адреса сокета", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private async void DonationAlertsLogoutButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await _appServices
                .DonationAlertsMusicService
                .LogoutAsync();

            UpdateDonationAlertsConnectionUi();
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось отключить Donation Alerts.\n\n{ex.Message}",
                "Donation Alerts",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void DonationAlertsSaveButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            // Собираем новые настройки целиком и сохраняем только после
            // успешного разбора всех сумм: при ошибке текущие значения
            // не должны измениться (SMR-013).
            var thresholds =
                new Dictionary<string, DonationThresholdSettings>(
                    StringComparer.OrdinalIgnoreCase)
                {
                    ["RUB"] = ParseDonationThreshold(
                        "RUB",
                        DonationAlertsRubNormalTextBox.Text,
                        DonationAlertsRubSuperTextBox.Text,
                        DonationAlertsRubSkipTextBox.Text),

                    ["EUR"] = ParseDonationThreshold(
                        "EUR",
                        DonationAlertsEurNormalTextBox.Text,
                        DonationAlertsEurSuperTextBox.Text,
                        DonationAlertsEurSkipTextBox.Text),

                    ["USD"] = ParseDonationThreshold(
                        "USD",
                        DonationAlertsUsdNormalTextBox.Text,
                        DonationAlertsUsdSuperTextBox.Text,
                        DonationAlertsUsdSkipTextBox.Text)
                };

            var settings =
                new DonationAlertsSettings
                {
                    MusicOrdersEnabled =
                        DonationAlertsMusicOrdersCheckBox.IsChecked == true,

                    DonationThresholds =
                        thresholds
                };

            await _appServices
                .DonationAlertsMusicService
                .SaveSettingsAsync(settings);

            AppMessageBox.Show(
                this,
                "Настройки Donation Alerts сохранены.",
                "Donation Alerts",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                ex.Message,
                "Donation Alerts",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static DonationThresholdSettings ParseDonationThreshold(
        string currency,
        string normalText,
        string superText,
        string skipText)
    {
        var normal =
            ParseDonationAmount(
                currency,
                "обычный заказ",
                normalText);

        var superPriority =
            ParseDonationAmount(
                currency,
                "приоритетный заказ",
                superText);

        var skipTrack =
            ParseDonationAmount(
                currency,
                "пропуск трека",
                skipText);

        if (!DonationThresholdValidator.TryValidate(
                normal,
                superPriority,
                skipTrack,
                out var validationError))
        {
            throw new InvalidOperationException(
                $"Для {currency}: {validationError}");
        }

        return new DonationThresholdSettings
        {
            Normal = normal,
            SuperPriority = superPriority,
            SkipTrack = skipTrack
        };
    }

    private static decimal ParseDonationAmount(
        string currency,
        string action,
        string text)
    {
        if (!DonationAmountParser.TryParse(
                text,
                out var value,
                out var error))
        {
            throw new InvalidOperationException(
                $"Для {currency} ({action}): {error}");
        }

        return value;
    }

    // ============================================================
    // BANS
    // ============================================================

    private void BanService_BanChanged(
        object? sender,
        EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(
                new Action(
                    RefreshBansUi));
            return;
        }

        RefreshBansUi();
    }

    private void RefreshBansUi()
    {
        BannedUsersPanel.Children.Clear();
        BannedTracksPanel.Children.Clear();

        var users =
            _appServices
                .BanService
                .GetBannedUsers();

        var tracks =
            _appServices
                .BanService
                .GetBannedTracks();

        if (users.Count == 0)
        {
            BannedUsersPanel.Children.Add(
                CreateBanEmptyText("Заблокированных пользователей нет."));
        }
        else
        {
            foreach (var user in users)
            {
                var row = new Grid
                {
                    Margin = new Thickness(0, 0, 0, 8)
                };

                row.ColumnDefinitions.Add(
                    new ColumnDefinition
                    {
                        Width = new GridLength(1, GridUnitType.Star)
                    });

                row.ColumnDefinitions.Add(
                    new ColumnDefinition
                    {
                        Width = GridLength.Auto
                    });

                var text = new TextBlock
                {
                    Text = user.Username,
                    FontSize = 13,
                    Foreground =
                        FindResource("TextPrimary") as Brush,
                    VerticalAlignment = VerticalAlignment.Center
                };

                Grid.SetColumn(text, 0);
                row.Children.Add(text);

                var button = new Button
                {
                    Content = "Разблокировать",
                    Style =
                        FindResource("ActionButton") as Style,
                    Tag = user.Username,
                    ToolTip = "Снять блокировку с пользователя"
                };

                button.Click += UnbanUserButton_Click;

                Grid.SetColumn(button, 1);
                row.Children.Add(button);

                BannedUsersPanel.Children.Add(row);
            }
        }

        if (tracks.Count == 0)
        {
            BannedTracksPanel.Children.Add(
                CreateBanEmptyText("Заблокированных треков нет."));
        }
        else
        {
            foreach (var track in tracks)
            {
                var row = new Grid
                {
                    Margin = new Thickness(0, 0, 0, 8)
                };

                row.ColumnDefinitions.Add(
                    new ColumnDefinition
                    {
                        Width = new GridLength(1, GridUnitType.Star)
                    });

                row.ColumnDefinitions.Add(
                    new ColumnDefinition
                    {
                        Width = GridLength.Auto
                    });

                var title =
                    string.IsNullOrWhiteSpace(track.Artist)
                        ? track.Title
                        : $"{track.Artist} — {track.Title}";

                var text = new TextBlock
                {
                    Text = title,
                    FontSize = 13,
                    Foreground =
                        FindResource("TextPrimary") as Brush,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };

                Grid.SetColumn(text, 0);
                row.Children.Add(text);

                var button = new Button
                {
                    Content = "Разблокировать",
                    Style =
                        FindResource("ActionButton") as Style,
                    Tag = track,
                    ToolTip = "Снять блокировку с трека"
                };

                button.Click += UnbanTrackButton_Click;

                Grid.SetColumn(button, 1);
                row.Children.Add(button);

                BannedTracksPanel.Children.Add(row);
            }
        }
    }

    private static TextBlock CreateBanEmptyText(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = 13,
            Foreground =
                System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 4, 0, 4)
        };
    }

    private async void UnbanUserButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not string username)
        {
            return;
        }

        try
        {
            await _appServices
                .BanService
                .UnbanUserAsync(username);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось разблокировать пользователя.\n\n{ex.Message}",
                "Разблокировка пользователя",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void UnbanTrackButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not Stream.MusicRequest.Core.Models.BannedTrack track)
        {
            return;
        }

        try
        {
            await _appServices
                .BanService
                .UnbanTrackAsync(
                    track.Source,
                    track.TrackId);
        }
        catch (Exception ex)
        {
            AppMessageBox.Show(
                this,
                $"Не удалось разблокировать трек.\n\n{ex.Message}",
                "Разблокировка трека",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ============================================================
    // WINDOW
    // ============================================================

    private void SettingsWindow_Closed(
        object? sender,
        EventArgs e)
    {
        _setHotkeysSuspended?.Invoke(false);
        Loaded -= SettingsWindow_Loaded;

        CloseYandexAuthorizationWindow();
        CloseTwitchAuthorizationWindow();

        _appServices
            .YandexAuthService
            .AuthenticationStateChanged -=
                YandexAuthService_AuthenticationStateChanged;

        _appServices
            .TwitchAuthService
            .AuthenticationStateChanged -=
                TwitchAuthService_AuthenticationStateChanged;

        _appServices
            .TwitchService
            .ConnectionStateChanged -=
                TwitchService_ConnectionStateChanged;

        _appServices
            .DonationAlertsMusicService
            .ConnectionStateChanged -=
                DonationAlertsMusicService_ConnectionStateChanged;

        _appServices
            .BanService
            .BanChanged -=
                BanService_BanChanged;

        Closed -=
            SettingsWindow_Closed;
    }
}