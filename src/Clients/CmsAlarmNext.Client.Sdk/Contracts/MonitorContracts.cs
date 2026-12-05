namespace CmsAlarmNext.Client.Sdk.Contracts;

// Hợp đồng TẠM màn hình trực ban (kế hoạch client trực ban mục 2.3). Bản ghi bất biến, thời gian UTC, enum gửi dạng chuỗi.
// TB-02 chỉ có phần đủ dựng khung; TB-03 bổ sung luồng realtime, lệnh, phiên.

/// <summary>Khoá site. Site Local (máy chủ tại chỗ) = <see cref="Guid.Empty"/> — không dùng null.</summary>
public readonly record struct SiteKey(Guid Value)
{
    public static readonly SiteKey Local = new(Guid.Empty);

    public bool IsLocal => Value == Guid.Empty;
}

/// <summary>Trạng thái ARM của site. <see cref="Unknown"/> không bao giờ được hiểu là DISARM.</summary>
public enum ArmState
{
    Unknown,
    Armed,
    Disarmed,
}

/// <summary>Tình trạng kết nối (site gộp từ thiết bị, hoặc từng thiết bị).</summary>
public enum LinkHealth
{
    Unknown,
    Online,

    /// <summary>Một phần thiết bị mất kết nối.</summary>
    Degraded,
    Offline,
}

public enum IncidentKind
{
    /// <summary>Báo động — hàng đợi đỏ.</summary>
    Alarm,

    /// <summary>Sự cố kỹ thuật (mất kết nối, lỗi thiết bị…) — hàng đợi vàng.</summary>
    Fault,
}

public enum IncidentState
{
    New,
    Acknowledged,
    Closed,
}

public sealed record UserRef(string Login, string DisplayName);

public sealed record SiteDto(SiteKey Site, string Name, string? Address);

public sealed record SiteStatusDto(
    SiteKey Site,
    ArmState Arm,
    long ArmVersion,
    LinkHealth Link,
    DateTimeOffset? ArmChangedAt,
    string? ArmChangedBy);

public sealed record DeviceStatusDto(Guid DeviceId, SiteKey Site, string Name, string Model, string Address, LinkHealth Link);

/// <param name="Priority">0–4, 4 cao nhất (như luật cảnh báo của Core).</param>
/// <param name="SourceName">Tên nguồn hiển thị, vd "Cửa cuốn 1 (DI1)".</param>
/// <param name="EventCode">Mã sự kiện; client dịch qua resx <c>Event_&lt;mã&gt;</c>.</param>
public sealed record IncidentDto(
    Guid Id,
    long Version,
    IncidentKind Kind,
    int Priority,
    IncidentState State,
    SiteKey Site,
    string SourceName,
    string EventCode,
    DateTimeOffset RaisedAt,
    DateTimeOffset LastEventAt,
    int Occurrences,
    UserRef? Owner,
    DateTimeOffset? AcknowledgedAt);

/// <param name="Code">Mã sự kiện; client dịch qua resx <c>Event_&lt;mã&gt;</c>, không có thì hiện mã.</param>
public sealed record EventDto(
    long Id,
    DateTimeOffset At,
    SiteKey Site,
    string Code,
    string SourceName,
    Guid? IncidentId,
    string? Actor);

/// <summary>Ảnh chụp toàn cảnh trực ban tại một thời điểm.</summary>
public sealed record MonitorSnapshot(
    DateTimeOffset ServerTime,
    IReadOnlyList<SiteDto> Sites,
    IReadOnlyList<SiteStatusDto> Status,
    IReadOnlyList<DeviceStatusDto> Devices,
    IReadOnlyList<IncidentDto> OpenIncidents,
    IReadOnlyList<EventDto> RecentEvents);

/// <summary>Mã sự kiện dùng chung client ↔ Server.</summary>
public static class EventCodes
{
    public const string Alarm = "alarm";
    public const string Restore = "restore";
    public const string LinkLost = "link_lost";
    public const string LinkRestored = "link_restored";
    public const string Armed = "armed";
    public const string Disarmed = "disarmed";
    public const string Acknowledged = "acknowledged";
    public const string Returned = "returned";
    public const string Closed = "closed";
    public const string Tamper = "tamper";
}
