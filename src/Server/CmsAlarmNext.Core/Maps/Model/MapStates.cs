using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Cách hiện một mục (kế hoạch bản đồ mục 3.4). Chưa rõ, mất kết nối, đã tắt, bình thường là bốn thứ khác nhau.</summary>
public enum MapVisual
{
    /// <summary>Chưa đọc được danh mục thiết bị / camera — hiện "?", không ẩn.</summary>
    NotLoaded,

    /// <summary>Đối tượng không còn hoặc đã xoá — ẩn khi xem, hiện "đã xoá" khi sửa.</summary>
    Gone,

    /// <summary>Liên kết tới bản đồ chưa có mục nào — không phải "bình thường".</summary>
    Empty,

    Disabled,
    Bypassed,

    /// <summary>Báo động đang giữ — đỏ nhấp nháy.</summary>
    Alarm,

    Disconnected,

    /// <summary>Kết nối chưa rõ hoặc chưa có giá trị — hiện "?", không suy từ giá trị cũ.</summary>
    Unknown,

    /// <summary>Đầu vào đang khác mức bình thường — đỏ đứng.</summary>
    Active,

    /// <summary>Đầu vào bình thường, camera có kết nối.</summary>
    Normal,

    /// <summary>Đầu ra đang bật.</summary>
    On,

    /// <summary>Đầu ra đang tắt.</summary>
    Off,
}

/// <summary>Kết nối tới thiết bị / camera. Mặc định là chưa rõ.</summary>
public enum MapConnection
{
    Unknown,
    Connected,
    Disconnected,
}

/// <summary>Trạng thái sống của một kênh.</summary>
/// <param name="Level">Mức tín hiệu thô đọc lần cuối; null = chưa đọc được. Chỉ có nghĩa khi đang kết nối.</param>
/// <param name="Bypassed">Đang bị bỏ qua (có nguồn từ G1-A5).</param>
public sealed record MapChannelLive(bool DeviceEnabled, bool DeviceDeleted, MapConnection Connection, bool? Level, bool NormallyClosed, bool Bypassed = false);

/// <summary>Trạng thái sống của một camera.</summary>
/// <param name="Enabled">false = tắt trong CMS hoặc tắt bên VMS Pro.</param>
public sealed record MapCameraLive(bool Enabled, bool Deleted, MapConnection Connection);

/// <summary>ARM của site nhìn từ bản đồ. Chưa nạp / chưa có dòng ⇒ chưa rõ — không bao giờ hiện là DISARM.</summary>
public enum MapArm
{
    Unknown,
    Armed,
    Disarmed,
}

/// <summary>Trạng thái sống của một site (GIS-04).</summary>
/// <param name="Devices">Thiết bị chưa xoá, đang bật của site — để đếm báo động của đầu vào thuộc site.</param>
/// <param name="Disconnected">Số thiết bị trong <paramref name="Devices"/> mất kết nối.</param>
/// <param name="Unknown">Số thiết bị trong <paramref name="Devices"/> chưa rõ kết nối.</param>
public sealed record MapSiteLive(IReadOnlySet<Guid> Devices, int Disconnected, int Unknown, MapArm Arm);

/// <summary>Luật trạng thái (thuần). Biểu tượng và hàng rào dùng chung — CMS cũ biểu tượng không xét mất kết nối nên thiết bị rớt mạng vẫn hiện xanh.</summary>
public static class MapStates
{
    /// <param name="alarmHeld">Đầu vào có báo động đang giữ. Không bao giờ bị che bởi "mất kết nối", "chưa rõ" hay "chưa đọc được danh mục" (KB-52).</param>
    public static MapVisual ForInput(Lookup<MapChannelLive> channel, bool alarmHeld)
    {
        if (channel.State == LookupState.Unknown)
        {
            return alarmHeld ? MapVisual.Alarm : MapVisual.NotLoaded;
        }

        if (channel.Value is not { DeviceDeleted: false } live)
        {
            return MapVisual.Gone;
        }

        if (!live.DeviceEnabled)
        {
            return MapVisual.Disabled;
        }

        if (live.Bypassed)
        {
            return MapVisual.Bypassed;
        }

        if (alarmHeld)
        {
            return MapVisual.Alarm;
        }

        return Level(live) is { } level
            ? InputLevel.IsAbnormal(live.NormallyClosed, level) ? MapVisual.Active : MapVisual.Normal
            : ForConnection(live.Connection);
    }

