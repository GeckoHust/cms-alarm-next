using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Ui.Maps;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>MAP-04: lõi bản đồ → cảnh để vẽ (trạng thái, tên, icon, nhãn, hàng rào, số đếm liên kết, thứ tự).</summary>
public sealed class MapSceneBuilderTests
{
    private static readonly Guid Device = Guid.NewGuid();
    private static readonly Guid Camera = Guid.NewGuid();
    private static readonly Guid Child = Guid.NewGuid();
    private static readonly SizeF ImageSize = new(800, 600);

    private readonly Dictionary<MapObject, Lookup<MapChannelLive>> _live = [];
    private readonly Dictionary<Guid, Lookup<MapSiteLive>> _sites = [];
    private readonly List<MapAlarm> _alarms = [];
    private MapCatalogState _state = MapCatalogState.Empty;

    [Fact]
    public void Only_a_known_good_state_is_shown_as_normal()
    {
        var expected = new Dictionary<MapVisual, SceneState>
        {
            [MapVisual.NotLoaded] = SceneState.Unknown,
            [MapVisual.Unknown] = SceneState.Unknown,
            [MapVisual.Gone] = SceneState.Deleted,
            [MapVisual.Empty] = SceneState.Empty,
            [MapVisual.Disabled] = SceneState.Disabled,
            [MapVisual.Bypassed] = SceneState.Bypassed,
            [MapVisual.Alarm] = SceneState.Alarm,
            [MapVisual.Disconnected] = SceneState.Disconnected,
            [MapVisual.Active] = SceneState.Active,
            [MapVisual.Normal] = SceneState.Normal,
            [MapVisual.On] = SceneState.On,
            [MapVisual.Off] = SceneState.Off,
        };
        Assert.Equal(expected, Enum.GetValues<MapVisual>().ToDictionary(v => v, MapSceneBuilder.ToState));
        Assert.Equal(SceneState.Unknown, MapSceneBuilder.ToState((MapVisual)99));
    }

    [Fact]
    public void Keys_go_both_ways()
    {
        foreach (var item in new[] { MapObject.Input(Device, 3), MapObject.Output(Device, 3), MapObject.Camera(Camera), MapObject.Map(Child), MapObject.Site(Child) })
        {
            Assert.Equal(item, MapSceneBuilder.ToObject(MapSceneBuilder.ToKey(item)));
        }

        Assert.Equal(new SceneKey(SceneItemKind.Link, Child, 0), MapSceneBuilder.ToKey(MapObject.Map(Child)));
        Assert.NotEqual(MapSceneBuilder.ToKey(MapObject.Input(Device, 0)), MapSceneBuilder.ToKey(MapObject.Output(Device, 0)));
    }

    [Fact]
    public void Names_come_from_the_catalogs_and_fall_back_to_the_channel_code()
    {
        _state = State(Map(Child, "Tầng 1"));
        var known = References(channel: Lookup<MapChannelInfo>.Found(new MapChannelInfo("Kho", "Cửa chính", null, false)), camera: Lookup<MapCameraInfo>.Found(new MapCameraInfo("Sân", null, false)));
        Assert.Equal(["Cửa chính", "Cửa chính", "Sân", "Tầng 1"], Names(known));
        Assert.Equal(["DI2", "DO5", "", "Tầng 1"], Names(References()));   // chưa nạp: không bịa tên
        _state = MapCatalogState.Empty;
        Assert.Equal("", Names(References())[3]);

        string[] Names(MapReferences references) =>
            [.. new[] { MapObject.Input(Device, 2), MapObject.Output(Device, 5), MapObject.Camera(Camera), MapObject.Map(Child) }.Select(o => MapSceneBuilder.NameOf(o, _state, references))];
    }

