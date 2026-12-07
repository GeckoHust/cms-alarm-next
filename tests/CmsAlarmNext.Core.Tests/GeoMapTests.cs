using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;
using static CmsAlarmNext.Core.Tests.MapRulesTests;

namespace CmsAlarmNext.Core.Tests;

/// <summary>GIS-01: loại bản đồ GIS, khung mặc định, Web Mercator; luật và danh mục (không ảnh nền, không đổi loại).</summary>
public sealed class GeoMapTests
{
    private static readonly CatalogActor Editor = CatalogActors.With("admin", Permissions.MapEdit);

    private readonly FakeMapStore _store = new();
    private readonly FakeMapObjects _objects = new();

    private static MapDraft Geo(string name = "Toàn quốc", params MapItem[] items) => MapDraft.CreateGeo(name) with { Items = items.ToValueList() };

    // ───────────── Web Mercator

    [Theory]
    [InlineData(21.0285, 105.8542)]
    [InlineData(10.7769, 106.7009)]
    [InlineData(-45, -120)]
    [InlineData(0, 180)]
    public void Projection_round_trips(double latitude, double longitude)
    {
        var point = WebMercator.ToPoint(latitude, longitude);

        Assert.True(point.IsInside);
        var (lat, lon) = WebMercator.ToLatLon(point);
        Assert.Equal(latitude, lat, 1e-9);
        Assert.Equal(longitude, lon, 1e-9);
    }

    [Fact]
    public void Projection_matches_known_values()
    {
        Assert.Equal(new MapPoint(0.5, 0.5), WebMercator.ToPoint(0, 0));
        var hanoi = WebMercator.ToPoint(21.0285, 105.8542);
        Assert.Equal(0.794039444, hanoi.X, 1e-9);
        // y = 0,5 − ln(tan(π/4 + φ/2)) / 2π
        Assert.Equal(0.5 - (Math.Log(Math.Tan((Math.PI / 4) + (21.0285 * Math.PI / 360))) / (2 * Math.PI)), hanoi.Y, 1e-12);
        Assert.Equal(0, WebMercator.ToPoint(89, 0).Y, 1e-12);   // kẹp ±85,05°
        Assert.Equal(103.9, WebMercator.Distance(hanoi, WebMercator.ToPoint(21.0285, 105.8552)), 0.2);
    }

    // ───────────── Luật

    [Fact]
    public void A_new_geo_map_is_valid_and_defaults_to_vietnam()
    {
        var draft = Geo("Toàn quốc", Item(x: 0.79, y: 0.44));

        Assert.Empty(MapRules.Validate(draft));
        Assert.Equal((MapKind.Geo, GeoView.Vietnam), (draft.Kind, draft.DefaultView));
        Assert.Equal((6.0, 18), (GeoView.Vietnam.Zoom, GeoView.Vietnam.MaxZoom));
        Assert.Equal(MapKind.Floor, MapDraft.Create("Tầng 1").Kind);
        Assert.Null(MapDraft.Create("Tầng 1").DefaultView);
    }

    [Theory]
    [InlineData(85.05, 180, 2, 2, true)]
    [InlineData(-85.05, -180, 20, 20, true)]
    [InlineData(21, 105.8, 12.75, 18, true)]
    [InlineData(85.06, 105, 6, 18, false)]
    [InlineData(21, 180.01, 6, 18, false)]
    [InlineData(21, 105, 1.9, 18, false)]
    [InlineData(21, 105, 19, 18, false)]   // mở sâu hơn mức tối đa
    [InlineData(21, 105, 6, 21, false)]
    [InlineData(21, 105, 2, 1, false)]
    [InlineData(double.NaN, 105, 6, 18, false)]
    [InlineData(21, 105, double.NaN, 18, false)]
    public void Default_view_limits(double latitude, double longitude, double zoom, int maxZoom, bool valid)
    {
        var problems = MapRules.Validate(Geo() with { DefaultView = new GeoView(latitude, longitude, zoom, maxZoom) });

        if (valid)
        {
            Assert.Empty(problems);
        }
        else
        {
            Assert.Equal(new MapProblem(MapIssue.GeoViewInvalid, MapField.View), Assert.Single(problems));
        }
    }

