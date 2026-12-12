using System.Diagnostics;
using Stream.MusicRequest.Core.Diagnostics;
using Stream.MusicRequest.Twitch.EventSub;
using Stream.MusicRequest.Twitch.Models;

namespace Stream.MusicRequest.Twitch.Services;

public class TwitchService : ITwitchService
{
    private readonly TwitchAuthService _authService;

    private readonly TwitchApiClient _apiClient;

    private readonly TwitchEventSubClient _eventSubClient;

    private readonly IReadOnlyList<TwitchRewardBinding>
        _rewardBindings;

    private TwitchUser? _currentUser;

    private CancellationTokenSource?
        _connectionCancellation;

    private TaskCompletionSource<bool>?
        _subscriptionReady;

    private bool _isConnected;

    private bool _connectionInProgress;

    private CancellationTokenSource? _monitorCancellation;
    private Task? _monitorTask;
    private readonly SemaphoreSlim _reconnectLock = new(1, 1);

    private readonly SemaphoreSlim _chatMessageLock =
        new(1, 1);

    private DateTime _lastChatMessageSentUtc =
        DateTime.MinValue;

    public TwitchUser? CurrentUser => _currentUser;

    public bool IsConnected => _isConnected;

    public event EventHandler<bool>? ConnectionStateChanged;

    public event EventHandler? AuthenticationRequired;

    public event EventHandler<
        TwitchRewardActionReceivedEventArgs>?
        RewardActionReceived;

    public TwitchService(
        TwitchAuthService authService,
        TwitchApiClient apiClient,
        TwitchEventSubClient eventSubClient,
        IEnumerable<TwitchRewardBinding> rewardBindings)
    {
        _authService =
            authService
            ?? throw new ArgumentNullException(
                nameof(authService));

        _apiClient =
            apiClient
            ?? throw new ArgumentNullException(
                nameof(apiClient));

        _eventSubClient =
            eventSubClient
            ?? throw new ArgumentNullException(
                nameof(eventSubClient));

        _rewardBindings =
            rewardBindings?.ToList()
            ?? throw new ArgumentNullException(
                nameof(rewardBindings));

        _eventSubClient.Connected +=
            EventSubClient_Connected;

        _eventSubClient.RewardRedemptionReceived +=
            EventSubClient_RewardRedemptionReceived;

        _eventSubClient.Disconnected +=
            EventSubClient_Disconnected;
    }

