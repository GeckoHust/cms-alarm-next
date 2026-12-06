using System.Globalization;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.MapView.Editing;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>Một đối tượng chưa đặt lên bản đồ đang sửa (tab "Chưa đặt lên bản đồ").</summary>
/// <param name="Detail">Thiết bị (với kênh) hoặc trống.</param>
internal sealed record MapCandidate(MapObject Object, string Name, string Detail, Guid? SiteId);

/// <summary>
/// Nối lõi bản đồ với lõi sửa (MAP-05): <see cref="MapItem"/> ⇄ <see cref="EditItem"/>, bản đang sửa ⇒ <see cref="MapDraft"/> để lưu và vẽ, danh sách "Chưa đặt". Thuần, test được.
/// Chuyển hai chiều không mất trường nào: mọi trường của <see cref="MapItem"/> có chỗ trong <see cref="EditItem"/>.
/// </summary>
internal static class MapEditBridge
{
    // Liên kết bản đồ con trên bản đồ GIS: cách nhau ≈ 40 px ở zoom mặc định, thử tối đa 6 vòng quanh tâm
    private const double GeoLinkPixels = 40;
    private const int GeoLinkRings = 6;

    public static EditItem ToEdit(MapItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new EditItem(
            MapSceneBuilder.ToKey(item.Object),
            ToVec(item.Position),
            item.IconKey,
            item.IconSize,
            item.Label.Hidden,
            item.Label.FontSize,
            ToVec(item.Label.Offset),
            item.Fence is { } f ? new SceneFence([.. f.Points.Select(ToVec)], f.Width, ToVec(f.LabelOffset)) : null)
        {
            Cone = MapSceneBuilder.ToCone(item.CameraView),
        };
    }

    public static MapItem ToCore(EditItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new MapItem(
            MapSceneBuilder.ToObject(item.Key),
            ToPoint(item.Position),
            item.Icon,
            item.IconSize,
            new MapLabel(item.LabelHidden, item.LabelFontSize, ToOffset(item.LabelOffset)),
            item.Fence is { } f ? new MapFence([.. f.Points.Select(ToPoint)], f.Width, ToOffset(f.LabelOffset)) : null)
        {
            CameraView = item.Cone is { } cone ? new MapCameraView(cone.Direction, cone.ViewAngle) : null,
        };
    }

    public static IEnumerable<EditItem> ToEdit(MapDraft map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Items.Select(ToEdit);
    }

