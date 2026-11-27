using CmsAlarmNext.DeviceGateway.Abstractions;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>
/// Giữ một kết nối thiết bị: kết nối / kết nối lại có backoff + jitter, đọc tín hiệu, phát hiện thay đổi, thực thi và đối soát lệnh.
/// Mọi sự kiện của kết nối được phát từ một luồng duy nhất (vòng chạy của worker) → giữ thứ tự theo kết nối.
/// </summary>
internal sealed class ConnectionWorker
{
    private readonly ConnectionRuntimeState _state;
    private readonly DriverRegistry _registry;
    private readonly IDeviceSignalSink _sink;
    private readonly DeviceGatewayOptions _options;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly ILogger _logger;
    private readonly ConnectPacer _pacer;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _pendingLock = new();
    private readonly List<PendingCommand> _pending = [];

    private IDeviceDriver? _connectedDriver;
    private Task _run = Task.CompletedTask;

    // Số phiên hỏng liên tiếp (chỉ vòng chạy của worker đọc / ghi). Chỉ phiên hỏng đầu tiên ghi Cảnh báo; các lần thử lại sau ghi Debug —
    // vài trăm thiết bị mất kết nối không làm tràn log (DG-02). Chuyển trạng thái (Mất kết nối / Đã kết nối) vẫn ghi Thông tin
    private int _failures;

    public ConnectionWorker(
        ConnectionDefinition definition,
        ConnectionRuntimeState state,
        DriverRegistry registry,
        IDeviceSignalSink sink,
        DeviceGatewayOptions options,
        TimeProvider time,
        Func<double> random,
        ILogger logger,
        ConnectPacer pacer)
    {
        Definition = definition;
        _pacer = pacer;
        _state = state;
        _registry = registry;
        _sink = sink;
        _options = options;
        _time = time;
        _random = random;
        _logger = logger;
    }

    public ConnectionDefinition Definition { get; }

    private Guid ConnectionId => Definition.ConnectionId;

    public void Start() => _run = Task.Run(() => RunAsync(_stopping.Token));

