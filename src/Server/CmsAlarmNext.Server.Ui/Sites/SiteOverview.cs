using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Sites;

/// <summary>Đếm kết nối của một nhóm thiết bị / camera (không tính đối tượng đã xoá). <see cref="Unknown"/> không bao giờ được coi là mất kết nối.</summary>
public sealed record ConnectionCounts(int Total, int Connected, int Disconnected, int Disabled, int Unknown)
{
    public static ConnectionCounts Empty { get; } = new(0, 0, 0, 0, 0);

    /// <summary>Số đang bật (để tính tỉ lệ kết nối).</summary>
    public int Active => Total - Disabled;

    public ConnectionCounts Add(ConnectionCounts other) => new(
        Total + other.Total, Connected + other.Connected, Disconnected + other.Disconnected, Disabled + other.Disabled, Unknown + other.Unknown);
}

/// <summary>Màu chấm trạng thái của thẻ site.</summary>
public enum SiteHealth
{
    /// <summary>Danh mục thiết bị / camera chưa nạp.</summary>
    Unknown,

    /// <summary>Chưa có thiết bị, camera nào.</summary>
    Idle,

    Ok,

    /// <summary>Có thiết bị / camera mất kết nối hoặc chưa rõ.</summary>
    Trouble,

    /// <summary>Có đầu vào đang báo.</summary>
    Alarm,
}

/// <summary>
/// Số liệu một thẻ site. Giá trị null = danh mục tương ứng chưa nạp (hiện "—"), không phải 0.
/// Thẻ Local (GD-05f): <paramref name="Maps"/> = số bản đồ chung (bản đồ không gắn site — hiện ở mọi site).
/// </summary>
public sealed record SiteSummary(
    SiteSelection Selection,
    string Name,
    string Description,
    ConnectionCounts? Devices,
    ConnectionCounts? Cameras,
    int? Maps,
    int? Rules,
    int? Alarms,
    ArmState Arm = ArmState.Unknown)
{
    public SiteHealth Health =>
        Alarms > 0 ? SiteHealth.Alarm
        : Devices is null || Cameras is null ? SiteHealth.Unknown
        : Devices.Disconnected + Devices.Unknown + Cameras.Disconnected + Cameras.Unknown > 0 ? SiteHealth.Trouble
        : Devices.Total + Cameras.Total == 0 ? SiteHealth.Idle
        : SiteHealth.Ok;
}

/// <summary>
/// Toàn hệ thống: thẻ Local + thẻ từng site + tổng. <paramref name="SitesLoaded"/> false = danh mục site chưa nạp (chỉ có thẻ Local).
/// <paramref name="SiteCount"/> tính cả Local.
/// </summary>
public sealed record SystemOverview(
    bool SitesLoaded,
    IReadOnlyList<SiteSummary> Sites,
    int SiteCount,
    ConnectionCounts? Devices,
    ConnectionCounts? Cameras,
    int Alarms);

/// <summary>Nguồn dữ liệu đã đọc cho một lượt tính; null = danh mục chưa nạp.</summary>
public sealed record SiteOverviewInput(
    IReadOnlyList<DeviceSite>? Sites,
    IReadOnlyList<DeviceRecord>? Devices,
    IReadOnlyList<Camera>? Cameras,
    IReadOnlyDictionary<Guid, CameraStatus>? CameraStatuses,
    IReadOnlyList<MapRow>? Maps,
    IReadOnlyList<AlarmRuleRow>? Rules,
    IReadOnlyList<MapAlarm> Alarms,
    ArmCatalogState? Arms = null);

