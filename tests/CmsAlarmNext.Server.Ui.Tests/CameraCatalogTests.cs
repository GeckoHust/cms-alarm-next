using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Media;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>CAM-05: cầu nối giao diện ↔ lõi camera (quyền, đệm danh sách kênh, kiểm tra kết nối, VMS Core, nạp danh mục) với VMS Pro giả và VMS Core giả.</summary>
public sealed class CameraCatalogTests : IAsyncDisposable
{
    private static readonly AdminUser Admin = User("admin", Permissions.CamerasManage);
    private static readonly AdminUser DeviceUser = User("kt", Permissions.DevicesManage);

    private readonly VmsCoreHostTests.FakeClock _clock = new();
    private readonly FakeStore _store = new();
    private readonly FakeVms _vms = new();
    private readonly FakeRuntime _runtime = new();
    private readonly RecordingErrorReporter _errors = new();
    private readonly List<(string Login, CameraAuditEntry Entry)> _audit = [];
    private readonly CameraCatalogService _service;
    private readonly CameraCatalog _catalog;

    public CameraCatalogTests()
    {
        _service = new CameraCatalogService(_store, new PlainSecrets(), new NoSites());
        _catalog = NewCatalog(_runtime);
    }

    public async ValueTask DisposeAsync() => await _catalog.DisposeAsync();

    [Fact]
    public async Task Every_action_that_uses_saved_passwords_needs_the_permission()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        var draft = Direct("10.0.0.1");