    [Fact]
    public void Icons_use_the_chosen_one_or_the_default_of_the_kind()
    {
        var icon = new MapIconRow(Guid.NewGuid(), "Riêng", MapIconImage.TryCreate(Png())!);
        var state = MapCatalogState.Create([], [icon]);
        string Of(string key, MapObject? item = null) => MapSceneBuilder.IconOf(Item(item ?? MapObject.Input(Device, 0)) with { IconKey = key }, state);

        Assert.Equal("door", Of("builtin:door"));
        Assert.Equal(IconShapes.DefaultOf(SceneItemKind.Input), Of(""));
        Assert.Equal(IconShapes.DefaultOf(SceneItemKind.Output), Of("", MapObject.Output(Device, 0)));
        Assert.Equal(IconShapes.DefaultOf(SceneItemKind.Camera), Of("", MapObject.Camera(Camera)));
        Assert.Equal(IconShapes.DefaultOf(SceneItemKind.Link), Of("", MapObject.Map(Child)));
        Assert.Equal(MapIconKeys.CustomKey(icon.Id), Of(MapIconKeys.CustomKey(icon.Id)));
        Assert.True(IconShapes.IsCustom(MapIconKeys.CustomKey(icon.Id)));
        Assert.Equal(IconShapes.DefaultOf(SceneItemKind.Input), Of(MapIconKeys.CustomKey(Guid.NewGuid())));   // icon vừa bị xoá
        Assert.Equal(IconShapes.DefaultOf(SceneItemKind.Input), Of("builtin:khong-co"));
        Assert.All(MapIconKeys.Builtin, name => Assert.Contains(Of(MapIconKeys.BuiltinKey(name)), IconShapes.Names));
    }

    [Fact]
    public void Everything_of_an_item_reaches_the_scene()
    {
        var fence = new MapFence([new MapPoint(0.1, 0.2), new MapPoint(0.3, 0.4)], 7, new MapOffset(0.5, -0.5));
        var draft = Map(Guid.NewGuid(), "A",
            Item(MapObject.Input(Device, 0)) with { Position = new MapPoint(0.25, 0.75), IconSize = 48, Label = new MapLabel(true, 12, new MapOffset(0.1, -0.2)), Fence = fence },
            Item(MapObject.Output(Device, 0)),
            Item(MapObject.Camera(Camera)) with { CameraView = new MapCameraView(200, 45) }).Settings;
        var scene = Build(draft);
        Assert.Equal(new SceneCone(200, 45), scene.Items.Single(i => i.Key.Kind == SceneItemKind.Camera).Cone);   // MAP-07
        Assert.Equal((ImageSize, true), (scene.ImageSize, scene.HasImage));
        var input = scene.Items.Single(i => i.Key.Kind == SceneItemKind.Input);
        Assert.Equal((new MapVec(0.25, 0.75), 48, 0), (input.Position, input.IconSize, input.Badge));
        Assert.Equal(new SceneLabel("DI0", true, 12, new MapVec(0.1, -0.2)), input.Label);
        Assert.Equal([new MapVec(0.1, 0.2), new MapVec(0.3, 0.4)], input.Fence!.Points.AsEnumerable());
        Assert.Equal((7, new MapVec(0.5, -0.5)), (input.Fence.Width, input.Fence.LabelOffset));
        var output = scene.Items.Single(i => i.Key.Kind == SceneItemKind.Output);
        Assert.Equal((null, null, SceneState.Unknown, (SceneCone?)null), (output.Fence, output.Label.Offset, output.State, output.Cone));
        Assert.False(Build(draft, SizeF.Empty).HasImage);
    }

    [Fact]
    public void Links_carry_the_worst_state_and_the_number_of_abnormal_items()
    {
        var (a, b) = (MapObject.Input(Device, 0), MapObject.Input(Device, 1));
        _live[a] = Live(level: true);
        _live[b] = Live(level: false);
        _state = State(Map(Child, "Tầng 1", Item(a), Item(b)));
        var parent = Map(Guid.NewGuid(), "Toà", Item(MapObject.Map(Child))).Settings;
        Assert.Equal((SceneState.Active, 1), StateOf(parent));
        _alarms.Add(new MapAlarm(b, 1, false, DateTimeOffset.UnixEpoch));
        Assert.Equal((SceneState.Alarm, 2), StateOf(parent));
        _state = MapCatalogState.Empty;
        Assert.Equal((SceneState.Deleted, 0), StateOf(parent));   // bản đồ đích không còn

        (SceneState State, int Badge) StateOf(MapDraft draft)
        {
            var link = Assert.Single(Build(draft).Items);
            return (link.State, link.Badge);
        }
    }