/// <summary>
/// Tính số liệu trang Tổng quan hệ thống theo site (GD-05c). Thuần, không đọc danh mục: trang đọc rồi đưa vào <see cref="SiteOverviewInput"/>.
/// Báo động và luật quy về site qua thiết bị của đầu vào (kể cả thiết bị đã xoá mềm — vẫn giữ site). Không tra được thiết bị ⇒ chỉ tính vào tổng.
/// </summary>
public static class SiteOverviewBuilder
{
    /// <param name="localName">Tên hiển thị của site Local.</param>
    /// <param name="localDescription">Mô tả của site Local.</param>
    public static SystemOverview Build(SiteOverviewInput input, string localName, string localDescription = "")
    {
        ArgumentNullException.ThrowIfNull(input);
        var deviceSite = input.Devices?.ToDictionary(d => d.Id, d => d.Settings.SiteId);

        var devices = input.Devices?.Where(d => !d.Deleted)
            .GroupBy(d => d.Settings.SiteId)
            .ToDictionary(g => g.Key ?? Guid.Empty, g => Count(g.Select(d => DeviceState(d.State))));
        var cameras = input.Cameras?.Where(c => !c.Deleted)
            .GroupBy(c => c.Settings.SiteId)
            .ToDictionary(g => g.Key ?? Guid.Empty, g => Count(g.Select(c => CameraState(c, input.CameraStatuses))));
        var maps = input.Maps?.Where(m => m.Settings.SiteId is not null)
            .GroupBy(m => m.Settings.SiteId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        Dictionary<Guid, int>? rules = deviceSite is null ? null : input.Rules?
            .Select(r => deviceSite.TryGetValue(r.Settings.Input.DeviceId, out var site) ? site ?? Guid.Empty : (Guid?)null)
            .Where(site => site is not null)
            .GroupBy(site => site!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        Dictionary<Guid, int>? alarms = deviceSite is null ? null : input.Alarms
            .Where(a => a.Input.IsChannel)
            .Select(a => deviceSite.TryGetValue(a.Input.Id, out var site) ? site ?? Guid.Empty : (Guid?)null)
            .Where(site => site is not null)
            .GroupBy(site => site!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        // ARM theo site (GD-05b); chưa nạp ⇒ chưa rõ — không bao giờ coi là DISARM
        ArmState ArmOf(Guid? siteId) => input.Arms?.Find(new ArmGroup(siteId))?.State ?? ArmState.Unknown;

        // Site Local (thiết bị / camera không gắn site khác) luôn có và đứng đầu, như máy chủ ★ của web admin VMS Pro
        var cards = new List<SiteSummary>
        {
            new(
                SiteSelection.Local, localName, localDescription,
                Of(devices, Guid.Empty), Of(cameras, Guid.Empty), input.Maps?.Count(m => m.Settings.SiteId is null),
                rules is null ? null : rules.GetValueOrDefault(Guid.Empty), alarms is null ? null : alarms.GetValueOrDefault(Guid.Empty), ArmOf(null)),
        };
        if (input.Sites is { } sites)
        {
            foreach (var site in sites)
            {
                cards.Add(new SiteSummary(
                    SiteSelection.Of(site.Id), site.Name, site.Description,
                    Of(devices, site.Id), Of(cameras, site.Id), maps is null ? null : maps.GetValueOrDefault(site.Id),
                    rules is null ? null : rules.GetValueOrDefault(site.Id), alarms is null ? null : alarms.GetValueOrDefault(site.Id), ArmOf(site.Id)));
            }
        }

        return new SystemOverview(
            input.Sites is not null,
            cards,
            (input.Sites?.Count ?? 0) + 1,
            devices?.Values.Aggregate(ConnectionCounts.Empty, (a, b) => a.Add(b)),
            cameras?.Values.Aggregate(ConnectionCounts.Empty, (a, b) => a.Add(b)),
            input.Alarms.Count(a => a.Input.IsChannel));
    }

    private static ConnectionCounts? Of(Dictionary<Guid, ConnectionCounts>? groups, Guid key) =>
        groups is null ? null : groups.GetValueOrDefault(key, ConnectionCounts.Empty);

    private static ConnectionCounts Count(IEnumerable<DeviceConnectionState> states)
    {
        int total = 0, connected = 0, disconnected = 0, disabled = 0, unknown = 0;
        foreach (var state in states)
        {
            total++;
            switch (state)
            {
                case DeviceConnectionState.Connected: connected++; break;
                case DeviceConnectionState.Disconnected: disconnected++; break;
                case DeviceConnectionState.Disabled: disabled++; break;
                default: unknown++; break;
            }
        }

        return new ConnectionCounts(total, connected, disconnected, disabled, unknown);
    }

    private static DeviceConnectionState DeviceState(DeviceConnectionState state) => state;

    /// <summary>Camera tắt trong CMS ⇒ Tắt; chưa có trạng thái ⇒ chưa rõ (không phải mất kết nối).</summary>
    private static DeviceConnectionState CameraState(Camera camera, IReadOnlyDictionary<Guid, CameraStatus>? statuses)
    {
        if (!camera.Settings.Enabled)
        {
            return DeviceConnectionState.Disabled;
        }

        return statuses is not null && statuses.TryGetValue(camera.Id, out var status)
            ? status.State switch
            {
                CameraConnectionState.Connected => DeviceConnectionState.Connected,
                CameraConnectionState.Disconnected => DeviceConnectionState.Disconnected,
                CameraConnectionState.Disabled => DeviceConnectionState.Disabled,
                _ => DeviceConnectionState.Unknown,
            }
            : DeviceConnectionState.Unknown;
    }
}
