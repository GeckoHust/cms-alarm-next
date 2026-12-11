namespace CMSAlarmNext.Client.Presentation.Models;

public enum ArmState { Unknown, Armed, Disarmed }
public enum LinkState { Unknown, Online, Degraded, Offline }
public enum IncidentState { New, Acknowledged, Closed }
public enum IncidentKind { Alarm, Fault }
public enum DataState { Loading, Current, Empty, Error, Stale, Unsupported, NoPermission }
public enum DemoScenario { Normal, Empty, Error, Unsupported, Stale, Recover }
public record Site(Guid Id, string Name, ArmState Arm, LinkState Link);
public record Device(Guid Id, Guid SiteId, LinkState Link);
public record Input(Guid Id, Guid DeviceId);
// AlarmType: khoá loại báo động phía client / Mock (Server chưa có trường này); null = "Other".
public record Incident(Guid Id, Guid SiteId, int Priority, IncidentKind Kind, IncidentState State, DateTimeOffset RaisedAt, string Source, string? AlarmType = null);
// Kỳ thống kê Dashboard: Realtime = từ 0 h hôm nay; Day = 24 h gần nhất; Week = 7 ngày; Month = 30 ngày.
public enum StatsPeriod { Realtime, Day, Week, Month }
// SiteIds là tập trạm đã giao giữa quyền và phạm vi chọn — rỗng thì không truy vấn (fail-closed).
public record StatisticsQuery(StatsPeriod Period, IReadOnlySet<Guid> SiteIds, DemoScenario Scenario);
// ByGroup: số theo nhóm ưu tiên [0] Cao (P4–P3), [1] Trung bình (P2), [2] Thấp (P1–P0).
public record StatBucket(DateTimeOffset Start, bool Future, IReadOnlyList<int> ByGroup) { public int Total => ByGroup.Sum(); }
public record StatRow(string Key, IReadOnlyList<int> ByGroup) { public int Total => ByGroup.Sum(); }
// ByState: [New, Acknowledged, Closed]; ByStateGroup[state][group].
public record AlarmStatistics(long Revision, DateTimeOffset UpdatedAt, StatsPeriod Period, bool Supported, bool SupportsTypes,
    IReadOnlyList<int> ByState, IReadOnlyList<IReadOnlyList<int>> ByStateGroup, IReadOnlyList<StatBucket> Trend,
    IReadOnlyList<StatRow> Sources, IReadOnlyList<StatRow> Types)
{
    public int Total => ByState.Sum();
}
public record MonitorSnapshot(long Revision, DateTimeOffset UpdatedAt, IReadOnlyList<Site> Sites,
    IReadOnlyList<Device> Devices, IReadOnlyList<Input> Inputs, IReadOnlyList<Incident> Incidents,
    bool SupportsInputs = true, bool SupportsStatistics = true);
public record DemoSession(string Account, string Profile, IReadOnlySet<Guid> AllowedSites, IReadOnlySet<string> Capabilities);
public record SiteScope(bool AllAuthorized, IReadOnlySet<Guid> SelectedIds)
{
    public static SiteScope All { get; } = new(true, new HashSet<Guid>());
    public static SiteScope None { get; } = new(false, new HashSet<Guid>());
    public static SiteScope One(Guid id) => new(false, new HashSet<Guid> { id });
    public bool Allows(Guid id, IReadOnlySet<Guid> allowed) => allowed.Contains(id) && (AllAuthorized || SelectedIds.Contains(id));
}
public record DashboardTotals(int Sites, int Devices, int? Inputs, int OpenAlarms, int NewAlarms, int Armed, int UnknownArm, int UnknownLink);
public static class DashboardProjection
{
    public static MonitorSnapshot Filter(MonitorSnapshot snapshot, SiteScope scope, IReadOnlySet<Guid> allowed)
    {
        var sites = snapshot.Sites.Where(s => scope.Allows(s.Id, allowed)).DistinctBy(s => s.Id).ToArray();
        var ids = sites.Select(s => s.Id).ToHashSet();
        var devices = snapshot.Devices.Where(d => ids.Contains(d.SiteId)).DistinctBy(d => d.Id).ToArray();
        var deviceIds = devices.Select(d => d.Id).ToHashSet();
        return snapshot with { Sites = sites, Devices = devices,
            Inputs = snapshot.Inputs.Where(i => deviceIds.Contains(i.DeviceId)).DistinctBy(i => i.Id).ToArray(),
            Incidents = snapshot.Incidents.Where(i => ids.Contains(i.SiteId)).DistinctBy(i => i.Id).ToArray() };
    }
    public static DashboardTotals Count(MonitorSnapshot s)
    {
        var alarms = s.Incidents.DistinctBy(i => i.Id).Where(i => i.Kind == IncidentKind.Alarm && i.State != IncidentState.Closed).ToArray();
        return new(s.Sites.DistinctBy(x => x.Id).Count(), s.Devices.DistinctBy(x => x.Id).Count(),
            s.SupportsInputs ? s.Inputs.DistinctBy(x => x.Id).Count() : null, alarms.Length,
            alarms.Count(a => a.State == IncidentState.New), s.Sites.Count(x => x.Arm == ArmState.Armed),
            s.Sites.Count(x => x.Arm == ArmState.Unknown), s.Sites.Count(x => x.Link == LinkState.Unknown));
    }
    public static IReadOnlyList<Incident> Queue(MonitorSnapshot s) => s.Incidents
        .Where(i => i.Kind == IncidentKind.Alarm && i.State != IncidentState.Closed).DistinctBy(i => i.Id)
        .OrderByDescending(i => i.Priority).ThenBy(i => i.RaisedAt).ThenBy(i => i.Id).ToArray();
}
