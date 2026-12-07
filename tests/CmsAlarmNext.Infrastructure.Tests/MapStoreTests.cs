using System.Globalization;
using System.Security.Cryptography;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.Maps;
using CmsAlarmNext.Infrastructure.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>MAP-02: đổi qua lại dòng CSDL ↔ bản đồ, mã lưu, lỗi CSDL → lỗi nghiệp vụ, ràng buộc khớp giới hạn của lõi, nạp không đọc ảnh (không cần PostgreSQL).</summary>
public sealed class MapStoreTests
{
    [Fact]
    public void Map_survives_the_round_trip_through_the_tables()
    {
        var row = new MapRow(Guid.NewGuid(), 7, MapRules.Normalize(MapSamples.Full(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()) with
        {
            SiteId = Guid.NewGuid(), ParentId = Guid.NewGuid(), SortOrder = 3, Image = MapSamples.Image(MapImageFormat.Jpeg),
        }));
        var rows = EfMapStore.ToRows(row, DateTimeOffset.UtcNow);

        Assert.Equal(row, EfMapStore.ToRow(rows, Header(row.Settings.Image!)));
        Assert.Equal(row, EfMapStore.ToRow(rows with { Items = [.. rows.Items.Reverse()] }, Header(row.Settings.Image!)));   // CSDL không giữ thứ tự
        Assert.Equal((MapRules.NameKey(row.Settings.Name), row.Settings.Image!.Id, "floor"), (rows.Map.NameNormalized, rows.Map.ImageId, rows.Map.Kind));
        Assert.Equal(rows.Items.Count, rows.Items.Select(i => i.Id).Distinct().Count());
        Assert.All(rows.Items, i => Assert.Equal(row.Id, i.MapId));
    }

    [Fact]
    public void Empty_map_without_picture_survives_the_round_trip()
    {
        var row = new MapRow(Guid.NewGuid(), 1, MapDraft.Create("Trống"));
        Assert.Equal(row, EfMapStore.ToRow(EfMapStore.ToRows(row, DateTimeOffset.UtcNow), null));
    }

    [Fact]
    public void Each_kind_of_item_fills_only_its_own_columns()
    {
        var (device, camera, map, icon) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var items = EfMapStore.ToRows(new MapRow(Guid.NewGuid(), 1, MapSamples.Full(device, camera, map, icon)), DateTimeOffset.UtcNow).Items;

        Assert.Equal(
            [("DI", device, 0, null, null), ("DI", device, 1, null, null), ("DO", device, 2, null, null), ("CAM", null, null, camera, null), ("MAP", null, null, null, map)],
            items.Select(i => (i.Kind, i.DeviceId, i.ChannelIndex, i.CameraId, i.TargetMapId)));
        Assert.Equal([(null, icon), ("beam", null), ("relay", null), (null, null), (null, null)], items.Select(i => (i.BuiltinIcon, i.IconId)));
        Assert.Equal([0.1, 0.2, 0.3, 0.4, 1.0, 0.0], items[1].FencePoints!);
        Assert.All(items.Where((_, n) => n != 1), i => Assert.Equal((null, null, null, null), (i.FencePoints, i.FenceWidth, i.FenceLabelDx, i.FenceLabelDy)));
        Assert.Equal([(null, null), (null, null), (null, null), ((short?)359, (short?)180), (null, null)], items.Select(i => (i.Direction, i.ViewAngle)));   // MAP-07
    }

