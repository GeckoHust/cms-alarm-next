using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Desktop.Presentation.Dashboard;

/// <summary>
/// Mức "xấu nhất" của một site trên Tổng quan — số lớn hơn là xấu hơn (sắp giảm dần). Kế hoạch dashboard client mục 2.2.
/// </summary>
public enum SiteSeverity
{
    Normal = 0,

    /// <summary>Một phần thiết bị mất kết nối.</summary>
    Degraded = 1,

    /// <summary>ARM hoặc kết nối không rõ — không bao giờ coi là bình thường / DISARM.</summary>
    Unknown = 2,

    /// <summary>Mất kết nối hẳn.</summary>
    Offline = 3,

    /// <summary>Có sự cố đang mở.</summary>
    Fault = 4,

    /// <summary>Có báo động đang mở.</summary>
    Alarm = 5,
}

/// <summary>Luật mức xấu nhất: Báo động &gt; Sự cố &gt; Mất kết nối hẳn &gt; Không rõ (ARM / kết nối) &gt; Mất một phần &gt; Bình thường.</summary>
public static class SiteSeverityRule
{
    public static SiteSeverity Evaluate(ArmState arm, LinkHealth link, int openAlarms, int openFaults)
    {
        if (openAlarms > 0)
        {
            return SiteSeverity.Alarm;
        }

        if (openFaults > 0)
        {
            return SiteSeverity.Fault;
        }

        if (link == LinkHealth.Offline)
        {
            return SiteSeverity.Offline;
        }

        if (arm == ArmState.Unknown || link == LinkHealth.Unknown)
        {
            return SiteSeverity.Unknown;
        }

        return link == LinkHealth.Degraded ? SiteSeverity.Degraded : SiteSeverity.Normal;
    }
}

/// <summary>Trạng thái một site trên Tổng quan. Site không có bản ghi trạng thái ⇒ ARM / kết nối Không rõ.</summary>
public sealed record DashboardSiteState(
    SiteKey Site,
    string Name,
    ArmState Arm,
    LinkHealth Link,
    int OpenAlarms,
    int OpenFaults,
    SiteSeverity Severity);

/// <summary>
/// Số liệu "hiện tại" của Tổng quan, tính thuần từ ảnh chụp trực ban (cùng nguồn với hàng đợi ⇒ số luôn khớp).
/// Vụ đang mở = mọi vụ trong ảnh chụp có trạng thái khác Đã đóng (như <c>OperatorViewModel</c>).
/// </summary>
public sealed record DashboardSummary(
    DateTimeOffset AsOf,
    int OpenAlarms,
    int NewAlarms,
    int OpenFaults,
    int NewFaults,
    int Sites,
    int SitesArmed,
    int SitesDisarmed,
    int SitesArmUnknown,
    int SitesOffline,
    int SitesDegraded,
    int SitesLinkUnknown,
    int Devices,
    int DevicesOnline,
    int DevicesOffline,
    int DevicesOther,
    IncidentDto? OldestUnacknowledged,
    IReadOnlyList<IncidentDto> LongestWaiting,
    IReadOnlyList<DashboardSiteState> SiteStates)
{
    /// <summary>Số dòng "vụ chờ lâu nhất" mặc định.</summary>
    public const int DefaultWaitingCount = 5;

    private static readonly StringComparer NameOrder = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true);

    public int AcknowledgedAlarms => OpenAlarms - NewAlarms;

    public static DashboardSummary From(MonitorSnapshot snapshot, int waitingCount = DefaultWaitingCount)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentOutOfRangeException.ThrowIfNegative(waitingCount);

        var open = snapshot.OpenIncidents.Where(i => i.State != IncidentState.Closed).ToList();
        var alarms = open.Where(i => i.Kind == IncidentKind.Alarm).ToList();
        var faults = open.Where(i => i.Kind == IncidentKind.Fault).ToList();

        // Trùng khoá (dữ liệu lỗi) thì lấy bản ghi đầu — không ném lỗi làm mất cả Tổng quan.
        var statusBySite = new Dictionary<SiteKey, SiteStatusDto>();
        foreach (var status in snapshot.Status)
        {
            statusBySite.TryAdd(status.Site, status);
        }

        var siteStates = snapshot.Sites
            .DistinctBy(s => s.Site)
            .Select(site =>
            {
                var status = statusBySite.GetValueOrDefault(site.Site);
                var arm = status?.Arm ?? ArmState.Unknown;
                var link = status?.Link ?? LinkHealth.Unknown;
                var siteAlarms = alarms.Count(i => i.Site == site.Site);
                var siteFaults = faults.Count(i => i.Site == site.Site);
                return new DashboardSiteState(
                    site.Site, site.Name, arm, link, siteAlarms, siteFaults, SiteSeverityRule.Evaluate(arm, link, siteAlarms, siteFaults));
            })
            .OrderByDescending(s => s.Severity)
            .ThenBy(s => s.Site.IsLocal ? 0 : 1)
            .ThenBy(s => s.Name, NameOrder)
            .ToList();

        // Chờ lâu nhất: vụ cũ nhất trước; cùng lúc thì ưu tiên cao trước, rồi id để thứ tự ổn định.
        var byWait = open
            .OrderBy(i => i.RaisedAt)
            .ThenByDescending(i => i.Priority)
            .ThenBy(i => i.Id)
            .ToList();

        return new DashboardSummary(
            snapshot.ServerTime,
            alarms.Count,
            alarms.Count(i => i.State == IncidentState.New),
            faults.Count,
            faults.Count(i => i.State == IncidentState.New),
            siteStates.Count,
            siteStates.Count(s => s.Arm == ArmState.Armed),
            siteStates.Count(s => s.Arm == ArmState.Disarmed),
            siteStates.Count(s => s.Arm == ArmState.Unknown),
            siteStates.Count(s => s.Link == LinkHealth.Offline),
            siteStates.Count(s => s.Link == LinkHealth.Degraded),
            siteStates.Count(s => s.Link == LinkHealth.Unknown),
            snapshot.Devices.Count,
            snapshot.Devices.Count(d => d.Link == LinkHealth.Online),
            snapshot.Devices.Count(d => d.Link == LinkHealth.Offline),
            snapshot.Devices.Count(d => d.Link is not LinkHealth.Online and not LinkHealth.Offline),
            byWait.FirstOrDefault(i => i.State == IncidentState.New),
            byWait.Take(waitingCount).ToList(),
            siteStates);
    }
}
