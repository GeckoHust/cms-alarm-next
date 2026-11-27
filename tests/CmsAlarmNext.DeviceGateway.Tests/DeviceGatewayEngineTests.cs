using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;
using CmsAlarmNext.DeviceGateway.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.DeviceGateway.Tests;

/// <summary>Device Gateway với driver giả + thời gian giả (G1-B2). Không cần thiết bị, không mở cổng mạng.</summary>
public sealed class DeviceGatewayEngineTests : IAsyncLifetime
{
    private static readonly Guid ConnectionId = Guid.Parse("00000000-0000-0000-0000-000000000007");
    private const string Host = "adam-1";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDeviceHub _hub = new();
    private readonly RecordingSink _sink = new();
    private readonly DeviceGatewayEngine _engine;
    private long _version;

    public DeviceGatewayEngineTests()
    {
        var registry = new DriverRegistry();
        registry.Register(FakeDeviceHub.DriverKey, _hub.CreateDriver);

        // Trễ khởi động 0, độ lệch ngẫu nhiên 0 (random = 0.5) → thời gian chờ xác định.
        // Không giãn nhịp kết nối (ConnectSpacing) ở các test này — có test riêng trong ConnectPacingTests
        var options = new DeviceGatewayOptions { StartupJitter = TimeSpan.Zero, ConnectSpacing = TimeSpan.Zero };
        _engine = new DeviceGatewayEngine(registry, _sink, NullLoggerFactory.Instance, options, _time, () => 0.5);
    }

    private FakeDevice Device => _hub[Host];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _engine.DisposeAsync();