    [Fact]
    public void A_geo_map_needs_a_view_and_has_no_image_nor_label_offsets()
    {
        Assert.Equal(new MapProblem(MapIssue.GeoViewRequired, MapField.View), Assert.Single(MapRules.Validate(Geo() with { DefaultView = null })));
        var image = new MapImageInfo(Guid.NewGuid(), MapImageFormat.Png, 10, 10, 100, "x");
        Assert.Equal(new MapProblem(MapIssue.GeoImageNotAllowed, MapField.Image), Assert.Single(MapRules.Validate(Geo() with { Image = image })));

        var moved = Item() with { Label = MapLabel.Default with { Offset = new MapOffset(0.01, 0) } };
        Assert.Equal(MapIssue.LabelInvalid, Assert.Single(MapRules.Validate(Geo("A", moved))).Issue);
        Assert.Empty(MapRules.Validate(Draft("A", moved)));   // mặt bằng vẫn dời nhãn được

        var fence = Item() with { Fence = Fence() with { LabelOffset = new MapOffset(0, 0.01) } };
        Assert.Equal(MapIssue.LabelInvalid, Assert.Single(MapRules.Validate(Geo("A", fence))).Issue);
        Assert.Empty(MapRules.Validate(Geo("A", Item() with { Fence = Fence() })));
    }

    [Fact]
    public void Normalize_drops_the_view_of_a_floor_map_and_keeps_it_on_a_geo_map()
    {
        Assert.Null(MapRules.Normalize(Draft() with { DefaultView = GeoView.Vietnam }).DefaultView);
        Assert.Equal(GeoView.Vietnam, MapRules.Normalize(Geo()).DefaultView);
    }

    [Fact]
    public void Changed_fields_include_kind_and_view()
    {
        var before = Geo();
        Assert.Equal([MapField.View], MapRules.ChangedFields(before, before with { DefaultView = GeoView.Vietnam with { Zoom = 8 } }));
        Assert.Equal([MapField.Kind, MapField.View], MapRules.ChangedFields(Draft("Toàn quốc"), before));
        Assert.Equal([MapField.View], MapRules.ChangedFields(before, before with { Basemap = GeoBasemap.OpenStreetMap }));
    }

    [Fact]
    public void A_geo_map_defaults_to_google_and_a_floor_map_has_no_basemap()
    {
        // VMC-2: chủ dự án không ưu tiên Map Server — bản đồ GIS mới / thiếu nền dùng Google
        Assert.Equal(GeoBasemap.GoogleMap, MapDraft.CreateGeo("GIS").Basemap);
        Assert.Equal(GeoBasemap.GoogleMap, MapRules.Normalize(Geo() with { Basemap = null }).Basemap);
        Assert.Equal(GeoBasemap.MapServer, MapRules.Normalize(Geo() with { Basemap = GeoBasemap.MapServer }).Basemap);
        Assert.Null(MapRules.Normalize(Draft() with { Basemap = GeoBasemap.OpenStreetMap }).Basemap);
        Assert.Equal(new MapProblem(MapIssue.GeoViewInvalid, MapField.View), Assert.Single(MapRules.Validate(Geo() with { Basemap = (GeoBasemap)99 })));
    }

    // ───────────── Danh mục

    [Fact]
    public async Task A_geo_map_is_saved_with_its_view_and_edited_in_place()
    {
        var service = await LoadedAsync();

        var added = await service.SaveAsync(null, 0, Geo(), MapImageChange.Keep, Editor, default);
        var row = service.State.Maps[Assert.Single(added.Ids)];
        Assert.Equal((MapKind.Geo, GeoView.Vietnam), (row.Settings.Kind, row.Settings.DefaultView));

        var view = new GeoView(21.0285, 105.8542, 13.5, 19);
        var edited = await service.SaveAsync(row.Id, row.Revision, row.Settings with { DefaultView = view }, MapImageChange.Keep, Editor, default);
        Assert.True(edited.Succeeded);
        Assert.Equal((view, 2L), (service.State.Maps[row.Id].Settings.DefaultView, service.State.Maps[row.Id].Revision));
    }

    [Fact]
    public async Task A_geo_map_refuses_a_background_image()
    {
        var service = await LoadedAsync();

        var result = await service.SaveAsync(null, 0, Geo(), MapImageChange.Replace(ImageBytes.Png(16, 16)), Editor, default);

        Assert.Equal(new MapProblem(MapIssue.GeoImageNotAllowed, MapField.Image), Assert.Single(result.Problems).Problem);
        Assert.Empty(_store.Saved);

        var removed = await service.SaveAsync(null, 0, Geo(), MapImageChange.Remove, Editor, default);
        Assert.Null(service.State.Maps[Assert.Single(removed.Ids)].Settings.Image);
    }

    [Fact]
    public async Task The_kind_cannot_change_after_creation()
    {
        var service = await LoadedAsync();
        var floor = await service.SaveAsync(null, 0, Draft("Tầng 1"), MapImageChange.Keep, Editor, default);
        var row = service.State.Maps[Assert.Single(floor.Ids)];

        var result = await service.SaveAsync(row.Id, row.Revision, Geo("Tầng 1"), MapImageChange.Keep, Editor, default);

        Assert.Equal(new MapProblem(MapIssue.KindChangeNotAllowed, MapField.Kind), Assert.Single(result.Problems).Problem);
        Assert.Equal(MapKind.Floor, service.State.Maps[row.Id].Settings.Kind);
    }