    /// <summary>Bản đồ với các mục của bản đang sửa; mục cũ giữ thứ tự, mục mới nối sau (thứ tự vẽ ổn định khi lưu xong đọc lại).</summary>
    public static MapDraft Apply(MapDraft map, IReadOnlyDictionary<SceneKey, EditItem> items)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(items);
        var kept = map.Items.Select(i => MapSceneBuilder.ToKey(i.Object)).Where(items.ContainsKey).ToList();
        var added = items.Keys.Except(kept).OrderBy(k => k.Kind).ThenBy(k => k.Id).ThenBy(k => k.Index);
        return map with { Items = [.. kept.Concat(added).Select(k => ToCore(items[k]))] };
    }

    /// <summary>
    /// Đối tượng chưa có trên bản đồ <paramref name="mapId"/>: kênh vào / ra của thiết bị chưa xoá, camera chưa xoá, bản đồ khác, site của <paramref name="sites"/> (GIS-04). Lọc theo site (<paramref name="site"/>:
    /// null = mọi site; <see cref="Guid.Empty"/> = chỉ đối tượng chưa có site) và chữ tìm (không dấu, không hoa / thường).
    /// </summary>
    public static IReadOnlyList<MapCandidate> Unplaced(
        Guid mapId,
        IReadOnlySet<MapObject> placed,
        IReadOnlyList<DeviceRecord> devices,
        IReadOnlyList<ChannelRecord> channels,
        IReadOnlyList<Camera> cameras,
        MapCatalogState maps,
        Guid? site,
        string search,
        IReadOnlyList<DeviceSite>? sites = null)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(channels);
        ArgumentNullException.ThrowIfNull(cameras);
        ArgumentNullException.ThrowIfNull(maps);
        var live = devices.Where(d => !d.Deleted).ToDictionary(d => d.Id);
        var list = new List<MapCandidate>();
        foreach (var channel in channels.OrderBy(c => live.GetValueOrDefault(c.DeviceId)?.Settings.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Kind).ThenBy(c => c.Index))
        {
            if (!live.TryGetValue(channel.DeviceId, out var device))
            {
                continue;
            }

            var item = channel.Kind == ChannelKind.DigitalInput ? MapObject.Input(channel.DeviceId, channel.Index) : MapObject.Output(channel.DeviceId, channel.Index);
            var code = string.Create(CultureInfo.InvariantCulture, $"{(channel.Kind == ChannelKind.DigitalInput ? "DI" : "DO")}{channel.Index}");
            list.Add(new MapCandidate(item, channel.Name.Length > 0 ? channel.Name : code, $"{device.Settings.Name} / {code}", device.Settings.SiteId));
        }

        list.AddRange(cameras.Where(c => !c.Deleted).OrderBy(c => c.Settings.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new MapCandidate(MapObject.Camera(c.Id), c.Settings.Name, string.Empty, c.Settings.SiteId)));
        list.AddRange(maps.Maps.Values.Where(m => m.Id != mapId).OrderBy(m => m.Settings.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new MapCandidate(MapObject.Map(m.Id), m.Settings.Name, string.Empty, m.Settings.SiteId)));
        // GIS-04: site chỉ đặt được trên bản đồ GIS ⇒ người gọi chỉ đưa danh sách site khi bản đồ đang sửa là GIS
        list.AddRange((sites ?? []).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new MapCandidate(MapObject.Site(s.Id), s.Name, string.Empty, s.Id)));
        return
        [
            .. list.Where(c => !placed.Contains(c.Object)
                && (site is not { } s || (s == Guid.Empty ? c.SiteId is null : c.SiteId == s))
                && Matches(c, search)),
        ];
    }

    /// <summary>Điểm đặt theo lưới cho <paramref name="count"/> mục quanh giữa khung (bước ≈ 2 lần cỡ icon trên màn hình, đổi sang toạ độ ảnh).</summary>
    public static MapVec GridStep(Viewport viewport, double dpiScale)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        var pixels = MapLimits.DefaultIconSize * 2.5 * dpiScale;
        return new MapVec(pixels / (viewport.Image.Width * viewport.Scale), pixels / (viewport.Image.Height * viewport.Scale));
    }

    /// <summary>
    /// Bản đồ cha có thêm mục liên kết tới <paramref name="child"/> ở chỗ trống gần giữa ảnh (thêm bản đồ con nhanh). Đã có liên kết thì trả nguyên bản.
    /// Bản đồ cha GIS (GIS-03b): chỗ trống quanh tâm khung mặc định, bước ≈ 40 px ở zoom mặc định — không đặt giữa "ảnh" (giữa thế giới, ngoài biển).
    /// </summary>
    public static MapDraft WithLink(MapDraft parent, Guid child)
    {
        ArgumentNullException.ThrowIfNull(parent);
        var link = MapObject.Map(child);
        if (parent.Items.Any(i => i.Object == link))
        {
            return parent;
        }

        var at = parent is { Kind: MapKind.Geo, DefaultView: { } view }
            ? FreeSpot(parent.Items.Select(i => i.Position), GeoLinkPixels / (256 * Math.Pow(2, view.Zoom)), CmsAlarmNext.Core.Maps.Model.WebMercator.ToPoint(view.Latitude, view.Longitude), GeoLinkRings)
            : FreeSpot(parent.Items.Select(i => i.Position));
        return parent with { Items = [.. parent.Items, MapItem.Create(link, at)] };
    }

    /// <summary>
    /// Ô trống gần <paramref name="center"/> (mặc định giữa ảnh) nhất trên lưới bước <paramref name="step"/>: cách mọi mục ít nhất <paramref name="step"/> (biểu tượng không chồng nhau).
    /// <paramref name="rings"/>: số vòng lưới quanh tâm được thử (mặc định tới mép ảnh). Kín hết thì đặt ở tâm.
    /// </summary>
    public static MapPoint FreeSpot(IEnumerable<MapPoint> taken, double step = 0.06, MapPoint? center = null, int? rings = null)
    {
        ArgumentNullException.ThrowIfNull(taken);
        var used = taken.ToList();
        var origin = center ?? new MapPoint(0.5, 0.5);
        var cells = rings ?? (int)Math.Floor(0.5 / step);
        var spots = from dx in Enumerable.Range(-cells, (2 * cells) + 1)
                    from dy in Enumerable.Range(-cells, (2 * cells) + 1)
                    let p = new MapPoint(origin.X + (dx * step), origin.Y + (dy * step))
                    where p.IsInside
                    orderby (dx * dx) + (dy * dy), dy, dx
                    select p;
        return spots.FirstOrDefault(p => used.TrueForAll(u => Math.Abs(u.X - p.X) >= step - 1e-9 || Math.Abs(u.Y - p.Y) >= step - 1e-9), origin);
    }

    private static bool Matches(MapCandidate candidate, string search)
    {
        var text = search.Trim();
        if (text.Length == 0)
        {
            return true;
        }

        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return compare.IndexOf(candidate.Name, text, options) >= 0 || compare.IndexOf(candidate.Detail, text, options) >= 0;
    }

    private static MapVec ToVec(MapPoint point) => new(point.X, point.Y);

    private static MapVec? ToVec(MapOffset? offset) => offset is { } o ? new MapVec(o.Dx, o.Dy) : null;

    private static MapPoint ToPoint(MapVec vec) => new(vec.X, vec.Y);

    private static MapOffset? ToOffset(MapVec? vec) => vec is { } v ? new MapOffset(v.X, v.Y) : null;
}