        Assert.Equal(CameraIssue.PermissionDenied, (await _catalog.GetVmsChannelsAsync(server, false, DeviceUser, default)).Problem?.Issue);
        Assert.Equal(CameraIssue.PermissionDenied, (await _catalog.TestVmsServerAsync(server, ServerDraft(), SecretChange.Keep, DeviceUser, default)).Problem?.Issue);
        Assert.Equal(CameraIssue.PermissionDenied, (await _catalog.TestCameraAsync(null, draft, SecretChange.Set("x"), DeviceUser, default)).Problem?.Issue);
        Assert.Equal(CameraIssue.PermissionDenied, Only(await _catalog.SetCoreRtspPortAsync(8600, DeviceUser, default)));
        Assert.Equal(CameraIssue.PermissionDenied, Only(await _catalog.RestartCoreAsync(DeviceUser, default)));
        Assert.Equal(CameraIssue.PermissionDenied, Only(await _catalog.SaveCameraAsync(null, 0, draft, SecretChange.Keep, DeviceUser, default)));
        Assert.Equal(0, _vms.Calls);
        Assert.Empty(_runtime.Tests);
        Assert.Null(_runtime.SavedPort);
        Assert.Equal(0, _runtime.Restarts);
    }

    [Fact]
    public async Task Channel_list_is_reused_for_a_minute_and_follows_catalog_changes()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        var channel = _vms.AddChannel("Cổng", "10.1.0.1");

        var first = await _catalog.GetVmsChannelsAsync(server, false, Admin, default);
        await _catalog.SaveCameraAsync(null, 0, VmsCamera(server, channel), SecretChange.Keep, Admin, default);
        var second = await _catalog.GetVmsChannelsAsync(server, false, Admin, default);
        Assert.Equal(1, _vms.Calls);
        Assert.Equal(VmsChannelAvailability.New, Assert.Single(first.Choices).Availability);
        Assert.Equal(VmsChannelAvailability.Added, Assert.Single(second.Choices).Availability);

        await _catalog.GetVmsChannelsAsync(server, true, Admin, default);
        Assert.Equal(2, _vms.Calls);
        _clock.Advance(CameraCatalog.ChannelCacheTime + TimeSpan.FromSeconds(1));
        await _catalog.GetVmsChannelsAsync(server, false, Admin, default);
        Assert.Equal(3, _vms.Calls);

        // Sửa máy chủ (đổi mật khẩu) ⇒ không dùng kết quả của tài khoản cũ
        await _catalog.SaveVmsServerAsync(server, 1, ServerDraft(), SecretChange.Set("mới"), Admin, default);
        await _catalog.GetVmsChannelsAsync(server, false, Admin, default);
        Assert.Equal(4, _vms.Calls);
        Assert.Equal("mới", _vms.LastPassword);
        Assert.All(_vms.UserInitiated, Assert.True);
    }

    [Fact]
    public async Task Vms_errors_are_reported_and_never_look_like_an_empty_server()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        _vms.Error = VmsProError.LoginRefused;

        var list = await _catalog.GetVmsChannelsAsync(server, false, Admin, default);
        var test = await _catalog.TestVmsServerAsync(server, ServerDraft(), SecretChange.Keep, Admin, default);

        Assert.False(list.Succeeded);
        Assert.Equal(CameraStatusReason.VmsLoginRefused, list.Error);
        Assert.Equal((0, CameraStatusReason.VmsLoginRefused), (test.Channels, test.Error));
        Assert.Equal(2, _errors.Reports.Count);
        Assert.DoesNotContain(_errors.Reports, r => (r.Context + r.Exception).Contains("mk-vms", StringComparison.Ordinal));

        // Lỗi không được đệm: gọi lại là hỏi VMS lần nữa
        _vms.Error = null;
        Assert.True((await _catalog.GetVmsChannelsAsync(server, false, Admin, default)).Succeeded);
    }

    [Fact]
    public async Task Testing_a_changed_server_address_needs_the_password_again()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        _vms.AddChannel("A", "10.1.0.1");

        Assert.Equal(1, (await _catalog.TestVmsServerAsync(server, ServerDraft(), SecretChange.Keep, Admin, default)).Channels);
        var moved = await _catalog.TestVmsServerAsync(server, ServerDraft() with { Host = "10.9.9.9" }, SecretChange.Keep, Admin, default);

        Assert.Equal(CameraIssue.PasswordReenterRequired, moved.Problem?.Issue);
        Assert.Equal(1, _vms.Calls);
    }

    [Theory]
    [InlineData(VmsChannelState.Recording, true, false, ConnectionTestOutcome.Succeeded, CameraStatusReason.None)]
    [InlineData(VmsChannelState.Connected, true, false, ConnectionTestOutcome.Succeeded, CameraStatusReason.None)]
    [InlineData(VmsChannelState.Offline, true, false, ConnectionTestOutcome.Failed, CameraStatusReason.VmsOffline)]
    [InlineData(VmsChannelState.Offline, false, false, ConnectionTestOutcome.Unknown, CameraStatusReason.VmsDisabled)]
    [InlineData(VmsChannelState.Offline, true, true, ConnectionTestOutcome.Unknown, CameraStatusReason.VmsLicenseLimited)]
    [InlineData(VmsChannelState.Starting, true, false, ConnectionTestOutcome.Unknown, CameraStatusReason.VmsStarting)]
    [InlineData(VmsChannelState.Unknown, true, false, ConnectionTestOutcome.Unknown, CameraStatusReason.VmsStarting)]
    public async Task Vms_camera_test_follows_the_vms_state(
        VmsChannelState state, bool enabled, bool limited, ConnectionTestOutcome outcome, CameraStatusReason reason)
    {
        await LoadAsync();
        var server = await AddServerAsync();
        var channel = _vms.AddChannel("A", "10.1.0.1", state, enabled, limited);

        var result = await _catalog.TestCameraAsync(null, VmsCamera(server, channel), SecretChange.Keep, Admin, default);

        Assert.Equal((outcome, reason), (result.Outcome, result.Reason));
    }

    [Fact]
    public async Task Vms_camera_that_is_not_listed_or_server_down_is_unknown()
    {
        await LoadAsync();
        var server = await AddServerAsync();

        var missing = await _catalog.TestCameraAsync(null, VmsCamera(server, Guid.NewGuid()), SecretChange.Keep, Admin, default);
        _vms.Error = VmsProError.Unreachable;
        var down = await _catalog.TestCameraAsync(null, VmsCamera(server, Guid.NewGuid()), SecretChange.Keep, Admin, default);

        Assert.Equal((ConnectionTestOutcome.Unknown, CameraStatusReason.NotListedOnVms), (missing.Outcome, missing.Reason));
        Assert.Equal((ConnectionTestOutcome.Unknown, CameraStatusReason.VmsUnreachable), (down.Outcome, down.Reason));
    }

    [Fact]
    public async Task Direct_test_uses_the_saved_password_only_for_the_saved_address()
    {
        await LoadAsync();
        var id = (await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Set("bí mật"), Admin, default)).Ids[0];
        _runtime.TestResult = new DirectTestResult(DirectTestOutcome.Succeeded, Stream: new VmsCoreStream("t", "H264", 1920, 1080, true));

        var ok = await _catalog.TestCameraAsync(id, Direct("10.0.0.1"), SecretChange.Keep, Admin, default);
        var moved = await _catalog.TestCameraAsync(id, Direct("10.0.0.2"), SecretChange.Keep, Admin, default);

        Assert.Equal((ConnectionTestOutcome.Succeeded, "H264", 1920, 1080), (ok.Outcome, ok.Codec, ok.Width, ok.Height));
        Assert.Equal(CameraIssue.PasswordReenterRequired, moved.Problem?.Issue);
        var (draft, password) = Assert.Single(_runtime.Tests);
        Assert.Equal(("10.0.0.1", "bí mật"), (((VendorConnection)draft.Connection).Host, password));
    }

    [Fact]
    public async Task Direct_test_outcomes_keep_unknown_apart_from_failed()
    {
        await LoadAsync();
        async Task<CameraTestResult> Test(DirectTestResult result)
        {
            _runtime.TestResult = result;
            return await _catalog.TestCameraAsync(null, Direct("10.0.0.1"), SecretChange.Set("x"), Admin, default);
        }

        var refused = await Test(new DirectTestResult(DirectTestOutcome.Failed, StreamFailure.Unauthorized));
        var noCore = await Test(new DirectTestResult(DirectTestOutcome.CoreUnavailable, Fault: VmsCoreFault.AnotherInstance));
        var late = await Test(new DirectTestResult(DirectTestOutcome.Unknown));

        Assert.Equal((ConnectionTestOutcome.Failed, CameraStatusReason.StreamUnauthorized), (refused.Outcome, refused.Reason));
        Assert.Equal((ConnectionTestOutcome.Unknown, CameraStatusReason.CoreNotRunning, VmsCoreFault.AnotherInstance), (noCore.Outcome, noCore.Reason, noCore.CoreFault));
        Assert.Equal(ConnectionTestOutcome.Unknown, late.Outcome);
    }

    [Fact]
    public async Task Sample_mode_never_runs_the_core()
    {
        await using var sample = NewCatalog(null);
        await _service.ReloadAsync(default);

        var test = await sample.TestCameraAsync(null, Direct("10.0.0.1"), SecretChange.Set("x"), Admin, default);

        Assert.Equal((ConnectionTestOutcome.Unknown, CameraStatusReason.SampleData), (test.Outcome, test.Reason));
        Assert.False(sample.GetCore().Managed);
        Assert.Equal(CameraIssue.SourceUnavailable, Only(await sample.SetCoreRtspPortAsync(8600, Admin, default)));
        Assert.Equal(CameraIssue.SourceUnavailable, Only(await sample.RestartCoreAsync(Admin, default)));
        Assert.Null(sample.GetViewUrl(Guid.NewGuid()));
    }

    [Fact]
    public async Task Core_port_change_is_saved_and_audited_and_failures_surface()
    {
        Assert.True((await _catalog.SetCoreRtspPortAsync(8600, Admin, default)).Succeeded);
        Assert.Equal(8600, _runtime.SavedPort);
        Assert.Equal(("admin", "vms_core_port_changed"), (_audit[0].Login, _audit[0].Entry.Code));
        Assert.Equal(CameraIssue.PortInvalid, Only(await _catalog.SetCoreRtspPortAsync(70_000, Admin, default)));

        _runtime.SaveError = new IOException("đĩa đầy");
        await Assert.ThrowsAsync<IOException>(() => _catalog.SetCoreRtspPortAsync(8700, Admin, default));
        Assert.Single(_audit);

        Assert.True((await _catalog.RestartCoreAsync(Admin, default)).Succeeded);
        Assert.Equal((1, "vms_core_restarted"), (_runtime.Restarts, _audit[1].Entry.Code));
    }

    [Fact]
    public async Task View_url_exists_only_for_an_enabled_direct_camera_on_a_running_core_and_has_no_account()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        var direct = (await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Set("bí mật"), Admin, default)).Ids[0];
        var vms = (await _catalog.SaveCameraAsync(null, 0, VmsCamera(server, Guid.NewGuid()), SecretChange.Keep, Admin, default)).Ids[0];
        Assert.Null(_catalog.GetViewUrl(direct));

        _runtime.Core = new VmsCoreStatus(VmsCoreState.Running, null, 8554, 1, null);
        var url = _catalog.GetViewUrl(direct);

        Assert.StartsWith("rtsp://", url, StringComparison.Ordinal);
        Assert.EndsWith(":8554/cms/" + CoreStreamName.Of(direct), url, StringComparison.Ordinal);
        Assert.DoesNotContain("@", url, StringComparison.Ordinal);
        Assert.Null(_catalog.GetViewUrl(vms));
        await _catalog.UpdateCamerasAsync([direct], new CameraPatch(Enabled: false), Admin, default);
        Assert.Null(_catalog.GetViewUrl(direct));
    }

    [Fact]
    public async Task Core_view_counts_enabled_direct_cameras_failures_and_live_streams()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Keep, Admin, default);
        await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.2") with { Enabled = false }, SecretChange.Keep, Admin, default);
        await _catalog.SaveCameraAsync(null, 0, VmsCamera(server, Guid.NewGuid()), SecretChange.Keep, Admin, default);
        var failed = Guid.NewGuid();
        _runtime.Core = new VmsCoreStatus(VmsCoreState.Running, null, 8554, 1, null);
        _runtime.Streams = new DirectStreamSnapshot(
            _runtime.Core, _clock.GetUtcNow(), 1,
            new Dictionary<string, VmsCoreStream> { ["a"] = new("a", "H264", 1, 1, true), ["b"] = new("b", "", 0, 0, false) },
            new Dictionary<Guid, DirectStreamView> { [failed] = new(failed, 1, DirectStreamPhase.Failed, StreamFailure.Refused, _clock.GetUtcNow()) });

        var core = _catalog.GetCore();

        Assert.Equal((true, 1, 1, 1), (core.Managed, core.EnabledCameras, core.FailedCameras, core.Streams));
        _runtime.Core = VmsCoreStatus.Stopped;
        Assert.Equal(0, _catalog.GetCore().Streams);
    }

    // ───────────── Vai trò Media ở Tổng quan (CAM-07)

    [Fact]
    public async Task Media_role_is_unknown_before_loading_and_off_without_cameras()
    {
        Assert.Equal(HealthState.Unknown, _catalog.GetHealth());
        await LoadAsync();
        Assert.Equal(HealthState.Off, _catalog.GetHealth());

        await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1") with { Enabled = false }, SecretChange.Keep, Admin, default);
        Assert.Equal(HealthState.Off, _catalog.GetHealth());
    }

    [Theory]
    [InlineData(CameraConnectionState.Connected, CameraStatusReason.None, HealthState.Ok)]
    [InlineData(CameraConnectionState.Disconnected, CameraStatusReason.StreamLost, HealthState.Warning)]
    [InlineData(CameraConnectionState.Unknown, CameraStatusReason.VmsUnreachable, HealthState.Warning)]
    [InlineData(CameraConnectionState.Unknown, CameraStatusReason.PasswordUnreadable, HealthState.Warning)]
    [InlineData(CameraConnectionState.Unknown, CameraStatusReason.NotChecked, HealthState.Unknown)]
    [InlineData(CameraConnectionState.Unknown, CameraStatusReason.Registering, HealthState.Unknown)]
    [InlineData(CameraConnectionState.DisabledOnVms, CameraStatusReason.None, HealthState.Off)]
    public async Task Media_role_follows_the_worst_camera(CameraConnectionState state, CameraStatusReason reason, HealthState expected)
    {
        await LoadAsync();
        var id = (await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Keep, Admin, default)).Ids[0];
        await using var catalog = NewCatalog(_runtime, new FixedStatuses(new Dictionary<Guid, CameraStatus> { [id] = new(state, reason) }));

        Assert.Equal(expected, catalog.GetHealth());
    }

    [Fact]
    public async Task One_lost_camera_among_connected_ones_is_a_warning_and_a_starting_one_is_not()
    {
        await LoadAsync();
        var a = (await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Keep, Admin, default)).Ids[0];
        var b = (await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.2"), SecretChange.Keep, Admin, default)).Ids[0];
        HealthState With(CameraStatus second)
        {
            var statuses = new FixedStatuses(new Dictionary<Guid, CameraStatus> { [a] = new(CameraConnectionState.Connected), [b] = second });
            return NewCatalog(_runtime, statuses).GetHealth();
        }

        Assert.Equal(HealthState.Warning, With(new CameraStatus(CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline)));
        Assert.Equal(HealthState.Ok, With(new CameraStatus(CameraConnectionState.Unknown, CameraStatusReason.Registering)));
    }

    [Fact]
    public async Task Core_failure_is_an_error_only_when_a_direct_camera_needs_it()
    {
        await LoadAsync();
        var server = await AddServerAsync();
        var vms = (await _catalog.SaveCameraAsync(null, 0, VmsCamera(server, Guid.NewGuid()), SecretChange.Keep, Admin, default)).Ids[0];
        _runtime.Core = new VmsCoreStatus(VmsCoreState.Failed, VmsCoreFault.AnotherInstance, 0, 0, null);
        await using var catalog = NewCatalog(_runtime, new FixedStatuses(new Dictionary<Guid, CameraStatus> { [vms] = new(CameraConnectionState.Connected) }));
        Assert.Equal(HealthState.Ok, catalog.GetHealth());

        await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Keep, Admin, default);
        Assert.Equal(HealthState.Error, catalog.GetHealth());
    }

    [Fact]
    public void Overview_shows_the_media_role_of_the_sample_cameras()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);

        // Camera mẫu có 2 camera mất kết nối
        Assert.Equal(HealthState.Warning, demo.Services.Status.GetSnapshot().Roles.Single(r => r.Role == ServerRole.Media).State);
    }

    [Fact]
    public async Task Import_needs_the_permission()
    {
        await LoadAsync();
        var row = new CameraImportRow(2, "A", CameraType.Dahua, null, null, "10.0.0.1", null, null, null, null, null, null, null, null, []);

        Assert.Equal(CameraIssue.PermissionDenied, Only(await _catalog.ApplyImportAsync([row], DeviceUser, default)));
        Assert.True(_catalog.PreviewImport([row]).CanApply);
        Assert.True((await _catalog.ApplyImportAsync([row], Admin, default)).Succeeded);
        Assert.Single(_catalog.GetCameras());
    }

    [Fact]
    public async Task Loading_retries_until_the_database_answers()
    {
        _store.FailLoads = 1;
        await using var catalog = new CameraCatalog(
            _service, _vms, _runtime, null, "cmsnext", (_, _, _) => Task.CompletedTask, _errors, new ImmediateClock());

        Assert.False(catalog.IsLoaded);
        Assert.Equal(CameraIssue.SourceUnavailable, Only(await catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Keep, Admin, default)));
        catalog.Start();
        await WaitAsync(() => catalog.IsLoaded);
        Assert.Single(_errors.Reports);
        Assert.True(_runtime.Started);
    }

    [Fact]
    public async Task Dispose_stops_the_core_and_signs_out_of_vms()
    {
        await _catalog.DisposeAsync();

        Assert.True(_runtime.Disposed);
        Assert.True(_vms.Disposed);
    }

    [Fact]
    public async Task Site_with_a_camera_is_in_use_even_when_the_camera_is_deleted()
    {
        await LoadAsync();
        var site = Guid.NewGuid();
        var id = (await _catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1") with { SiteId = site }, SecretChange.Keep, Admin, default)).Ids[0];
        await _catalog.DeleteCamerasAsync([id], Admin, default);

        Assert.True(_catalog.IsSiteInUse(site));
        Assert.False(_catalog.IsSiteInUse(Guid.NewGuid()));
    }

    [Fact]
    public async Task Demo_environment_shows_sample_cameras_and_blocks_deleting_their_site()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var cameras = demo.Services.Cameras;

        Assert.True(cameras.IsLoaded);
        Assert.Null(cameras.SourceName);
        Assert.Contains(cameras.GetCameras(), c => c.Deleted);
        Assert.Equal(2, cameras.GetVmsServers().Count);
        Assert.All(cameras.GetCameras(), c => Assert.Null(c.Settings.SiteId));
        Assert.False(cameras.GetCore().Managed);

        var devices = demo.Services.Devices;
        var admin = User("admin", Permissions.CamerasManage, Permissions.DevicesManage);
        var site = (await devices.CreateSiteAsync("Chỉ có camera", string.Empty, admin, default)).Ids[0];
        var camera = cameras.GetCameras().First(c => !c.Deleted);
        Assert.True((await cameras.UpdateCamerasAsync([camera.Id], new CameraPatch(new CameraSiteChange(site)), admin, default)).Succeeded);
        Assert.Equal(DeviceIssue.SiteNotEmpty, Assert.Single((await devices.DeleteSiteAsync(site, admin, default)).Problems).Problem.Issue);

        // Site không có trong danh mục thiết bị ⇒ camera không nhận
        var unknown = await cameras.UpdateCamerasAsync([camera.Id], new CameraPatch(new CameraSiteChange(Guid.NewGuid())), admin, default);
        Assert.Equal(CameraIssue.SiteNotFound, Only(unknown));
    }

    [Fact]
    public void Media_paths_follow_the_database_config_file()
    {
        var root = Path.Combine(Path.GetTempPath(), "cms-media-paths");
        var paths = MediaPaths.Resolve([], Path.Combine(root, "app"), Path.Combine(root, ".run", "config", "dbconfig.json"));
        Assert.Equal(Path.Combine(root, "app", "vmscore", "VMSCoreServer.exe"), paths.CoreExe);
        Assert.Equal(Path.Combine(root, ".run", "vmscore-data"), paths.CoreDataDirectory);
        Assert.Equal(Path.Combine(root, ".run", "config", "mediaconfig.json"), paths.ConfigFile);

        var folder = MediaPaths.Resolve(["--vmscore=../.run/vmscore"], Path.Combine(root, "app"), Path.Combine(root, ".run", "config", "dbconfig.json"));
        Assert.Equal(Path.Combine(root, ".run", "vmscore", "VMSCoreServer.exe"), folder.CoreExe);
        var exe = MediaPaths.Resolve([@"--vmscore=C:\core\VMSCoreServer.exe"], Path.Combine(root, "app"), Path.Combine(root, ".run", "config", "dbconfig.json"));
        Assert.Equal(@"C:\core\VMSCoreServer.exe", exe.CoreExe);
    }

    [Fact]
    public async Task Real_runtime_stays_idle_without_direct_cameras_and_reports_a_missing_core()
    {
        // Ghép thật (tiến trình, hook, giữ luồng) nhưng không có VMSCoreServer.exe: không chạy tiến trình nào
        using var temp = new TempDirectory();
        var logs = new List<string>();
        var runtime = new DirectCameraRuntime(
            _service, new MediaPaths(temp.File("VMSCoreServer.exe"), temp.File("data"), temp.File("mediaconfig.json")),
            message => { lock (logs) { logs.Add(message); } }, _errors.Report);
        await using var catalog = NewCatalog(runtime);
        catalog.Start();
        await WaitAsync(() => catalog.IsLoaded);
        var server = (await catalog.SaveVmsServerAsync(null, 0, ServerDraft(), SecretChange.Set("x"), Admin, default)).Ids[0];
        await catalog.SaveCameraAsync(null, 0, VmsCamera(server, Guid.NewGuid()), SecretChange.Keep, Admin, default);
        Assert.Equal((VmsCoreState.Stopped, 0), (catalog.GetCore().Status.State, catalog.GetCore().EnabledCameras));
        Assert.False(Directory.Exists(temp.File("data")));

        await catalog.SaveCameraAsync(null, 0, Direct("10.0.0.1"), SecretChange.Keep, Admin, default);
        var test = await catalog.TestCameraAsync(null, Direct("10.0.0.2"), SecretChange.Keep, Admin, default);

        Assert.Equal((ConnectionTestOutcome.Unknown, CameraStatusReason.CoreNotRunning, VmsCoreFault.NotInstalled), (test.Outcome, test.Reason, test.CoreFault));
        Assert.Equal((VmsCoreState.Failed, VmsCoreFault.NotInstalled), (catalog.GetCore().Status.State, catalog.GetCore().Status.Fault));

        await catalog.SetCoreRtspPortAsync(8600, Admin, default);
        Assert.Equal(8600, catalog.GetCore().ConfiguredRtspPort);
        Assert.Equal(8600, MediaConfigFile.Load(temp.File("mediaconfig.json")).RtspPort);
        Assert.Empty(_errors.Reports);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private static AdminUser User(string login, params string[] permissions) =>
        new(login, login) { Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, [.. permissions])]) };

    private static CameraDraft Direct(string host) =>
        new("Camera " + host, CameraType.Hikvision, new VendorConnection(host, 554, 1), "admin", null, true, string.Empty);

    private static CameraDraft VmsCamera(Guid server, Guid channel) =>
        new("Kênh", CameraType.VmsPro, new VmsProConnection(server, channel), string.Empty, null, true, string.Empty);

    private static VmsServerDraft ServerDraft() => new("VMS", "10.1.1.1", 10243, "cms");

    private static CameraIssue Only(CameraWriteResult result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem.Issue;
    }

    private CameraCatalog NewCatalog(IDirectCameraRuntime? runtime, ICameraStatusSource? statuses = null) => new(
        _service, _vms, runtime, statuses, "cmsnext",
        (login, entry, _) =>
        {
            _audit.Add((login, entry));
            return Task.CompletedTask;
        },
        _errors, _clock);

    private Task LoadAsync() => _service.ReloadAsync(default);

    private async Task<Guid> AddServerAsync() =>
        (await _catalog.SaveVmsServerAsync(null, 0, ServerDraft(), SecretChange.Set("mk-vms"), Admin, default)).Ids[0];

    private sealed class FixedStatuses(IReadOnlyDictionary<Guid, CameraStatus> statuses) : ICameraStatusSource
    {
        public long Version => 1;

        public IReadOnlyDictionary<Guid, CameraStatus> Statuses => statuses;

        public void Start()
        {
        }
    }

    private sealed class FakeStore : ICameraStore
    {
        public int FailLoads { get; set; }

        public string Name => "cmsnext";

        public Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken) =>
            FailLoads-- > 0 ? Task.FromException<CameraCatalogState>(new InvalidOperationException("chưa có bảng")) : Task.FromResult(CameraCatalogState.Empty);

        public Task<CameraProblem?> SaveAsync(
            CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken) =>
            Task.FromResult<CameraProblem?>(null);
    }

    private sealed class FakeVms : IVmsProApi, IAsyncDisposable
    {
        private readonly List<VmsProChannel> _channels = [];

        public VmsProError? Error { get; set; }

        public int Calls { get; private set; }

        public string? LastPassword { get; private set; }

        public List<bool> UserInitiated { get; } = [];

        public bool Disposed { get; private set; }

        public Guid AddChannel(string name, string ip, VmsChannelState state = VmsChannelState.Recording, bool enabled = true, bool limited = false)
        {
            var id = Guid.NewGuid();
            _channels.Add(new VmsProChannel(id, name, ip, "H264", "H264", enabled, limited, false, state));
            return id;
        }

        public Task<IReadOnlyList<VmsProChannel>> GetChannelsAsync(VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
        {
            Calls++;
            LastPassword = credential.Password;
            UserInitiated.Add(userInitiated);
            return Error is { } error
                ? Task.FromException<IReadOnlyList<VmsProChannel>>(new VmsProException(error, $"VMS {credential.Host}: {error}"))
                : Task.FromResult<IReadOnlyList<VmsProChannel>>([.. _channels]);
        }

        public Task<IReadOnlyDictionary<Guid, VmsChannelState>> GetStatesAsync(
            VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeRuntime : IDirectCameraRuntime
    {
        public VmsCoreStatus Core { get; set; } = VmsCoreStatus.Stopped;

        public DirectStreamSnapshot Streams { get; set; } = DirectStreamSnapshot.Empty;

        public MediaConfig Config => new(SavedPort ?? 0);

        public bool Started { get; private set; }

        public bool Disposed { get; private set; }

        public int? SavedPort { get; private set; }

        public Exception? SaveError { get; set; }

        public int Restarts { get; private set; }

        public DirectTestResult TestResult { get; set; } = new(DirectTestOutcome.Unknown);

        public List<(CameraDraft Draft, string? Password)> Tests { get; } = [];

        public void Start() => Started = true;

        public Task<DirectTestResult> TestAsync(CameraDraft draft, string? password, CancellationToken cancellationToken)
        {
            Tests.Add((draft, password));
            return Task.FromResult(TestResult);
        }

        public void SaveRtspPort(int port)
        {
            if (SaveError is not null)
            {
                throw SaveError;
            }

            SavedPort = port;
        }

        public void RestartCore() => Restarts++;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>Hẹn giờ chạy ngay (thử lại không phải chờ 5 s).</summary>
    private sealed class ImmediateClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }

    private sealed class PlainSecrets : ISecretProtector
    {
        public string Protect(string plainText) => "enc:" + plainText;

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            plainText = protectedText.StartsWith("enc:", StringComparison.Ordinal) ? protectedText[4..] : string.Empty;
            return plainText.Length > 0;
        }
    }

    private sealed class NoSites : ISiteDirectory
    {
        public bool? Exists(Guid siteId) => null;
    }
}
