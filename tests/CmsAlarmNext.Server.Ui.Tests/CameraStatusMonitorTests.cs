using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Server.Media;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>CAM-06: bộ theo dõi trạng thái camera với VMS Pro giả và VMS Core giả (không gọi mạng).</summary>
public sealed class CameraStatusMonitorTests : IAsyncDisposable
{
    private static readonly CameraActor Actor =
        new("admin", PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.CamerasManage])]));

    private readonly VmsCoreHostTests.FakeClock _clock = new();
    private readonly ScriptedVms _vms = new();
    private readonly StubRuntime _runtime = new();
    private readonly Secrets _secrets = new();
    private readonly List<string> _log = [];
    private readonly List<string> _reports = [];
    private readonly CameraCatalogService _catalog;
    private readonly CameraStatusMonitor _monitor;

    public CameraStatusMonitorTests()
    {
        _catalog = new CameraCatalogService(new Store(), _secrets, new NoSites());
        _monitor = new CameraStatusMonitor(
            _catalog, _vms, _runtime, _log.Add, (context, ex) => _reports.Add($"{context}: {ex.Message}"), _clock, () => 0);
    }

    public async ValueTask DisposeAsync() => await _monitor.DisposeAsync();

    [Fact]
    public async Task Nothing_happens_before_the_catalog_is_loaded()
    {
        await TickAsync();

        Assert.Empty(_monitor.Statuses);
        Assert.Equal(0, _monitor.Version);
        Assert.Equal(0, _vms.StateCalls);
    }

    [Fact]
    public async Task Servers_without_an_enabled_camera_are_not_asked()
    {
        var server = await AddServerAsync();
        await TickAsync();
        Assert.Equal(0, _vms.StateCalls);

        var camera = await AddVmsCameraAsync(server, _vms.Add(VmsChannelState.Recording));
        await TickAsync();
        Assert.Equal(1, _vms.StateCalls);

        await _catalog.UpdateCamerasAsync([camera], new CameraPatch(Enabled: false), Actor, default);
        await AdvanceAsync(TimeSpan.FromMinutes(5));
        Assert.Equal(1, _vms.StateCalls);
        Assert.Equal(CameraStatus.Disabled, _monitor.Statuses[camera]);
    }

    [Fact]
    public async Task Server_is_asked_every_fifteen_seconds_and_never_as_user_action()
    {
        await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        await TickAsync();
        for (var i = 0; i < 7; i++)
        {
            await AdvanceAsync(TimeSpan.FromSeconds(2));
        }

        Assert.Equal(1, _vms.StateCalls);   // 14 s
        await AdvanceAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(2, _vms.StateCalls);
        Assert.Equal(1, _vms.ListCalls);    // danh sách kênh chỉ lần đầu
        Assert.All(_vms.UserInitiated, Assert.False);
    }

    [Fact]
    public async Task A_slow_server_is_not_asked_twice_at_once()
    {
        var camera = await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        var gate = _vms.Hold = new TaskCompletionSource();
        await _monitor.TickAsync(default);
        await WaitForFirstCallAsync();
        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(15));
            await _monitor.TickAsync(default);
        }

        Assert.Equal(1, _vms.StateCalls);
        Assert.Equal(CameraStatus.NotChecked, _monitor.Statuses[camera]);
        _vms.Hold = null;
        gate.SetResult();
        await SettleAsync();
        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[camera].State);
    }

    [Fact]
    public async Task Errors_back_off_to_a_minute_are_logged_once_and_recover()
    {
        var camera = await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        _vms.StatesError = VmsProError.Unreachable;
        await TickAsync();
        Assert.Equal((CameraConnectionState.Unknown, CameraStatusReason.VmsUnreachable), (_monitor.Statuses[camera].State, _monitor.Statuses[camera].Reason));

        foreach (var wait in new[] { 30, 60, 60 })
        {
            var calls = _vms.StateCalls;
            await AdvanceAsync(TimeSpan.FromSeconds(wait - 1));
            Assert.Equal(calls, _vms.StateCalls);
            await AdvanceAsync(TimeSpan.FromSeconds(1));
            Assert.Equal(calls + 1, _vms.StateCalls);
        }

        Assert.Single(_reports);
        Assert.DoesNotContain("mk-vms", _reports[0], StringComparison.Ordinal);

        _vms.StatesError = null;
        await AdvanceAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[camera].State);
        Assert.Contains("đã trả lời lại", Assert.Single(_log), StringComparison.Ordinal);
        var after = _vms.StateCalls;
        await AdvanceAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(after + 1, _vms.StateCalls);
    }

    [Fact]
    public async Task Camera_lost_on_vms_is_reported_after_two_answers_with_one_list()
    {
        var channel = _vms.Add(VmsChannelState.Recording);
        var camera = await AddVmsCameraAsync(await AddServerAsync(), channel);
        await TickAsync();
        await AdvanceAsync(TimeSpan.FromSeconds(60));
        var version = _monitor.Version;
        _vms.States[channel] = VmsChannelState.Offline;

        await AdvanceAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[camera].State);
        Assert.Equal(version, _monitor.Version);   // chưa đổi ⇒ giao diện không vẽ lại
        await AdvanceAsync(TimeSpan.FromSeconds(15));
        Assert.Equal((CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline), (_monitor.Statuses[camera].State, _monitor.Statuses[camera].Reason));
        Assert.Equal(version + 1, _monitor.Version);
        Assert.Equal(2, _vms.ListCalls);

        for (var i = 0; i < 5; i++)
        {
            await AdvanceAsync(TimeSpan.FromSeconds(15));
        }

        Assert.Equal(2, _vms.ListCalls);
        Assert.Equal(version + 1, _monitor.Version);
    }

    [Fact]
    public async Task Failing_channel_list_keeps_states_but_never_concludes_a_loss()
    {
        var channel = _vms.Add(VmsChannelState.Recording);
        var camera = await AddVmsCameraAsync(await AddServerAsync(), channel);
        _vms.ListError = VmsProError.Rejected;
        await TickAsync();
        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[camera].State);

        _vms.States[channel] = VmsChannelState.Offline;
        for (var i = 0; i < 8; i++)
        {
            await AdvanceAsync(TimeSpan.FromSeconds(15));
        }

        Assert.Equal((CameraConnectionState.Unknown, CameraStatusReason.VmsRejected), (_monitor.Statuses[camera].State, _monitor.Statuses[camera].Reason));
        Assert.Single(_reports);   // không ghi mỗi lần thử
    }

    [Fact]
    public async Task Editing_the_server_asks_again_at_once_with_the_new_password()
    {
        var server = await AddServerAsync();
        var camera = await AddVmsCameraAsync(server, _vms.Add(VmsChannelState.Recording));
        _vms.StatesError = VmsProError.LoginRefused;
        await TickAsync();
        Assert.Equal("mk-vms", _vms.LastPassword);

        _vms.StatesError = null;
        await _catalog.SaveVmsServerAsync(server, 1, Draft(), SecretChange.Set("mới"), Actor, default);
        await TickAsync();

        Assert.Equal((2, "mới"), (_vms.StateCalls, _vms.LastPassword));
        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[camera].State);
    }

    [Fact]
    public async Task Answer_that_arrives_after_the_server_was_edited_is_dropped()
    {
        var server = await AddServerAsync();
        var camera = await AddVmsCameraAsync(server, _vms.Add(VmsChannelState.Recording));
        var slow = _vms.Hold = new TaskCompletionSource();
        await _monitor.TickAsync(default);
        await WaitForFirstCallAsync();

        _vms.Hold = null;
        _vms.StatesError = VmsProError.Busy;
        await _catalog.SaveVmsServerAsync(server, 1, Draft() with { Name = "VMS mới" }, SecretChange.Set("mới"), Actor, default);
        await _monitor.TickAsync(default);
        await WaitAsync(() => _vms.StateCalls == 2);
        slow.SetResult();   // câu trả lời của cấu hình cũ
        await SettleAsync();

        Assert.Equal(CameraStatusReason.VmsBusy, _monitor.Statuses[camera].Reason);
    }

    [Fact]
    public async Task Unreadable_server_password_is_unknown_and_not_sent()
    {
        var camera = await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        _secrets.Broken = true;
        await TickAsync();
        await AdvanceAsync(TimeSpan.FromSeconds(40));

        Assert.Equal((CameraConnectionState.Unknown, CameraStatusReason.VmsPasswordMissing), (_monitor.Statuses[camera].State, _monitor.Statuses[camera].Reason));
        Assert.Equal(0, _vms.StateCalls);
        Assert.Single(_log);
    }

    [Fact]
    public async Task Unexpected_errors_do_not_stop_the_monitor()
    {
        var camera = await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        _vms.Crash = new InvalidOperationException("lỗi bất ngờ");
        await TickAsync();
        Assert.Equal(CameraConnectionState.Unknown, _monitor.Statuses[camera].State);
        Assert.Single(_reports);

        _vms.Crash = null;
        await AdvanceAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[camera].State);
    }

    [Fact]
    public async Task Two_servers_fail_independently()
    {
        var good = await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        var other = (await _catalog.SaveVmsServerAsync(null, 0, Draft() with { Host = "10.1.1.2" }, SecretChange.Set("x"), Actor, default)).Ids[0];
        var bad = await AddVmsCameraAsync(other, _vms.Add(VmsChannelState.Recording));
        _vms.BrokenHost = "10.1.1.2";
        await TickAsync();

        Assert.Equal(CameraConnectionState.Connected, _monitor.Statuses[good].State);
        Assert.Equal(CameraStatusReason.VmsUnreachable, _monitor.Statuses[bad].Reason);
    }

    [Fact]
    public async Task Direct_cameras_follow_the_core_snapshot()
    {
        await LoadAsync();
        var camera = (await _catalog.SaveCameraAsync(null, 0,
            new CameraDraft("Cổng", CameraType.Hikvision, new VendorConnection("10.0.0.1", 554, 1), "admin", null, true, ""), SecretChange.Keep, Actor, default)).Ids[0];
        await TickAsync();
        Assert.Equal(CameraStatusReason.CoreNotRunning, _monitor.Statuses[camera].Reason);

        var running = new VmsCoreStatus(VmsCoreState.Running, null, 8554, 1, null);
        var name = CoreStreamName.Of(camera);
        _runtime.Core = running;
        _runtime.Streams = new DirectStreamSnapshot(
            running, _clock.GetUtcNow(), 1,
            new Dictionary<string, VmsCoreStream> { [name] = new(name, "H264", 1280, 720, true) },
            new Dictionary<Guid, DirectStreamView> { [camera] = new(camera, 1, DirectStreamPhase.Registered, null, _clock.GetUtcNow()) });
        await TickAsync();

        Assert.Equal(new CameraStatus(CameraConnectionState.Connected, Codec: "H264", Width: 1280, Height: 720), _monitor.Statuses[camera]);
        Assert.Equal(0, _vms.StateCalls);
    }

    [Fact]
    public async Task Dispose_cancels_a_running_question_before_the_vms_client_is_closed()
    {
        await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        _vms.Hold = new TaskCompletionSource();
        var catalog = new CameraCatalog(_catalog, _vms, _runtime, _monitor, "cmsnext", (_, _, _) => Task.CompletedTask, new RecordingErrorReporter(), _clock);
        await _monitor.TickAsync(default);
        await WaitForFirstCallAsync();

        await catalog.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(_vms.Disposed);
        Assert.Equal(0, _vms.InFlightAtDispose);   // ngừng theo dõi xong mới đóng (đăng xuất) VMS Pro
        Assert.False(_vms.CalledAfterDispose);
        Assert.Empty(_reports);
    }

    [Fact]
    public async Task Background_loop_publishes_on_its_own()
    {
        var camera = await AddVmsCameraAsync(await AddServerAsync(), _vms.Add(VmsChannelState.Recording));
        await using var monitor = new CameraStatusMonitor(_catalog, _vms, _runtime, _log.Add, (c, e) => _reports.Add(c + e.Message), new FastClock(), () => 0);
        monitor.Start();
        for (var i = 0; i < 500 && !(monitor.Statuses.TryGetValue(camera, out var s) && s.State == CameraConnectionState.Connected); i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(CameraConnectionState.Connected, monitor.Statuses[camera].State);
        Assert.Empty(_reports);
    }

    private static VmsServerDraft Draft() => new("VMS", "10.1.1.1", 10243, "cms");

    private async Task LoadAsync()
    {
        if (!_catalog.IsLoaded)
        {
            await _catalog.ReloadAsync(default);
        }
    }

    private async Task<Guid> AddServerAsync()
    {
        await LoadAsync();
        return (await _catalog.SaveVmsServerAsync(null, 0, Draft(), SecretChange.Set("mk-vms"), Actor, default)).Ids[0];
    }

    private async Task<Guid> AddVmsCameraAsync(Guid server, Guid channel) =>
        (await _catalog.SaveCameraAsync(
            null, 0, new CameraDraft("Kênh", CameraType.VmsPro, new VmsProConnection(server, channel), "", null, true, ""), SecretChange.Keep, Actor, default)).Ids[0];

    /// <summary>Một nhịp: hỏi (nếu tới hạn), chờ trả lời, rồi nhịp nữa để công bố.</summary>
    private async Task TickAsync()
    {
        await _monitor.TickAsync(default);
        await SettleAsync();
    }

    /// <summary>Lần hỏi chạy trên thread pool: chờ nó bắt đầu thật rồi mới đổi kịch bản.</summary>
    private Task WaitForFirstCallAsync() => WaitAsync(() => _vms.StateCalls == 1);

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private async Task SettleAsync()
    {
        await _monitor.DrainAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await _monitor.TickAsync(default);
    }

    private async Task AdvanceAsync(TimeSpan by)
    {
        _clock.Advance(by);
        await TickAsync();
    }

    private sealed class ScriptedVms : IVmsProApi, IAsyncDisposable
    {
        private int _stateCalls;
        private int _inFlight;

        public Dictionary<Guid, VmsChannelState> States { get; } = [];

        public VmsProError? StatesError { get; set; }

        public VmsProError? ListError { get; set; }

        public Exception? Crash { get; set; }

        public string? BrokenHost { get; set; }

        public TaskCompletionSource? Hold { get; set; }

        public int StateCalls => Volatile.Read(ref _stateCalls);

        public int ListCalls { get; private set; }

        public string? LastPassword { get; private set; }

        public List<bool> UserInitiated { get; } = [];

        public bool Disposed { get; private set; }

        public int InFlightAtDispose { get; private set; }

        public bool CalledAfterDispose { get; private set; }

        public Guid Add(VmsChannelState state)
        {
            var id = Guid.NewGuid();
            States[id] = state;
            return id;
        }

        public async Task<IReadOnlyDictionary<Guid, VmsChannelState>> GetStatesAsync(
            VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
        {
            CalledAfterDispose |= Disposed;
            LastPassword = credential.Password;
            lock (UserInitiated)
            {
                UserInitiated.Add(userInitiated);
            }

            var hold = Hold;
            Interlocked.Increment(ref _stateCalls);
            if (hold is not null)
            {
                Interlocked.Increment(ref _inFlight);
                try
                {
                    await hold.Task.WaitAsync(cancellationToken);
                }
                finally
                {
                    Interlocked.Decrement(ref _inFlight);
                }
            }

            if (Crash is { } crash)
            {
                throw crash;
            }

            if (credential.Host == BrokenHost)
            {
                throw new VmsProException(VmsProError.Unreachable, "không kết nối được");
            }

            return StatesError is { } error && hold is null
                ? throw new VmsProException(error, $"VMS {credential.Host}: {error}")
                : new Dictionary<Guid, VmsChannelState>(States);
        }

        public Task<IReadOnlyList<VmsProChannel>> GetChannelsAsync(VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
        {
            CalledAfterDispose |= Disposed;
            ListCalls++;
            lock (UserInitiated)
            {
                UserInitiated.Add(userInitiated);
            }

            return ListError is { } error
                ? Task.FromException<IReadOnlyList<VmsProChannel>>(new VmsProException(error, "danh sách lỗi"))
                : Task.FromResult<IReadOnlyList<VmsProChannel>>([.. States.Select(s => new VmsProChannel(s.Key, "Kênh", "10.2.0.1", "H264", "H264", true, false, false, s.Value))]);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            InFlightAtDispose = Volatile.Read(ref _inFlight);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class StubRuntime : IDirectCameraRuntime
    {
        public VmsCoreStatus Core { get; set; } = VmsCoreStatus.Stopped;

        public DirectStreamSnapshot Streams { get; set; } = DirectStreamSnapshot.Empty;

        public MediaConfig Config => new(0);

        public void Start()
        {
        }

        public Task<DirectTestResult> TestAsync(CameraDraft draft, string? password, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void SaveRtspPort(int port) => throw new NotSupportedException();

        public void RestartCore() => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Store : ICameraStore
    {
        public string Name => "bộ nhớ";

        public Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(CameraCatalogState.Empty);

        public Task<CameraProblem?> SaveAsync(
            CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken) =>
            Task.FromResult<CameraProblem?>(null);
    }

    private sealed class Secrets : ISecretProtector
    {
        public bool Broken { get; set; }

        public string Protect(string plainText) => "enc:" + plainText;

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            plainText = Broken ? string.Empty : protectedText[4..];
            return !Broken;
        }
    }

    private sealed class NoSites : ISiteDirectory
    {
        public bool? Exists(Guid siteId) => null;
    }

    /// <summary>Hẹn giờ nhanh: nhịp 2 s thành 10 ms.</summary>
    private sealed class FastClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10));
    }
}