    /// <summary>Dừng worker, giải phóng driver; lệnh còn chờ đối soát kết thúc với <c>Unknown</c>.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await _run.WaitAsync(_options.StopTimeout, _time, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.LogError("Kết nối {ConnectionId}: worker không dừng sau {Timeout} — bỏ qua, driver có thể chưa được giải phóng",
                ConnectionId, _options.StopTimeout);
        }

        // Không Dispose _stopping: worker có thể vẫn chạy (hết thời gian chờ dừng) và còn dùng token.

        List<PendingCommand> remaining;
        lock (_pendingLock)
        {
            remaining = [.. _pending];
            _pending.Clear();
        }

        foreach (var pending in remaining)
        {
            await PublishAsync(CommandUnknown(pending, "Kết nối dừng / đổi cấu hình trước khi đối soát"), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Thực thi lệnh trên driver đang kết nối (ADR 0007, G1-01).</summary>
    public async Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken cancellationToken)
    {
        var driver = Volatile.Read(ref _connectedDriver);
        if (driver is null)
        {
            // Chắc chắn chưa tới thiết bị → thất bại, không phải "không rõ".
            return new CommandResult(command.CommandId, CommandOutcome.Failed, "Kết nối chưa sẵn sàng");
        }

        CommandResult result;
        try
        {
            result = await driver.ExecuteAsync(command, cancellationToken)
                .WaitAsync(_options.CommandTimeout, _time, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Người gửi huỷ khi lệnh có thể đã tới thiết bị → vẫn đối soát và phát CommandCompleted.
            RegisterPending(command);
            throw;
        }
        catch (TimeoutException)
        {
            result = new CommandResult(command.CommandId, CommandOutcome.Unknown, "Hết thời gian chờ lệnh");
        }
        catch (Exception ex)
        {
            // Lỗi giữa chừng (mất kết nối, driver bị giải phóng…) — lệnh có thể đã tới thiết bị.
            _logger.LogWarning(ex, "Kết nối {ConnectionId}: lệnh {CommandId} lỗi, kết quả không rõ", ConnectionId, command.CommandId);
            result = new CommandResult(command.CommandId, CommandOutcome.Unknown, ex.Message);
        }

        if (result.Outcome == CommandOutcome.Unknown)
        {
            RegisterPending(command);
        }

        return result;
    }

    private void RegisterPending(DeviceCommand command)
    {
        lock (_pendingLock)
        {
            _pending.Add(new PendingCommand(command, _time.GetUtcNow() + _options.ReconcileTimeout));
        }

        _logger.LogWarning("Kết nối {ConnectionId}: lệnh {CommandId} chưa rõ kết quả — chờ đối soát với trạng thái thật",
            ConnectionId, command.CommandId);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_state.LastPublishedState is null)
            {
                await PublishStatusAsync(ConnectionState.Connecting, null, cancellationToken).ConfigureAwait(false);
            }

            await Task.Delay(_options.StartupJitter * _random(), _time, cancellationToken).ConfigureAwait(false);

            // Chưa kết nối được lần nào cũng tính là "đang mất" để phát Disconnected nếu thiết bị không tới được.
            DateTimeOffset? lostSince = _time.GetUtcNow();
            string? lastError = null;
            var attempt = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var session = await RunSessionAsync(cancellationToken).ConfigureAwait(false);
                    if (session.Connected)
                    {
                        attempt = 0;
                        lostSince = _time.GetUtcNow();
                    }

                    // Phiên có kết nối rồi mới mất = lần hỏng đầu (đã ghi Cảnh báo)
                    _failures = session.Connected ? 1 : _failures + 1;
                    lastError = session.Error;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Lỗi ngoài dự kiến: ghi log rồi tiếp tục vòng kết nối lại, worker không chết im lặng.
                    _logger.LogError(ex, "Kết nối {ConnectionId}: lỗi không mong đợi trong worker", ConnectionId);
                    _failures++;
                    lastError = ex.Message;
                }

                lostSince ??= _time.GetUtcNow();
                var delay = BackoffPolicy.GetDelay(attempt, _random(), _options);
                attempt++;
                _logger.LogDebug("Kết nối {ConnectionId}: thử kết nối lại sau {Delay} (lần {Attempt}), lỗi: {Error}",
                    ConnectionId, delay, attempt, lastError);
                await WaitWithHousekeepingAsync(delay, lostSince.Value, lastError, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Dừng bình thường.
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "Kết nối {ConnectionId}: worker dừng vì lỗi không mong đợi", ConnectionId);
        }
    }

    /// <summary>Một phiên: tạo driver, kết nối, đọc tín hiệu tới khi mất kết nối. Trả lỗi để ghi log; huỷ thì ném.</summary>
    private async Task<SessionResult> RunSessionAsync(CancellationToken cancellationToken)
    {
        var driver = _registry.Create(Definition.DriverKey);
        if (driver is null)
        {
            _logger.Log(_failures == 0 ? LogLevel.Error : LogLevel.Debug,
                "Kết nối {ConnectionId}: driver '{DriverKey}' chưa đăng ký", ConnectionId, Definition.DriverKey);
            return new SessionResult(false, $"Driver '{Definition.DriverKey}' chưa đăng ký");
        }

        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IAsyncEnumerator<DriverSignal>? signals = null;
        Task<bool>? pendingRead = null;
        var gotSignal = false;
        try
        {
            // Giãn nhịp chung mọi kết nối (DG-02): chờ lượt trước khi mở socket; thời gian chờ lượt không tính vào ConnectTimeout
            var turn = _pacer.Reserve();
            if (turn > TimeSpan.Zero)
            {
                await Task.Delay(turn, _time, cancellationToken).ConfigureAwait(false);
            }

            await driver.ConnectAsync(Definition.Settings, session.Token)
                .WaitAsync(_options.ConnectTimeout, _time, cancellationToken)
                .ConfigureAwait(false);
            Volatile.Write(ref _connectedDriver, driver);

            var signalTimeout = GetSignalTimeout();
            signals = driver.ReadSignalsAsync(session.Token).GetAsyncEnumerator(session.Token);
            while (true)
            {
                pendingRead = signals.MoveNextAsync().AsTask();
                var hasSignal = signalTimeout is { } timeout
                    ? await pendingRead.WaitAsync(timeout, _time, cancellationToken).ConfigureAwait(false)
                    : await pendingRead.WaitAsync(cancellationToken).ConfigureAwait(false);
                pendingRead = null;
                if (!hasSignal)
                {
                    return new SessionResult(gotSignal, "Driver kết thúc luồng tín hiệu");
                }

                if (!gotSignal)
                {
                    gotSignal = true;
                    if (_state.LastPublishedState != ConnectionState.Connected)
                    {
                        await PublishStatusAsync(ConnectionState.Connected, null, cancellationToken).ConfigureAwait(false);
                    }
                }

                await HandleSignalAsync(signals.Current, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TimeoutException)
        {
            var error = gotSignal || pendingRead is not null ? "Không nhận được tín hiệu trong thời gian chờ" : "Hết thời gian chờ kết nối";
            _logger.Log(FailureLevel(gotSignal), "Kết nối {ConnectionId}: {Error}", ConnectionId, error);
            return new SessionResult(gotSignal, error);
        }
        catch (Exception ex)
        {
            _logger.Log(FailureLevel(gotSignal), ex, "Kết nối {ConnectionId}: mất kết nối", ConnectionId);
            return new SessionResult(gotSignal, ex.Message);
        }
        finally
        {
            Volatile.Write(ref _connectedDriver, null);
            await session.CancelAsync().ConfigureAwait(false);
            await CloseAsync(driver, signals, pendingRead).ConfigureAwait(false);
        }
    }

    private async Task CloseAsync(IDeviceDriver driver, IAsyncEnumerator<DriverSignal>? signals, Task<bool>? pendingRead)
    {
        if (pendingRead is { IsCompleted: false })
        {
            // MoveNextAsync còn treo (hết thời gian chờ tín hiệu): không giải phóng enumerator (iterator không cho phép),
            // chỉ quan sát lỗi về sau để không thành lỗi task không được quan sát. Task này không còn ai await.
            _ = pendingRead.ContinueWith(
                static t => _ = t.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        else if (signals is not null)
        {
            try
            {
                await signals.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Kết nối {ConnectionId}: lỗi khi đóng luồng tín hiệu", ConnectionId);
            }
        }

        try
        {
            await driver.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Kết nối {ConnectionId}: lỗi khi giải phóng driver", ConnectionId);
        }
    }

    /// <summary>Phiên đã có tín hiệu (vừa mất kết nối) hoặc lần hỏng đầu ⇒ Cảnh báo; thử lại hỏng tiếp ⇒ Debug.</summary>
    private LogLevel FailureLevel(bool gotSignal) => gotSignal || _failures == 0 ? LogLevel.Warning : LogLevel.Debug;

    private TimeSpan? GetSignalTimeout()
    {
        // Driver hỏi vòng (ADAM) có chu kỳ đọc → im lặng quá 3 chu kỳ là mất kết nối. Driver đẩy sự kiện (PollInterval = 0) không giới hạn.
        var poll = Definition.Settings.PollInterval;
        return poll > TimeSpan.Zero ? (poll * 3) + _options.SignalTimeoutMargin : null;
    }

    private async Task HandleSignalAsync(DriverSignal signal, CancellationToken cancellationToken)
    {
        switch (signal)
        {
            case PointSnapshot snapshot:
                foreach (var change in _state.Detector.Detect(snapshot))
                {
                    var pointChange = new PointChange(
                        ConnectionId, change.NodeId, change.Kind, change.Index, change.OldValue, change.NewValue,
                        _state.Sequence.Next(), snapshot.ReceivedAt);
                    await PublishAsync(pointChange, cancellationToken).ConfigureAwait(false);
                }

                await ReconcileAsync(snapshot, cancellationToken).ConfigureAwait(false);
                break;

            case PanelEvent panelEvent:
                await PublishAsync(new PanelEventReceived(ConnectionId, panelEvent), cancellationToken).ConfigureAwait(false);
                break;

            case Telemetry telemetry:
                await PublishAsync(new TelemetryReceived(ConnectionId, telemetry), cancellationToken).ConfigureAwait(false);
                break;

            default:
                _logger.LogWarning("Kết nối {ConnectionId}: bỏ qua tín hiệu không hỗ trợ {SignalType}", ConnectionId, signal.GetType().Name);
                break;
        }

        await ExpirePendingAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Đối soát lệnh "không rõ" với ảnh chụp thứ hai của node nhận sau khi lệnh trả về
    /// (ảnh chụp thứ nhất có thể đã đọc trước khi lệnh có hiệu lực).
    /// </summary>
    private async Task ReconcileAsync(PointSnapshot snapshot, CancellationToken cancellationToken)
    {
        List<CommandCompleted>? completed = null;
        lock (_pendingLock)
        {
            for (var i = _pending.Count - 1; i >= 0; i--)
            {
                var pending = _pending[i];
                if (pending.Command.NodeId != snapshot.NodeId)
                {
                    continue;
                }

                pending.SnapshotsSeen++;
                if (pending.SnapshotsSeen < 2)
                {
                    continue;
                }

                _pending.RemoveAt(i);
                (completed ??= []).Add(Resolve(pending.Command, snapshot));
            }
        }

        if (completed is null)
        {
            return;
        }

        // Danh sách duyệt ngược → đảo lại để phát theo thứ tự lệnh.
        completed.Reverse();
        foreach (var item in completed)
        {
            _logger.LogInformation("Kết nối {ConnectionId}: đối soát lệnh {CommandId} → {Outcome}",
                ConnectionId, item.Result.CommandId, item.Result.Outcome);
            await PublishAsync(item, cancellationToken).ConfigureAwait(false);
        }
    }

    private CommandCompleted Resolve(DeviceCommand command, PointSnapshot snapshot)
    {
        var result = command switch
        {
            SetOutputCommand set when set.OutputIndex >= 0 && set.OutputIndex < snapshot.Outputs.Count =>
                snapshot.Outputs[set.OutputIndex] == set.On
                    ? new CommandResult(command.CommandId, CommandOutcome.Succeeded, "Đối soát: đầu ra đúng trạng thái yêu cầu")
                    : new CommandResult(command.CommandId, CommandOutcome.Failed, "Đối soát: đầu ra khác trạng thái yêu cầu"),
            SetOutputCommand => new CommandResult(command.CommandId, CommandOutcome.Unknown, "Đối soát: thiết bị không có đầu ra này"),
            _ => new CommandResult(command.CommandId, CommandOutcome.Unknown, "Loại lệnh không đối soát được"),
        };
        return new CommandCompleted(ConnectionId, result, snapshot.ReceivedAt);
    }

    private async Task ExpirePendingAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        List<PendingCommand>? expired = null;
        lock (_pendingLock)
        {
            for (var i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].Deadline <= now)
                {
                    (expired ??= []).Add(_pending[i]);
                }
            }

            if (expired is not null)
            {
                _pending.RemoveAll(expired.Contains);
            }
        }

        foreach (var pending in expired ?? [])
        {
            _logger.LogWarning("Kết nối {ConnectionId}: không đối soát được lệnh {CommandId} trong {Timeout} — vẫn là không rõ",
                ConnectionId, pending.Command.CommandId, _options.ReconcileTimeout);
            await PublishAsync(CommandUnknown(pending, "Quá thời gian đối soát"), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Chờ tới lần thử kết nối lại; trong lúc chờ vẫn phát Disconnected đúng hạn và kết thúc lệnh quá hạn đối soát.</summary>
    private async Task WaitWithHousekeepingAsync(
        TimeSpan delay,
        DateTimeOffset lostSince,
        string? lastError,
        CancellationToken cancellationToken)
    {
        var end = _time.GetUtcNow() + delay;
        while (true)
        {
            var now = _time.GetUtcNow();
            if (_state.LastPublishedState != ConnectionState.Disconnected && now - lostSince >= _options.DisconnectGracePeriod)
            {
                await PublishStatusAsync(ConnectionState.Disconnected, lastError, cancellationToken).ConfigureAwait(false);
            }

            await ExpirePendingAsync(cancellationToken).ConfigureAwait(false);
            if (now >= end)
            {
                return;
            }

            var wakeAt = end;
            if (_state.LastPublishedState != ConnectionState.Disconnected)
            {
                wakeAt = Min(wakeAt, lostSince + _options.DisconnectGracePeriod);
            }

            lock (_pendingLock)
            {
                foreach (var pending in _pending)
                {
                    wakeAt = Min(wakeAt, pending.Deadline);
                }
            }

            var wait = wakeAt - now;
            await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task PublishStatusAsync(ConnectionState state, string? detail, CancellationToken cancellationToken)
    {
        _state.LastPublishedState = state;
        _logger.LogInformation("Kết nối {ConnectionId}: {State} {Detail}", ConnectionId, state, detail);
        await PublishAsync(new ConnectionStatusChange(ConnectionId, null, state, _time.GetUtcNow(), detail), cancellationToken)
            .ConfigureAwait(false);
    }

    private CommandCompleted CommandUnknown(PendingCommand pending, string detail) =>
        new(ConnectionId, new CommandResult(pending.Command.CommandId, CommandOutcome.Unknown, detail), _time.GetUtcNow());

    private async ValueTask PublishAsync(DeviceGatewayEvent gatewayEvent, CancellationToken cancellationToken)
    {
        try
        {
            await _sink.PublishAsync(gatewayEvent, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Hợp đồng: sink không ném lỗi. Nếu vẫn ném thì sự kiện này mất — ghi rõ để truy vết.
            _logger.LogError(ex, "Kết nối {ConnectionId}: sink lỗi, MẤT sự kiện {Event}", ConnectionId, gatewayEvent);
        }
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private sealed record SessionResult(bool Connected, string? Error);

    private sealed class PendingCommand(DeviceCommand command, DateTimeOffset deadline)
    {
        public DeviceCommand Command { get; } = command;

        public DateTimeOffset Deadline { get; } = deadline;

        public int SnapshotsSeen { get; set; }
    }
}