    [Fact]
    public async Task First_connection_publishes_connecting_connected_then_baseline()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);

        Device.Send(Snapshot(inputs: [true, false], outputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 3);

        var states = _sink.OfType<ConnectionStatusChange>().Select(s => s.State).ToList();
        Assert.Equal([ConnectionState.Connecting, ConnectionState.Connected], states);
        Assert.All(_sink.OfType<PointChange>(), c => Assert.True(c.IsBaseline));
        Assert.IsType<ConnectionStatusChange>(_sink.Events[1]);
        Assert.Equal(1, _sink.OfType<PointChange>()[0].Sequence);
    }

    [Fact]
    public async Task KB08_change_during_short_outage_is_a_real_transition_without_disconnected()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);
        Device.Send(Snapshot(inputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 1);

        Device.Drop();
        await ConnectedAsync(2, advance: true);
        Device.Send(Snapshot(inputs: [true]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 2);

        var change = _sink.OfType<PointChange>()[1];
        Assert.False(change.IsBaseline);
        Assert.Equal(false, change.OldValue);
        Assert.True(change.NewValue);
        Assert.DoesNotContain(_sink.OfType<ConnectionStatusChange>(), s => s.State == ConnectionState.Disconnected);
        Assert.Single(_sink.OfType<ConnectionStatusChange>(), s => s.State == ConnectionState.Connected);
    }

    [Fact]
    public async Task Long_outage_publishes_disconnected_once_then_connected_without_new_baseline()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);
        Device.Send(Snapshot(inputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 1);

        Device.Reachable = false;
        Device.Drop();
        await Eventually(() => HasState(ConnectionState.Disconnected), advance: true);
        await AdvanceAsync(TimeSpan.FromSeconds(90));
        Assert.Single(_sink.OfType<ConnectionStatusChange>(), s => s.State == ConnectionState.Disconnected);

        Device.Reachable = true;
        await ConnectedAsync(2, advance: true);
        Device.Send(Snapshot(inputs: [true]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 2);

        var states = _sink.OfType<ConnectionStatusChange>().Select(s => s.State).ToList();
        Assert.Equal([ConnectionState.Connecting, ConnectionState.Connected, ConnectionState.Disconnected, ConnectionState.Connected], states);
        Assert.False(_sink.OfType<PointChange>()[1].IsBaseline);
    }

    [Fact]
    public async Task Reconnect_backoff_never_exceeds_thirty_seconds()
    {
        Device.Reachable = false;
        await ApplyAsync(Definition());
        await AdvanceAsync(TimeSpan.FromMinutes(3));

        Device.Reachable = true;
        var start = _time.GetUtcNow();
        await ConnectedAsync(1, advance: true);

        Assert.True(_time.GetUtcNow() - start <= TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Unreachable_device_publishes_disconnected_after_grace_period()
    {
        Device.Reachable = false;
        await ApplyAsync(Definition());

        await Eventually(() => HasState(ConnectionState.Disconnected), advance: true);

        var disconnected = _sink.OfType<ConnectionStatusChange>().Single(s => s.State == ConnectionState.Disconnected);
        Assert.True(disconnected.OccurredAt - _sink.Events[0].OccurredAt >= TimeSpan.FromSeconds(10));
        Assert.Equal(0, Device.ConnectCount);
    }

    [Fact]
    public async Task Short_pulse_is_not_filtered()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);

        Device.Send(Snapshot(inputs: [false]));
        Device.Send(Snapshot(inputs: [true]));
        Device.Send(Snapshot(inputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 3);

        var changes = _sink.OfType<PointChange>();
        Assert.Equal([null, false, true], changes.Select(c => c.OldValue));
        Assert.Equal([1L, 2L, 3L], changes.Select(c => c.Sequence));
    }

    [Fact]
    public async Task Two_connections_keep_separate_state_sequence_and_commands()
    {
        // DG-01: mã kết nối Guid — hai kết nối không lẫn trạng thái đã biết, số thứ tự và lệnh
        var otherId = Guid.Parse("00000000-0000-0000-0000-000000000008");
        var other = new ConnectionDefinition(
            otherId, FakeDeviceHub.DriverKey, new ConnectionSettings("adam-2", 502, TimeSpan.Zero), [new NodeDefinition(1, "Adam6060")]);
        await _engine.ApplyAsync(new DeviceGatewayConfiguration(++_version, [Definition(), other]), CancellationToken.None);
        await ConnectedAsync(1);
        await Eventually(() => _hub["adam-2"].ConnectCount == 1 && _hub["adam-2"].IsAttached);

        Device.Send(Snapshot(inputs: [false]));
        Device.Send(Snapshot(inputs: [true]));
        _hub["adam-2"].Send(Snapshot(inputs: [true]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 3);

        var first = _sink.OfType<PointChange>().Where(c => c.ConnectionId == ConnectionId).ToList();
        var second = Assert.Single(_sink.OfType<PointChange>(), c => c.ConnectionId == otherId);
        Assert.Equal([1L, 2L], first.Select(c => c.Sequence));
        Assert.Equal(1, second.Sequence);
        Assert.True(second.IsBaseline);

        var executedOn = new List<string>();
        Device.OnExecute = (command, _) =>
        {
            lock (executedOn) { executedOn.Add("adam-1"); }
            return Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Succeeded));
        };
        _hub["adam-2"].OnExecute = (command, _) =>
        {
            lock (executedOn) { executedOn.Add("adam-2"); }
            return Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Succeeded));
        };

        var result = await _engine.ExecuteAsync(otherId, SetOutput(true), CancellationToken.None);
        Assert.Equal(CommandOutcome.Succeeded, result.Outcome);
        Assert.Equal(["adam-2"], executedOn);
        Assert.Equal([ConnectionId, otherId], _engine.ActiveConnectionIds.Order());
    }

    [Fact]
    public async Task Identity_change_restarts_with_new_baseline_and_keeps_sequence()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);
        Device.Send(Snapshot(inputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 1);

        await ApplyAsync(Definition(port: 503));
        await ConnectedAsync(2);
        Device.Send(Snapshot(inputs: [true]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 2);

        var change = _sink.OfType<PointChange>()[1];
        Assert.True(change.IsBaseline);
        Assert.Equal(2, change.Sequence);
        Assert.Equal(2, _sink.OfType<ConnectionStatusChange>().Count(s => s.State == ConnectionState.Connecting));
    }

    [Fact]
    public async Task Poll_interval_only_change_keeps_known_state()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);
        Device.Send(Snapshot(inputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 1);

        await ApplyAsync(Definition(pollInterval: TimeSpan.FromSeconds(1)));
        await ConnectedAsync(2);
        Device.Send(Snapshot(inputs: [true]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 2);

        Assert.False(_sink.OfType<PointChange>()[1].IsBaseline);
        Assert.Single(_sink.OfType<ConnectionStatusChange>(), s => s.State == ConnectionState.Connecting);
    }

    [Fact]
    public async Task Same_configuration_with_new_option_instances_does_not_restart()
    {
        await ApplyAsync(Definition(options: new Dictionary<string, string> { ["model"] = "Adam6060" }));
        await ConnectedAsync(1);

        await ApplyAsync(Definition(options: new Dictionary<string, string> { ["model"] = "Adam6060" }));
        await AdvanceAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, Device.ConnectCount);
    }

    [Fact]
    public async Task Disabled_connection_is_stopped_and_commands_fail()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);

        await ApplyAsync(Definition(enabled: false));

        Assert.Empty(_engine.ActiveConnectionIds);
        Assert.False(Device.IsAttached);
        var result = await _engine.ExecuteAsync(ConnectionId, SetOutput(true), CancellationToken.None);
        Assert.Equal(CommandOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Command_while_disconnected_fails_immediately()
    {
        Device.Reachable = false;
        await ApplyAsync(Definition());

        var result = await _engine.ExecuteAsync(ConnectionId, SetOutput(true), CancellationToken.None);

        Assert.Equal(CommandOutcome.Failed, result.Outcome);
        Assert.Empty(_sink.OfType<CommandCompleted>());
    }

    [Fact]
    public async Task Hanging_command_is_unknown_then_reconciled_with_second_snapshot()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);
        Device.Send(Snapshot(inputs: [false], outputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 2);
        Device.OnExecute = (_, ct) => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => new CommandResult(Guid.Empty, CommandOutcome.Succeeded), TaskScheduler.Default);

        var command = SetOutput(true);
        var pending = _engine.ExecuteAsync(ConnectionId, command, CancellationToken.None);
        await Eventually(() => pending.IsCompleted, advance: true);
        var result = await pending;
        Assert.Equal(CommandOutcome.Unknown, result.Outcome);

        Device.Send(Snapshot(inputs: [false], outputs: [true]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 3);
        Assert.Empty(_sink.OfType<CommandCompleted>());

        Device.Send(Snapshot(inputs: [false], outputs: [true]));
        await Eventually(() => _sink.OfType<CommandCompleted>().Count == 1);
        var completed = _sink.OfType<CommandCompleted>().Single();
        Assert.Equal(command.CommandId, completed.Result.CommandId);
        Assert.Equal(CommandOutcome.Succeeded, completed.Result.Outcome);
    }

    [Fact]
    public async Task Unknown_command_not_reconciled_in_time_stays_unknown()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);
        Device.OnExecute = (command, _) => Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Unknown, "giả"));

        var result = await _engine.ExecuteAsync(ConnectionId, SetOutput(true), CancellationToken.None);
        Assert.Equal(CommandOutcome.Unknown, result.Outcome);

        Device.Reachable = false;
        Device.Drop();
        await Eventually(() => _sink.OfType<CommandCompleted>().Count == 1, advance: true);

        var completed = _sink.OfType<CommandCompleted>().Single();
        Assert.Equal(CommandOutcome.Unknown, completed.Result.Outcome);
        Assert.True(_time.GetUtcNow() - _sink.Events[0].OccurredAt >= TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task Silent_polling_device_is_treated_as_lost_and_reconnected()
    {
        await ApplyAsync(Definition(pollInterval: TimeSpan.FromMilliseconds(300)));
        await ConnectedAsync(1);
        Device.Send(Snapshot(inputs: [false]));
        await Eventually(() => _sink.OfType<PointChange>().Count == 1);

        // Không gửi gì: quá 3 × 300 ms + 2 s → coi là mất kết nối, kết nối lại.
        await ConnectedAsync(2, advance: true);
    }

    [Fact]
    public async Task Panel_event_is_forwarded()
    {
        await ApplyAsync(Definition());
        await ConnectedAsync(1);

        var signal = new PanelEvent(1, _time.GetUtcNow(), "130", 1, 5, null, null);
        Device.Send(signal);
        await Eventually(() => _sink.OfType<PanelEventReceived>().Count == 1);

        Assert.Same(signal, _sink.OfType<PanelEventReceived>()[0].Signal);
        Assert.Equal(ConnectionId, _sink.OfType<PanelEventReceived>()[0].ConnectionId);
    }

    [Fact]
    public async Task Unknown_driver_key_does_not_crash_and_reports_disconnected()
    {
        await ApplyAsync(Definition(driverKey: "missing"));

        await Eventually(() => HasState(ConnectionState.Disconnected), advance: true);

        Assert.Contains(ConnectionId, _engine.ActiveConnectionIds);
    }

    [Fact]
    public async Task Older_configuration_version_is_ignored()
    {
        await _engine.ApplyAsync(new DeviceGatewayConfiguration(5, [Definition()]), CancellationToken.None);
        await ConnectedAsync(1);

        await _engine.ApplyAsync(new DeviceGatewayConfiguration(4, []), CancellationToken.None);

        Assert.Contains(ConnectionId, _engine.ActiveConnectionIds);
    }

    private static ConnectionDefinition Definition(
        int port = 502,
        TimeSpan? pollInterval = null,
        bool enabled = true,
        string driverKey = FakeDeviceHub.DriverKey,
        IReadOnlyDictionary<string, string>? options = null) =>
        new(ConnectionId, driverKey, new ConnectionSettings(Host, port, pollInterval ?? TimeSpan.Zero, options), [new NodeDefinition(1, "Adam6060")], enabled);

    private PointSnapshot Snapshot(bool[] inputs, bool[]? outputs = null) => new(1, _time.GetUtcNow(), inputs, outputs ?? []);

    private static SetOutputCommand SetOutput(bool on) => new(Guid.NewGuid(), 1, 0, on);

    private Task ApplyAsync(ConnectionDefinition definition) =>
        _engine.ApplyAsync(new DeviceGatewayConfiguration(++_version, [definition]), CancellationToken.None);

    private bool HasState(ConnectionState state) => _sink.OfType<ConnectionStatusChange>().Any(s => s.State == state);

    private Task ConnectedAsync(int connectCount, bool advance = false) =>
        Eventually(() => Device.ConnectCount == connectCount && Device.IsAttached, advance);

    private async Task AdvanceAsync(TimeSpan total)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < total; elapsed += TimeSpan.FromMilliseconds(500))
        {
            _time.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Delay(2);
        }
    }

    /// <summary>
    /// Chờ điều kiện đúng (tối đa 10 s thời gian thật). <paramref name="advance"/> = đẩy thời gian giả từng bước 500 ms trong lúc chờ
    /// (bước nhỏ để worker kịp đăng ký bộ hẹn giờ giữa các lần đẩy).
    /// </summary>
    private async Task Eventually(Func<bool> condition, bool advance = false)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail("Điều kiện không đạt. Sự kiện: " + string.Join(" | ", _sink.Events));
            }

            if (advance)
            {
                _time.Advance(TimeSpan.FromMilliseconds(500));
            }

            await Task.Delay(2);
        }
    }
}