    public async Task ConnectAsync(
        CancellationToken cancellationToken = default)
    {
        if (_isConnected ||
            _connectionInProgress)
        {
            return;
        }

        _connectionInProgress =
            true;

        var total = Stopwatch.StartNew();

        try
        {
            FileLogger.Info(
                "Twitch: начало подключения.");

            var accessToken =
                await _authService.GetValidAccessTokenAsync(
                    cancellationToken);

            if (string.IsNullOrWhiteSpace(accessToken))
            {
                FileLogger.Info(
                    "Twitch: подключение отменено — нет действующей авторизации.");

                return;
            }

            _currentUser =
                await _apiClient.GetCurrentUserAsync(
                    accessToken,
                    cancellationToken);

            FileLogger.Info(
                $"Twitch: аккаунт канала получен ({_currentUser.DisplayName}).");

            await ValidateRewardsAsync(
                accessToken,
                _currentUser.Id,
                cancellationToken);

            _connectionCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken);

            _subscriptionReady =
                new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

            await _eventSubClient.ConnectAsync(
                _connectionCancellation.Token);

            await _subscriptionReady.Task.WaitAsync(
                cancellationToken);

            StartConnectionMonitor();

            FileLogger.Info(
                "Twitch: подключение установлено, подписка EventSub активна " +
                $"(за {total.ElapsedMilliseconds} мс).");
        }
        finally
        {
            _connectionInProgress =
                false;
        }
    }

    public async Task<bool> SendChatMessageAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        if (_currentUser == null)
        {
            FileLogger.Info(
                "Twitch Chat: сообщение не отправлено, так как аккаунт стримера не подключён.");

            return false;
        }

        var accessToken =
            await _authService.GetValidAccessTokenAsync(
                cancellationToken);

        if (string.IsNullOrWhiteSpace(accessToken))
        {
            FileLogger.Info(
                "Twitch Chat: сообщение не отправлено, так как OAuth-токен отсутствует.");

            return false;
        }

        await _chatMessageLock.WaitAsync(
            cancellationToken);

        try
        {
            var elapsed =
                DateTime.UtcNow -
                _lastChatMessageSentUtc;

            var minimumInterval =
                TimeSpan.FromSeconds(1);

            if (elapsed < minimumInterval)
            {
                await Task.Delay(
                    minimumInterval - elapsed,
                    cancellationToken);
            }

            var sent =
                await _apiClient.SendChatMessageAsync(
                    accessToken,
                    _currentUser.Id,
                    _currentUser.Id,
                    message,
                    cancellationToken);

            if (sent)
            {
                _lastChatMessageSentUtc =
                    DateTime.UtcNow;

                FileLogger.Info(
                    $"Twitch Chat: отправлено сообщение: {message}");
            }
            else
            {
                FileLogger.Info(
                    "Twitch Chat: Twitch не подтвердил отправку сообщения.");
            }

            return sent;
        }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Twitch Chat: не удалось отправить сообщение.",
                ex);

            return false;
        }
        finally
        {
            _chatMessageLock.Release();
        }
    }

    public async Task DisconnectAsync()
    {
        _monitorCancellation?.Cancel();
        _monitorCancellation?.Dispose();
        _monitorCancellation = null;
        _monitorTask = null;

        _connectionCancellation?.Cancel();

        _connectionCancellation?.Dispose();

        _connectionCancellation =
            null;

        _subscriptionReady?.TrySetCanceled();

        _subscriptionReady =
            null;

        await _eventSubClient.DisconnectAsync();

        _currentUser =
            null;

        SetConnectionState(false);
    }

    private void StartConnectionMonitor()
    {
        if (_monitorTask != null && !_monitorTask.IsCompleted) return;
        _monitorCancellation?.Cancel();
        _monitorCancellation?.Dispose();
        _monitorCancellation = new CancellationTokenSource();
        _monitorTask = MonitorConnectionAsync(_monitorCancellation.Token);
    }

    private async Task MonitorConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMinutes(5), cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    return;

                if (_isConnected)
                {
                    var accessToken =
                        await _authService.GetValidAccessTokenAsync(
                            cancellationToken);

                    if (string.IsNullOrWhiteSpace(accessToken))
                    {
                        FileLogger.Error(
                            "Twitch EventSub: сохранённая OAuth-сессия больше не действительна.");

                        SetConnectionState(false);

                        try
                        {
                            await _eventSubClient.DisconnectAsync();
                        }
                        catch
                        {
                        }

                        AuthenticationRequired?.Invoke(
                            this,
                            EventArgs.Empty);

                        return;
                    }

                    continue;
                }

                await RecoverConnectionAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            FileLogger.Error(
                "Twitch EventSub: ошибка мониторинга соединения.",
                ex);
        }
    }

    private void EventSubClient_Disconnected(object? sender, EventArgs e)
    {
        SetConnectionState(false);

        FileLogger.Info("Twitch EventSub: соединение потеряно, запускается восстановление.");

        _ = RecoverConnectionAsync(CancellationToken.None);
    }

    private async Task RecoverConnectionAsync(CancellationToken cancellationToken)
    {
        await _reconnectLock.WaitAsync(cancellationToken);

        try
        {
            if (_isConnected || _connectionInProgress)
            {
                return;
            }

            var attempt = 0;

            while (!cancellationToken.IsCancellationRequested &&
                   !_isConnected)
            {
                attempt++;

                try
                {
                    var accessToken =
                        await _authService.GetValidAccessTokenAsync(
                            cancellationToken);

                    if (string.IsNullOrWhiteSpace(accessToken))
                    {
                        FileLogger.Error(
                            "Twitch EventSub: OAuth-сессия больше не действительна. " +
                            "Требуется повторная авторизация.");

                        AuthenticationRequired?.Invoke(
                            this,
                            EventArgs.Empty);

                        return;
                    }

                    await ConnectAsync(
                        cancellationToken);

                    if (_isConnected)
                    {
                        FileLogger.Info(
                            $"Twitch EventSub: соединение успешно восстановлено с попытки {attempt}.");

                        return;
                    }
                }
                catch (OperationCanceledException)
                    when (!cancellationToken.IsCancellationRequested)
                {
                    FileLogger.Error(
                        $"Twitch EventSub: попытка восстановления {attempt} прервана таймаутом.");
                }
                catch (Exception ex)
                {
                    FileLogger.Error(
                        $"Twitch EventSub: попытка восстановления {attempt} завершилась ошибкой.",
                        ex);
                }

                await Task.Delay(
                    TimeSpan.FromSeconds(30),
                    cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Ожидаемая отмена при завершении приложения.
        }
        finally
        {
            _reconnectLock.Release();
        }
    }

    private void SetConnectionState(bool isConnected)
    {
        if (_isConnected == isConnected)
        {
            return;
        }

        _isConnected = isConnected;

        ConnectionStateChanged?.Invoke(
            this,
            isConnected);
    }
    private async Task ValidateRewardsAsync(
        string accessToken,
        string broadcasterId,
        CancellationToken cancellationToken)
    {
        var rewardService =
            new TwitchRewardService(
                _apiClient);

        foreach (var binding in _rewardBindings)
        {
            if (binding == null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(
                    binding.RewardId))
            {
                binding.IsEnabled =
                    false;

                continue;
            }

            try
            {
                await rewardService.ValidateRewardAsync(
                    accessToken,
                    broadcasterId,
                    binding,
                    cancellationToken);
            }
            catch
            {
                binding.IsEnabled =
                    false;
            }
        }
    }

    private async void EventSubClient_Connected(
        object? sender,
        TwitchEventSubWelcomeMessage message)
    {
        try
        {
            await RegisterSubscriptionsAsync(
                message);

            SetConnectionState(true);

            _subscriptionReady?.TrySetResult(
                true);
        }
        catch (Exception ex)
        {
            SetConnectionState(false);

            _subscriptionReady?.TrySetException(
                ex);

            try
            {
                await _eventSubClient.DisconnectAsync();
            }
            catch
            {
                // EventSub уже мог быть отключён.
            }
        }
    }

    private async Task RegisterSubscriptionsAsync(
        TwitchEventSubWelcomeMessage message)
    {
        if (_currentUser == null)
        {
            throw new InvalidOperationException(
                "Невозможно зарегистрировать EventSub: " +
                "текущий Twitch-пользователь не определён.");
        }

        var accessToken =
            await _authService.GetValidAccessTokenAsync();

        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException(
                "Невозможно зарегистрировать EventSub: " +
                "действующий Twitch access token отсутствует.");
        }

        await _apiClient.CreateEventSubSubscriptionAsync(
            accessToken,
            message.Payload.Session.Id,
            _currentUser.Id);
    }

    private void EventSubClient_RewardRedemptionReceived(
        object? sender,
        TwitchRewardRedemption redemption)
    {
        if (_currentUser == null)
        {
            return;
        }

        if (!redemption.BroadcasterUserId.Equals(
                _currentUser.Id,
                StringComparison.Ordinal))
        {
            return;
        }

        var binding =
            FindBinding(
                redemption.Reward.Id);

        if (binding == null)
        {
            FileLogger.Info(
                $"Twitch: погашение награды {redemption.Reward.Id} проигнорировано — награда не привязана к функции SMR.");

            return;
        }

        if (!binding.IsEnabled)
        {
            FileLogger.Info(
                $"Twitch: погашение награды «{binding.FeatureKey}» проигнорировано — награда отключена в настройках.");

            return;
        }

        var action =
            TwitchRewardService.ResolveAction(
                binding);

        if (action ==
            TwitchRewardAction.Unknown)
        {
            FileLogger.Info(
                $"Twitch: для награды «{binding.FeatureKey}» не определено действие.");

            return;
        }

        FileLogger.Info(
            $"Twitch: получено погашение награды «{binding.FeatureKey}» " +
            $"от {redemption.UserName}; действие: {action}.");

        RewardActionReceived?.Invoke(
            this,
            new TwitchRewardActionReceivedEventArgs(
                action,
                redemption));
    }

    private TwitchRewardBinding? FindBinding(
        string rewardId)
    {
        if (string.IsNullOrWhiteSpace(
                rewardId))
        {
            return null;
        }

        foreach (var binding in _rewardBindings)
        {
            if (binding == null)
            {
                continue;
            }

            if (!binding.RewardId.Equals(
                    rewardId,
                    StringComparison.Ordinal))
            {
                continue;
            }

            return binding;
        }

        return null;
    }
}