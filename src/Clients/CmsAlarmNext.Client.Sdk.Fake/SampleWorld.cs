using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Client.Sdk.Fake;

/// <summary>
/// Dữ liệu trực ban MẪU, cố định (cùng mốc giờ ⇒ cùng kết quả). Đủ ca để soát giao diện: site Local, site mất kết nối hẳn,
/// site mất một phần, site nhiều báo động, tên rất dài, site không có thiết bị, vụ đã có người nhận, sự kiện lặp.
/// Thời điểm tính lùi từ <c>now</c> để màn hình trông như đang trực.
/// </summary>
public static class SampleWorld
{
    public static readonly SiteKey LongBien = Site(1);
    public static readonly SiteKey CauGiay = Site(2);
    public static readonly SiteKey BacNinh = Site(3);
    public static readonly SiteKey DongDa = Site(4);
    public static readonly SiteKey HaiPhong = Site(5);
    public static readonly SiteKey HungYen = Site(6);
    public static readonly SiteKey HoaSen = Site(7);
    public static readonly SiteKey ThanhXuan = Site(8);
    public static readonly SiteKey QuangMinh = Site(9);
    public static readonly SiteKey MyDinh = Site(10);
    public static readonly SiteKey DaNang = Site(11);

    private static readonly UserRef Operator2 = new("trucban2", "trucban2");

