using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;
using CmsAlarmNext.DeviceGateway.Drivers.Adam;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.DeviceGateway;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Ui.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace CmsAlarmNext.Server.Ui.Tests.DeviceGateway;

/// <summary>
/// DG-02: Device Gateway chạy trong Server — cấu hình từ danh mục thiết bị (chế độ CSDL, nơi lưu giả), trạng thái sống lên danh mục.
/// Driver giả đăng ký dưới khoá <c>adam60xx</c>: không mở cổng mạng, không cần thiết bị / PostgreSQL.
/// </summary>
public sealed class DeviceGatewayServerTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid DeviceId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    // ───────────── Mapper

    [Fact]
    public void Mapper_turns_adam_device_into_connection_with_unit_and_poll_interval()
    {
        var device = Device(DeviceId, "192.168.0.168", unitId: 3, pollMs: 250);

        var result = DeviceGatewayConfigurationMapper.Map(7, [device]);

        var connection = Assert.Single(result.Configuration.Connections);
        Assert.Equal(7, result.Configuration.Version);
        Assert.Equal(DeviceId, connection.ConnectionId);
        Assert.Equal(AdamDriverInfo.DriverKey, connection.DriverKey);
        Assert.Equal("192.168.0.168", connection.Settings.Host);
        Assert.Equal(502, connection.Settings.Port);
        Assert.Equal(TimeSpan.FromMilliseconds(250), connection.Settings.PollInterval);
        Assert.Equal("Adam6060", connection.Settings.Options!["model"]);
        Assert.Equal("3", connection.Settings.Options["unitId"]);
        Assert.Equal("3", connection.Settings.Options["nodeId"]);
        Assert.Equal(3, Assert.Single(connection.Nodes).NodeId);
        Assert.True(connection.Enabled);
        Assert.Empty(result.Unsupported);
    }

    [Fact]
    public void Mapper_skips_deleted_keeps_disabled_as_disabled_and_reports_unknown_profile()
    {
        var deleted = Device(Guid.NewGuid(), "10.0.0.1") with { Deleted = true };
        var disabled = Device(Guid.NewGuid(), "10.0.0.2", enabled: false);
        var unknown = Device(Guid.NewGuid(), "10.0.0.3", profile: "VHB-01");

        var result = DeviceGatewayConfigurationMapper.Map(1, [deleted, disabled, unknown]);

        var connection = Assert.Single(result.Configuration.Connections);
        Assert.Equal(disabled.Id, connection.ConnectionId);
        Assert.False(connection.Enabled);
        Assert.Equal(unknown.Id, Assert.Single(result.Unsupported).Id);
    }

    // ───────────── Kho trạng thái sống

    [Fact]
    public async Task Live_store_hides_values_while_disconnected_and_restores_them_on_reconnect()
    {
        var live = new DeviceLiveStore();
        await live.PublishAsync(Status(ConnectionState.Connecting), default);
        await live.PublishAsync(Status(ConnectionState.Connected), default);
        await live.PublishAsync(Point(PointKind.Input, 0, null, true), default);
        Assert.Equal((true, At), Value(live, ChannelKind.DigitalInput, 0));

        await live.PublishAsync(Status(ConnectionState.Disconnected, "hết giờ"), default);
        Assert.Equal(DeviceConnectionState.Disconnected, live.Get(DeviceId)!.State);
        Assert.Equal("hết giờ", live.Get(DeviceId)!.LastError);
        Assert.Equal((null, null), Value(live, ChannelKind.DigitalInput, 0));

        // KB-08: kết nối lại không có đọc nền — kênh không đổi vẫn phải hiện lại giá trị đã biết
        await live.PublishAsync(Status(ConnectionState.Connected), default);
        Assert.Equal((true, At), Value(live, ChannelKind.DigitalInput, 0));
    }

    [Fact]
    public async Task Connecting_again_after_definition_change_drops_old_values_and_is_unknown_not_disconnected()
    {
        var live = new DeviceLiveStore();
        await live.PublishAsync(Status(ConnectionState.Connected), default);
        await live.PublishAsync(Point(PointKind.Output, 2, null, true), default);
        var before = live.Version;

        await live.PublishAsync(Status(ConnectionState.Connecting), default);

        var snapshot = live.Get(DeviceId)!;
        Assert.Equal(DeviceConnectionState.Unknown, snapshot.State);
        Assert.Empty(snapshot.Points);
        Assert.True(live.Version > before);
    }

    // ───────────── Danh mục phủ trạng thái sống

    [Fact]
    public async Task Catalog_overlays_live_state_on_enabled_devices_and_channels_added_later()
    {
        var disabledId = Guid.NewGuid();
        using var catalog = await LoadedCatalogAsync(
            [Device(DeviceId, "192.168.0.168"), Device(disabledId, "192.168.0.169", enabled: false)],
            [Channel(DeviceId, ChannelKind.DigitalInput, 0)]);
        var live = new DeviceLiveStore();
        catalog.LiveStore = live;
        var version = catalog.LiveVersion;

        await live.PublishAsync(Status(ConnectionState.Connected), default);
        await live.PublishAsync(Point(PointKind.Input, 0, null, true), default);
        await live.PublishAsync(Point(PointKind.Input, 1, null, false), default);
        await live.PublishAsync(Status(ConnectionState.Disconnected, "x", disabledId), default);

        Assert.True(catalog.LiveVersion > version);
        var device = catalog.GetDevices().Single(d => d.Id == DeviceId);
        Assert.Equal(DeviceConnectionState.Connected, device.State);
        Assert.Equal(At, device.LastReadAt);
        // Thiết bị đã tắt khi đang báo mất kết nối: hiện "Đã tắt", không đếm là mất kết nối
        Assert.Equal(DeviceConnectionState.Disabled, catalog.GetDevices().Single(d => d.Id == disabledId).State);
        Assert.True(Assert.Single(catalog.GetChannels()).Value);

        var summary = catalog.GetSummary();
        Assert.Equal(1, summary.Connected);
        Assert.Equal(0, summary.Disconnected);

        // Kênh DI1 thêm sau: giá trị Device Gateway đã biết hiện ngay
        var added = await catalog.AddChannelsAsync(
            [new ChannelDraft(DeviceId, ChannelKind.DigitalInput, 1, "DI1", ContactType.NormallyOpen)], DeviceStoreCatalogTests.Manager, default);
        Assert.True(added.Succeeded);
        Assert.False(catalog.GetChannels().Single(c => c.Index == 1).Value);
    }

    [Fact]
    public async Task Test_connection_reports_live_state_of_saved_device_without_opening_a_socket()
    {
        using var catalog = await LoadedCatalogAsync([Device(DeviceId, "192.168.0.168")], []);
        var draft = Device(DeviceId, "192.168.0.168").Settings;

        Assert.Equal(ConnectionTestOutcome.Unknown, (await catalog.TestConnectionAsync(draft, default)).Outcome);

        var live = new DeviceLiveStore();
        catalog.LiveStore = live;
        Assert.Equal(ConnectionTestOutcome.Unknown, (await catalog.TestConnectionAsync(draft, default)).Outcome);

        await live.PublishAsync(Status(ConnectionState.Connected), default);
        Assert.Equal(ConnectionTestOutcome.Succeeded, (await catalog.TestConnectionAsync(draft, default)).Outcome);

        await live.PublishAsync(Status(ConnectionState.Disconnected, "từ chối kết nối"), default);
        var failed = await catalog.TestConnectionAsync(draft, default);
        Assert.Equal(ConnectionTestOutcome.Failed, failed.Outcome);
        Assert.Contains("từ chối kết nối", failed.Detail, StringComparison.Ordinal);

        // Địa chỉ chưa lưu: không kiểm được — "không rõ", không phải thất bại
        var unsaved = await catalog.TestConnectionAsync(draft with { Host = "192.168.0.200" }, default);
        Assert.Equal(ConnectionTestOutcome.Unknown, unsaved.Outcome);
    }

    // ───────────── Nguồn cấu hình

    [Fact]
    public async Task Configuration_source_waits_for_catalog_load_then_publishes_on_each_version_change()
    {
        var store = new MemoryDeviceStore(new DeviceCatalogState([], [Device(DeviceId, "192.168.0.168")], []));
        using var catalog = NewCatalog(store);
        var source = new CatalogConfigurationSource(catalog, () => catalog.IsLoaded, NullLogger.Instance, pollInterval: TimeSpan.FromMilliseconds(10));
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var watch = source.WatchAsync(cancel.Token).GetAsyncEnumerator(cancel.Token);

        var first = watch.MoveNextAsync().AsTask();
        await Task.Delay(100);
        Assert.False(first.IsCompleted);   // danh mục chưa nạp: không phát cấu hình rỗng

        await catalog.ReloadAsync(default);
        Assert.True(await first);
        Assert.Equal(DeviceId, Assert.Single(watch.Current.Connections).ConnectionId);
        var version = watch.Current.Version;

        var saved = await catalog.SaveAsync(DeviceId, 1, Device(DeviceId, "192.168.0.170").Settings, DeviceStoreCatalogTests.Manager, default);
        Assert.True(saved.Succeeded);
        Assert.True(await watch.MoveNextAsync());
        Assert.True(watch.Current.Version > version);
        Assert.Equal("192.168.0.170", Assert.Single(watch.Current.Connections).Settings.Host);
    }

    // ───────────── Đầu–cuối: runtime + driver giả

    [Fact]
    public async Task Runtime_connects_catalog_device_and_driver_changes_reach_catalog_channels()
    {
        using var catalog = await LoadedCatalogAsync(
            [Device(DeviceId, "192.168.0.168")], [Channel(DeviceId, ChannelKind.DigitalInput, 0), Channel(DeviceId, ChannelKind.DigitalOutput, 0)]);
        var live = new DeviceLiveStore();
        catalog.LiveStore = live;
        var driver = new FakeAdamDriver();
        var errors = new RecordingErrorReporter();
        await using var runtime = NewRuntime(catalog, live, errors, () => driver);

        runtime.Start();
        await Eventually(() => driver.Connected);
        Assert.Equal("192.168.0.168", driver.Settings!.Host);

        driver.Send(new PointSnapshot(1, At, [false, true], [true]));
        await Eventually(() => catalog.GetDevices()[0].State == DeviceConnectionState.Connected
                               && catalog.GetChannels().All(c => c.Value is not null));
        Assert.False(catalog.GetChannels().Single(c => c.Kind == ChannelKind.DigitalInput).Value);
        Assert.True(catalog.GetChannels().Single(c => c.Kind == ChannelKind.DigitalOutput).Value);

        driver.Send(new PointSnapshot(1, At.AddSeconds(1), [true, true], [true]));
        await Eventually(() => catalog.GetChannels().Single(c => c.Kind == ChannelKind.DigitalInput).Value == true);
        Assert.Equal(HealthState.Ok, runtime.GetHealth());
        Assert.Empty(errors.Reports);
    }

    [Fact]
    public async Task Runtime_stops_within_shutdown_timeout_even_when_driver_hangs()
    {
        using var catalog = await LoadedCatalogAsync([Device(DeviceId, "192.168.0.168")], []);
        var live = new DeviceLiveStore();
        var driver = new FakeAdamDriver { IgnoreCancellation = true };
        var runtime = NewRuntime(catalog, live, new RecordingErrorReporter(), () => driver);
        runtime.Start();
        await Eventually(() => driver.Connected);

        var stopwatch = Stopwatch.StartNew();
        await runtime.DisposeAsync();

        Assert.True(stopwatch.Elapsed < DeviceGatewayRuntime.ShutdownTimeout + TimeSpan.FromSeconds(2), $"Dừng mất {stopwatch.Elapsed}");
        Assert.NotEqual(HealthState.Ok, runtime.GetHealth());
    }

    // ───────────── Dựng trong môi trường giao diện

    [Fact]
    public void Environment_runs_device_gateway_only_in_database_mode()
    {
        using var temp = new TempDirectory();
        using (var sample = DemoEnvironment.Create(preferencesPath: temp.File("a.json"), startBackgroundLog: false, deviceGateway: true))
        {
            Assert.Null(sample.DeviceGateway);
        }

        using (var off = DemoEnvironment.Create(
                   preferencesPath: temp.File("b.json"), startBackgroundLog: false, deviceStore: new MemoryDeviceStore(DeviceCatalogState.Empty), deviceGateway: false))
        {
            Assert.Null(off.DeviceGateway);
            Assert.Equal(HealthState.Off, GatewayRole(off));
        }

        using var on = DemoEnvironment.Create(
            preferencesPath: temp.File("c.json"), startBackgroundLog: false, deviceStore: new MemoryDeviceStore(DeviceCatalogState.Empty), deviceGateway: true);
        Assert.NotNull(on.DeviceGateway);
        Assert.Same(on.DeviceGateway!.Live, on.DeviceCatalog.LiveStore);
        Assert.Equal(HealthState.Off, GatewayRole(on));   // chưa Start
        Assert.DoesNotContain(on.Services.Logs.GetSince(0), e => e.Category == UiLogLoggerFactory.Category);
    }

    [Fact]
    public void Ui_logger_writes_device_gateway_category_and_drops_debug()
    {
        var written = new List<(UiLogLevel Level, string Category, string Message)>();
        using var factory = new UiLogLoggerFactory((level, category, message) => written.Add((level, category, message)));
        var logger = factory.CreateLogger("x");

        Microsoft.Extensions.Logging.LoggerExtensions.LogDebug(logger, "bỏ");
        Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(logger, new IOException("cáp"), "Kết nối {Id}: mất", 5);

        var entry = Assert.Single(written);
        Assert.Equal(UiLogLevel.Warning, entry.Level);
        Assert.Equal("DeviceGateway", entry.Category);
        Assert.Equal("Kết nối 5: mất — IOException: cáp", entry.Message);
    }

    // ───────────── Hỗ trợ

    private static HealthState GatewayRole(DemoEnvironment environment) =>
        environment.Services.Status.GetSnapshot().Roles.Single(r => r.Role == ServerRole.DeviceGateway).State;

    private static DeviceGatewayRuntime NewRuntime(DemoDeviceCatalog catalog, DeviceLiveStore live, IUiErrorReporter errors, Func<IDeviceDriver> driver)
    {
        var registry = new DriverRegistry();
        registry.Register(AdamDriverInfo.DriverKey, driver);
        var options = new DeviceGatewayOptions { StartupJitter = TimeSpan.Zero, ConnectSpacing = TimeSpan.Zero, StopTimeout = TimeSpan.FromSeconds(1) };
        return new DeviceGatewayRuntime(
            catalog, () => catalog.IsLoaded, live, NullLoggerFactory.Instance, errors, registry, options, configurationPollInterval: TimeSpan.FromMilliseconds(10));
    }

    private static DemoDeviceCatalog NewCatalog(IDeviceStore store) =>
        new(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), store, new RecordingErrorReporter());

    private static async Task<DemoDeviceCatalog> LoadedCatalogAsync(IReadOnlyList<DeviceRecord> devices, IReadOnlyList<ChannelRecord> channels)
    {
        var catalog = NewCatalog(new MemoryDeviceStore(new DeviceCatalogState([], devices, channels)));
        await catalog.ReloadAsync(default);
        return catalog;
    }

    private static DeviceRecord Device(Guid id, string host, int unitId = 1, int pollMs = 300, bool enabled = true, string profile = "ADAM-6060") =>
        new(id, 1, new DeviceDraft("TB " + host, profile, host, 502, unitId, null, enabled, pollMs, string.Empty), false,
            enabled ? DeviceConnectionState.Unknown : DeviceConnectionState.Disabled, null);

    private static ChannelRecord Channel(Guid deviceId, ChannelKind kind, int index) =>
        new(deviceId, kind, index, $"{kind}{index}", ContactType.NormallyOpen, null, null);

    private static ConnectionStatusChange Status(ConnectionState state, string? detail = null, Guid? id = null) =>
        new(id ?? DeviceId, null, state, At, detail);

    private static PointChange Point(PointKind kind, int index, bool? oldValue, bool newValue) =>
        new(DeviceId, 1, kind, index, oldValue, newValue, 1, At);

    private static (bool? Value, DateTimeOffset? ChangedAt) Value(DeviceLiveStore live, ChannelKind kind, int index) =>
        live.Get(DeviceId)!.Channel(kind, index);

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Điều kiện không đạt trong 10 s");
            await Task.Delay(10);
        }
    }

    /// <summary>Nơi lưu giả: nạp trạng thái cho trước, lưu luôn thành công.</summary>
    private sealed class MemoryDeviceStore(DeviceCatalogState state) : IDeviceStore
    {
        public string Name => "memory";

        public Task<DeviceCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(state);

        public Task<DeviceProblem?> SaveAsync(DeviceChangeSet changes, string actorLogin, IReadOnlyList<DeviceAuditEntry> audit,
            CancellationToken cancellationToken) => Task.FromResult<DeviceProblem?>(null);
    }

    /// <summary>Driver ADAM giả: test đẩy ảnh chụp; <see cref="IgnoreCancellation"/> = treo không nhả khi bị huỷ.</summary>
    private sealed class FakeAdamDriver : IDeviceDriver
    {
        private readonly Channel<DriverSignal> _signals = System.Threading.Channels.Channel.CreateUnbounded<DriverSignal>();

        public bool IgnoreCancellation { get; init; }

        public ConnectionSettings? Settings { get; private set; }

        public bool Connected { get; private set; }

        public string DriverKey => AdamDriverInfo.DriverKey;

        public bool IsConnected => Connected;

        public void Send(DriverSignal signal) => _signals.Writer.TryWrite(signal);

        public Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
        {
            Settings = settings;
            Connected = true;
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<DriverSignal> ReadSignalsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var token = IgnoreCancellation ? CancellationToken.None : cancellationToken;
            while (await _signals.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                while (_signals.Reader.TryRead(out var signal))
                {
                    yield return signal;
                }
            }
        }

        public Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken cancellationToken) =>
            Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Succeeded));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
