using System.Collections.Immutable;
using System.Drawing;
using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>
/// DTO bản đồ + trạng thái sống ⇒ cảnh cho bộ vẽ dùng chung (TB-10) — cùng cách với <c>Server.Ui/Maps/MapSceneBuilder</c>. Thuần, không chữ theo ngôn ngữ.
/// Trạng thái thiếu / lạ ⇒ "?" (không bao giờ "bình thường"). Giá trị ngoài giới hạn của bộ vẽ bị kẹp lại (dữ liệu Server hỏng không làm vỡ màn trực ban).
/// </summary>
public static class ClientSceneBuilder
{
    private const string BuiltinPrefix = "builtin:";

    /// <param name="imageSize">Kích thước ảnh đã giải mã; rỗng = dùng kích thước Server báo (ảnh chưa tải xong) hoặc nền mặc định.</param>
    public static MapScene Build(MapDto map, MapLiveDto? live, SizeF imageSize = default)
    {
        ArgumentNullException.ThrowIfNull(map);
        var states = live?.Points.GroupBy(p => p.Object).ToDictionary(g => g.Key, g => g.Last()) ?? [];
        var badges = live?.Summaries.GroupBy(s => s.MapId).ToDictionary(g => g.Key, g => g.Last().Abnormal) ?? [];
        if (imageSize.IsEmpty && map.ImageWidth > 0 && map.ImageHeight > 0)
        {
            imageSize = new SizeF(map.ImageWidth, map.ImageHeight);
        }

        var items = map.Items
            .Where(i => i.Object.Kind is not MapObjectKind.Site || map.Kind == MapKind.Geo)   // Site chỉ có trên GIS
            .Select(i => Item(i, states, badges))
            .OrderBy(i => i.State == SceneState.Alarm);   // báo động nằm trên cùng: không bị che, bấm chỗ chồng nhau trúng nó
        return new MapScene(imageSize, [.. items]);
    }

    public static SceneKey ToKey(MapObjectRef target) => new(
        target.Kind switch
        {
            MapObjectKind.Input => SceneItemKind.Input,
            MapObjectKind.Output => SceneItemKind.Output,
            MapObjectKind.Camera => SceneItemKind.Camera,
            MapObjectKind.Site => SceneItemKind.Site,
            _ => SceneItemKind.Link,
        },
        target.Id,
        target.Index);

    public static MapObjectRef ToRef(SceneKey key) => new(
        key.Kind switch
        {
            SceneItemKind.Input => MapObjectKind.Input,
            SceneItemKind.Output => MapObjectKind.Output,
            SceneItemKind.Camera => MapObjectKind.Camera,
            SceneItemKind.Site => MapObjectKind.Site,
            _ => MapObjectKind.Map,
        },
        key.Id,
        key.Index);

    public static SceneState ToState(MapPointState? state) => state switch
    {
        MapPointState.Normal => SceneState.Normal,
        MapPointState.Active => SceneState.Active,
        MapPointState.Alarm => SceneState.Alarm,
        MapPointState.Disconnected => SceneState.Disconnected,
        MapPointState.Disabled => SceneState.Disabled,
        MapPointState.Bypassed => SceneState.Bypassed,
        MapPointState.On => SceneState.On,
        MapPointState.Off => SceneState.Off,
        MapPointState.Empty => SceneState.Empty,
        _ => SceneState.Unknown,
    };

    /// <summary>Tên icon cho bộ vẽ: icon tự thêm giữ khoá (chưa tải ảnh ⇒ bộ vẽ vẽ mặc định), icon có sẵn lạ ⇒ mặc định theo loại.</summary>
    public static string IconOf(MapItemDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var key = item.IconKey ?? string.Empty;
        if (CustomIconId(key) is not null)
        {
            return key;
        }

        return key.StartsWith(BuiltinPrefix, StringComparison.Ordinal) && IconShapes.Names.Contains(key[BuiltinPrefix.Length..])
            ? key[BuiltinPrefix.Length..]
            : IconShapes.DefaultOf(ToKey(item.Object).Kind);
    }

