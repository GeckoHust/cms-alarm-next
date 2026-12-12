using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Alarms;
using CMSAlarmNext.Client.Presentation.Modules.Notifications;

namespace CMSAlarmNext.Client.Presentation.Tests;

// V2-05: Notification Center của phiên — tin báo động / hệ thống, badge vụ chưa nhận, đọc / chưa đọc, mở đích.
public sealed class NotificationCenterTests
{
    private static readonly DemoSession Session = new("operator", "Operator", new HashSet<Guid> { FakeAlarms.SiteA }, new HashSet<string> { "Alarms", "Monitoring" });
    private readonly FakeAlarms _alarms = new();
    private readonly FakeStations _stations = new();
    private readonly List<(string Module, string Context)> _opened = [];

    private NotificationCenter Create(DemoSession? session = null, int capacity = NotificationCenter.DefaultCapacity, bool navigateResult = true)
        => new(_alarms, _stations, session ?? Session, new KeyText(), new FixedTime(), (m, c) => { _opened.Add((m, c)); return navigateResult; }, capacity: capacity);

    private static StationState Station(Guid? id = null, ArmState arm = ArmState.Disarmed, LinkState link = LinkState.Online, long version = 1)
        => new(id ?? FakeAlarms.SiteA, "ST-01", 1, arm, link, version, FakeAlarms.Now, true);

    [Fact] public async Task Badge_counts_unacknowledged_in_scope_and_is_unknown_until_loaded()
    {
        _alarms.Add(4); _alarms.Add(2, IncidentState.Acknowledged); _alarms.Add(3, site: FakeAlarms.SiteB);
        using var center = Create();
        Assert.Equal("—", center.Badge); Assert.Null(center.Unacknowledged);
        await center.RefreshAsync();
        Assert.Equal("1", center.Badge);
        _alarms.Raise(_alarms.Create(2), isNew: true);
        _alarms.Raise(_alarms.Create(4, FakeAlarms.SiteB), isNew: true);           // ngoài quyền
        Assert.Equal("2", center.Badge);
        Assert.Single(center.Items);
    }

    [Fact] public async Task Badge_stays_unknown_when_load_fails_or_alarms_not_permitted()
    {
        _alarms.QueryError = new InvalidOperationException("mất kết nối");
        using (var center = Create()) { await center.RefreshAsync(); Assert.Equal("—", center.Badge); }
        _alarms.QueryError = null;
        using var restricted = Create(Session with { Capabilities = new HashSet<string> { "Monitoring" } });
        await restricted.RefreshAsync();
        _alarms.Raise(_alarms.Create(4), isNew: true);
        Assert.Equal("—", restricted.Badge); Assert.Empty(restricted.Items);
    }

    [Fact] public async Task Update_of_incident_changes_item_status_and_badge_without_duplicating()
    {
        using var center = Create(); await center.RefreshAsync();
        var record = _alarms.Create(3);
        _alarms.Raise(record, isNew: true);
        _alarms.Raise(record, isNew: true);                                              // trùng
        var item = Assert.Single(center.Items);
        Assert.Equal("Alarm", item.Status); Assert.Equal("High", item.Tone); Assert.Equal("1", center.Badge);
        _alarms.Raise(record with { State = IncidentState.Acknowledged, AcknowledgedBy = "operator-2", Version = 2 }, isNew: false);
        Assert.Equal("NotifAcknowledgedBy", item.Status); Assert.Equal("0", center.Badge);
        _alarms.Raise(record, isNew: false);                                             // bản cũ hơn tới muộn
        Assert.Equal("NotifAcknowledgedBy", item.Status); Assert.Equal("0", center.Badge);
        Assert.Single(center.Items);
    }

    [Fact] public void Station_events_create_system_items_and_own_arm_change_is_ignored()
    {
        using var center = Create();
        _stations.Raise(Station(), Station(link: LinkState.Offline, version: 2), null);
        _stations.Raise(Station(link: LinkState.Offline, version: 2), Station(version: 3), null);
        _stations.Raise(Station(version: 3), Station(arm: ArmState.Armed, version: 4), "trucban2");
        _stations.Raise(Station(arm: ArmState.Armed, version: 4), Station(version: 5), "operator");      // chính mình
        _stations.Raise(Station(FakeAlarms.SiteB), Station(FakeAlarms.SiteB, link: LinkState.Offline), null);   // ngoài quyền
        _stations.Raise(null, Station(link: LinkState.Offline), null);                                    // không biết trước
        Assert.Equal([NotificationKind.ArmChangedByOther, NotificationKind.StationOnline, NotificationKind.StationOffline], center.Items.Select(i => i.Kind));
        Assert.All(center.Items, i => Assert.Equal(NotificationGroup.System, i.Group));
        center.ReportArmUnknown(FakeAlarms.SiteA, "ST-01", "abc123");
        center.ReportArmUnknown(FakeAlarms.SiteB, "ST-02", "zzz");
        Assert.Equal(NotificationKind.ArmUnknown, center.Items[0].Kind); Assert.Contains("abc123", center.Items[0].Subtitle);
        Assert.Equal(4, center.Items.Count);
    }