    public static MonitorSnapshot Create(DateTimeOffset now)
    {
        var sites = new List<SiteDto>
        {
            new(SiteKey.Local, "Local — Trung tâm giám sát", "Máy chủ tại chỗ"),
            new(LongBien, "Kho Long Biên", "12 Nguyễn Văn Cừ, Long Biên, Hà Nội"),
            new(CauGiay, "Văn phòng Cầu Giấy", "88 Trần Duy Hưng, Cầu Giấy, Hà Nội"),
            new(BacNinh, "Nhà xưởng Bắc Ninh", "KCN Quế Võ, Bắc Ninh"),
            new(DongDa, "Cửa hàng Đống Đa", "201 Tây Sơn, Đống Đa, Hà Nội"),
            new(HaiPhong, "Chi nhánh Hải Phòng", "5 Lạch Tray, Ngô Quyền, Hải Phòng"),
            new(HungYen, "Kho lạnh Hưng Yên", "KCN Phố Nối A, Hưng Yên"),
            new(HoaSen, "Trường mầm non Hoa Sen", "17 Hoàng Quốc Việt, Cầu Giấy, Hà Nội"),
            new(ThanhXuan, "Ngân hàng — Phòng giao dịch Thanh Xuân", "310 Nguyễn Trãi, Thanh Xuân, Hà Nội"),
            new(QuangMinh, "Trung tâm phân phối hàng hoá miền Bắc — Khu công nghiệp Quang Minh, Mê Linh (kho số 3, cổng phía tây)",
                "Lô B4, KCN Quang Minh, Mê Linh, Hà Nội"),
            new(MyDinh, "Bãi xe Mỹ Đình", "Lê Đức Thọ, Nam Từ Liêm, Hà Nội"),
            new(DaNang, "Showroom Đà Nẵng", "45 Nguyễn Văn Linh, Hải Châu, Đà Nẵng"),
        };

        var status = new List<SiteStatusDto>
        {
            Status(SiteKey.Local, ArmState.Armed, LinkHealth.Online, now.AddHours(-9), "admin"),
            Status(LongBien, ArmState.Armed, LinkHealth.Online, now.AddHours(-3), "trucban1"),
            Status(CauGiay, ArmState.Armed, LinkHealth.Online, now.AddHours(-2.5), "trucban2"),
            Status(BacNinh, ArmState.Armed, LinkHealth.Degraded, now.AddHours(-12), "trucban1"),
            Status(DongDa, ArmState.Disarmed, LinkHealth.Online, now.AddMinutes(-50), "trucban1"),
            new(HaiPhong, ArmState.Unknown, 0, LinkHealth.Offline, null, null),
            Status(HungYen, ArmState.Armed, LinkHealth.Online, now.AddHours(-20), "admin"),
            Status(HoaSen, ArmState.Disarmed, LinkHealth.Online, now.AddHours(-1.2), "trucban2"),
            Status(ThanhXuan, ArmState.Armed, LinkHealth.Online, now.AddHours(-4), "trucban1"),
            Status(QuangMinh, ArmState.Armed, LinkHealth.Online, now.AddHours(-30), "admin"),
            new(MyDinh, ArmState.Disarmed, 1, LinkHealth.Unknown, null, null),
            Status(DaNang, ArmState.Armed, LinkHealth.Online, now.AddHours(-6), "trucban2"),
        };

        var devices = new List<DeviceStatusDto>
        {
            Device(1, SiteKey.Local, "Tủ trung tâm", "192.168.0.20", LinkHealth.Online),
            Device(2, LongBien, "ADAM-6060 #1 — Kho 1", "192.168.10.21", LinkHealth.Online),
            Device(3, LongBien, "ADAM-6060 #2 — Kho 2", "192.168.10.22", LinkHealth.Online),
            Device(4, CauGiay, "ADAM-6060 — Sảnh", "192.168.20.21", LinkHealth.Online),
            Device(5, BacNinh, "ADAM-6060 #1 — Xưởng A", "10.1.3.21", LinkHealth.Online),
            Device(6, BacNinh, "ADAM-6060 #2 — Xưởng B", "10.1.3.22", LinkHealth.Offline),
            Device(7, DongDa, "ADAM-6060 — Cửa hàng", "192.168.40.21", LinkHealth.Online),
            Device(8, HaiPhong, "ADAM-6060 — Chi nhánh", "10.5.0.21", LinkHealth.Offline),
            Device(9, HungYen, "ADAM-6060 #1 — Kho lạnh 1–6", "10.6.0.21", LinkHealth.Online),
            Device(10, HungYen, "ADAM-6060 #2 — Kho lạnh 7–12", "10.6.0.22", LinkHealth.Online),
            Device(11, HoaSen, "ADAM-6060 — Trường", "192.168.70.21", LinkHealth.Online),
            Device(12, ThanhXuan, "ADAM-6060 — Kho tiền", "192.168.80.21", LinkHealth.Online),
            Device(13, QuangMinh, "ADAM-6060 — Kho số 3", "10.9.3.21", LinkHealth.Online),
            Device(14, DaNang, "ADAM-6060 — Showroom", "192.168.110.21", LinkHealth.Online),
        };

        var incidents = new List<IncidentDto>
        {
            Alarm(1, LongBien, 4, "Cửa cuốn 1 (DI1)", now.AddMinutes(-2), occurrences: 3, lastEvent: now.AddSeconds(-40)),
            Alarm(2, LongBien, 2, "Kính vỡ kho 2 (DI4)", now.AddMinutes(-9)),
            Alarm(3, CauGiay, 3, "Hồng ngoại sảnh (DI3)", now.AddMinutes(-4), owner: Operator2, acknowledgedAt: now.AddMinutes(-3)),
            Alarm(4, ThanhXuan, 4, "Nút khẩn quầy giao dịch (DI2)", now.AddMinutes(-1), code: EventCodes.Alarm),
            Alarm(5, QuangMinh, 1, "Cửa thoát hiểm phía tây (DI5)", now.AddMinutes(-26)),
            Fault(6, BacNinh, 1, "ADAM-6060 #2 — Xưởng B", now.AddMinutes(-15)),
            Fault(7, HaiPhong, 2, "ADAM-6060 — Chi nhánh", now.AddMinutes(-48), owner: Operator2, acknowledgedAt: now.AddMinutes(-40)),
            Fault(8, ThanhXuan, 3, "Phá hoại hộp đấu nối (DI6)", now.AddMinutes(-6), code: EventCodes.Tamper),
        };

        // Site nhiều báo động: 12 cảm biến cửa kho lạnh, ưu tiên xen kẽ — kiểm cuộn và sắp xếp hàng đợi.
        for (var n = 1; n <= 12; n++)
        {
            incidents.Add(Alarm(
                100 + n,
                HungYen,
                n % 3 + 1,
                string.Create(CultureInfo.InvariantCulture, $"Cửa kho lạnh {n} (DI{(n - 1) % 6 + 1})"),
                now.AddMinutes(-(30 + n * 3))));
        }

        return new MonitorSnapshot(now, sites, status, devices, incidents, Events(now, incidents));
    }

