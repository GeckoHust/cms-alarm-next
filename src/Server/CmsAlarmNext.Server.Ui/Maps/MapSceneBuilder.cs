using System.Collections.Immutable;
using System.Globalization;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>
/// Nối lõi bản đồ với bộ vẽ (MAP-04): bản đồ + trạng thái ⇒ cảnh để vẽ. Thuần, không chữ theo ngôn ngữ, không luật trạng thái (luật ở <see cref="MapStates"/>). Bộ vẽ không tham chiếu
/// Core nên hai bên đổi kiểu qua đây.
/// </summary>
internal static class MapSceneBuilder
{
    /// <param name="imageSize">Kích thước ảnh <b>đã giải mã</b> (đã xoay theo hướng chụp); rỗng = bản đồ không có ảnh hoặc ảnh chưa tải xong.</param>
    public static MapScene Build(MapDraft map, SizeF imageSize, MapCatalogState state, MapStateView view, MapReferences references)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(references);
        var items = map.Items.Select(i => Item(i, state, view, references));

        // Đang báo động nằm trên cùng: không bị biểu tượng khác che, bấm vào chỗ chồng nhau là trúng nó
        return new MapScene(imageSize, [.. items.OrderBy(i => i.State == SceneState.Alarm)]);
    }

    public static SceneKey ToKey(MapObject item) => new(
        item.Kind switch
        {
            MapObjectKind.Input => SceneItemKind.Input,
            MapObjectKind.Output => SceneItemKind.Output,
            MapObjectKind.Camera => SceneItemKind.Camera,
            MapObjectKind.Site => SceneItemKind.Site,
            _ => SceneItemKind.Link,
        },
        item.Id,
        item.Index);

    public static MapObject ToObject(SceneKey key) => new(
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

    public static SceneState ToState(MapVisual visual) => visual switch
    {
        MapVisual.Gone => SceneState.Deleted,
        MapVisual.Empty => SceneState.Empty,
        MapVisual.Disabled => SceneState.Disabled,
        MapVisual.Bypassed => SceneState.Bypassed,
        MapVisual.Alarm => SceneState.Alarm,
        MapVisual.Disconnected => SceneState.Disconnected,
        MapVisual.Active => SceneState.Active,
        MapVisual.Normal => SceneState.Normal,
        MapVisual.On => SceneState.On,
        MapVisual.Off => SceneState.Off,
        // Chưa đọc được danh mục, chưa rõ, và mọi giá trị chưa biết: "?", không bao giờ thành "bình thường"
        _ => SceneState.Unknown,
    };

    /// <summary>Tên của đối tượng; chưa biết tên thì ghi loại và số kênh.</summary>
    public static string NameOf(MapObject item, MapCatalogState state, MapReferences references)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(references);
        return item.Kind switch
        {
            MapObjectKind.Input or MapObjectKind.Output => references.Channel(item).Value?.ChannelName
                ?? string.Create(CultureInfo.InvariantCulture, $"{(item.Kind == MapObjectKind.Input ? "DI" : "DO")}{item.Index}"),
            MapObjectKind.Camera => references.Camera(item.Id).Value?.Name ?? string.Empty,
            MapObjectKind.Site => references.Site(item.Id).Value?.Name ?? string.Empty,
            _ => state.Maps.GetValueOrDefault(item.Id)?.Settings.Name ?? string.Empty,
        };
    }

    /// <summary>Tên icon cho bộ vẽ; khoá lạ hoặc icon tự thêm đã xoá thì về mặc định theo loại.</summary>
    public static string IconOf(MapItem item, MapCatalogState state)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(state);
        if (MapIconKeys.CustomId(item.IconKey) is { } custom && state.Icons.ContainsKey(custom))
        {
            return item.IconKey;
        }

        return MapIconKeys.IsBuiltin(item.IconKey) ? item.IconKey[MapIconKeys.BuiltinPrefix.Length..] : IconShapes.DefaultOf(ToKey(item.Object).Kind);
    }

    private static SceneItem Item(MapItem item, MapCatalogState state, MapStateView view, MapReferences references)
    {
        var fence = item.Fence is { } f
            ? new SceneFence([.. f.Points.Select(ToVec)], f.Width, ToVec(f.LabelOffset))
            : null;
        // Liên kết: số mục bất thường của bản đồ con; site (GIS-04): số đầu vào đang báo động của site
        var badge = item.Object.Kind switch
        {
            MapObjectKind.Map when state.Maps.ContainsKey(item.Object.Id) => view.Summary(item.Object.Id).Abnormal,
            MapObjectKind.Site => view.SiteAlarms(item.Object.Id),
            _ => 0,
        };
        var arm = item.Object.Kind == MapObjectKind.Site ? ToArm(view.SiteArm(item.Object.Id)) : SceneArm.None;
        return new SceneItem(
            ToKey(item.Object),
            ToVec(item.Position),
            new SceneLabel(NameOf(item.Object, state, references), item.Label.Hidden, item.Label.FontSize, ToVec(item.Label.Offset)),
            ToState(view.Of(item.Object)),
            IconOf(item, state),
            item.IconSize,
            fence,
            badge,
            ToCone(item.CameraView),
            arm);
    }

    /// <summary>Trạng thái ARM của site ⇒ huy hiệu của bộ vẽ; chưa rõ thì "?", không bao giờ coi là DISARM.</summary>
    public static SceneArm ToArm(MapArm arm) => arm switch
    {
        MapArm.Armed => SceneArm.Armed,
        MapArm.Disarmed => SceneArm.Disarmed,
        _ => SceneArm.Unknown,
    };

    /// <summary>Hướng camera của lõi ⇒ nón góc nhìn của bộ vẽ (MAP-07).</summary>
    public static SceneCone? ToCone(MapCameraView? view) => view is { } v ? new SceneCone(v.Direction, v.ViewAngle) : null;

    private static MapVec ToVec(MapPoint point) => new(point.X, point.Y);

    private static MapVec? ToVec(MapOffset? offset) => offset is { } o ? new MapVec(o.Dx, o.Dy) : null;
}