    [Fact] public void Filter_unread_only_and_mark_all_read_per_tab_do_not_touch_other_tab_or_incident()
    {
        using var center = Create();
        var record = _alarms.Create(2);
        _alarms.Raise(record, isNew: true);
        _stations.Raise(Station(), Station(link: LinkState.Offline, version: 2), null);
        Assert.Equal(2, center.Visible.Count);
        Assert.Equal(["NotifTabAll (2)", "NotifTabAlarm (1)", "NotifTabSystem (1)"], center.Tabs.Select(t => t.Label));
        center.Filter = NotificationFilter.Alarm;
        Assert.Equal(NotificationGroup.Alarm, Assert.Single(center.Visible).Group);
        center.MarkAllReadCommand.Execute(null);
        Assert.Equal(0, center.UnreadCount(NotificationFilter.Alarm)); Assert.Equal(1, center.UnreadCount(NotificationFilter.System));
        Assert.Equal(IncidentState.New, _alarms.Items[record.Id].State); Assert.Equal(0, _alarms.AckCalls);
        center.Filter = NotificationFilter.All; center.UnreadOnly = true;
        Assert.Equal(NotificationGroup.System, Assert.Single(center.Visible).Group);
        Assert.Equal("NotifNoUnread", center.EmptyText);
        center.SetFilterCommand.Execute(NotificationFilter.System); center.MarkAllReadCommand.Execute(null);
        Assert.True(center.IsEmpty);
    }

    [Fact] public void Capacity_drops_oldest_and_burst_of_100_counts_correctly()
    {
        using var center = Create(capacity: 50);
        var first = _alarms.Create(1);
        _alarms.Raise(first, isNew: true);
        for (var i = 0; i < 100; i++) _alarms.Raise(_alarms.Create(i % 5), isNew: true);
        Assert.Equal(50, center.Items.Count); Assert.Equal(50, center.Visible.Count);
        Assert.DoesNotContain(center.Items, x => x.IncidentId == first.Id);
        Assert.Equal(50, center.UnreadCount(NotificationFilter.Alarm));
        // Tin đã bị bỏ khỏi danh sách: cập nhật sau đó không tạo lại tin.
        _alarms.Raise(first with { State = IncidentState.Acknowledged, Version = 2 }, isNew: false);
        Assert.Equal(50, center.Items.Count);
    }

    [Fact] public void Open_navigates_to_incident_or_station_marks_read_and_reports_failure()
    {
        using var center = Create();
        var record = _alarms.Create(4);
        _alarms.Raise(record, isNew: true);
        _stations.Raise(Station(), Station(link: LinkState.Offline, version: 2), null);
        var system = center.Items[0]; var alarm = center.Items[1];
        center.OpenCommand.Execute(alarm);
        Assert.Equal(("Alarms", "incident=" + record.Id + ";site=" + FakeAlarms.SiteA), _opened[^1]);
        Assert.True(alarm.IsRead); Assert.False(center.HasMessage);
        center.OpenCommand.Execute(system);
        Assert.Equal(("Monitoring", "site=" + FakeAlarms.SiteA), _opened[^1]);
        Assert.Equal(IncidentState.New, _alarms.Items[record.Id].State);

        using var failing = Create(navigateResult: false);
        _alarms.Raise(_alarms.Create(3), isNew: true);
        failing.OpenCommand.Execute(failing.Items[0]);
        Assert.Equal("NotifOpenFailed", failing.Message);
    }

    [Fact] public void Dispose_clears_items_and_ignores_later_events()
    {
        var center = Create();
        _alarms.Raise(_alarms.Create(4), isNew: true);
        center.Dispose();
        Assert.Empty(center.Items); Assert.Equal("—", center.Badge);
        _alarms.Raise(_alarms.Create(4), isNew: true);
        _stations.Raise(Station(), Station(link: LinkState.Offline, version: 2), null);
        Assert.Empty(center.Items);
    }

    [Fact] public void Header_and_popup_share_one_mute_state_and_new_alarm_unmutes()
    {
        using var popup = new AlarmPopupManager(_alarms, Session, new KeyText(), new FixedTime(), (_, _) => { });
        popup.Receive(_alarms.Create(3), isNew: true);
        popup.MuteCommand.Execute(null);
        Assert.True(popup.Muted);
        popup.Muted = false;                                                             // nút ở header ghi vào cùng trạng thái
        Assert.True(popup.IsAlerting);
        popup.Muted = true;
        popup.Receive(_alarms.Create(4), isNew: true);
        Assert.False(popup.Muted);
    }

    private sealed class FakeStations : IMonitoringService
    {
        public event EventHandler<StationChangedEventArgs>? Changed;
        public void Raise(StationState? before, StationState now, string? actor) => Changed?.Invoke(this, new(before, now, actor));
        public Task<MonitoringSnapshot> QueryAsync(DemoSession session, DemoScenario scenario, CancellationToken cancellationToken) => Task.FromResult(new MonitoringSnapshot(FakeAlarms.Now, [], [], []));
    }
}