    [Fact]
    public void Codes_are_stable_and_unknown_codes_are_not_guessed()
    {
        Assert.Equal(["DI", "DO", "CAM", "MAP", "SIT"], Enum.GetValues<MapObjectKind>().Select(MapCodes.Code));
        Assert.Equal(["png", "jpeg", "bmp"], Enum.GetValues<MapImageFormat>().Select(MapCodes.Code));
        Assert.All(Enum.GetValues<MapObjectKind>(), k => Assert.Equal(k, MapCodes.ParseKind(MapCodes.Code(k))));
        Assert.All(Enum.GetValues<MapImageFormat>(), f => Assert.Equal(f, MapCodes.ParseFormat(MapCodes.Code(f))));
        Assert.Contains("XYZ", Assert.Throws<InvalidOperationException>(() => MapCodes.ParseKind("XYZ")).Message, StringComparison.Ordinal);
        Assert.Contains("webp", Assert.Throws<InvalidOperationException>(() => MapCodes.ParseFormat("webp")).Message, StringComparison.Ordinal);

        var outdoor = EfMapStore.ToRows(new MapRow(Guid.NewGuid(), 1, MapDraft.Create("Ngoài trời")), DateTimeOffset.UtcNow);
        outdoor.Map.Kind = "3d";   // bản mới hơn ghi loại bản đồ khác: không được hiểu là mặt bằng
        Assert.Contains("3d", Assert.Throws<InvalidOperationException>(() => EfMapStore.ToRow(outdoor, null)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Icons_and_pictures_survive_the_round_trip_and_a_broken_icon_is_reported()
    {
        var icon = new MapIconRow(Guid.NewGuid(), "Van", MapIconImage.TryCreate(MapSamples.Png(16, 16))!);
        Assert.Equal(icon, EfMapStore.ToIcon(EfMapStore.ToEntity(icon, DateTimeOffset.UtcNow)));
        var broken = EfMapStore.ToEntity(icon, DateTimeOffset.UtcNow);
        broken.Data = [1, 2, 3];
        Assert.Contains("Van", Assert.Throws<InvalidOperationException>(() => EfMapStore.ToIcon(broken)).Message, StringComparison.Ordinal);

        var image = new MapImageContent(MapSamples.Image(MapImageFormat.Png), MapSamples.Png(4, 3));
        var entity = EfMapStore.ToEntity(image, DateTimeOffset.UtcNow);
        Assert.Equal(image.Info, EfMapStore.ToInfo(new ImageRow(entity.Id, entity.Format, entity.Width, entity.Height, entity.ByteLength, entity.Sha256)));
        Assert.Equal(image.Data.ToArray(), entity.Data);
    }

    [Fact]
    public void Loading_the_catalog_never_selects_picture_bytes()
    {
        using var db = NewModelContext();
        var sql = EfMapStore.ImageHeaders(db).ToQueryString();

        Assert.Contains("byte_length", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("data", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false, MapEntity.NameUniqueIndex, false, MapIssue.NameDuplicate, MapField.Name)]
    [InlineData(true, MapEntity.SiteForeignKey, false, MapIssue.SiteNotFound, MapField.Site)]
    [InlineData(true, MapEntity.ParentForeignKey, false, MapIssue.ParentNotFound, MapField.Parent)]
    [InlineData(true, MapEntity.ParentForeignKey, true, MapIssue.HasChildren, null)]
    [InlineData(true, MapItemEntity.ChannelForeignKey, false, MapIssue.ObjectNotFound, MapField.Items)]
    [InlineData(true, MapItemEntity.CameraForeignKey, false, MapIssue.ObjectNotFound, MapField.Items)]
    [InlineData(true, MapItemEntity.TargetForeignKey, false, MapIssue.ObjectNotFound, MapField.Items)]
    [InlineData(true, MapItemEntity.IconForeignKey, false, MapIssue.IconInvalid, MapField.Items)]
    [InlineData(true, MapItemEntity.IconForeignKey, true, MapIssue.ModifiedElsewhere, null)]   // xoá icon vừa được bản đồ khác dùng
    [InlineData(true, MapItemEntity.MapForeignKey, false, MapIssue.ModifiedElsewhere, null)]   // bản đồ vừa bị xoá
    [InlineData(false, MapItemEntity.ObjectUniqueIndex, false, MapIssue.ModifiedElsewhere, null)]
    [InlineData(false, "pk_maps", false, MapIssue.ModifiedElsewhere, null)]
    [InlineData(true, null, false, MapIssue.ModifiedElsewhere, null)]
    public void Constraint_violations_become_business_problems(bool foreignKey, string? constraint, bool removing, MapIssue issue, MapField? field) =>
        Assert.Equal(new MapProblem(issue, field), EfMapStore.ToProblem(new PostgresViolation(foreignKey, constraint), removing));

    [Fact]
    public void Check_constraints_match_the_limits_of_the_core()
    {
        using var db = NewModelContext();
        var model = db.GetService<IDesignTimeModel>().Model;
        var checks = new[] { typeof(MapEntity), typeof(MapItemEntity), typeof(MapImageEntity), typeof(MapIconEntity) }
            .SelectMany(t => model.FindEntityType(t)!.GetCheckConstraints()).ToDictionary(c => c.Name!, c => c.Sql);

        Assert.Equal($"icon_size BETWEEN {MapItem.MinIconSize} AND {MapItem.MaxIconSize}", checks["ck_map_items_icon_size"]);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"label_font_size BETWEEN {MapLabel.MinFontSize} AND {MapLabel.MaxFontSize}"), checks["ck_map_items_label_font"]);
        Assert.Contains($"fence_width BETWEEN {MapFence.MinWidth} AND {MapFence.MaxWidth}", checks["ck_map_items_fence"], StringComparison.Ordinal);
        Assert.Contains($"cardinality(fence_points) BETWEEN {MapFence.MinPoints * 2} AND {MapFence.MaxPoints * 2}", checks["ck_map_items_fence"], StringComparison.Ordinal);
        Assert.Contains($"byte_length BETWEEN 1 AND {MapImageInfo.MaxBytes}", checks["ck_map_images_length"], StringComparison.Ordinal);
        Assert.Contains($"<= {MapImageInfo.MaxPixels}", checks["ck_map_images_size"], StringComparison.Ordinal);
        Assert.Equal($"format IN ({string.Join(", ", Enum.GetValues<MapImageFormat>().Select(f => $"'{MapCodes.Code(f)}'"))})", checks["ck_map_images_format"]);
        Assert.Equal($"octet_length(data) BETWEEN 1 AND {MapIconImage.MaxBytes}", checks["ck_map_icons_length"]);
        Assert.All(Enum.GetValues<MapObjectKind>(), k => Assert.Contains($"'{MapCodes.Code(k)}'", checks["ck_map_items_object"], StringComparison.Ordinal));
        Assert.Equal($"kind IN ({string.Join(", ", Enum.GetValues<MapKind>().Select(k => $"'{MapCodes.Code(k)}'"))})", checks["ck_maps_kind"]);
        Assert.Contains($"geo_max_zoom BETWEEN {GeoView.MinZoom} AND {GeoView.MaxZoomLimit}", checks["ck_maps_geo"], StringComparison.Ordinal);
        Assert.Contains($"geo_zoom BETWEEN {GeoView.MinZoom} AND geo_max_zoom", checks["ck_maps_geo"], StringComparison.Ordinal);
        Assert.Contains("geo_lon BETWEEN -180 AND 180", checks["ck_maps_geo"], StringComparison.Ordinal);
        // Giới hạn vĩ độ ở CSDL làm tròn lên: mọi giá trị lõi nhận thì CSDL cũng nhận
        var latitude = double.Parse(checks["ck_maps_geo"]!.Split("geo_lat BETWEEN -")[1].Split(' ')[0], CultureInfo.InvariantCulture);
        Assert.InRange(latitude - WebMercator.MaxLatitude, 0, 1e-12);
        Assert.Contains("image_id IS NULL", checks["ck_maps_geo"], StringComparison.Ordinal);
        Assert.Contains($"view_angle BETWEEN {MapCameraView.MinViewAngle} AND {MapCameraView.MaxViewAngle}", checks["ck_map_items_camera_view"], StringComparison.Ordinal);
        Assert.Contains("direction BETWEEN 0 AND 359", checks["ck_map_items_camera_view"], StringComparison.Ordinal);
        Assert.Contains($"kind = '{MapCodes.Code(MapObjectKind.Camera)}'", checks["ck_map_items_camera_view"], StringComparison.Ordinal);
        Assert.Contains($"kind = '{MapCodes.Code(MapObjectKind.Site)}' AND site_id IS NOT NULL", checks["ck_map_items_object"], StringComparison.Ordinal);

        var settings = model.FindEntityType(typeof(MapSettingsEntity))!;
        Assert.Equal(MapGeoSettings.MaxUrlLength, settings.FindProperty(nameof(MapSettingsEntity.TileBaseUrl))!.GetMaxLength());
        Assert.Equal(["id = 1", "revision >= 1"], settings.GetCheckConstraints().Select(c => c.Sql).Order());
    }

    // ───────────── Bản đồ GIS (GIS-02)

    [Fact]
    public void Geo_map_survives_the_round_trip_and_fills_the_view_columns()
    {
        var view = new GeoView(21.0285, 105.8542, 13.25, 19);
        var row = new MapRow(Guid.NewGuid(), 4, MapRules.Normalize(MapDraft.CreateGeo("Toàn quốc") with
        {
            DefaultView = view,
            Items = [MapSamples.Item(MapObject.Camera(Guid.NewGuid()), 0.79, 0.44), MapSamples.Item(MapObject.Input(Guid.NewGuid(), 3), 0.8, 0.45) with { Fence = MapSamples.Fence with { LabelOffset = null } }],
        }));
        var rows = EfMapStore.ToRows(row, DateTimeOffset.UtcNow);

        Assert.Equal(("geo", 21.0285, 105.8542, 13.25, 19, null), (rows.Map.Kind, rows.Map.GeoLat, rows.Map.GeoLon, rows.Map.GeoZoom, rows.Map.GeoMaxZoom, rows.Map.ImageId));
        Assert.Equal("google_map", rows.Map.GeoBasemap);
        Assert.Equal(row, EfMapStore.ToRow(rows, null));

        var floor = EfMapStore.ToRows(new MapRow(Guid.NewGuid(), 1, MapDraft.Create("Tầng")), DateTimeOffset.UtcNow).Map;
        Assert.Equal(("floor", null, null, null, null), (floor.Kind, floor.GeoLat, floor.GeoLon, floor.GeoZoom, (int?)floor.GeoMaxZoom));
        Assert.Null(floor.GeoBasemap);
    }

    [Theory]
    [InlineData(GeoBasemap.GoogleMap, "google_map")]
    [InlineData(GeoBasemap.GoogleSatellite, "google_satellite")]
    [InlineData(GeoBasemap.GoogleHybrid, "google_hybrid")]
    [InlineData(GeoBasemap.GoogleTerrain, "google_terrain")]
    [InlineData(GeoBasemap.OpenStreetMap, "osm")]
    [InlineData(GeoBasemap.MapServer, "map_server")]
    public void Geo_basemap_survives_the_round_trip_by_its_stable_code(GeoBasemap basemap, string code)
    {
        // VMC-2: mã ổn định, cùng khoá với hợp đồng client
        var row = new MapRow(Guid.NewGuid(), 1, MapRules.Normalize(MapDraft.CreateGeo("GIS") with { Basemap = basemap }));
        var rows = EfMapStore.ToRows(row, DateTimeOffset.UtcNow);

        Assert.Equal(code, rows.Map.GeoBasemap);
        Assert.Equal(basemap, EfMapStore.ToRow(rows, null).Settings.Basemap);
        Assert.Equal(basemap, MapCodes.ParseBasemap(code));
    }

    [Fact]
    public void A_geo_row_with_an_unknown_or_missing_basemap_is_reported()
    {
        var rows = EfMapStore.ToRows(new MapRow(Guid.NewGuid(), 1, MapDraft.CreateGeo("GIS")), DateTimeOffset.UtcNow);
        rows.Map.GeoBasemap = "bing";
        Assert.Contains("'bing'", Assert.Throws<InvalidOperationException>(() => EfMapStore.ToRow(rows, null)).Message, StringComparison.Ordinal);

        rows.Map.GeoBasemap = null;
        Assert.Contains("khung mặc định", Assert.Throws<InvalidOperationException>(() => EfMapStore.ToRow(rows, null)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Site_item_survives_the_round_trip_in_its_own_column()
    {
        // GIS-04
        var site = Guid.NewGuid();
        var row = new MapRow(Guid.NewGuid(), 2, MapRules.Normalize(MapDraft.CreateGeo("Toàn quốc") with { Items = [MapSamples.Item(MapObject.Site(site), 0.8, 0.45) with { IconSize = 32 }] }));
        var rows = EfMapStore.ToRows(row, DateTimeOffset.UtcNow);

        var item = Assert.Single(rows.Items);
        Assert.Equal(("SIT", site, null, null, null, null), (item.Kind, item.SiteId, item.DeviceId, item.ChannelIndex, item.CameraId, item.TargetMapId));
        Assert.Equal(row, EfMapStore.ToRow(rows, null));
        Assert.Equal(MapObjectKind.Site, MapCodes.ParseKind("SIT"));
    }

    [Fact]
    public void A_geo_row_without_its_view_or_with_an_unknown_kind_is_reported()
    {
        var rows = EfMapStore.ToRows(new MapRow(Guid.NewGuid(), 1, MapDraft.CreateGeo("Toàn quốc")), DateTimeOffset.UtcNow);
        rows.Map.GeoZoom = null;
        Assert.Contains("khung mặc định", Assert.Throws<InvalidOperationException>(() => EfMapStore.ToRow(rows, null)).Message, StringComparison.Ordinal);

        rows.Map.Kind = "3d";
        Assert.Contains("'3d'", Assert.Throws<InvalidOperationException>(() => EfMapStore.ToRow(rows, null)).Message, StringComparison.Ordinal);
        Assert.Equal((MapKind.Floor, MapKind.Geo), (MapCodes.ParseMapKind("floor"), MapCodes.ParseMapKind("geo")));
    }

    [Fact]
    public void Missing_settings_row_means_not_configured()
    {
        Assert.Same(MapGeoSettings.Default, EfMapStore.ToGeoSettings(null));
        Assert.Equal(new MapGeoSettings("http://a:1", 3), EfMapStore.ToGeoSettings(new MapSettingsEntity { TileBaseUrl = "http://a:1", Revision = 3 }));
    }

    [Fact]
    public void Deleting_a_channel_takes_its_items_while_cameras_sites_parents_and_icons_are_protected()
    {
        var expected = new Dictionary<string, DeleteBehavior>
        {
            [MapItemEntity.ChannelForeignKey] = DeleteBehavior.Cascade,
            [MapItemEntity.MapForeignKey] = DeleteBehavior.Cascade,
            [MapItemEntity.TargetForeignKey] = DeleteBehavior.Cascade,
            [MapItemEntity.CameraForeignKey] = DeleteBehavior.Restrict,
            [MapItemEntity.SiteForeignKey] = DeleteBehavior.Restrict,
            [MapItemEntity.IconForeignKey] = DeleteBehavior.Restrict,
            [MapEntity.SiteForeignKey] = DeleteBehavior.Restrict,
            [MapEntity.ParentForeignKey] = DeleteBehavior.Restrict,
            ["fk_maps_map_images"] = DeleteBehavior.Restrict,
        };

        using var db = NewModelContext();
        var actual = new[] { typeof(MapEntity), typeof(MapItemEntity), typeof(MapImageEntity), typeof(MapIconEntity) }
            .SelectMany(t => db.GetService<IDesignTimeModel>().Model.FindEntityType(t)!.GetForeignKeys())
            .ToDictionary(f => f.GetConstraintName()!, f => f.DeleteBehavior);

        Assert.Equal(expected.OrderBy(e => e.Key), actual.OrderBy(a => a.Key));
    }

    private static ImageRow Header(MapImageInfo i) => new(i.Id, MapCodes.Code(i.Format), i.Width, i.Height, i.ByteLength, i.Sha256);

    private static CmsDbContext NewModelContext() => new(DatabaseServiceCollectionExtensions.CreateContextOptions(
        DatabaseOptions.Create("Host=localhost;Database=cmsnext_test_model;Username=postgres"), enableRetry: false));
}

/// <summary>
/// MAP-02 với PostgreSQL thật — chỉ chạy khi đặt <c>CMSNEXT_TEST_DB</c> hoặc <c>CMSNEXT_TEST_DBCONFIG</c> (CSDL <c>cmsnext_test_*</c>, bị xoá sạch), xem
/// <see cref="DatabaseIntegrationTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MapStoreIntegrationTests
{
    private static readonly CatalogActor Editor = new("admin", PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.MapEdit])]));

    [Fact]
    public async Task Maps_icons_and_pictures_round_trip_with_audit()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var icon = Id(await maps.AddIconAsync("Van", MapSamples.Png(16, 16), Editor, default));
        var root = Id(await maps.SaveAsync(null, 0, MapDraft.Create("Tổng thể"), MapImageChange.Replace(MapSamples.Png(40, 30)), Editor, default));
        var floor = Id(await maps.SaveAsync(null, 0, MapSamples.Full(seed.Device, seed.Camera, root, icon) with { SiteId = seed.Site, ParentId = root, Note = "x" },
            MapImageChange.Keep, Editor, default));
        var other = Id(await maps.SaveAsync(null, 0, MapDraft.Create("Sân") with { Items = [MapSamples.Item(MapObject.Input(seed.Device, 0))] }, MapImageChange.Keep, Editor, default));
        Assert.Equal(await StateAsync(options), maps.State, StateComparer.Instance);

        // Đổi mọi trường của một bản đồ; bản đồ kia (kể cả mục) phải nguyên
        var edited = maps.State.Maps[floor].Settings with
        {
            Name = "Tầng trệt", SiteId = null, ParentId = null, Note = "mới",
            Items = [MapSamples.Item(MapObject.Output(seed.Device, 2), 0.9, 0.8) with { IconSize = 96 }, MapSamples.Item(MapObject.Map(other))],
        };
        Assert.True((await maps.SaveAsync(floor, 1, edited, MapImageChange.Replace(MapSamples.Png(8, 8)), Editor, default)).Succeeded);
        Assert.True((await maps.ReorderAsync([floor, other, root], Editor, default)).Succeeded);

        // Một tiến trình khác đọc lại thấy đúng như vậy
        var fresh = await StateAsync(options);
        Assert.Equal(maps.State, fresh, StateComparer.Instance);
        Assert.Equal(("Tầng trệt", 3L, 0, 2), (fresh.Maps[floor].Settings.Name, fresh.Maps[floor].Revision, fresh.Maps[floor].Settings.SortOrder, fresh.Maps[floor].Settings.Items.Count));
        Assert.Single(fresh.Maps[other].Settings.Items);

        Assert.True((await maps.DeleteIconAsync(icon, Editor, default)).Succeeded);
        Assert.True((await maps.DeleteAsync(other, Editor, default)).Succeeded);
        fresh = await StateAsync(options);
        Assert.Equal(maps.State, fresh, StateComparer.Instance);
        Assert.Equal([MapObject.Output(seed.Device, 2)], fresh.Maps[floor].Settings.Items.Select(i => i.Object));   // liên kết tới bản đồ đã xoá được gỡ
        Assert.Empty(fresh.Icons);

        await using var db = NewContext(options);
        var stored = await db.Maps.SingleAsync(m => m.Id == floor);
        Assert.Equal(("Tầng trệt", "tầng trệt", "floor"), (stored.Name, stored.NameNormalized, stored.Kind));   // đổi tên thì cột unique đổi theo
        var audit = await db.AuditLog.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(["map_icon_added", "map_created", "map_created", "map_created", "map_updated", "maps_reordered", "map_icon_deleted", "map_deleted"], audit.Select(a => a.Action));
        Assert.All(audit, a => Assert.Equal(("admin", "server_console"), (a.ActorLogin, a.Source)));
    }

