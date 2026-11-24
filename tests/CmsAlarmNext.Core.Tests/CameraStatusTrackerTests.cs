using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-06: bảng trạng thái camera (từng dòng), chống báo mất nhầm, theo dõi một máy chủ VMS Pro.</summary>
public sealed class CameraStatusTrackerTests
{
    private static readonly Guid Server = Guid.NewGuid();
    private static readonly Guid Channel = Guid.NewGuid();
    private static readonly VmsCoreStatus Running = new(VmsCoreState.Running, null, 8554, 1, null);

    private readonly CameraStatusTracker _tracker = new();
    private readonly VmsServerWatch _watch = new(3);
    private readonly CameraRow _vmsCamera = Row(new CameraDraft("Kênh", CameraType.VmsPro, new VmsProConnection(Server, Channel), "", null, true, ""));
    private readonly CameraRow _direct = Row(new CameraDraft("Cổng", CameraType.Hikvision, new VendorConnection("10.0.0.1", 554, 1), "admin", null, true, ""));
    private DateTimeOffset _now = new(2026, 11, 24, 8, 0, 0, TimeSpan.Zero);
    private long _listSequence;

    // ───────────── VMS Pro

    [Fact]
    public void Vms_camera_is_not_checked_before_the_first_answer() =>
        AssertVms(Vms(null), CameraConnectionState.Unknown, CameraStatusReason.NotChecked);

    [Theory]
    [InlineData(VmsChannelState.Connected, false)]
    [InlineData(VmsChannelState.Recording, true)]
    public void Vms_connected_or_recording_is_connected(VmsChannelState state, bool recording)
    {
        var status = Vms(Poll(state));

        Assert.Equal(new CameraStatus(CameraConnectionState.Connected, Codec: "H265", ChannelName: "Cửa chính", Recording: recording), status);
    }

    [Theory]
    [InlineData(VmsChannelState.Starting)]
    [InlineData(VmsChannelState.Unknown)]
    public void Vms_starting_is_unknown_not_lost(VmsChannelState state)
    {
        Vms(Poll(VmsChannelState.Recording));
        for (var i = 0; i < 5; i++)
        {
            AssertVms(Vms(Poll(state)), CameraConnectionState.Unknown, CameraStatusReason.VmsStarting);
        }
    }

    [Fact]
    public void Vms_offline_needs_two_answers_in_a_row()
    {
        var connected = Vms(Poll(VmsChannelState.Recording));

        Assert.Equal(connected, Vms(Poll(VmsChannelState.Offline)));   // một lần: giữ
        AssertVms(Vms(Poll(VmsChannelState.Offline)), CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline);
        AssertVms(Vms(Poll(VmsChannelState.Offline)), CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline);
        AssertVms(Vms(Poll(VmsChannelState.Connected)), CameraConnectionState.Connected, CameraStatusReason.None);
        AssertVms(Vms(Poll(VmsChannelState.Offline)), CameraConnectionState.Connected, CameraStatusReason.None);   // đếm lại từ đầu
    }