    public static MapVisual ForOutput(Lookup<MapChannelLive> channel)
    {
        if (channel.State == LookupState.Unknown)
        {
            return MapVisual.NotLoaded;
        }

        if (channel.Value is not { DeviceDeleted: false } live)
        {
            return MapVisual.Gone;
        }

        if (!live.DeviceEnabled)
        {
            return MapVisual.Disabled;
        }

        return Level(live) is { } level ? level ? MapVisual.On : MapVisual.Off : ForConnection(live.Connection);
    }

    public static MapVisual ForCamera(Lookup<MapCameraLive> camera)
    {
        if (camera.State == LookupState.Unknown)
        {
            return MapVisual.NotLoaded;
        }

        if (camera.Value is not { Deleted: false } live)
        {
            return MapVisual.Gone;
        }

        if (!live.Enabled)
        {
            return MapVisual.Disabled;
        }

        return live.Connection == MapConnection.Connected ? MapVisual.Normal : ForConnection(live.Connection);
    }

    /// <summary>
    /// Site (GIS-04): báo động đang giữ trên đầu vào của site ⇒ báo động (kể cả khi chưa đọc được danh mục); site không còn ⇒ đã xoá; có thiết bị mất kết nối ⇒ mất kết nối
    /// (xám nét đứt như mục khác — chủ dự án chốt 2026-12-06); có thiết bị chưa rõ ⇒ chưa rõ; không có thiết bị ⇒ trống.
    /// </summary>
    public static MapVisual ForSite(Lookup<MapSiteLive> site, int alarms)
    {
        if (site.State == LookupState.Unknown)
        {
            return alarms > 0 ? MapVisual.Alarm : MapVisual.NotLoaded;
        }

        if (site.Value is not { } live)
        {
            return MapVisual.Gone;
        }

        return alarms > 0 ? MapVisual.Alarm
            : live.Disconnected > 0 ? MapVisual.Disconnected
            : live.Unknown > 0 ? MapVisual.Unknown
            : live.Devices.Count == 0 ? MapVisual.Empty
            : MapVisual.Normal;
    }

    // Giá trị đọc lần cuối chỉ dùng khi chắc chắn đang kết nối
    private static bool? Level(MapChannelLive live) => live.Connection == MapConnection.Connected ? live.Level : null;

    private static MapVisual ForConnection(MapConnection connection) =>
        connection == MapConnection.Disconnected ? MapVisual.Disconnected : MapVisual.Unknown;
}

/// <summary>Đếm trạng thái các mục của một bản đồ (dòng trạng thái, chấm trên cây, liên kết bản đồ con). Đối tượng không còn thì không tính.</summary>
/// <param name="Unknown">Gồm cả "chưa đọc được danh mục".</param>
/// <param name="Disabled">Gồm cả đang bỏ qua.</param>
public sealed record MapSummary(int Total, int Alarm, int Active, int Disconnected, int Unknown, int Disabled)
{
    public static MapSummary None { get; } = new(0, 0, 0, 0, 0, 0);

    /// <summary>Số mục báo động hoặc đang kích hoạt.</summary>
    public int Abnormal => Alarm + Active;

    /// <summary>Trạng thái xấu nhất: báo động, kích hoạt, mất kết nối, chưa rõ, bình thường, tắt. Không có mục nào ⇒ <see cref="MapVisual.Empty"/>.</summary>
    public MapVisual Worst => this switch
    {
        { Alarm: > 0 } => MapVisual.Alarm,
        { Active: > 0 } => MapVisual.Active,
        { Disconnected: > 0 } => MapVisual.Disconnected,
        { Unknown: > 0 } => MapVisual.Unknown,
        { Total: 0 } => MapVisual.Empty,
        _ => Total == Disabled ? MapVisual.Disabled : MapVisual.Normal,
    };

    public static MapSummary Of(IEnumerable<MapVisual> visuals)
    {
        ArgumentNullException.ThrowIfNull(visuals);
        var (total, alarm, active, disconnected, unknown, disabled) = (0, 0, 0, 0, 0, 0);
        foreach (var visual in visuals)
        {
            if (visual is MapVisual.Gone or MapVisual.Empty)
            {
                continue;
            }

            total++;
            switch (visual)
            {
                case MapVisual.Alarm:
                    alarm++;
                    break;
                case MapVisual.Active:
                    active++;
                    break;
                case MapVisual.Disconnected:
                    disconnected++;
                    break;
                case MapVisual.Unknown or MapVisual.NotLoaded:
                    unknown++;
                    break;
                case MapVisual.Disabled or MapVisual.Bypassed:
                    disabled++;
                    break;
            }
        }

        return new MapSummary(total, alarm, active, disconnected, unknown, disabled);
    }
}
