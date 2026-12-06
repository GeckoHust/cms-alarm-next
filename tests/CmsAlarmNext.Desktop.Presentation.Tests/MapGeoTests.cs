using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>GIS-05: bản đồ GIS phía client — mục Site, tự chuyển sang GIS, bấm đúp Site, nguồn nền, dữ liệu mẫu "Toàn quốc".</summary>
public sealed class MapGeoTests : IDisposable
{
    private static readonly Guid G = Id(50);
    private static readonly Guid Site = Id(60);
    private static readonly Guid BareSite = Id(61);
    private static readonly MapObjectRef W = MapObjectRef.Input(Device, 7);
    private static readonly MapGeoViewDto Home = new(21.0, 105.8, 10, 17);

    private readonly ScriptedMapApi _api = new();
    private readonly FakePreferences _preferences = new();
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero));
    private readonly List<OperatorMapViewModel> _created = [];

    public void Dispose()
    {
        foreach (var vm in _created)
        {
            vm.Dispose();
        }
    }

    [Fact]
    public void Site_items_carry_badge_and_arm_on_geo_maps_unknown_arm_is_never_disarmed()
    {
        var armed = MapObjectRef.Site(Site);
        var unknown = MapObjectRef.Site(Id(62));
        var odd = MapObjectRef.Site(Id(63));
        var geo = GeoMap(Item(armed), Item(unknown), Item(odd), Item(MapObjectRef.Site(BareSite)), Item(W));
        var live = new MapLiveDto(1,
        [
            new(armed, MapPointState.Alarm, 2, MapArmState.Armed),
            new(unknown, MapPointState.Normal, -3, MapArmState.Unknown),
            new(odd, MapPointState.Normal, 0, (MapArmState)42),
            new(W, MapPointState.Normal, 9, MapArmState.Disarmed),
        ], [], []);

        var items = ClientSceneBuilder.Build(geo, live).Items.ToDictionary(i => ClientSceneBuilder.ToRef(i.Key));

        Assert.Equal(5, items.Count);
        Assert.Equal((2, SceneArm.Armed, SceneState.Alarm), (items[armed].Badge, items[armed].Arm, items[armed].State));
        Assert.Equal((0, SceneArm.Unknown), (items[unknown].Badge, items[unknown].Arm));
        Assert.Equal(SceneArm.Unknown, items[odd].Arm);
        Assert.Equal((SceneArm.Unknown, SceneState.Unknown), (items[MapObjectRef.Site(BareSite)].Arm, items[MapObjectRef.Site(BareSite)].State));
        Assert.Equal((0, SceneArm.None), (items[W].Badge, items[W].Arm));   // huy hiệu / ARM chỉ cho mục Site
        Assert.Empty(ClientSceneBuilder.Build(Map(A, null, "A", null, Item(armed)), live).Items);   // Site không vẽ trên mặt bằng
    }

    [Fact]
    public void Site_root_map_is_the_shallowest_floor_plan_of_the_site()
    {
        var tree = new MapCatalogTree(SiteCatalog().Maps);

        Assert.Equal(B, tree.SiteRootMap(Site)?.Id);   // B (cấp 1) trước C (cấp 2); GIS cùng site không tính
        Assert.Null(tree.SiteRootMap(BareSite));
    }

    [Fact]
    public async Task An_alarm_on_an_input_placed_only_on_a_geo_map_jumps_to_it()
    {
        _api.Catalog = SiteCatalog();
        _api.Live = Live();
        var vm = Create();
        var centered = new List<SceneKey>();
        vm.CenterRequested += (_, key) => centered.Add(key);
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(A, vm.Current?.Id);

        _api.Live = new MapLiveDto(1, [new(W, MapPointState.Alarm)], [], [Alarm(W, 3)]);
        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(G, vm.Current?.Id);
        Assert.True(vm.IsGeo);
        Assert.False(vm.IsFloor);
        Assert.Equal(MapImageStatus.None, vm.ImageStatus);
        Assert.Equal([ClientSceneBuilder.ToKey(W)], centered);
        Assert.Contains(vm.Scene.Items, i => i.Key == ClientSceneBuilder.ToKey(W) && i.State == SceneState.Alarm);
        Assert.DoesNotContain(_api.ImageCalls, i => i != ImageA);   // GIS không tải ảnh nền
    }

    [Fact]
    public async Task Double_clicking_a_site_opens_its_floor_plan_or_says_it_has_none()
    {
        _api.Catalog = SiteCatalog();
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        vm.Open(G);

        vm.OpenItem(ClientSceneBuilder.ToKey(MapObjectRef.Site(BareSite)));
        Assert.Equal(G, vm.Current?.Id);
        Assert.True(vm.HasNotice);
        Assert.Equal("[vi] Map_SiteNoFloor", vm.Notice);

        vm.OpenItem(ClientSceneBuilder.ToKey(MapObjectRef.Site(Site)));
        Assert.Equal(B, vm.Current?.Id);
        Assert.False(vm.HasNotice);   // mở bản đồ khác thì thông báo cũ tắt
        Assert.Equal(B, _preferences.Current.LastMapId);
    }

    [Fact]
    public async Task Geo_settings_come_from_the_catalog()
    {
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Null(vm.GeoSettings);

        _api.Catalog = SiteCatalog(2) with { Geo = new MapGeoSettingsDto("http://maps.local:15020", "© OSM") };
        _api.Live = Live(2);
        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal("http://maps.local:15020", vm.GeoSettings?.TileBaseUrl);
    }

    [Fact]
    public async Task Sample_nationwide_map_puts_every_site_in_vietnam_and_reports_site_status()
    {
        var api = new SampleMapApi(_time, TimeSpan.Zero, "http://localhost:15020");
        var catalog = await api.GetCatalogAsync(CancellationToken.None);
        var live = await api.GetLiveAsync(CancellationToken.None);
        var world = SampleWorld.Create(_time.GetUtcNow());

        Assert.Equal(new MapGeoSettingsDto("http://localhost:15020", SampleMaps.Attribution), catalog.Geo);
        Assert.Null((await new SampleMapApi(_time, TimeSpan.Zero).GetCatalogAsync(CancellationToken.None)).Geo);
        var geo = catalog.Maps.Single(m => m.Kind == MapKind.Geo);
        Assert.Equal(SampleMaps.Nationwide, geo.Id);
        Assert.NotNull(geo.Geo);
        foreach (var item in geo.Items)
        {
            var (latitude, longitude) = WebMercator.ToLatLon(new MapVec(item.Position.X, item.Position.Y));
            Assert.InRange(latitude, 8, 23.5);
            Assert.InRange(longitude, 102, 110);
        }

        var sites = geo.Items.Where(i => i.Object.Kind == MapObjectKind.Site).ToList();
        Assert.All(sites, s => Assert.Contains(world.Sites, w => w.Site.Value == s.Object.Id && w.Name == s.Name));
        var status = live.Points.Where(p => p.Object.Kind == MapObjectKind.Site).ToDictionary(p => new SiteKey(p.Object.Id));
        Assert.Equal(sites.Count, status.Count);
        Assert.Equal((MapPointState.Alarm, 2, MapArmState.Armed), Of(status[SampleWorld.LongBien]));   // cửa cuốn 1 + kính vỡ kho 2
        Assert.Equal((MapPointState.Disconnected, 0, MapArmState.Unknown), Of(status[SampleWorld.HaiPhong]));
        Assert.Equal((MapPointState.Unknown, 0, MapArmState.Disarmed), Of(status[SampleWorld.MyDinh]));

        // Thử báo động đầu vào chỉ có trên GIS: site Thanh Xuân có số
        await api.TestAlarmAsync(SampleMaps.TellerPanic, CancellationToken.None);
        var after = await api.GetLiveAsync(CancellationToken.None);
        Assert.Equal((MapPointState.Alarm, 1, MapArmState.Armed),
            Of(after.Points.Single(p => p.Object == MapObjectRef.Site(SampleWorld.ThanhXuan.Value))));
        Assert.Equal(SampleMaps.Nationwide, new MapCatalogTree(catalog.Maps).FindDeepest(SampleMaps.TellerPanic)?.Id);

        static (MapPointState, int, MapArmState) Of(MapPointStatusDto point) => (point.State, point.Badge, point.Arm);
    }

    // A (gốc, site S) → B (site S) → C (site S); G (GIS gốc, site S) có Site S, Site trống, đầu vào W
    private static MapCatalogDto SiteCatalog(long version = 1) => new(version,
    [
        Map(A, null, "A", ImageA, Item(X), Item(MapObjectRef.Map(B))) with { SiteId = Id(99) },
        Map(B, A, "B", ImageB, Item(Y)) with { SiteId = Site },
        Map(C, B, "C", null, Item(X)) with { SiteId = Site },
        GeoMap(Item(MapObjectRef.Site(Site)), Item(MapObjectRef.Site(BareSite)), Item(W)) with { SiteId = Site },
    ]);

    private static MapDto GeoMap(params MapItemDto[] items) =>
        new(G, null, "G", 5, MapKind.Geo, null, null, 0, 0, items, Home);

    private OperatorMapViewModel Create()
    {
        var vm = new OperatorMapViewModel(_api, _preferences, _localizer, _time, NullLogger<OperatorMapViewModel>.Instance);
        _created.Add(vm);
        return vm;
    }
}
