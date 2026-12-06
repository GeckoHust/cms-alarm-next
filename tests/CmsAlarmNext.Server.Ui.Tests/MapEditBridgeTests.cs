using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Maps;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>MAP-05: lớp nối lõi bản đồ ⇄ lõi sửa — chuyển hai chiều không mất trường, ghép mục, danh sách "Chưa đặt". Thuần, không control.</summary>
public sealed class MapEditBridgeTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid OtherSite = Guid.NewGuid();
    private static readonly Guid DeviceId = Guid.NewGuid();
    private static readonly Guid GoneDevice = Guid.NewGuid();
    private static readonly Guid MapId = Guid.NewGuid();
    private static readonly Guid OtherMap = Guid.NewGuid();

    [Fact]
    public void Every_field_survives_the_round_trip()
    {
        var full = new MapItem(
            MapObject.Input(DeviceId, 3),
            new MapPoint(0.25, 0.75),
            MapIconKeys.CustomKey(Guid.NewGuid()),
            40,
            new MapLabel(true, 9, new MapOffset(0.1, -0.2)),
            new MapFence([new MapPoint(0.1, 0.1), new MapPoint(0.5, 0.2), new MapPoint(0.9, 0.1)], 7, new MapOffset(-0.05, 0.05)));
        var plain = MapItem.Create(MapObject.Camera(Guid.NewGuid()), new MapPoint(0.5, 0.5));
        var viewing = plain with { CameraView = new MapCameraView(300, 120) };   // MAP-07

        Assert.Equal(full, MapEditBridge.ToCore(MapEditBridge.ToEdit(full)));
        Assert.Equal(plain, MapEditBridge.ToCore(MapEditBridge.ToEdit(plain)));
        Assert.Equal(viewing, MapEditBridge.ToCore(MapEditBridge.ToEdit(viewing)));
        Assert.Equal(new SceneCone(300, 120), MapEditBridge.ToEdit(viewing).Cone);
        Assert.Equal(SceneItemKind.Input, MapEditBridge.ToEdit(full).Key.Kind);
    }

    [Fact]
    public void Apply_keeps_the_order_of_old_items_appends_new_ones_and_drops_removed_ones()
    {
        var a = MapItem.Create(MapObject.Input(DeviceId, 0), new MapPoint(0.1, 0.1));
        var b = MapItem.Create(MapObject.Input(DeviceId, 1), new MapPoint(0.2, 0.2));
        var c = MapItem.Create(MapObject.Output(DeviceId, 0), new MapPoint(0.3, 0.3));
        var map = MapDraft.Create("Tầng") with { Note = "ghi chú", Items = [c, a, b] };
        var edit = MapEditBridge.ToEdit(map).ToDictionary(i => i.Key);
        edit.Remove(MapSceneBuilder.ToKey(a.Object));
        var added = MapEditBridge.ToEdit(MapItem.Create(MapObject.Camera(Guid.NewGuid()), new MapPoint(0.9, 0.9)));
        edit[added.Key] = added;
        edit[MapSceneBuilder.ToKey(b.Object)] = edit[MapSceneBuilder.ToKey(b.Object)] with { Position = new MapVec(0.6, 0.6) };

        var result = MapEditBridge.Apply(map, edit);
        Assert.Equal([c.Object, b.Object, MapSceneBuilder.ToObject(added.Key)], result.Items.Select(i => i.Object));
        Assert.Equal(new MapPoint(0.6, 0.6), result.Items[1].Position);
        Assert.Equal(("Tầng", "ghi chú"), (result.Name, result.Note));   // thuộc tính bản đồ giữ nguyên
    }

    [Fact]
    public void Unplaced_lists_live_objects_not_on_this_map_with_site_and_text_filters()
    {
        var devices = new[] { Device(DeviceId, "Kho lạnh", Site, deleted: false), Device(GoneDevice, "Đã tháo", Site, deleted: true) };
        var channels = new[]
        {
            Channel(DeviceId, ChannelKind.DigitalInput, 0, "Cửa chính"), Channel(DeviceId, ChannelKind.DigitalInput, 1, string.Empty),
            Channel(DeviceId, ChannelKind.DigitalOutput, 0, "Còi"), Channel(GoneDevice, ChannelKind.DigitalInput, 0, "Cửa cũ"),
        };
        var cameras = new[] { CameraOf("Sân", OtherSite, deleted: false), CameraOf("Cổng cũ", Site, deleted: true), CameraOf("Chưa có site", null, deleted: false) };
        var maps = MapCatalogState.Create(
            [new MapRow(MapId, 1, MapDraft.Create("Đang sửa", Site)), new MapRow(OtherMap, 1, MapDraft.Create("Tầng 2", Site))], []);
        IReadOnlySet<MapObject> placed = new HashSet<MapObject> { MapObject.Input(DeviceId, 1) };

        var all = MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, null, string.Empty);
        Assert.Equal(["Cửa chính", "Còi", "Chưa có site", "Sân", "Tầng 2"], all.Select(c => c.Name));   // kênh theo thiết bị, rồi camera, bản đồ theo tên
        Assert.Equal("Kho lạnh / DI0", all[0].Detail);

        Assert.Equal(["Cửa chính", "Còi", "Tầng 2"], MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, Site, string.Empty).Select(c => c.Name));
        Assert.Equal(["Chưa có site"], MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, Guid.Empty, string.Empty).Select(c => c.Name));

        // Tìm không dấu, theo tên hoặc thiết bị
        Assert.Equal(["Cửa chính"], MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, null, "cua").Select(c => c.Name));
        Assert.Equal(2, MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, null, "KHO LANH").Count);

        // Kênh chưa có tên: hiện mã kênh, không để trống
        Assert.Contains(MapEditBridge.Unplaced(MapId, new HashSet<MapObject>(), devices, channels, cameras, maps, null, string.Empty), c => c.Name == "DI1");

        // GIS-04: site chỉ có khi người gọi đưa danh sách (bản đồ GIS); site đã đặt không hiện; lọc theo site của chính nó
        DeviceSite[] sites = [new(Site, "Trụ sở", string.Empty, 1), new(OtherSite, "Chi nhánh", string.Empty, 1)];
        var withSites = MapEditBridge.Unplaced(MapId, new HashSet<MapObject> { MapObject.Site(OtherSite) }, devices, channels, cameras, maps, null, string.Empty, sites);
        Assert.Equal([MapObject.Site(Site)], withSites.Select(c => c.Object).Where(o => o.Kind == MapObjectKind.Site));
        Assert.DoesNotContain(all, c => c.Object.Kind == MapObjectKind.Site);
        Assert.Contains(MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, Site, "tru so", sites), c => c.Object == MapObject.Site(Site));
        Assert.Empty(MapEditBridge.Unplaced(MapId, placed, devices, channels, cameras, maps, Guid.Empty, "tru so", sites));
    }

    [Fact]
    public void Link_goes_to_the_free_spot_nearest_the_middle_and_only_once()
    {
        Assert.Equal(new MapPoint(0.5, 0.5), MapEditBridge.FreeSpot([]));
        var next = MapEditBridge.FreeSpot([new MapPoint(0.5, 0.5)]);
        Assert.Equal(0.06, Math.Max(Math.Abs(next.X - 0.5), Math.Abs(next.Y - 0.5)), 9);   // ô kề giữa ảnh

        var parent = MapDraft.Create("Toà") with { Items = [MapItem.Create(MapObject.Input(DeviceId, 0), new MapPoint(0.5, 0.5))] };
        var child = Guid.NewGuid();
        var linked = MapEditBridge.WithLink(parent, child);
        var link = Assert.Single(linked.Items, i => i.Object == MapObject.Map(child));
        Assert.True(Math.Abs(link.Position.X - 0.5) >= 0.06 - 1e-9 || Math.Abs(link.Position.Y - 0.5) >= 0.06 - 1e-9);   // không chồng lên mục có sẵn
        Assert.Same(linked, MapEditBridge.WithLink(linked, child));                                                         // đã có liên kết: không thêm lần nữa

        // Kín cả lưới: vẫn đặt được (giữa ảnh), không lỗi
        var full = Enumerable.Range(0, 17).SelectMany(x => Enumerable.Range(0, 17).Select(y => new MapPoint(0.02 + (x * 0.06), 0.02 + (y * 0.06))));
        Assert.Equal(new MapPoint(0.5, 0.5), MapEditBridge.FreeSpot(full));
    }

    [Fact]
    public void Grid_step_follows_the_zoom()
    {
        var fit = Viewport.Fit(new SizeF(1000, 500), new SizeF(1000, 500));
        var step = MapEditBridge.GridStep(fit, 1);
        Assert.Equal(MapLimits.DefaultIconSize * 2.5 / 1000, step.X, 9);
        Assert.Equal(MapLimits.DefaultIconSize * 2.5 / 500, step.Y, 9);
        var zoomed = MapEditBridge.GridStep(fit.ZoomTo(2), 1);
        Assert.Equal(step.X / 2, zoomed.X, 9);
    }

    private static DeviceRecord Device(Guid id, string name, Guid? site, bool deleted) =>
        new(id, 1, new DeviceDraft(name, "adam6060", "10.0.0.1", 502, 1, site, true, 500, string.Empty), deleted, DeviceConnectionState.Unknown, null);

    private static ChannelRecord Channel(Guid device, ChannelKind kind, int index, string name) => new(device, kind, index, name, ContactType.NormallyOpen, null, null);

    private static Camera CameraOf(string name, Guid? site, bool deleted) =>
        new(Guid.NewGuid(), 1, CameraDraftOf(name, site), false, deleted);

    private static CameraDraft CameraDraftOf(string name, Guid? site) =>
        (CameraDraft)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(CameraDraft)) with { Name = name, SiteId = site };
}