    [Fact]
    public async Task Geo_and_floor_maps_nest_freely()
    {
        var service = await LoadedAsync();
        var country = Assert.Single((await service.SaveAsync(null, 0, Geo(), MapImageChange.Keep, Editor, default)).Ids);
        var store = Assert.Single((await service.SaveAsync(null, 0, Draft("Kho A") with { ParentId = country }, MapImageChange.Keep, Editor, default)).Ids);
        var floor = await service.SaveAsync(null, 0, Draft("Tầng 1") with { ParentId = store }, MapImageChange.Keep, Editor, default);

        Assert.True(floor.Succeeded);
        var link = Item(MapObject.Map(store), 0.79, 0.44);
        Assert.True((await service.SaveAsync(country, 1, Geo("Toàn quốc", link), MapImageChange.Keep, Editor, default)).Succeeded);
    }

    // ───────────── Địa chỉ Map Server (GIS-02)

    [Theory]
    [InlineData("", true)]
    [InlineData("http://localhost:15020", true)]
    [InlineData("https://map.cty.vn", true)]
    [InlineData("http://10.0.0.5:15020/tiles", true)]
    [InlineData("ftp://10.0.0.5", false)]
    [InlineData("localhost:15020", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("http://admin:123@10.0.0.5", false)]   // không lưu mật khẩu trong CSDL
    [InlineData("http://10.0.0.5?key=x", false)]
    [InlineData("http://10.0.0.5#a", false)]
    [InlineData("http://10.0.0.5 /x", false)]
    [InlineData("/raster", false)]
    public void Map_server_address_rules(string url, bool valid) => Assert.Equal(valid, MapGeoSettings.IsValidUrl(url));

    [Fact]
    public void Map_server_address_is_trimmed_and_limited()
    {
        Assert.Equal("http://a:1", MapGeoSettings.NormalizeUrl("  http://a:1// "));
        var longest = "http://a.vn/" + new string('x', MapGeoSettings.MaxUrlLength - 12);
        Assert.True(MapGeoSettings.IsValidUrl(longest));
        Assert.False(MapGeoSettings.IsValidUrl(longest + "x"));
        Assert.Equal((false, 0L), (MapGeoSettings.Default.IsConfigured, MapGeoSettings.Default.Revision));
    }

    [Fact]
    public async Task Map_server_address_is_saved_with_a_revision_and_audited()
    {
        var audited = new List<CatalogAuditEntry>();
        var service = new MapCatalogService(_store, _objects, _objects, (_, e) => audited.Add(e));
        await service.ReloadAsync(default);

        Assert.True((await service.SaveGeoSettingsAsync(0, " http://localhost:15020/ ", Editor, default)).Succeeded);
        Assert.Equal(new MapGeoSettings("http://localhost:15020", 1), service.State.Geo);
        Assert.Equal(new MapGeoSettings("http://localhost:15020", 1), Assert.Single(_store.Saved).Changes.GeoChanged!.Value.New);

        // Không đổi gì: không ghi
        Assert.True((await service.SaveGeoSettingsAsync(1, "http://localhost:15020", Editor, default)).Succeeded);
        Assert.Single(_store.Saved);

        Assert.Equal(new MapProblem(MapIssue.ModifiedElsewhere), Assert.Single((await service.SaveGeoSettingsAsync(0, "http://b", Editor, default)).Problems).Problem);
        Assert.Equal(new MapProblem(MapIssue.TileUrlInvalid, MapField.TileServer),
            Assert.Single((await service.SaveGeoSettingsAsync(1, "b:1", Editor, default)).Problems).Problem);
        Assert.Equal(MapIssue.PermissionDenied,
            Assert.Single((await service.SaveGeoSettingsAsync(1, "http://b", CatalogActors.With("kt", Permissions.RulesManage), default)).Problems).Problem.Issue);

        Assert.True((await service.SaveGeoSettingsAsync(1, "", Editor, default)).Succeeded);
        Assert.Equal(new MapGeoSettings("", 2), service.State.Geo);
        Assert.Equal(["(chưa có) → http://localhost:15020", "http://localhost:15020 → (bỏ cấu hình)"], audited.Select(a => a.Detail));
        Assert.All(audited, a => Assert.Equal("map_settings_updated", a.Code));
    }

    private async Task<MapCatalogService> LoadedAsync()
    {
        var service = new MapCatalogService(_store, _objects, _objects, (_, _) => { });
        await service.ReloadAsync(default);
        return service;
    }
}
