using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Server.Media;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>CAM-04: giữ luồng camera trực tiếp trên VMS Core với Core giả có hành vi theo số đo G0 (trùng tên, xoá khi hỏng lần đầu, giữ khi hết giờ).</summary>
public sealed class DirectStreamManagerTests : IAsyncDisposable
{
    private static readonly CameraActor Actor =
        new("admin", PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.CamerasManage])]));

    private readonly VmsCoreHostTests.FakeClock _clock = new();
    private readonly FakeCore _core = new();
    private readonly MemoryStore _store = new();
    private readonly CameraCatalogService _catalog;
    private readonly DirectStreamManager _manager;
    private readonly List<string> _errors = [];

    public DirectStreamManagerTests()
    {
        _catalog = new CameraCatalogService(_store, new PlainSecrets(), new NoSites());
        _manager = new DirectStreamManager(
            _catalog, _core, (context, ex) => _errors.Add(context + ": " + ex.Message), _clock, () => 0, TimeSpan.FromMilliseconds(5));
    }

    public async ValueTask DisposeAsync()
    {
        await _manager.DisposeAsync();
        Assert.Empty(_errors);
    }

    [Fact]
    public async Task Nothing_is_removed_before_the_catalog_is_loaded()
    {
        await TickAsync();

        Assert.False(_core.Wanted);
        Assert.DoesNotContain(_core.Commands, c => c != "list");
    }

    [Fact]
    public async Task Enabled_direct_cameras_get_main_and_sub_streams_with_escaped_accounts()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"), "p@ss/1");
        await AddAsync(Cam("10.0.0.2") with { Enabled = false });
        var server = (await _catalog.SaveVmsServerAsync(null, 0, new VmsServerDraft("V", "10.1.1.1", 10243, "u"), SecretChange.Set("x"), Actor, default)).Ids[0];
        await AddAsync(new CameraDraft("Kênh", CameraType.VmsPro, new VmsProConnection(server, Guid.NewGuid()), "", null, true, ""));

        await TickAsync();

        Assert.True(_core.Wanted);
        Assert.Equal([CoreStreamName.Of(id), CoreStreamName.Of(id, sub: true)], _core.Proxies.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("rtsp://admin:p%40ss%2F1@10.0.0.1/PSIA/streaming/channels/101", _core.Proxies[CoreStreamName.Of(id)]);
        Assert.Equal(DirectStreamPhase.Registered, _manager.Snapshot.Cameras[id].Phase);
        Assert.Single(_manager.Snapshot.Cameras);
    }

    [Fact]
    public async Task Core_is_not_wanted_when_no_direct_camera_is_enabled()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"));
        await TickAsync();
        await _catalog.UpdateCamerasAsync([id], new CameraPatch(Enabled: false), Actor, default);

        await TickAsync();

        Assert.False(_core.Wanted);
        Assert.Empty(_core.Proxies);
        Assert.Empty(_manager.Snapshot.Cameras);
    }

    [Fact]
    public async Task Camera_going_offline_is_not_added_again_core_pulls_by_itself()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"));
        await TickAsync();
        var adds = _core.AddCount;
        _core.Online.Clear();   // camera mất mạng: luồng biến khỏi danh sách, proxy vẫn còn

        for (var i = 0; i < 30; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(10));
            await TickAsync();
        }

        Assert.Equal(adds, _core.AddCount);
        Assert.Equal(DirectStreamPhase.Registered, _manager.Snapshot.Cameras[id].Phase);
        Assert.DoesNotContain(CoreStreamName.Of(id), _manager.Snapshot.Streams.Keys);
    }

    [Fact]
    public async Task First_pull_failure_is_retried_every_minute_and_shows_the_reason()
    {
        await LoadAsync();
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Failed, StreamFailure.Refused);
        var id = await AddAsync(Cam("10.0.0.1"));
        await TickAsync();
        Assert.Equal((DirectStreamPhase.Failed, StreamFailure.Refused), Phase(id));
        var adds = _core.AddCount;

        _clock.Advance(TimeSpan.FromSeconds(59));
        await TickAsync();
        Assert.Equal(adds, _core.AddCount);
        _core.Reply = null;   // camera có mạng
        _clock.Advance(TimeSpan.FromSeconds(1));
        await TickAsync();

        Assert.Equal((DirectStreamPhase.Registered, null), Phase(id));
    }

    [Fact]
    public async Task Wrong_account_waits_ten_minutes_but_editing_the_camera_retries_at_once()
    {
        await LoadAsync();
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Failed, StreamFailure.Unauthorized);
        var id = await AddAsync(Cam("10.0.0.1"), "sai");
        await TickAsync();
        var adds = _core.AddCount;
        _clock.Advance(TimeSpan.FromMinutes(9));
        await TickAsync();
        Assert.Equal(adds, _core.AddCount);

        _core.Reply = null;
        await _catalog.SaveCameraAsync(id, 1, Cam("10.0.0.1"), SecretChange.Set("đúng"), Actor, default);
        await TickAsync();

        Assert.Equal((DirectStreamPhase.Registered, null), Phase(id));
        Assert.Equal(2, _manager.Snapshot.Cameras[id].Revision);
    }

    [Fact]
    public async Task Changed_password_replaces_the_old_proxy()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"), "cu");
        await TickAsync();
        await _catalog.SaveCameraAsync(id, 1, Cam("10.0.0.1"), SecretChange.Set("moi"), Actor, default);

        await TickAsync();

        // Core trả "already exists" bất kể link ⇒ phải gỡ rồi thêm, không được tin
        Assert.Contains(":moi@", _core.Proxies[CoreStreamName.Of(id)], StringComparison.Ordinal);
        Assert.Contains($"del {CoreStreamName.Of(id)}", _core.Commands);
    }

    [Fact]
    public async Task Renaming_a_camera_touches_nothing_on_core()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"), "mk");
        await TickAsync();
        var commands = _core.Commands.Count(c => !c.StartsWith("list", StringComparison.Ordinal));

        await _catalog.SaveCameraAsync(id, 1, Cam("10.0.0.1") with { Name = "Tên mới" }, SecretChange.Keep, Actor, default);
        await TickAsync();

        Assert.Equal(commands, _core.Commands.Count(c => !c.StartsWith("list", StringComparison.Ordinal)));
        Assert.Equal(2, _manager.Snapshot.Cameras[id].Revision);
    }

    [Fact]
    public async Task Slow_camera_is_unknown_not_failed_and_is_accepted_as_soon_as_it_shows_up()
    {
        await LoadAsync();
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Unknown);   // client hết giờ, Core vẫn giữ proxy
        _core.KeepOnUnknown = true;
        var id = await AddAsync(Cam("10.0.0.1"));
        await TickAsync();
        Assert.Equal((DirectStreamPhase.Registering, null), Phase(id));

        _core.Online.Add(CoreStreamName.Of(id));
        _clock.Advance(TimeSpan.FromSeconds(5));
        var adds = _core.AddCount;
        await TickAsync();

        Assert.Equal((DirectStreamPhase.Registered, null), Phase(id));
        Assert.Equal(adds, _core.AddCount);
    }

    [Fact]
    public async Task Unknown_then_already_exists_without_picture_is_left_alone()
    {
        await LoadAsync();
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Unknown);
        _core.KeepOnUnknown = true;
        var id = await AddAsync(Cam("10.0.0.1"));
        await TickAsync();
        _core.Reply = null;
        _clock.Advance(TimeSpan.FromMinutes(1));

        await TickAsync();

        Assert.DoesNotContain($"del {CoreStreamName.Of(id)}", _core.Commands);   // có thể sắp lên — không gỡ
        Assert.Equal(DirectStreamPhase.Registering, Phase(id).Phase);
    }

    [Fact]
    public async Task Core_restart_registers_everything_again_online_cameras_first()
    {
        await LoadAsync();
        var offline = await AddAsync(Cam("10.0.0.1"));
        var online = await AddAsync(Cam("10.0.0.2"));
        await TickAsync();
        _core.Online.Remove(CoreStreamName.Of(offline));
        _core.Online.Remove(CoreStreamName.Of(offline, sub: true));
        await TickAsync();
        _core.Restart();
        _core.Commands.Clear();

        await TickAsync();

        var adds = _core.Commands.Where(c => c.StartsWith("add", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, adds.Count);
        Assert.All(adds.Take(2), a => Assert.Contains(online.ToString(), a, StringComparison.Ordinal));
        Assert.Equal(DirectStreamPhase.Registered, Phase(offline).Phase);
    }

    [Fact]
    public async Task Core_restart_does_not_wait_for_retries_of_the_old_session()
    {
        await LoadAsync();
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Failed, StreamFailure.Unauthorized);
        var id = await AddAsync(Cam("10.0.0.1"), "mk");
        await TickAsync();
        _core.Reply = null;
        _core.Restart();

        await TickAsync();

        Assert.Equal(DirectStreamPhase.Registered, Phase(id).Phase);
    }

    [Fact]
    public async Task Failed_listing_keeps_the_old_list_and_does_not_count_as_an_observation()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"));
        await TickAsync();
        await TickAsync();
        var before = _manager.Snapshot;
        Assert.Contains(CoreStreamName.Of(id), before.Streams.Keys);
        _core.ListFails = true;
        _clock.Advance(TimeSpan.FromSeconds(30));

        await TickAsync();

        Assert.Equal((before.ListSequence, before.ListedAt), (_manager.Snapshot.ListSequence, _manager.Snapshot.ListedAt));
        Assert.Contains(CoreStreamName.Of(id), _manager.Snapshot.Streams.Keys);
    }

    [Fact]
    public async Task Core_down_keeps_streams_in_the_snapshot_with_the_fault()
    {
        await LoadAsync();
        await AddAsync(Cam("10.0.0.1"));
        _core.Down(VmsCoreFault.AnotherInstance);

        await TickAsync();

        Assert.True(_core.Wanted);
        Assert.Equal(VmsCoreFault.AnotherInstance, _manager.Snapshot.Core.Fault);
        Assert.Equal(DirectStreamPhase.Registering, Assert.Single(_manager.Snapshot.Cameras.Values).Phase);
        Assert.Empty(_core.Commands);
    }

    [Fact]
    public async Task Unreadable_password_is_never_sent_as_empty()
    {
        var id = Guid.NewGuid();
        _store.Current = CameraCatalogState.Create([new CameraRow(id, 1, Cam("10.0.0.1"), "hỏng", false)], []);
        await LoadAsync();

        await TickAsync();

        Assert.Empty(_core.Proxies);
        Assert.Equal((DirectStreamPhase.PasswordUnreadable, null), Phase(id));
        Assert.Equal(SecretState.Undecryptable, _manager.FindHookCamera(id)!.Password.State);
    }

    [Fact]
    public async Task Removal_is_repeated_until_core_confirms()
    {
        await LoadAsync();
        var id = await AddAsync(Cam("10.0.0.1"));
        var keep = await AddAsync(Cam("10.0.0.2"));
        await TickAsync();
        _core.RemoveFails = true;
        await _catalog.DeleteCamerasAsync([id], Actor, default);
        await TickAsync();
        Assert.Contains(CoreStreamName.Of(id), _core.Proxies.Keys);

        _core.RemoveFails = false;
        await TickAsync();

        Assert.Equal([CoreStreamName.Of(keep), CoreStreamName.Of(keep, sub: true)], _core.Proxies.Keys.Order(StringComparer.Ordinal));
        Assert.Null(_manager.FindHookCamera(id));
    }

    [Fact]
    public async Task Camera_deleted_while_its_add_is_in_flight_is_removed_afterwards()
    {
        await LoadAsync();
        var id = await AddAsync(RtspCam("rtsp://10.0.0.1/live"));
        await AddAsync(Cam("10.0.0.2"));
        var gate = new TaskCompletionSource();
        _core.AddGate = gate.Task;
        await _manager.TickAsync(default);   // lệnh thêm đang treo
        await _catalog.DeleteCamerasAsync([id], Actor, default);
        await _manager.TickAsync(default);
        gate.SetResult();
        await _manager.DrainAsync();

        await TickAsync();

        Assert.DoesNotContain(CoreStreamName.Of(id), _core.Proxies.Keys);
    }

    [Fact]
    public async Task Test_pulls_through_core_and_always_removes_the_temporary_stream()
    {
        await LoadAsync();
        _core.Codec = "H265";

        var ok = await _manager.TestAsync(Cam("10.0.0.9"), "mk", default);
        Assert.Equal((DirectTestOutcome.Succeeded, "H265"), (ok.Outcome, ok.Stream?.Codec));
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Failed, StreamFailure.Unauthorized);
        Assert.Equal(new DirectTestResult(DirectTestOutcome.Failed, StreamFailure.Unauthorized), await _manager.TestAsync(Cam("10.0.0.9"), "sai", default));
        _core.Reply = _ => new AddProxyReply(AddProxyOutcome.Unknown);
        _core.KeepOnUnknown = true;
        Assert.Equal(DirectTestOutcome.Unknown, (await _manager.TestAsync(Cam("10.0.0.9"), "mk", default)).Outcome);

        Assert.Empty(_core.Proxies);
        Assert.All(_core.Commands.Where(c => c.StartsWith("add", StringComparison.Ordinal)), c => Assert.Contains("test", c, StringComparison.Ordinal));
        await TickAsync();
        Assert.False(_core.Wanted);   // hết kiểm tra, không có camera ⇒ Core dừng
    }

    [Fact]
    public async Task Test_reports_why_core_is_unavailable_and_survives_cancel()
    {
        await LoadAsync();
        _core.Down(VmsCoreFault.NotInstalled);
        Assert.Equal(
            new DirectTestResult(DirectTestOutcome.CoreUnavailable, Fault: VmsCoreFault.NotInstalled), await _manager.TestAsync(Cam("10.0.0.9"), null, default));

        _core.Restart();
        using var cancel = new CancellationTokenSource();
        _core.OnAdd = cancel.Cancel;   // người dùng đóng hộp ngay sau khi Core nhận lệnh
        _core.Codec = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _manager.TestAsync(Cam("10.0.0.9"), null, cancel.Token));
        Assert.Empty(_core.Proxies);
    }

    [Fact]
    public async Task Vms_channel_is_not_testable_through_core()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _manager.TestAsync(
            new CameraDraft("K", CameraType.VmsPro, new VmsProConnection(Guid.NewGuid(), Guid.NewGuid()), "", null, true, ""), null, default));
    }

    private static CameraDraft Cam(string host) =>
        new("Cam", CameraType.Hikvision, new VendorConnection(host, 554, 1), "admin", null, true, string.Empty);

    private static CameraDraft RtspCam(string url) =>
        new("Link", CameraType.CustomRtsp, new CustomRtspConnection(url, null), "admin", null, true, string.Empty);

    private (DirectStreamPhase Phase, StreamFailure? Failure) Phase(Guid id)
    {
        var view = _manager.Snapshot.Cameras[id];
        return (view.Phase, view.Failure);
    }

    private Task LoadAsync() => _catalog.ReloadAsync(default);

    private async Task<Guid> AddAsync(CameraDraft draft, string? password = null)
    {
        var result = await _catalog.SaveCameraAsync(null, 0, draft, password is null ? SecretChange.Keep : SecretChange.Set(password), Actor, default);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    /// <summary>Một nhịp, chờ lệnh thêm xong, rồi một nhịp nữa để ảnh chụp có kết quả.</summary>
    private async Task TickAsync()
    {
        await _manager.TickAsync(default);
        await _manager.DrainAsync();
        await _manager.TickAsync(default);
        await _manager.DrainAsync();
    }

    private sealed class FakeCore : IVmsCoreHost, IVmsCoreApi
    {
        private readonly Lock _gate = new();
        private long _session = 1;
        private VmsCoreFault? _fault;

        public bool Wanted { get; private set; }

        public Dictionary<string, string> Proxies { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Online { get; } = new(StringComparer.Ordinal);

        public List<string> Commands { get; } = [];

        public int AddCount { get; private set; }

        public Func<string, AddProxyReply>? Reply { get; set; }

        public bool KeepOnUnknown { get; set; }

        public bool ListFails { get; set; }

        public bool RemoveFails { get; set; }

        public Task? AddGate { get; set; }

        public Action? OnAdd { get; set; }

        public string? Codec { get; set; } = "H264";

        public VmsCoreStatus Status => _fault is { } fault
            ? new VmsCoreStatus(VmsCoreState.Failed, fault, 0, _session, null)
            : new VmsCoreStatus(VmsCoreState.Running, null, 8554, _session, null);

        public VmsCoreConnection? Connection => _fault is null ? new VmsCoreConnection(this, _session) : null;

        public void SetWanted(bool wanted) => Wanted = wanted;

        public void Down(VmsCoreFault fault) => _fault = fault;

        public void Restart()
        {
            _fault = null;
            _session++;
            Proxies.Clear();   // Core không giữ proxy qua lần khởi động lại
            Online.Clear();
        }

        public Task<bool> PingAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        public async Task<AddProxyReply> AddProxyAsync(string stream, string fullUrl, CancellationToken cancellationToken)
        {
            if (AddGate is not null)
            {
                await AddGate;
            }

            lock (_gate)
            {
                Commands.Add("add " + stream);
                AddCount++;
                OnAdd?.Invoke();
                if (Proxies.ContainsKey(stream))
                {
                    return new AddProxyReply(AddProxyOutcome.AlreadyExists);   // bất kể link
                }

                var reply = Reply?.Invoke(stream) ?? new AddProxyReply(AddProxyOutcome.Ok);
                if (reply.Outcome == AddProxyOutcome.Ok)
                {
                    Proxies[stream] = fullUrl;
                    Online.Add(stream);
                }
                else if (reply.Outcome == AddProxyOutcome.Unknown && KeepOnUnknown)
                {
                    Proxies[stream] = fullUrl;
                }

                return reply;
            }
        }

        public Task<bool> RemoveProxyAsync(string stream, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                Commands.Add("del " + stream);
                if (RemoveFails)
                {
                    return Task.FromResult(false);
                }

                Proxies.Remove(stream);
                Online.Remove(stream);
                return Task.FromResult(true);   // Core trả code 0 cả khi không có
            }
        }

        public Task<IReadOnlyDictionary<string, VmsCoreStream>?> GetStreamsAsync(CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                Commands.Add("list");
                return Task.FromResult<IReadOnlyDictionary<string, VmsCoreStream>?>(ListFails
                    ? null
                    : Online.ToDictionary(n => n, n => new VmsCoreStream(n, Codec ?? string.Empty, 1920, 1080, Codec is not null)));
            }
        }
    }

    private sealed class MemoryStore : ICameraStore
    {
        public CameraCatalogState Current { get; set; } = CameraCatalogState.Empty;

        public string Name => "bộ nhớ";

        public Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Current);

        public Task<CameraProblem?> SaveAsync(
            CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken) =>
            Task.FromResult<CameraProblem?>(null);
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