    private static List<EventDto> Events(DateTimeOffset now, IReadOnlyList<IncidentDto> incidents)
    {
        var raw = new List<(DateTimeOffset At, SiteKey Site, string Code, string Source, Guid? Incident, string? Actor)>
        {
            (now.AddHours(-3), LongBien, EventCodes.Armed, "Kho Long Biên", null, "trucban1"),
            (now.AddHours(-2.5), CauGiay, EventCodes.Armed, "Văn phòng Cầu Giấy", null, "trucban2"),
            (now.AddHours(-1.2), HoaSen, EventCodes.Disarmed, "Trường mầm non Hoa Sen", null, "trucban2"),
            (now.AddMinutes(-50), DongDa, EventCodes.Disarmed, "Cửa hàng Đống Đa", null, "trucban1"),
            (now.AddMinutes(-35), DongDa, EventCodes.LinkLost, "ADAM-6060 — Cửa hàng", null, null),
            (now.AddMinutes(-33), DongDa, EventCodes.LinkRestored, "ADAM-6060 — Cửa hàng", null, null),
            (now.AddMinutes(-12), DaNang, EventCodes.Alarm, "Cửa kính mặt tiền (DI1)", null, null),
            (now.AddMinutes(-11), DaNang, EventCodes.Restore, "Cửa kính mặt tiền (DI1)", null, null),
        };

        foreach (var incident in incidents)
        {
            raw.Add((incident.RaisedAt, incident.Site, incident.EventCode, incident.SourceName, incident.Id, null));
            for (var i = 1; i < incident.Occurrences; i++)
            {
                var at = incident.RaisedAt + (incident.LastEventAt - incident.RaisedAt) * i / (incident.Occurrences - 1);
                raw.Add((at, incident.Site, incident.EventCode, incident.SourceName, incident.Id, null));
            }

            if (incident.AcknowledgedAt is { } acknowledgedAt)
            {
                raw.Add((acknowledgedAt, incident.Site, EventCodes.Acknowledged, incident.SourceName, incident.Id, incident.Owner?.DisplayName));
            }
        }

        // Id tăng theo thời gian như Server cấp.
        return raw
            .OrderBy(e => e.At)
            .Select((e, index) => new EventDto(index + 1, e.At, e.Site, e.Code, e.Source, e.Incident, e.Actor))
            .ToList();
    }

    /// <summary>Id thiết bị mẫu số <paramref name="n"/> (1–14) — bản đồ mẫu đặt kênh của các thiết bị này.</summary>
    public static Guid DeviceId(int n) => Id(0xde71, n);

    private static SiteKey Site(int n) => new(Id(0x5173, n));

    private static Guid Id(int kind, int n) =>
        Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"{kind:x8}-0000-4000-8000-{n:x12}"));

    private static SiteStatusDto Status(SiteKey site, ArmState arm, LinkHealth link, DateTimeOffset changedAt, string by) =>
        new(site, arm, 1, link, changedAt, by);

    private static DeviceStatusDto Device(int n, SiteKey site, string name, string address, LinkHealth link) =>
        new(DeviceId(n), site, name, "ADAM-6060", address, link);

    private static IncidentDto Alarm(
        int n,
        SiteKey site,
        int priority,
        string source,
        DateTimeOffset raisedAt,
        int occurrences = 1,
        DateTimeOffset? lastEvent = null,
        UserRef? owner = null,
        DateTimeOffset? acknowledgedAt = null,
        string code = EventCodes.Alarm) =>
        Incident(n, IncidentKind.Alarm, site, priority, source, raisedAt, occurrences, lastEvent, owner, acknowledgedAt, code);

    private static IncidentDto Fault(
        int n,
        SiteKey site,
        int priority,
        string source,
        DateTimeOffset raisedAt,
        UserRef? owner = null,
        DateTimeOffset? acknowledgedAt = null,
        string code = EventCodes.LinkLost) =>
        Incident(n, IncidentKind.Fault, site, priority, source, raisedAt, 1, null, owner, acknowledgedAt, code);

    private static IncidentDto Incident(
        int n,
        IncidentKind kind,
        SiteKey site,
        int priority,
        string source,
        DateTimeOffset raisedAt,
        int occurrences,
        DateTimeOffset? lastEvent,
        UserRef? owner,
        DateTimeOffset? acknowledgedAt,
        string code) =>
        new(
            Id(0x1c1d, n),
            1,
            kind,
            priority,
            owner is null ? IncidentState.New : IncidentState.Acknowledged,
            site,
            source,
            code,
            raisedAt,
            lastEvent ?? raisedAt,
            occurrences,
            owner,
            acknowledgedAt);
}