    [Fact]
    public void A_site_shows_its_alarm_count_and_arm_badge()
    {
        // GIS-04: số trên mục site = đầu vào đang báo của site; huy hiệu ARM theo trạng thái site
        var site = Guid.NewGuid();
        var door = MapObject.Input(Device, 0);
        _sites[site] = Lookup<MapSiteLive>.Found(new MapSiteLive(new HashSet<Guid> { Device }, 0, 0, MapArm.Armed));
        _alarms.Add(new MapAlarm(door, 1, false, DateTimeOffset.UnixEpoch));
        _alarms.Add(new MapAlarm(MapObject.Input(Guid.NewGuid(), 0), 1, false, DateTimeOffset.UnixEpoch));
        var item = Assert.Single(Build(MapDraft.CreateGeo("GIS") with { Items = [Item(MapObject.Site(site))] }).Items);
        Assert.Equal(SceneItemKind.Site, item.Key.Kind);
        Assert.Equal((SceneState.Alarm, 1, SceneArm.Armed, "site"), (item.State, item.Badge, item.Arm, item.Icon));

        // Chưa đọc được site: "?" — không bao giờ coi là DISARM / bình thường
        _sites.Clear();
        _alarms.Clear();
        item = Assert.Single(Build(MapDraft.CreateGeo("GIS") with { Items = [Item(MapObject.Site(site))] }).Items);
        Assert.Equal((SceneState.Unknown, 0, SceneArm.Unknown), (item.State, item.Badge, item.Arm));
    }

    [Fact]
    public void Arm_maps_to_a_badge_and_only_sites_get_one()
    {
        Assert.Equal(SceneArm.Armed, MapSceneBuilder.ToArm(MapArm.Armed));
        Assert.Equal(SceneArm.Disarmed, MapSceneBuilder.ToArm(MapArm.Disarmed));
        Assert.Equal(SceneArm.Unknown, MapSceneBuilder.ToArm(MapArm.Unknown));
        Assert.Equal(SceneArm.Unknown, MapSceneBuilder.ToArm((MapArm)99));
        Assert.Equal(SceneArm.None, Assert.Single(Build(Map(Guid.NewGuid(), "A", Item(MapObject.Input(Device, 0))).Settings).Items).Arm);
        Assert.Equal("Hải Phòng", MapSceneBuilder.NameOf(MapObject.Site(Child), _state, References() with { Site = _ => Lookup<MapSiteInfo>.Found(new MapSiteInfo("Hải Phòng")) }));
        Assert.Equal(string.Empty, MapSceneBuilder.NameOf(MapObject.Site(Child), _state, References()));
    }

    [Fact]
    public void Items_in_alarm_are_drawn_last_and_the_rest_keep_their_order()
    {
        var items = Enumerable.Range(0, 4).Select(i => MapObject.Input(Device, i)).ToList();
        _alarms.Add(new MapAlarm(items[1], 1, false, DateTimeOffset.UnixEpoch));
        _live[items[1]] = Live(level: false);
        var scene = Build(Map(Guid.NewGuid(), "A", [.. items.Select(Item)]).Settings);
        Assert.Equal([0, 2, 3, 1], scene.Items.Select(i => i.Key.Index));
        Assert.Equal(SceneState.Alarm, scene.Items[^1].State);
    }

    private MapScene Build(MapDraft draft, SizeF? size = null) =>
        MapSceneBuilder.Build(draft, size ?? ImageSize, _state, new MapStateView(_state, new FakeLive(_live, _sites), _alarms), References());

    private static MapItem Item(MapObject item) => MapItem.Create(item, new MapPoint(0.5, 0.5));

    private static MapRow Map(Guid id, string name, params MapItem[] items) => new(id, 1, MapDraft.Create(name) with { Items = [.. items] });

    private static MapCatalogState State(params MapRow[] maps) => MapCatalogState.Create(maps, []);

    private static Lookup<MapChannelLive> Live(bool? level) => Lookup<MapChannelLive>.Found(new MapChannelLive(true, false, MapConnection.Connected, level, false));

    private static MapReferences References(Lookup<MapChannelInfo> channel = default, Lookup<MapCameraInfo> camera = default) => new(_ => channel, _ => camera, _ => null, _ => null);

    private static byte[] Png()
    {
        using var bitmap = new Bitmap(16, 16);
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }

    private sealed class FakeLive(Dictionary<MapObject, Lookup<MapChannelLive>> channels, Dictionary<Guid, Lookup<MapSiteLive>> sites) : IMapLiveSource
    {
        public Lookup<MapChannelLive> FindChannel(MapObject channel) => channels.GetValueOrDefault(channel);

        public Lookup<MapCameraLive> FindCamera(Guid cameraId) => Lookup<MapCameraLive>.Unknown;

        public Lookup<MapSiteLive> FindSite(Guid siteId) => sites.GetValueOrDefault(siteId);
    }
}