    /// <summary>Id icon tự thêm của khoá <c>custom:&lt;id N&gt;</c>; null = không phải / khoá hỏng.</summary>
    public static Guid? CustomIconId(string key) =>
        key.StartsWith(IconShapes.CustomPrefix, StringComparison.Ordinal)
        && Guid.TryParseExact(key[IconShapes.CustomPrefix.Length..], "N", out var id) && id != Guid.Empty
            ? id
            : null;

    /// <summary>Tên hiển thị; Server không gửi tên thì "DI3" / "DO1" (số kênh đếm từ 1 như Server UI ghi trên nhãn).</summary>
    public static string NameOf(MapItemDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!string.IsNullOrWhiteSpace(item.Name))
        {
            return item.Name;
        }

        return item.Object.Kind switch
        {
            MapObjectKind.Input => string.Create(CultureInfo.InvariantCulture, $"DI{item.Object.Index}"),
            MapObjectKind.Output => string.Create(CultureInfo.InvariantCulture, $"DO{item.Object.Index}"),
            _ => string.Empty,
        };
    }

    /// <summary>ARM của site ⇒ huy hiệu của bộ vẽ; giá trị lạ / thiếu ⇒ "?" (không bao giờ coi là DISARM).</summary>
    public static SceneArm ToArm(MapArmState? arm) => arm switch
    {
        MapArmState.Armed => SceneArm.Armed,
        MapArmState.Disarmed => SceneArm.Disarmed,
        _ => SceneArm.Unknown,
    };

    private static SceneItem Item(MapItemDto item, Dictionary<MapObjectRef, MapPointStatusDto> states, Dictionary<Guid, int> badges)
    {
        var fence = item.Fence is { Points.Count: >= MapLimits.MinFencePoints } f
            ? new SceneFence(
                [.. f.Points.Take(MapLimits.MaxFencePoints).Select(ToVec)],
                Math.Clamp(f.Width, MapLimits.MinFenceWidth, MapLimits.MaxFenceWidth),
                ToVec(f.LabelOffset))
            : null;
        var status = states.GetValueOrDefault(item.Object);
        // Liên kết: số mục bất thường của bản đồ con; Site: số đầu vào đang báo động của site
        var badge = item.Object.Kind switch
        {
            MapObjectKind.Map => Math.Max(0, badges.GetValueOrDefault(item.Object.Id)),
            MapObjectKind.Site => Math.Max(0, status?.Badge ?? 0),
            _ => 0,
        };
        var cone = item.Object.Kind == MapObjectKind.Camera && item.CameraView is { } view
            ? new SceneCone(SceneCone.Normalize(view.Direction), Math.Clamp(view.ViewAngle, MapLimits.MinViewAngle, MapLimits.MaxViewAngle))
            : (SceneCone?)null;
        var label = item.Label ?? new MapLabelDto(false, MapLimits.DefaultFontSize, null);
        return new SceneItem(
            ToKey(item.Object),
            ToVec(item.Position),
            new SceneLabel(
                NameOf(item),
                label.Hidden,
                double.IsFinite(label.FontSize) ? Math.Clamp(label.FontSize, MapLimits.MinFontSize, MapLimits.MaxFontSize) : MapLimits.DefaultFontSize,
                ToVec(label.Offset)),
            ToState(status?.State),
            IconOf(item),
            Math.Clamp(item.IconSize, MapLimits.MinIconSize, MapLimits.MaxIconSize),
            fence,
            badge,
            cone,
            item.Object.Kind == MapObjectKind.Site ? ToArm(status?.Arm) : SceneArm.None);
    }

    private static MapVec ToVec(MapPointDto point) => new(Finite(point.X), Finite(point.Y));

    private static MapVec? ToVec(MapPointDto? point) => point is { } p ? ToVec(p) : null;

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;
}