    [Fact]
    public void Reading_the_same_answer_twice_does_not_count_twice()
    {
        var connected = Vms(Poll(VmsChannelState.Recording));
        var once = Poll(VmsChannelState.Offline);

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(connected, Vms(once));
        }
    }

    [Fact]
    public void Vms_offline_right_after_start_is_unknown_until_confirmed()
    {
        AssertVms(Vms(Poll(VmsChannelState.Offline)), CameraConnectionState.Unknown, CameraStatusReason.VmsOffline);
        AssertVms(Vms(Poll(VmsChannelState.Offline)), CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline);
    }

    [Fact]
    public void Vms_errors_are_unknown_and_restart_the_count()
    {
        foreach (var error in new[] { CameraStatusReason.VmsUnreachable, CameraStatusReason.VmsLoginRefused, CameraStatusReason.VmsBusy, CameraStatusReason.VmsPasswordMissing })
        {
            Vms(Poll(VmsChannelState.Recording));
            Vms(Poll(VmsChannelState.Offline));
            AssertVms(Vms(_watch.Fail(error, Advance())), CameraConnectionState.Unknown, error);
            // VMS vừa trả lời lại và báo -1 một lần: chưa phải mất
            Assert.NotEqual(CameraConnectionState.Disconnected, Vms(Poll(VmsChannelState.Offline)).State);
        }
    }

    [Fact]
    public void Disabled_on_vms_is_not_a_lost_camera()
    {
        Vms(Poll(VmsChannelState.Recording));

        // VMS trả -1 (hoặc bỏ khỏi danh sách trạng thái) cho camera bị tắt
        AssertVms(Vms(Poll(VmsChannelState.Offline, Info(enabled: false))), CameraConnectionState.DisabledOnVms, CameraStatusReason.None);
        AssertVms(Vms(Poll(null, Info(enabled: false))), CameraConnectionState.DisabledOnVms, CameraStatusReason.None);
        AssertVms(Vms(Poll(VmsChannelState.Offline, Info(enabled: false))), CameraConnectionState.DisabledOnVms, CameraStatusReason.None);
    }

    [Fact]
    public void License_limited_is_unknown_with_its_reason()
    {
        for (var i = 0; i < 3; i++)
        {
            AssertVms(Vms(Poll(VmsChannelState.Offline, Info(limited: true))), CameraConnectionState.Unknown, CameraStatusReason.VmsLicenseLimited);
        }
    }

    [Fact]
    public void Camera_missing_on_vms_is_unknown_not_lost()
    {
        Vms(Poll(VmsChannelState.Recording));
        for (var i = 0; i < 4; i++)
        {
            AssertVms(Vms(Poll(null, [])), CameraConnectionState.Unknown, CameraStatusReason.NotListedOnVms);
        }
    }

    [Fact]
    public void Camera_listed_but_without_state_is_unknown() =>
        AssertVms(Vms(Poll(null, Info())), CameraConnectionState.Unknown, CameraStatusReason.VmsStarting);

    [Fact]
    public void Offline_without_a_channel_list_never_becomes_lost()
    {
        // Không lấy được danh sách kênh ⇒ không phân biệt được tắt bên VMS / vượt license với mất kết nối
        Vms(Poll(VmsChannelState.Recording, [], listError: CameraStatusReason.VmsRejected));
        for (var i = 0; i < 6; i++)
        {
            var status = Vms(Poll(VmsChannelState.Offline, [], listError: CameraStatusReason.VmsRejected));
            Assert.NotEqual(CameraConnectionState.Disconnected, status.State);
        }

        AssertVms(Vms(Poll(VmsChannelState.Offline, [], listError: CameraStatusReason.VmsRejected)), CameraConnectionState.Unknown, CameraStatusReason.VmsRejected);
    }

    [Fact]
    public void Answer_of_an_older_server_config_is_ignored()
    {
        var answer = Poll(VmsChannelState.Recording);

        AssertVms(Vms(answer, serverRevision: 4), CameraConnectionState.Unknown, CameraStatusReason.NotChecked);
    }

    [Fact]
    public void Stuck_polling_turns_unknown()
    {
        var answer = Poll(VmsChannelState.Recording);
        Assert.Equal(CameraConnectionState.Connected, Vms(answer).State);
        _now += CameraStatusTracker.VmsStaleAfter + TimeSpan.FromSeconds(1);

        AssertVms(Vms(answer), CameraConnectionState.Unknown, CameraStatusReason.VmsTimeout);
    }

    [Fact]
    public void Disabled_camera_is_disabled_whatever_the_vms_says()
    {
        Poll(VmsChannelState.Recording);
        var disabled = _vmsCamera with { Settings = _vmsCamera.Settings with { Enabled = false }, Revision = 2 };

        Assert.Equal(CameraStatus.Disabled, Vms(Poll(VmsChannelState.Offline), camera: disabled));
    }

    [Fact]
    public void Editing_the_camera_restarts_the_count()
    {
        Vms(Poll(VmsChannelState.Recording));
        Vms(Poll(VmsChannelState.Offline));
        var edited = _vmsCamera with { Revision = 2 };

        AssertVms(Vms(Poll(VmsChannelState.Offline), camera: edited), CameraConnectionState.Unknown, CameraStatusReason.VmsOffline);
        AssertVms(Vms(Poll(VmsChannelState.Offline), camera: edited), CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline);
    }

    // ───────────── Khi nào hỏi danh sách kênh

    [Fact]
    public void Channel_list_is_asked_first_then_rarely()
    {
        Assert.True(Ask(VmsChannelState.Recording));
        _watch.ApplyList(Info(), _now);

        for (var i = 0; i < 15; i++)
        {
            Assert.False(Ask(VmsChannelState.Recording));   // 15 lần x 15 s < 5 phút
        }

        _now += VmsServerWatch.ListInterval;
        Assert.True(Ask(VmsChannelState.Recording));
    }

    [Fact]
    public void Channel_list_is_asked_once_per_outage()
    {
        Ask(VmsChannelState.Recording);
        _watch.ApplyList(Info(), _now);
        _now += TimeSpan.FromMinutes(1);

        Assert.True(Ask(VmsChannelState.Offline));
        _watch.ApplyList(Info(), _now);
        for (var i = 0; i < 5; i++)
        {
            Assert.False(Ask(VmsChannelState.Offline));
        }

        Ask(VmsChannelState.Recording);
        _now += TimeSpan.FromMinutes(1);
        Assert.True(Ask(VmsChannelState.Offline));   // lần mất mới
    }

    [Fact]
    public void Flapping_cameras_do_not_ask_the_list_every_time()
    {
        Ask(VmsChannelState.Recording);
        _watch.ApplyList(Info(), _now);

        Assert.False(Ask(VmsChannelState.Offline));   // mới 15 s
        Assert.True(Ask(VmsChannelState.Offline));    // đủ 30 s
        _watch.ApplyListError(CameraStatusReason.VmsTimeout, _now);
        Assert.False(Ask(VmsChannelState.Offline));   // lỗi cũng giữ khoảng cách
    }

    [Fact]
    public void Channel_list_is_asked_again_after_the_vms_was_unreachable()
    {
        // Camera đang -1 có thể đã bị tắt bên VMS trong lúc mất liên lạc
        Ask(VmsChannelState.Offline);
        _watch.ApplyList(Info(), _now);
        _now += TimeSpan.FromMinutes(1);
        Assert.False(Ask(VmsChannelState.Offline));
        _watch.Fail(CameraStatusReason.VmsUnreachable, Advance());

        Assert.True(Ask(VmsChannelState.Offline));
    }

    [Fact]
    public void Unwanted_channels_do_not_trigger_the_list()
    {
        Ask(VmsChannelState.Recording);
        _watch.ApplyList(Info(), _now);
        _now += TimeSpan.FromMinutes(1);

        Assert.False(_watch.ApplyStates(new Dictionary<Guid, VmsChannelState> { [Guid.NewGuid()] = VmsChannelState.Offline }, [], _now));
    }

    // ───────────── Camera trực tiếp

    [Theory]
    [InlineData(VmsCoreState.Stopped)]
    [InlineData(VmsCoreState.Starting)]
    [InlineData(VmsCoreState.Failed)]
    public void Direct_camera_is_unknown_while_the_core_is_not_running(VmsCoreState state)
    {
        var core = Running with { State = state };

        AssertStatus(Direct(Streams(DirectStreamPhase.Registered, online: true), core), CameraConnectionState.Unknown, CameraStatusReason.CoreNotRunning);
    }

    [Fact]
    public void Direct_camera_with_video_is_connected_with_its_picture_size()
    {
        Assert.Equal(
            new CameraStatus(CameraConnectionState.Connected, Codec: "H264", Width: 1920, Height: 1080),
            Direct(Streams(DirectStreamPhase.Registered, online: true)));
    }

    [Fact]
    public void Stream_without_video_is_not_connected() =>
        AssertStatus(Direct(Streams(DirectStreamPhase.Registered, online: true, video: false)), CameraConnectionState.Unknown, CameraStatusReason.Registering);

    [Theory]
    [InlineData(StreamFailure.Unauthorized, CameraConnectionState.Disconnected, CameraStatusReason.StreamUnauthorized)]
    [InlineData(StreamFailure.NotFound, CameraConnectionState.Disconnected, CameraStatusReason.StreamNotFound)]
    [InlineData(StreamFailure.Refused, CameraConnectionState.Disconnected, CameraStatusReason.StreamRefused)]
    [InlineData(StreamFailure.Timeout, CameraConnectionState.Disconnected, CameraStatusReason.StreamTimeout)]
    [InlineData(StreamFailure.Other, CameraConnectionState.Unknown, CameraStatusReason.StreamFailed)]
    public void Clear_answers_of_the_core_are_final_and_unknown_ones_are_not(StreamFailure failure, CameraConnectionState state, CameraStatusReason reason) =>
        AssertStatus(Direct(Streams(DirectStreamPhase.Failed, failure: failure)), state, reason);

    [Fact]
    public void Lost_stream_needs_three_lists_in_a_row()
    {
        var connected = Direct(Streams(DirectStreamPhase.Registered, online: true));

        Assert.Equal(connected, Direct(Streams(DirectStreamPhase.Registered)));
        Assert.Equal(connected, Direct(Streams(DirectStreamPhase.Registered)));
        AssertStatus(Direct(Streams(DirectStreamPhase.Registered)), CameraConnectionState.Disconnected, CameraStatusReason.StreamLost);
        AssertStatus(Direct(Streams(DirectStreamPhase.Registered, online: true)), CameraConnectionState.Connected, CameraStatusReason.None);
    }

    [Fact]
    public void Same_list_read_many_times_counts_once()
    {
        var connected = Direct(Streams(DirectStreamPhase.Registered, online: true));
        var once = Streams(DirectStreamPhase.Registered);

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(connected, Direct(once));
        }
    }

    [Fact]
    public void Just_registered_stream_gets_time_to_show_video()
    {
        for (var i = 0; i < 5; i++)
        {
            AssertStatus(
                Direct(Streams(DirectStreamPhase.Registered, since: _now - TimeSpan.FromSeconds(10))), CameraConnectionState.Unknown, CameraStatusReason.Registering);
        }
    }

    [Fact]
    public void Core_restart_does_not_report_lost_cameras()
    {
        Assert.Equal(CameraConnectionState.Connected, Direct(Streams(DirectStreamPhase.Registered, online: true)).State);

        // Core chết, lên phiên 2: ảnh chụp còn của phiên 1 (có lúc rỗng), rồi đang đăng ký lại, rồi có hình
        var session2 = Running with { Session = 2 };
        var seen = new List<CameraConnectionState>
        {
            Direct(Streams(DirectStreamPhase.Registered), Running with { State = VmsCoreState.Failed }).State,
            Direct(Streams(DirectStreamPhase.Registered), session2).State,
            Direct(Streams(DirectStreamPhase.Registering, core: session2), session2).State,
            Direct(Streams(DirectStreamPhase.Registered, core: session2, since: _now), session2).State,
            Direct(Streams(DirectStreamPhase.Registered, core: session2, since: _now - TimeSpan.FromSeconds(14)), session2).State,
            Direct(Streams(DirectStreamPhase.Registered, online: true, core: session2), session2).State,
        };

        Assert.DoesNotContain(CameraConnectionState.Disconnected, seen);
        Assert.Equal(CameraConnectionState.Connected, seen[^1]);
    }

    [Fact]
    public void Snapshot_of_an_older_core_session_says_nothing_about_this_session()
    {
        var session2 = Running with { Session = 2 };

        // Luồng của phiên cũ: không được coi là đang có hình, cũng không được đếm là vắng
        AssertStatus(Direct(Streams(DirectStreamPhase.Registered, online: true), session2), CameraConnectionState.Unknown, CameraStatusReason.Registering);
        for (var i = 0; i < 5; i++)
        {
            AssertStatus(Direct(Streams(DirectStreamPhase.Registered), session2), CameraConnectionState.Unknown, CameraStatusReason.Registering);
        }
    }

    [Fact]
    public void Old_stream_list_is_unknown_not_lost()
    {
        Direct(Streams(DirectStreamPhase.Registered, online: true));
        var stale = Streams(DirectStreamPhase.Registered) with { ListedAt = _now - TimeSpan.FromSeconds(31) };
        for (var i = 0; i < 5; i++)
        {
            AssertStatus(Direct(stale with { ListSequence = ++_listSequence }), CameraConnectionState.Unknown, CameraStatusReason.CoreDataStale);
        }

        AssertStatus(Direct(stale with { ListedAt = null }), CameraConnectionState.Unknown, CameraStatusReason.CoreDataStale);
    }

    [Fact]
    public void Unreadable_password_and_edited_camera_are_unknown()
    {
        AssertStatus(Direct(Streams(DirectStreamPhase.PasswordUnreadable)), CameraConnectionState.Unknown, CameraStatusReason.PasswordUnreadable);

        // Vừa sửa camera: ảnh chụp còn của cấu hình trước
        var edited = _direct with { Revision = 2 };
        AssertStatus(Direct(Streams(DirectStreamPhase.Registered, online: true), camera: edited), CameraConnectionState.Unknown, CameraStatusReason.Registering);
        AssertStatus(Direct(Streams(DirectStreamPhase.Failed, failure: StreamFailure.Unauthorized), camera: edited), CameraConnectionState.Unknown, CameraStatusReason.Registering);
    }

    [Fact]
    public void Deleted_cameras_have_no_status_and_come_back_fresh()
    {
        Direct(Streams(DirectStreamPhase.Registered, online: true));
        var deleted = _direct with { Deleted = true, Revision = 2 };
        Assert.Empty(_tracker.Update(Catalog(deleted), new Dictionary<Guid, VmsServerObservation>(), Running, DirectStreamSnapshot.Empty, _now));

        AssertStatus(Direct(Streams(DirectStreamPhase.Registered)), CameraConnectionState.Unknown, CameraStatusReason.Registering);
    }

    [Fact]
    public void Every_unknown_status_has_a_reason()
    {
        var statuses = new List<CameraStatus>
        {
            Vms(null), Vms(Poll(VmsChannelState.Starting)), Vms(Poll(VmsChannelState.Offline)), Vms(Poll(null, [])), Vms(_watch.Fail(CameraStatusReason.VmsBusy, Advance())),
            Direct(DirectStreamSnapshot.Empty), Direct(Streams(DirectStreamPhase.Registering)), Direct(Streams(DirectStreamPhase.Failed, failure: StreamFailure.Other)),
        };

        Assert.All(statuses.Where(s => s.State == CameraConnectionState.Unknown), s => Assert.NotEqual(CameraStatusReason.None, s.Reason));
        Assert.Equal(statuses.Count, statuses.Count(s => s.State == CameraConnectionState.Unknown));
    }

    // ───────────── Dùng chung

    private static CameraRow Row(CameraDraft draft) => new(Guid.NewGuid(), 1, draft, null, false);

    private static VmsProChannel[] Info(bool enabled = true, bool limited = false) =>
        [new VmsProChannel(Channel, "Cửa chính", "10.1.0.1", "H265", "H264", enabled, limited, false, VmsChannelState.Unknown)];

    private static CameraCatalogState Catalog(CameraRow camera, long serverRevision = 3) => CameraCatalogState.Create(
        [camera], [new VmsServerRow(Server, serverRevision, new VmsServerDraft("VMS", "10.1.1.1", 10243, "cms"), "enc", false)]);

    private DateTimeOffset Advance() => _now += TimeSpan.FromSeconds(15);

    private bool Ask(VmsChannelState? state) => _watch.ApplyStates(
        state is { } value ? new Dictionary<Guid, VmsChannelState> { [Channel] = value } : new Dictionary<Guid, VmsChannelState>(), [Channel], Advance());

    /// <summary>Một lần hỏi VMS sau 15 s; cần danh sách kênh thì trả <paramref name="list"/> (hoặc lỗi).</summary>
    private VmsServerObservation Poll(VmsChannelState? state, VmsProChannel[]? list = null, CameraStatusReason? listError = null)
    {
        if (Ask(state))
        {
            if (listError is { } error)
            {
                _watch.ApplyListError(error, _now);
            }
            else
            {
                _watch.ApplyList(list ?? Info(), _now);
            }
        }
        else if (list is not null && listError is null)
        {
            // Chưa tới lượt hỏi danh sách (30 s): nhịp sau mới hỏi
            return Poll(state, list);
        }

        return _watch.Complete(_now);
    }

    private CameraStatus Vms(VmsServerObservation? observation, CameraRow? camera = null, long serverRevision = 3)
    {
        var observations = new Dictionary<Guid, VmsServerObservation>();
        if (observation is not null)
        {
            observations[Server] = observation;
        }

        return _tracker.Update(Catalog(camera ?? _vmsCamera, serverRevision), observations, VmsCoreStatus.Stopped, DirectStreamSnapshot.Empty, _now)[_vmsCamera.Id];
    }

    private DirectStreamSnapshot Streams(
        DirectStreamPhase phase, bool online = false, bool video = true, StreamFailure? failure = null, DateTimeOffset? since = null, VmsCoreStatus? core = null)
    {
        var name = CoreStreamName.Of(_direct.Id);
        return new DirectStreamSnapshot(
            core ?? Running, _now, ++_listSequence,
            online ? new Dictionary<string, VmsCoreStream> { [name] = new(name, "H264", 1920, 1080, video) } : new Dictionary<string, VmsCoreStream>(),
            new Dictionary<Guid, DirectStreamView> { [_direct.Id] = new(_direct.Id, 1, phase, failure, since ?? _now - TimeSpan.FromMinutes(1)) });
    }

    private CameraStatus Direct(DirectStreamSnapshot streams, VmsCoreStatus? core = null, CameraRow? camera = null) =>
        _tracker.Update(Catalog(camera ?? _direct), new Dictionary<Guid, VmsServerObservation>(), core ?? Running, streams, _now)[_direct.Id];

    private static void AssertVms(CameraStatus status, CameraConnectionState state, CameraStatusReason reason) => AssertStatus(status, state, reason);

    private static void AssertStatus(CameraStatus status, CameraConnectionState state, CameraStatusReason reason) =>
        Assert.Equal((state, reason), (status.State, status.Reason));
}