    [Fact]
    public async Task Database_catches_what_a_stale_instance_cannot_see()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var (a, b) = (await MapsAsync(options), await MapsAsync(options));
        var id = Id(await a.SaveAsync(null, 0, MapDraft.Create("Tầng 1"), MapImageChange.Keep, Editor, default));

        // B chưa thấy bản đồ A vừa thêm: lõi cho qua, CSDL chặn rồi B đọc lại. Site và cha đều NULL vẫn phải trùng
        Assert.Equal(new MapProblem(MapIssue.NameDuplicate, MapField.Name), Only(await b.SaveAsync(null, 0, MapDraft.Create("TẦNG 1"), MapImageChange.Keep, Editor, default)));
        Assert.True(b.State.Maps.ContainsKey(id));

        // Hai nơi cùng sửa: nơi sau bị từ chối và thấy bản của nơi trước; xoá bản cũ cũng vậy
        Assert.True((await b.SaveAsync(id, 1, MapDraft.Create("B sửa"), MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(MapIssue.ModifiedElsewhere, Only(await a.SaveAsync(id, 1, MapDraft.Create("A sửa"), MapImageChange.Replace(MapSamples.Png(9, 9)), Editor, default)).Issue);
        Assert.Equal("B sửa", a.State.Maps[id].Settings.Name);
        Assert.Equal(0, await CountAsync(options, db => db.MapImages.CountAsync()));   // ảnh của lần bị từ chối không được để lại
        Assert.True((await b.SaveAsync(id, 2, MapDraft.Create("B sửa nữa"), MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(MapIssue.ModifiedElsewhere, Only(await a.DeleteAsync(id, Editor, default)).Issue);

        // B thêm bản đồ con mà A chưa thấy: A không xoá được bản đồ cha
        var child = Id(await b.SaveAsync(null, 0, MapDraft.Create("Con") with { ParentId = id }, MapImageChange.Keep, Editor, default));
        Assert.Equal(MapIssue.HasChildren, Only(await a.DeleteAsync(id, Editor, default)).Issue);
        Assert.True(a.State.Maps.ContainsKey(child));
        Assert.Equal(2, (await StateAsync(options)).Maps.Count);
    }

    [Fact]
    public async Task References_that_do_not_exist_are_refused_by_field()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var store = new EfMapStore(options);
        async Task AssertRefused(MapDraft draft, MapIssue issue, MapField field) => Assert.Equal(new MapProblem(issue, field), await SaveNewAsync(store, draft));
        MapDraft With(MapItem item) => MapDraft.Create("A") with { Items = [item] };

        await AssertRefused(With(MapSamples.Item(MapObject.Input(seed.Device, 5))), MapIssue.ObjectNotFound, MapField.Items);      // kênh chưa thêm
        await AssertRefused(With(MapSamples.Item(MapObject.Output(seed.Device, 0))), MapIssue.ObjectNotFound, MapField.Items);     // DI0 có, DO0 không
        await AssertRefused(With(MapSamples.Item(MapObject.Input(Guid.NewGuid(), 0))), MapIssue.ObjectNotFound, MapField.Items);
        await AssertRefused(With(MapSamples.Item(MapObject.Camera(Guid.NewGuid()))), MapIssue.ObjectNotFound, MapField.Items);
        await AssertRefused(With(MapSamples.Item(MapObject.Map(Guid.NewGuid()))), MapIssue.ObjectNotFound, MapField.Items);
        await AssertRefused(With(MapSamples.Item(MapObject.Input(seed.Device, 0)) with { IconKey = MapIconKeys.CustomKey(Guid.NewGuid()) }), MapIssue.IconInvalid, MapField.Items);
        await AssertRefused(MapDraft.Create("A", siteId: Guid.NewGuid()), MapIssue.SiteNotFound, MapField.Site);
        await AssertRefused(MapDraft.Create("A", parentId: Guid.NewGuid()), MapIssue.ParentNotFound, MapField.Parent);
        Assert.Empty((await store.LoadAsync(default)).Maps);   // nguyên khối: bản đồ không được lưu dở
    }

    [Fact]
    public async Task Deleting_a_channel_removes_its_items_and_a_stale_instance_cannot_bring_them_back()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var (lost, kept) = (MapObject.Input(seed.Device, 0), MapObject.Input(seed.Device, 1));
        var id = Id(await maps.SaveAsync(null, 0, MapDraft.Create("A") with { Items = [MapSamples.Item(lost), MapSamples.Item(kept) with { Fence = MapSamples.Fence }] },
            MapImageChange.Keep, Editor, default));
        var other = Id(await maps.SaveAsync(null, 0, MapDraft.Create("B") with { Items = [MapSamples.Item(lost)] }, MapImageChange.Keep, Editor, default));

        await DeleteChannelAsync(options, seed.Device, "DI", 0);

        var reloaded = await StateAsync(options);
        Assert.Equal([kept], reloaded.Maps[id].Settings.Items.Select(i => i.Object));
        Assert.Empty(reloaded.Maps[other].Settings.Items);
        Assert.Equal(1L, reloaded.Maps[id].Revision);   // mất mục theo kênh không tăng phiên bản

        // Bản nhớ cũ còn giữ mục đã mất. Đổi tên, đổi thứ tự: được, và không hồi sinh mục
        Assert.True((await maps.SaveAsync(id, 1, maps.State.Maps[id].Settings with { Name = "A2" }, MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.True((await maps.ReorderAsync([other, id], Editor, default)).Succeeded);
        Assert.Equal([kept], (await StateAsync(options)).Maps[id].Settings.Items.Select(i => i.Object));

        // Sửa mục trên bản nhớ cũ: khoá ngoại chặn, không lưu nửa vời, đọc lại
        var draft = maps.State.Maps[id].Settings;
        var moved = draft with { Items = draft.Items.Select(i => i with { Position = new MapPoint(0.9, 0.9) }).ToValueList() };
        Assert.Equal(new MapProblem(MapIssue.ObjectNotFound, MapField.Items), Only(await maps.SaveAsync(id, 3, moved, MapImageChange.Keep, Editor, default)));
        Assert.Equal([kept], maps.State.Maps[id].Settings.Items.Select(i => i.Object));
        Assert.Equal(new MapPoint(0.5, 0.5), maps.State.Maps[id].Settings.Items[0].Position);
    }

    [Fact]
    public async Task Soft_deleted_objects_keep_their_items_and_used_sites_and_cameras_cannot_be_removed()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var id = Id(await maps.SaveAsync(null, 0, MapDraft.Create("A", siteId: seed.Site) with
        {
            Items = [MapSamples.Item(MapObject.Input(seed.Device, 0)), MapSamples.Item(MapObject.Camera(seed.Camera))],
        }, MapImageChange.Keep, Editor, default));

        await using var db = NewContext(options);
        await db.Devices.ExecuteUpdateAsync(u => u.SetProperty(d => d.Deleted, true));
        await db.Cameras.ExecuteUpdateAsync(u => u.SetProperty(c => c.Deleted, true));
        Assert.Equal(new PostgresViolation(true, MapItemEntity.CameraForeignKey), PostgresViolation.Find(await Assert.ThrowsAnyAsync<Exception>(() => db.Cameras.ExecuteDeleteAsync())));
        Assert.Equal(new PostgresViolation(true, MapEntity.SiteForeignKey), PostgresViolation.Find(await Assert.ThrowsAnyAsync<Exception>(() => db.Sites.ExecuteDeleteAsync())));
        Assert.Equal(maps.State.Maps[id], (await StateAsync(options)).Maps[id]);
    }

    [Fact]
    public async Task Pictures_are_stored_loaded_replaced_and_never_orphaned()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var maps = await MapsAsync(options);
        var images = new EfMapImageStore(options);
        var full = new byte[MapImageInfo.MaxBytes];   // đúng 20 MB, không nén được
        RandomNumberGenerator.Fill(full);
        MapSamples.Png(8000, 5000).CopyTo(full, 0);

        var id = Id(await maps.SaveAsync(null, 0, MapDraft.Create("A"), MapImageChange.Replace(full), Editor, default));
        var first = maps.State.Maps[id].Settings.Image!;
        var loaded = await images.LoadAsync(first.Id, default);
        Assert.Equal(first, loaded!.Info);
        Assert.True(loaded.Data.Span.SequenceEqual(full));

        Assert.True((await maps.SaveAsync(id, 1, MapDraft.Create("A"), MapImageChange.Replace(MapSamples.Png(5, 5)), Editor, default)).Succeeded);
        var second = maps.State.Maps[id].Settings.Image!;
        Assert.Null(await images.LoadAsync(first.Id, default));   // ảnh cũ mất cùng lúc
        Assert.Equal(40, (await images.LoadAsync(second.Id, default))!.Data.Length);

        Assert.True((await maps.SaveAsync(id, 2, MapDraft.Create("A"), MapImageChange.Remove, Editor, default)).Succeeded);
        Assert.Equal(0, await CountAsync(options, db => db.MapImages.CountAsync()));
        Assert.True((await maps.SaveAsync(id, 3, MapDraft.Create("A"), MapImageChange.Replace(MapSamples.Png(6, 6)), Editor, default)).Succeeded);
        Assert.True((await maps.DeleteAsync(id, Editor, default)).Succeeded);
        Assert.Equal(0, await CountAsync(options, db => db.MapImages.CountAsync()));
        Assert.Null(await images.LoadAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Icon_taken_by_another_instance_cannot_be_deleted_behind_its_back()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var a = await MapsAsync(options);
        var icon = Id(await a.AddIconAsync("Van", MapSamples.Png(16, 16), Editor, default));
        var b = await MapsAsync(options);
        var id = Id(await b.SaveAsync(null, 0, MapDraft.Create("B") with { Items = [MapSamples.Item(MapObject.Input(seed.Device, 0)) with { IconKey = MapIconKeys.CustomKey(icon) }] },
            MapImageChange.Keep, Editor, default));

        Assert.Equal(MapIssue.ModifiedElsewhere, Only(await a.DeleteIconAsync(icon, Editor, default)).Issue);   // A chưa thấy bản đồ của B
        Assert.True((await a.DeleteIconAsync(icon, Editor, default)).Succeeded);                                // đã đọc lại: gỡ khỏi bản đồ rồi xoá
        Assert.Equal("", Assert.Single((await StateAsync(options)).Maps[id].Settings.Items).IconKey);

        // B còn nhớ icon đã mất: không gán lại được
        var draft = b.State.Maps[id].Settings with { Items = [MapSamples.Item(MapObject.Input(seed.Device, 1)) with { IconKey = MapIconKeys.CustomKey(icon) }] };
        Assert.Equal(MapIssue.ModifiedElsewhere, Only(await b.SaveAsync(id, 1, draft, MapImageChange.Keep, Editor, default)).Issue);
        Assert.Empty(b.State.Icons);
    }

    [Fact]
    public async Task Save_is_all_or_nothing()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var store = new EfMapStore(options);
        var content = new MapImageContent(MapSamples.Image(MapImageFormat.Png), MapSamples.Png(4, 3));
        var row = new MapRow(Guid.NewGuid(), 1, MapDraft.Create("A") with { Image = content.Info });
        var changes = MapChangeSet.Diff(MapCatalogState.Empty, MapCatalogState.Create([row], []), content);
        CatalogAuditEntry[] tooLong = [new CatalogAuditEntry(new string('x', 60), "t", "d")];   // nhật ký không ghi được (mã quá dài) ⇒ dữ liệu cũng không được lưu

        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(changes, "admin", tooLong, default));
        Assert.Empty((await store.LoadAsync(default)).Maps);
        Assert.Equal(0, await CountAsync(options, db => db.MapImages.CountAsync()));   // ảnh lưu trước cũng phải quay lui
        Assert.Null(await store.SaveAsync(changes, "admin", [new CatalogAuditEntry("map_created", "t", "d")], default));
        Assert.Equal(row, Assert.Single((await store.LoadAsync(default)).Maps.Values));
        Assert.Equal(MapIssue.ModifiedElsewhere, (await store.SaveAsync(changes, "admin", [], default))!.Issue);   // id đã có

        // Bản đồ thứ hai trong cùng lô không khớp phiên bản ⇒ bản đồ thứ nhất cũng không đổi
        var wrong = new MapRow(Guid.NewGuid(), 1, MapDraft.Create("Không có"));
        var both = new MapChangeSet([], [(row, row with { Revision = 2, Settings = row.Settings with { Note = "x" } }), (wrong, wrong with { Revision = 2 })], [], [], [], [], []);
        Assert.Equal(MapIssue.ModifiedElsewhere, (await store.SaveAsync(both, "admin", [], default))!.Issue);
        var lostIcon = new MapIconRow(Guid.NewGuid(), "x", MapIconImage.TryCreate(MapSamples.Png(8, 8))!);
        var noIcon = new MapChangeSet([], [(row, row with { Revision = 2, Settings = row.Settings with { Note = "x" } })], [], [], [lostIcon], [], []);
        Assert.Equal(MapIssue.ModifiedElsewhere, (await store.SaveAsync(noIcon, "admin", [], default))!.Issue);
        Assert.Equal(row, Assert.Single((await store.LoadAsync(default)).Maps.Values));
    }

    [Fact]
    public async Task Same_name_is_allowed_in_another_site_or_parent()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var store = new EfMapStore(options);
        Assert.Null(await SaveNewAsync(store, MapDraft.Create("Tầng 1")));
        Assert.Null(await SaveNewAsync(store, MapDraft.Create("Tầng 1", siteId: seed.Site)));
        var parent = (await store.LoadAsync(default)).Maps.Values.First().Id;
        Assert.Null(await SaveNewAsync(store, MapDraft.Create("Tầng 1", parentId: parent)));
        Assert.Equal(MapIssue.NameDuplicate, (await SaveNewAsync(store, MapDraft.Create("Tầng 1", parentId: parent)))!.Issue);
        Assert.Equal(MapIssue.NameDuplicate, (await SaveNewAsync(store, MapDraft.Create("Tầng 1", siteId: seed.Site)))!.Issue);
    }

    [Fact]
    public async Task Two_thousand_items_save_and_load()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        await using (var db = NewContext(options))
        {
            db.DeviceChannels.AddRange(Enumerable.Range(100, MapDraft.MaxItems).Select(i => new DeviceChannelEntity
            {
                DeviceId = seed.Device, Kind = "DI", ChannelIndex = i, Name = $"DI{i}", Contact = "NO",
            }));
            await db.SaveChangesAsync();
        }

        var items = Enumerable.Range(100, MapDraft.MaxItems).Select(i => MapSamples.Item(MapObject.Input(seed.Device, i)) with { Fence = MapSamples.Fence }).ToValueList();
        var maps = await MapsAsync(options);
        var id = Id(await maps.SaveAsync(null, 0, MapDraft.Create("Lớn") with { Items = items }, MapImageChange.Keep, Editor, default));
        Assert.True((await maps.SaveAsync(id, 1, MapDraft.Create("Lớn") with { Items = items.Skip(1).ToValueList() }, MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(maps.State, await StateAsync(options), StateComparer.Instance);
    }

    [Theory]
    [InlineData("maps", "kind", "'geo'")]
    [InlineData("maps", "parent_id", "id")]
    [InlineData("maps", "sort_order", "-1")]
    [InlineData("map_images", "format", "'gif'")]
    [InlineData("map_images", "width", "0")]
    [InlineData("map_images", "height", "-1")]
    [InlineData("map_images", "width, height", "2000000000, 2000000000")]   // tích tràn int vẫn phải bị từ chối, không được lỗi tràn số
    [InlineData("map_images", "byte_length", "39")]                          // không khớp dữ liệu
    [InlineData("map_icons", "data", "''")]
    [InlineData("map_items", "kind", "'XX'")]
    [InlineData("map_items", "kind", "'CAM'")]                               // mục kênh mà ghi là camera
    [InlineData("map_items", "device_id", "NULL")]
    [InlineData("map_items", "channel_index", "NULL")]
    [InlineData("map_items", "camera_id", "gen_random_uuid()")]
    [InlineData("map_items", "target_map_id", "map_id")]
    [InlineData("map_items", "x", "1.01")]
    [InlineData("map_items", "x", "'NaN'")]
    [InlineData("map_items", "y", "-0.01")]
    [InlineData("map_items", "icon_size", "11")]
    [InlineData("map_items", "label_font_size", "25")]
    [InlineData("map_items", "label_dx", "0.5")]                             // thiếu dy
    [InlineData("map_items", "label_dx, label_dy", "0.5, 1.5")]
    [InlineData("map_items", "fence_points", "NULL")]                        // còn độ dày
    [InlineData("map_items", "fence_width", "NULL")]
    [InlineData("map_items", "fence_width", "13")]
    [InlineData("map_items", "fence_points", "'{0.1,0.1}'")]                 // một điểm
    [InlineData("map_items", "fence_points", "'{0.1,0.1,0.2,0.2,0.3}'")]     // lẻ
    [InlineData("map_items", "fence_points", "'{0.1,0.1,0.2,1.2}'")]
    [InlineData("map_items", "fence_points", "'{0.1,-0.1,0.2,0.2}'")]
    [InlineData("map_items", "fence_points", "'{0.1,NULL,0.2,0.2}'")]
    [InlineData("map_items", "fence_points", "'{0.1,NaN,0.2,0.2}'")]
    [InlineData("map_items", "fence_label_dx", "NULL")]                      // còn dy
    [InlineData("map_items", "fence_label_dx, fence_label_dy", "0.1, -1.5")]
    [InlineData("map_items", "kind", "'DO'")]                                // đầu ra không có hàng rào (kênh DO0 không có ⇒ CHECK xét trước khoá ngoại)
    public async Task Database_refuses_values_outside_the_limits(string table, string column, string value)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        Id(await maps.AddIconAsync("Van", MapSamples.Png(16, 16), Editor, default));
        Id(await maps.SaveAsync(null, 0, MapDraft.Create("A") with { Items = [MapSamples.Item(MapObject.Input(seed.Device, 0)) with { Fence = MapSamples.Fence }] },
            MapImageChange.Replace(MapSamples.Png(4, 4)), Editor, default));

        // Tên bảng, cột và giá trị là hằng của test, không phải dữ liệu ngoài
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync(options, $"UPDATE {table} SET ({column}) = ROW({value})"))).SqlState);
    }

    [Fact]
    public async Task Geo_maps_and_the_map_server_address_round_trip_with_audit()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var (a, b) = (await MapsAsync(options), await MapsAsync(options));
        var country = Id(await a.SaveAsync(null, 0, MapDraft.CreateGeo("Toàn quốc") with
        {
            Items = [MapSamples.Item(MapObject.Camera(seed.Camera), 0.79, 0.44), MapSamples.Item(MapObject.Input(seed.Device, 0), 0.8, 0.45)],
        }, MapImageChange.Keep, Editor, default));
        var store = Id(await a.SaveAsync(null, 0, MapDraft.Create("Kho A") with { ParentId = country }, MapImageChange.Keep, Editor, default));
        var view = new GeoView(21.0285, 105.8542, 12.5, 19);
        Assert.True((await a.SaveAsync(country, 1, a.State.Maps[country].Settings with { DefaultView = view, Items = [MapSamples.Item(MapObject.Map(store), 0.79, 0.44)] },
            MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.True((await a.SaveGeoSettingsAsync(0, "http://10.0.0.5:15020/", Editor, default)).Succeeded);

        var fresh = await StateAsync(options);
        Assert.Equal(a.State, fresh, StateComparer.Instance);
        Assert.Equal((MapKind.Geo, view, 2L), (fresh.Maps[country].Settings.Kind, fresh.Maps[country].Settings.DefaultView, fresh.Maps[country].Revision));
        Assert.Equal(new MapGeoSettings("http://10.0.0.5:15020", 1), fresh.Geo);

        // B chưa thấy cấu hình A vừa lưu: CSDL chặn (thêm dòng lần đầu cũng vậy), B đọc lại rồi sửa được
        Assert.Equal(new MapProblem(MapIssue.ModifiedElsewhere), Only(await b.SaveGeoSettingsAsync(0, "http://b", Editor, default)));
        Assert.Equal(1, b.State.Geo.Revision);
        Assert.True((await b.SaveGeoSettingsAsync(1, "https://b.vn", Editor, default)).Succeeded);
        Assert.Equal(new MapProblem(MapIssue.ModifiedElsewhere), Only(await a.SaveGeoSettingsAsync(1, "http://c", Editor, default)));
        Assert.Equal(new MapGeoSettings("https://b.vn", 2), (await StateAsync(options)).Geo);

        // Đổi loại bản đồ: lõi chặn trước khi tới CSDL
        Assert.Equal(MapIssue.KindChangeNotAllowed, Only(await a.SaveAsync(store, 1, MapDraft.CreateGeo("Kho A") with { ParentId = country }, MapImageChange.Keep, Editor, default)).Issue);
        await using var db = NewContext(options);
        var audit = await db.AuditLog.OrderBy(x => x.Id).Select(x => x.Action).ToListAsync();
        Assert.Equal(["map_created", "map_created", "map_updated", "map_settings_updated", "map_settings_updated"], audit);
    }

    [Fact]
    public async Task Migrating_down_removes_geo_maps_and_keeps_their_floor_children()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var maps = await MapsAsync(options);
        var country = Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("Toàn quốc"), MapImageChange.Keep, Editor, default));
        var region = Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("Miền Bắc") with { ParentId = country }, MapImageChange.Keep, Editor, default));
        var store = Id(await maps.SaveAsync(null, 0, MapDraft.Create("Kho A") with { ParentId = region }, MapImageChange.Keep, Editor, default));
        var floor = Id(await maps.SaveAsync(null, 0, MapDraft.Create("Tầng 1") with { ParentId = store, Items = [MapSamples.Item(MapObject.Map(region))] },
            MapImageChange.Keep, Editor, default));
        Assert.True((await maps.SaveGeoSettingsAsync(0, "http://a:1", Editor, default)).Succeeded);

        await using (var db = NewContext(options))
        {
            await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync("20261127075859_ArmStates");
        }

        // Bản cũ đọc lại được: chỉ còn mặt bằng, "Kho A" về gốc, liên kết tới bản đồ GIS mất theo
        await using var check = new NpgsqlConnection(options.ConnectionString);
        await check.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT id, parent_id, kind, (SELECT count(*) FROM map_items WHERE map_id = maps.id) FROM maps ORDER BY name", check);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<(Guid, Guid?, string, long)>();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetGuid(1), reader.GetString(2), reader.GetInt64(3)));
        }

        Assert.Equal([(store, null, "floor", 0L), (floor, store, "floor", 0L)], rows);
    }

    [Fact]
    public async Task Basemap_is_saved_and_migrating_down_then_up_gives_existing_geo_maps_google()
    {
        // VMC-2
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var maps = await MapsAsync(options);
        var id = Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("Toàn quốc") with { Basemap = GeoBasemap.MapServer }, MapImageChange.Keep, Editor, default));
        Assert.Equal(GeoBasemap.MapServer, (await StateAsync(options)).Maps[id].Settings.Basemap);
        Assert.True((await maps.SaveAsync(id, 1, maps.State.Maps[id].Settings with { Basemap = GeoBasemap.OpenStreetMap }, MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(GeoBasemap.OpenStreetMap, (await StateAsync(options)).Maps[id].Settings.Basemap);

        await using (var db = NewContext(options))
        {
            await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync("20261206075948_SiteItems");
        }

        await using (var check = new NpgsqlConnection(options.ConnectionString))
        {
            await check.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT count(*) FROM information_schema.columns WHERE table_name = 'maps' AND column_name = 'geo_basemap'", check);
            Assert.Equal(0L, await command.ExecuteScalarAsync());
        }

        // Lên lại: bản đồ GIS đã có dùng Google (không ưu tiên Map Server)
        await new DatabaseMigrator(options).MigrateAsync();
        Assert.Equal(GeoBasemap.GoogleMap, (await StateAsync(options)).Maps[id].Settings.Basemap);
    }

    // ───────────── Hướng camera (MAP-07)

    [Theory]
    [InlineData("UPDATE map_items SET direction = 360 WHERE kind = 'CAM'")]
    [InlineData("UPDATE map_items SET direction = -1 WHERE kind = 'CAM'")]
    [InlineData("UPDATE map_items SET view_angle = 9 WHERE kind = 'CAM'")]
    [InlineData("UPDATE map_items SET view_angle = 181 WHERE kind = 'CAM'")]
    [InlineData("UPDATE map_items SET view_angle = NULL WHERE kind = 'CAM'")]                  // một cột NULL
    [InlineData("UPDATE map_items SET direction = NULL WHERE kind = 'CAM'")]
    [InlineData("UPDATE map_items SET direction = 0, view_angle = 60 WHERE kind = 'DO'")]     // chỉ camera
    public async Task Database_refuses_camera_views_outside_the_limits(string sql)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var camera = MapSamples.Item(MapObject.Camera(seed.Camera)) with { CameraView = new MapCameraView(90, 60) };
        Id(await maps.SaveAsync(null, 0, MapDraft.Create("A") with { Items = [camera, MapSamples.Item(MapObject.Output(seed.Device, 2), 0.2)] },
            MapImageChange.Keep, Editor, default));

        // Câu lệnh là hằng của test, không phải dữ liệu ngoài
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options, sql))).SqlState);
    }

    [Fact]
    public async Task Camera_view_is_saved_and_migrating_down_drops_it()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var camera = MapSamples.Item(MapObject.Camera(seed.Camera)) with { CameraView = new MapCameraView(45, 80) };
        var id = Id(await maps.SaveAsync(null, 0, MapDraft.Create("Tầng 1") with { Items = [camera] }, MapImageChange.Keep, Editor, default));
        Assert.Equal(new MapCameraView(45, 80), Assert.Single((await StateAsync(options)).Maps[id].Settings.Items).CameraView);

        await using (var db = NewContext(options))
        {
            await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync("20261205161737_GeoMaps");
        }

        await using (var check = new NpgsqlConnection(options.ConnectionString))
        {
            await check.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM information_schema.columns WHERE table_name = 'map_items' AND column_name IN ('direction', 'view_angle')", check);
            Assert.Equal(0L, await command.ExecuteScalarAsync());
        }

        // Lên lại: camera còn, không có hướng
        await new DatabaseMigrator(options).MigrateAsync();
        Assert.Null(Assert.Single((await StateAsync(options)).Maps[id].Settings.Items).CameraView);
    }

    // ───────────── Mục Site (GIS-04)

    [Theory]
    [InlineData("UPDATE map_items SET site_id = NULL WHERE kind = 'SIT'")]
    [InlineData("UPDATE map_items SET kind = 'CAM' WHERE kind = 'SIT'")]                       // camera không mang site_id
    [InlineData("UPDATE map_items SET device_id = (SELECT id FROM devices LIMIT 1) WHERE kind = 'SIT'")]
    [InlineData("UPDATE map_items SET site_id = (SELECT id FROM sites LIMIT 1) WHERE kind = 'CAM'")]
    public async Task Database_refuses_site_items_that_mix_columns(string sql)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("GIS") with
        {
            Items = [MapSamples.Item(MapObject.Site(seed.Site)), MapSamples.Item(MapObject.Camera(seed.Camera), 0.2)],
        }, MapImageChange.Keep, Editor, default));

        // Câu lệnh là hằng của test, không phải dữ liệu ngoài
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options, sql))).SqlState);
    }

    [Fact]
    public async Task Site_item_is_saved_protects_its_site_and_migrating_down_removes_it()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var site = MapSamples.Item(MapObject.Site(seed.Site), 0.4, 0.6);
        var camera = MapSamples.Item(MapObject.Camera(seed.Camera), 0.2);
        var id = Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("GIS") with { Items = [site, camera] }, MapImageChange.Keep, Editor, default));
        Assert.Contains(site, (await StateAsync(options)).Maps[id].Settings.Items);

        // Site không còn ⇒ khoá ngoại từ chối, báo theo đối tượng
        var missing = await maps.SaveAsync(id, 1, MapDraft.CreateGeo("GIS") with { Items = [MapSamples.Item(MapObject.Site(Guid.NewGuid()))] }, MapImageChange.Keep, Editor, default);
        Assert.Contains(missing.Problems, p => p.Problem.Issue == MapIssue.ObjectNotFound);

        // Site đang đặt trên bản đồ ⇒ không xoá được (RESTRICT)
        await using (var db = NewContext(options))
        {
            Assert.Equal(new PostgresViolation(true, MapItemEntity.SiteForeignKey), PostgresViolation.Find(await Assert.ThrowsAnyAsync<Exception>(() => db.Sites.ExecuteDeleteAsync())));
        }

        await using (var db = NewContext(options))
        {
            await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync("20261206015331_CameraViews");
        }

        await using (var check = new NpgsqlConnection(options.ConnectionString))
        {
            await check.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT count(*) FROM information_schema.columns WHERE table_name = 'map_items' AND column_name = 'site_id'", check);
            Assert.Equal(0L, await command.ExecuteScalarAsync());
        }

        // Lên lại: mục Site đã bỏ khi xuống, mục khác còn
        await new DatabaseMigrator(options).MigrateAsync();
        Assert.Equal([camera], (await StateAsync(options)).Maps[id].Settings.Items);
    }

    [Theory]
    [InlineData("kind", "'3d'")]
    [InlineData("kind", "'floor'")]                                          // mặt bằng còn cột geo_*
    [InlineData("geo_lat", "NULL")]
    [InlineData("geo_lat", "85.06")]
    [InlineData("geo_lat", "'NaN'")]
    [InlineData("geo_lon", "-180.5")]
    [InlineData("geo_zoom", "1.5")]
    [InlineData("geo_zoom", "geo_max_zoom + 0.5")]
    [InlineData("geo_max_zoom", "21")]
    [InlineData("geo_max_zoom", "NULL")]
    [InlineData("geo_basemap", "NULL")]                                       // VMC-2: GIS phải có nền
    [InlineData("geo_basemap", "'bing'")]
    public async Task Database_refuses_geo_values_outside_the_limits(string column, string value)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var maps = await MapsAsync(options);
        Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("Toàn quốc"), MapImageChange.Keep, Editor, default));

        // Tên cột và giá trị là hằng của test, không phải dữ liệu ngoài
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync(options, $"UPDATE maps SET ({column}) = ROW({value})"))).SqlState);
    }

    [Theory]
    [InlineData("UPDATE maps SET geo_lat = 21 WHERE kind = 'floor'")]       // mặt bằng không có khung GIS
    [InlineData("UPDATE maps SET geo_basemap = 'osm' WHERE kind = 'floor'")]   // mặt bằng không có nền GIS (VMC-2)
    [InlineData("UPDATE maps SET image_id = (SELECT id FROM map_images) WHERE kind = 'geo'")]
    [InlineData("INSERT INTO map_settings (id, tile_base_url, revision, updated_at) VALUES (2, '', 1, now())")]
    [InlineData("INSERT INTO map_settings (id, tile_base_url, revision, updated_at) VALUES (1, '', 0, now())")]
    public async Task Database_keeps_geo_maps_imageless_and_a_single_settings_row(string sql)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var maps = await MapsAsync(options);
        Id(await maps.SaveAsync(null, 0, MapDraft.CreateGeo("Toàn quốc"), MapImageChange.Keep, Editor, default));
        Id(await maps.SaveAsync(null, 0, MapDraft.Create("Tầng 1"), MapImageChange.Replace(MapSamples.Png(4, 4)), Editor, default));

        // UPDATE … map_images: ảnh đang thuộc bản đồ "Tầng 1" ⇒ có thể vấp unique trước CHECK; cả hai đều là từ chối
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options, sql));
        Assert.Contains(error.SqlState, new[] { PostgresErrorCodes.CheckViolation, PostgresErrorCodes.UniqueViolation });
    }

    [Fact]
    public async Task Two_icons_self_links_and_the_same_object_twice_are_refused()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var seed = await SeedAsync(options);
        var maps = await MapsAsync(options);
        var icon = Id(await maps.AddIconAsync("Van", MapSamples.Png(16, 16), Editor, default));
        var target = Id(await maps.SaveAsync(null, 0, MapDraft.Create("B"), MapImageChange.Keep, Editor, default));
        Id(await maps.SaveAsync(null, 0, MapSamples.Full(seed.Device, seed.Camera, target, icon), MapImageChange.Replace(MapSamples.Png(4, 4)), Editor, default));

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync(options, "UPDATE map_items SET builtin_icon = 'sensor' WHERE icon_id IS NOT NULL"))).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync(options, "UPDATE map_items SET target_map_id = map_id WHERE kind = 'MAP'"))).SqlState);   // liên kết tới chính nó
        var columns = "map_id, kind, device_id, channel_index, camera_id, target_map_id, x, y, icon_size, label_hidden, label_font_size";
        foreach (var kind in new[] { "DI", "DO", "CAM", "MAP" })   // cột của loại khác là NULL: vẫn phải trùng
        {
            Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options,
                $"INSERT INTO map_items (id, {columns}) SELECT gen_random_uuid(), {columns} FROM map_items WHERE kind = '{kind}'"))).SqlState);
        }

        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options,
            "UPDATE maps SET image_id = (SELECT id FROM map_images)"))).SqlState);   // một ảnh chỉ thuộc một bản đồ
    }

    private sealed record Seeded(Guid Site, Guid Device, Guid Camera);

    /// <summary>Một site, một thiết bị có DI0, DI1, DO2 và một camera.</summary>
    private static async Task<Seeded> SeedAsync(DatabaseOptions options)
    {
        await using var db = NewContext(options);
        var now = DateTimeOffset.UtcNow;
        var site = new SiteEntity { Id = Guid.NewGuid(), Name = "Trụ sở", NameNormalized = "trụ sở", Revision = 1, CreatedAt = now, UpdatedAt = now };
        var device = new DeviceEntity
        {
            Id = Guid.NewGuid(), Name = "Kho 1", ProfileId = "ADAM-6060", Host = "10.1.0.1", Port = 502, UnitId = 1, Enabled = true, PollIntervalMs = 500, Note = string.Empty,
            Revision = 1, CreatedAt = now, UpdatedAt = now,
        };
        db.Sites.Add(site);
        db.Devices.Add(device);
        foreach (var (kind, index) in new[] { ("DI", 0), ("DI", 1), ("DO", 2) })
        {
            db.DeviceChannels.Add(new DeviceChannelEntity { DeviceId = device.Id, Kind = kind, ChannelIndex = index, Name = $"{kind}{index}", Contact = "NO" });
        }

        var camera = EfCameraStore.ToEntity(new CameraRow(Guid.NewGuid(), 1, CameraSamples.Vendor(CameraType.Hikvision, "10.0.0.1"), null, false), now);
        db.Cameras.Add(camera);
        await db.SaveChangesAsync();
        return new Seeded(site.Id, device.Id, camera.Id);
    }

    private static async Task DeleteChannelAsync(DatabaseOptions options, Guid device, string kind, int index)
    {
        await using var db = NewContext(options);
        Assert.Equal(1, await db.DeviceChannels.Where(c => c.DeviceId == device && c.Kind == kind && c.ChannelIndex == index).ExecuteDeleteAsync());
    }

    private static async Task<int> CountAsync(DatabaseOptions options, Func<CmsDbContext, Task<int>> count)
    {
        await using var db = NewContext(options);
        return await count(db);
    }

    private static async Task ExecuteAsync(DatabaseOptions options, string sql)
    {
        await using var connection = new NpgsqlConnection(options.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Task<MapProblem?> SaveNewAsync(EfMapStore store, MapDraft draft) =>
        store.SaveAsync(MapChangeSet.Diff(MapCatalogState.Empty, MapCatalogState.Create([new MapRow(Guid.NewGuid(), 1, draft)], []), null), "admin", [], default);

    private static Task<MapCatalogState> StateAsync(DatabaseOptions options) => new EfMapStore(options).LoadAsync(default);

    private static async Task<MapCatalogService> MapsAsync(DatabaseOptions options)
    {
        var unknown = new UnknownReferences();
        var service = new MapCatalogService(new EfMapStore(options), unknown, unknown);
        await service.ReloadAsync(default);
        return service;
    }

    private static CmsDbContext NewContext(DatabaseOptions options) =>
        new(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));

    private static Guid Id(CatalogWriteResult<MapProblem> result)
    {
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private static MapProblem Only(CatalogWriteResult<MapProblem> result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem;
    }

    /// <summary>Danh mục tham chiếu "chưa nạp" ⇒ để khoá ngoại ở CSDL quyết định.</summary>
    private sealed class UnknownReferences : IMapObjectDirectory, IMapRuleUsage
    {
        public Lookup<MapChannelInfo> FindChannel(MapObject channel) => Lookup<MapChannelInfo>.Unknown;

        public Lookup<MapCameraInfo> FindCamera(Guid cameraId) => Lookup<MapCameraInfo>.Unknown;

        public bool? SiteExists(Guid siteId) => null;

        public Lookup<MapSiteInfo> FindSite(Guid siteId) => Lookup<MapSiteInfo>.Unknown;

        public bool? HasFlashRule(MapObject input) => null;
    }

    /// <summary>So cả bản đồ lẫn icon, không phụ thuộc thứ tự từ điển.</summary>
    private sealed class StateComparer : IEqualityComparer<MapCatalogState>
    {
        public static StateComparer Instance { get; } = new();

        public bool Equals(MapCatalogState? x, MapCatalogState? y) =>
            x!.Maps.OrderBy(m => m.Key).SequenceEqual(y!.Maps.OrderBy(m => m.Key)) && x.Icons.OrderBy(i => i.Key).SequenceEqual(y.Icons.OrderBy(i => i.Key));

        public int GetHashCode(MapCatalogState obj) => obj.Maps.Count;
    }
}

internal static class MapSamples
{
    public static MapFence Fence { get; } = new([new MapPoint(0.1, 0.2), new MapPoint(0.3, 0.4), new MapPoint(1, 0)], 7, new MapOffset(-0.25, 1));

    public static MapItem Item(MapObject item, double x = 0.5, double y = 0.5) => MapItem.Create(item, new MapPoint(x, y));

    public static MapImageInfo Image(MapImageFormat format) => new(Guid.NewGuid(), format, 4, 3, 40, new string('a', 64));

    /// <summary>Bản đồ đủ mọi loại mục và mọi trường: DI0 (icon tự thêm), DI1 (hàng rào), DO2, camera, liên kết.</summary>
    public static MapDraft Full(Guid device, Guid camera, Guid map, Guid icon) => MapRules.Normalize(MapDraft.Create("Tầng 1") with
    {
        Note = "ghi chú",
        Items =
        [
            Item(MapObject.Input(device, 0), 0, 1) with { IconKey = MapIconKeys.CustomKey(icon), IconSize = 12, Label = new MapLabel(true, 24, new MapOffset(0.125, -1)) },
            Item(MapObject.Input(device, 1), 1.0 / 3, 0.1) with { IconKey = "builtin:beam", Fence = Fence },
            Item(MapObject.Output(device, 2)) with { IconKey = "builtin:relay", Label = new MapLabel(false, 5, null) },
            Item(MapObject.Camera(camera)) with { CameraView = new MapCameraView(359, MapCameraView.MaxViewAngle) },
            Item(MapObject.Map(map), 1, 0),
        ],
    });

    /// <summary>Đầu tệp PNG tối thiểu (không giải mã được thành ảnh thật).</summary>
    public static byte[] Png(int width, int height)
    {
        var data = new byte[40];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(data, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);
        return data;
    }
}
