using System.Reflection;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Maps;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Preferences;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>MAP-04: nối danh mục thiết bị / camera / luật vào lõi bản đồ, trạng thái sống, nơi lưu bộ nhớ, bản đồ mẫu, sở thích. Không mở kết nối nào.</summary>
public sealed class MapCatalogsTests
{
    private static readonly AdminUser Editor = User(Permissions.MapEdit, Permissions.DevicesManage, Permissions.RulesManage);
    private static readonly AdminUser Viewer = User();
    private static readonly Guid DeviceId = Guid.NewGuid();
    private static readonly Guid CameraId = Guid.NewGuid();
    private static readonly MapObject Door = MapObject.Input(DeviceId, 0);
    private static readonly MapObject Siren = MapObject.Output(DeviceId, 0);

    private readonly FakeCatalogs _fake = new();
    private readonly RecordingErrorReporter _errors = new();
    private readonly List<string> _audit = [];

    // ───────────── Tra tham chiếu

    [Fact]
    public void Catalogs_that_are_not_loaded_answer_unknown_not_missing()
    {
        var directory = new MapObjectDirectory(_fake.Devices, () => _fake.DevicesLoaded, _fake.Cameras, new FakeSites(null));
        _fake.DevicesLoaded = _fake.CamerasLoaded = false;
        Assert.Equal((LookupState.Unknown, LookupState.Unknown, null), (directory.FindChannel(Door).State, directory.FindCamera(CameraId).State, directory.SiteExists(Guid.NewGuid())));
        _fake.DevicesLoaded = _fake.CamerasLoaded = true;
        Assert.Equal(new MapChannelInfo("Kho 1", "Cửa", FakeCatalogs.SiteId, false), directory.FindChannel(Door).Value);
        Assert.Equal("Còi", directory.FindChannel(Siren).Value!.ChannelName);
        Assert.Equal(LookupState.Missing, directory.FindChannel(MapObject.Input(DeviceId, 9)).State);
        Assert.Equal(new MapCameraInfo("Sân", FakeCatalogs.SiteId, false), directory.FindCamera(CameraId).Value);
        Assert.Equal(LookupState.Missing, directory.FindCamera(Guid.NewGuid()).State);

        _fake.Channels = [_fake.Channels[0] with { Name = "Cửa mới" }];
        Assert.Equal("Cửa", directory.FindChannel(Door).Value!.ChannelName);   // chưa báo phiên bản mới: còn bảng tra cũ
        _fake.DeviceVersion++;
        Assert.Equal("Cửa mới", directory.FindChannel(Door).Value!.ChannelName);
        Assert.Equal(LookupState.Missing, directory.FindChannel(Siren).State);
        _fake.DeviceRecords = [_fake.DeviceRecords[0] with { Deleted = true }];
        _fake.CameraRecords = [_fake.CameraRecords[0] with { Deleted = true }];
        _fake.DeviceVersion++;
        _fake.CameraVersion++;
        Assert.True(directory.FindChannel(Door).Value!.DeviceDeleted && directory.FindCamera(CameraId).Value!.Deleted);
    }

    [Fact]
    public async Task Flash_rules_are_unknown_until_the_rules_are_loaded()
    {
        await using var alarms = Alarms(new FakeRules { Fail = true });
        var usage = new MapRuleUsage(alarms.Rules);
        Assert.Null(usage.HasFlashRule(Door));

        await using var loaded = Alarms(new MemoryRuleStore(RuleCatalogState.Empty));
        usage = new MapRuleUsage(loaded.Rules);
        Assert.False(usage.HasFlashRule(Door));
        async Task<Guid> Add(string name, int index, bool enabled, bool flash) => (await loaded.Rules.SaveAsync(null, 0, Rule(name, index, enabled, flash), Actor, default)).Ids[0];
        await Add("Tắt", 0, enabled: false, flash: true);
        await Add("Không nháy", 0, enabled: true, flash: false);
        Assert.False(usage.HasFlashRule(Door));
        var id = await Add("Nháy", 0, enabled: true, flash: true);
        Assert.True(usage.HasFlashRule(Door));
        Assert.False(usage.HasFlashRule(Siren));
        Assert.False(usage.HasFlashRule(MapObject.Input(DeviceId, 1)));
        Assert.True((await loaded.Rules.DeleteAsync([id], Actor, default)).Succeeded);
        Assert.False(usage.HasFlashRule(Door));
    }

    // ───────────── Trạng thái sống

    [Theory]
    [InlineData(DeviceConnectionState.Connected, MapConnection.Connected)]
    [InlineData(DeviceConnectionState.Disconnected, MapConnection.Disconnected)]
    [InlineData(DeviceConnectionState.Unknown, MapConnection.Unknown)]
    [InlineData(DeviceConnectionState.Disabled, MapConnection.Unknown)]
    public void Channel_state_follows_the_device(DeviceConnectionState state, MapConnection expected)
    {
        _fake.DeviceRecords = [_fake.DeviceRecords[0] with { State = state }];
        _fake.Channels = [_fake.Channels[0] with { Value = true, Contact = ContactType.NormallyClosed }, _fake.Channels[1]];
        var live = Live().Current();
        Assert.Equal(new MapChannelLive(true, false, expected, true, true), live.FindChannel(Door).Value);
        Assert.Equal(new MapChannelLive(true, false, expected, null, false), live.FindChannel(Siren).Value);
        Assert.Equal(LookupState.Missing, live.FindChannel(MapObject.Input(DeviceId, 7)).State);
    }

    [Fact]
    public void Disabled_and_deleted_devices_are_told_apart()
    {
        _fake.DeviceRecords = [_fake.DeviceRecords[0] with { Deleted = true, Settings = _fake.DeviceRecords[0].Settings with { Enabled = false } }];
        var live = Live().Current().FindChannel(Door).Value!;
        Assert.Equal((false, true), (live.DeviceEnabled, live.DeviceDeleted));
    }

    [Theory]
    [InlineData(CameraConnectionState.Connected, true, true, MapConnection.Connected)]
    [InlineData(CameraConnectionState.Disconnected, true, true, MapConnection.Disconnected)]
    [InlineData(CameraConnectionState.Unknown, true, true, MapConnection.Unknown)]
    [InlineData(CameraConnectionState.DisabledOnVms, true, false, MapConnection.Unknown)]
    [InlineData(CameraConnectionState.Disabled, true, false, MapConnection.Unknown)]
    [InlineData(CameraConnectionState.Connected, false, false, MapConnection.Connected)]   // vừa tắt, trạng thái chưa kịp đổi
    [InlineData(null, true, true, MapConnection.Unknown)]                                  // chưa kiểm
    public void Camera_state_follows_the_catalog_and_the_monitor(CameraConnectionState? state, bool enabled, bool expectedEnabled, MapConnection expected)
    {
        _fake.CameraRecords = [_fake.CameraRecords[0] with { Settings = _fake.CameraRecords[0].Settings with { Enabled = enabled } }];
        _fake.Statuses = state is { } s ? new Dictionary<Guid, CameraStatus> { [CameraId] = new(s) } : [];
        Assert.Equal(new MapCameraLive(expectedEnabled, false, expected), Live().Current().FindCamera(CameraId).Value);
    }

    [Fact]
    public void A_snapshot_never_changes_and_a_new_one_is_made_only_when_something_did()
    {
        var source = Live();
        var first = source.Current();
        Assert.Same(first, source.Current());
        _fake.Channels = [_fake.Channels[0] with { Value = true }, _fake.Channels[1]];
        _fake.DeviceLive++;
        var second = source.Current();
        Assert.NotSame(first, second);
        Assert.Equal((null, true), (first.FindChannel(Door).Value!.Level, second.FindChannel(Door).Value!.Level));

        foreach (var change in new Action[] { () => _fake.DeviceVersion++, () => _fake.CameraVersion++, () => _fake.CameraLive++, () => _fake.CamerasLoaded = false, () => _fake.DevicesLoaded = false })
        {
            var before = source.Current();
            change();
            Assert.NotSame(before, source.Current());
        }

        Assert.Equal((LookupState.Unknown, LookupState.Unknown), (source.Current().FindChannel(Door).State, source.Current().FindCamera(CameraId).State));
    }

    // ───────────── Nơi lưu trong bộ nhớ

    [Fact]
    public async Task Memory_store_follows_the_database_rules()
    {
        var row = new MapRow(Guid.NewGuid(), 3, MapDraft.Create("A"));
        var icon = new MapIconRow(Guid.NewGuid(), "Icon", MapIconImage.TryCreate(Png(16, 16))!);
        var store = new MemoryMapStore(MapCatalogState.Create([row], [icon]), []);
        var other = new MapRow(Guid.NewGuid(), 1, MapDraft.Create("B"));
        static MapChangeSet Changes(MapRow[]? added = null, (MapRow, MapRow)[]? changed = null, MapRow[]? removed = null, MapIconRow[]? iconsRemoved = null) =>
            new(added ?? [], changed ?? [], removed ?? [], [], iconsRemoved ?? [], [], []);

        foreach (var stale in new[]
                 {
                     Changes([other], [(row with { Revision = 2 }, row with { Revision = 3 })]),
                     Changes([other], removed: [row with { Revision = 4 }]),
                     Changes([other], removed: [other]),
                     Changes([other], iconsRemoved: [icon with { Id = Guid.NewGuid() }]),
                 })
        {
            Assert.Equal(MapIssue.ModifiedElsewhere, (await store.SaveAsync(stale, "x", [], default))!.Issue);
            Assert.Equal([row.Id], (await store.LoadAsync(default)).Maps.Keys);   // không ghi nửa chừng
        }

        var renamed = row with { Revision = 4, Settings = row.Settings with { Name = "A2" } };
        Assert.Null(await store.SaveAsync(Changes([other], [(row, renamed)], iconsRemoved: [icon]), "x", [], default));
        var state = await store.LoadAsync(default);
        Assert.Equal((renamed, other, 0), (state.Maps[row.Id], state.Maps[other.Id], state.Icons.Count));
        Assert.Null(await store.SaveAsync(Changes(removed: [other]), "x", [], default));
        Assert.Equal([row.Id], (await store.LoadAsync(default)).Maps.Keys);
    }

    [Fact]
    public async Task Pictures_are_kept_exactly_as_long_as_a_map_uses_them()
    {
        var store = new MemoryMapStore(MapCatalogState.Empty, []);
        await using var setup = new Setup(this, new MapStores(store, store));
        var maps = setup.Catalog;
        var (first, second) = (Png(40, 30), Png(50, 20));
        var id = (await maps.SaveAsync(null, 0, MapDraft.Create("A"), MapImageChange.Replace(first), Editor, default)).Ids[0];
        var info = maps.State.Maps[id].Settings.Image!;
        Assert.Equal((40, 30), (info.Width, info.Height));
        Assert.Equal(first, (await maps.LoadImageAsync(info.Id, default))!.Data.ToArray());

        Assert.True((await maps.SaveAsync(id, 1, maps.State.Maps[id].Settings, MapImageChange.Replace(second), Editor, default)).Succeeded);
        Assert.Null(await maps.LoadImageAsync(info.Id, default));
        Assert.Equal(1, store.ImageCount);
        Assert.True((await maps.DeleteAsync(id, Editor, default)).Succeeded);
        Assert.Equal(0, store.ImageCount);
        Assert.Equal(["Thêm bản đồ", "Sửa bản đồ", "Xoá bản đồ"], _audit);
    }

    [Fact]
    public async Task Memory_store_keeps_the_map_server_address_and_checks_its_revision()
    {
        var store = new MemoryMapStore(MapCatalogState.Empty, []);
        var first = MapCatalogState.Empty with { Geo = new MapGeoSettings("http://a:1", 1) };

        Assert.Null(await store.SaveAsync(MapChangeSet.Diff(MapCatalogState.Empty, first, null), "admin", [], default));
        Assert.Equal(new MapGeoSettings("http://a:1", 1), (await store.LoadAsync(default)).Geo);

        // Nơi khác còn thấy bản chưa cấu hình: bị từ chối như CSDL
        var stale = MapChangeSet.Diff(MapCatalogState.Empty, MapCatalogState.Empty with { Geo = new MapGeoSettings("http://b", 1) }, null);
        Assert.Equal(new MapProblem(MapIssue.ModifiedElsewhere), await store.SaveAsync(stale, "admin", [], default));
        Assert.Equal("http://a:1", (await store.LoadAsync(default)).Geo.TileBaseUrl);
    }

    // ───────────── Danh mục của tiến trình

    [Fact]
    public async Task Database_catalog_loads_in_the_background_and_refuses_writes_until_then()
    {
        var store = new FakeMaps { Failures = 1 };
        await using var setup = new Setup(this, new MapStores(store, store), new ImmediateClock());
        Assert.Equal(("giả", false), (setup.Catalog.SourceName, setup.Catalog.Versions.MapsLoaded));
        Assert.Equal(MapIssue.SourceUnavailable, Assert.Single((await setup.Catalog.SaveAsync(null, 0, MapDraft.Create("A"), MapImageChange.Keep, Editor, default)).Problems).Problem.Issue);
        setup.Maps.Start();
        for (var i = 0; i < 500 && !setup.Catalog.Versions.MapsLoaded; i++)
        {
            await Task.Delay(10);
        }

        Assert.True(setup.Catalog.Versions.MapsLoaded);
        Assert.Equal(2, store.Loads);
        Assert.Contains("bản đồ từ giả", Assert.Single(_errors.Reports).Context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writing_needs_the_map_permission_and_goes_through_the_core()
    {
        await using var setup = new Setup(this, null);
        var maps = setup.Catalog;
        Assert.Null(maps.SourceName);
        Assert.True(maps.Versions.MapsLoaded);   // bộ nhớ: có ngay
        foreach (var write in new Func<Task<CatalogWriteResult<MapProblem>>>[]
                 {
                     () => maps.SaveAsync(null, 0, MapDraft.Create("A"), MapImageChange.Keep, Viewer, default),
                     () => maps.DeleteAsync(Guid.NewGuid(), Viewer, default),
                     () => maps.ReorderAsync([Guid.NewGuid()], Viewer, default),
                     () => maps.AddIconAsync("A", Png(16, 16), Viewer, default),
                     () => maps.DeleteIconAsync(Guid.NewGuid(), Viewer, default),
                 })
        {
            Assert.Equal(MapIssue.PermissionDenied, Assert.Single((await write()).Problems).Problem.Issue);
        }

        async Task<Guid> Add(string name, MapDraft? draft = null)
        {
            var result = await maps.SaveAsync(null, 0, (draft ?? MapDraft.Create(name)) with { Name = name }, MapImageChange.Keep, Editor, default);
            Assert.True(result.Succeeded, string.Join(", ", result.Problems));
            return result.Ids[0];
        }

        var (a, b) = (await Add("A"), await Add("B"));
        Assert.True((await maps.ReorderAsync([b, a], Editor, default)).Succeeded);
        Assert.Equal([0, 1], new[] { b, a }.Select(id => maps.State.Maps[id].Settings.SortOrder));
        var icon = (await maps.AddIconAsync("Riêng", Png(16, 16), Editor, default)).Ids[0];
        Assert.True((await maps.DeleteIconAsync(icon, Editor, default)).Succeeded);
        var child = await Add("Con", MapDraft.Create("Con", parentId: a));
        Assert.Equal(1, maps.PreviewDelete(a)!.Children);
        Assert.Equal(MapIssue.HasChildren, Assert.Single((await maps.DeleteAsync(a, Editor, default)).Problems).Problem.Issue);
        Assert.True((await maps.DeleteAsync(child, Editor, default)).Succeeded);

        // Tham chiếu tra qua danh mục thật: kênh không có ⇒ từ chối, chưa nạp ⇒ để CSDL quyết
        var missing = MapDraft.Create("C") with { Items = [MapItem.Create(MapObject.Input(DeviceId, 9), new MapPoint(0, 0))] };
        Assert.Equal(MapIssue.ObjectNotFound, Assert.Single((await maps.SaveAsync(null, 0, missing, MapImageChange.Keep, Editor, default)).Problems).Problem.Issue);
        _fake.DevicesLoaded = false;
        Assert.False(maps.Review(missing).Complete);
        await Add("C", missing);
    }

    [Fact]
    public async Task Every_source_of_the_page_moves_the_version()
    {
        await using var setup = new Setup(this, null);
        var maps = setup.Catalog;
        foreach (var change in new Func<Task>[]
                 {
                     () => maps.SaveAsync(null, 0, MapDraft.Create("A"), MapImageChange.Keep, Editor, default),
                     () => Task.FromResult(_fake.DeviceVersion++),
                     () => Task.FromResult(_fake.DeviceLive++),
                     () => Task.FromResult(_fake.CameraVersion++),
                     () => Task.FromResult(_fake.CameraLive++),
                     () => Task.FromResult(_fake.DevicesLoaded = false),
                     () => Task.FromResult(_fake.CamerasLoaded = false),
                     () => setup.Alarms.Rules.SaveAsync(null, 0, Rule("R", 0, true, true), Actor, default),
                     () =>
                     {
                         setup.Maps.Alarms.Raise(Signal(Door));
                         return Task.CompletedTask;
                     },
                 })
        {
            var before = maps.Versions;
            await change();
            Assert.NotEqual(before, maps.Versions);
            Assert.Equal(maps.Versions, maps.Versions);
        }
    }

    [Fact]
    public async Task Held_alarms_reach_the_state_view()
    {
        await using var setup = new Setup(this, null);
        _fake.DeviceRecords = [_fake.DeviceRecords[0] with { State = DeviceConnectionState.Disconnected }];
        _fake.DeviceLive++;
        Assert.Equal(MapVisual.Disconnected, setup.Catalog.CreateStateView().Of(Door));
        setup.Maps.Alarms.Raise(Signal(Door));
        Assert.Equal(MapVisual.Alarm, setup.Catalog.CreateStateView().Of(Door));   // KB-52: thắng mất kết nối
        Assert.Equal(Door, Assert.Single(setup.Catalog.Alarms.GetActive()).Input);
    }

    // ───────────── Dữ liệu mẫu, DemoEnvironment

    [Fact]
    public void Sample_maps_are_valid_and_every_item_exists()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var maps = demo.Services.Maps;
        Assert.Null(maps.SourceName);
        Assert.Equal(6, maps.State.Maps.Count);   // 5 mặt bằng + GIS "Toàn quốc" (GIS-03)
        var view = maps.CreateStateView();
        Assert.Equal(new[] { "Tổng thể", "Toà A", "Kho (chưa có ảnh)", "Toàn quốc" }.Order(), view.Tree.Roots.Select(m => m.Settings.Name).Order());
        Assert.Equal(["Tầng 1", "Tầng 2"], view.Tree.Children(maps.State.Maps.Values.Single(m => m.Settings.Name == "Toà A").Id).Select(m => m.Settings.Name));
        foreach (var map in maps.State.Maps.Values)
        {
            Assert.Empty(MapRules.Validate(map.Settings));
            Assert.Equal(map.Settings.Items, MapRules.Sort(map.Settings.Items));
            Assert.All(map.Settings.Items, i => Assert.NotNull(MapWarnings.Find(i.Object, maps.State, maps.References)));
            Assert.DoesNotContain(maps.Review(map.Settings).Warnings, w => w.Kind == MapWarningKind.ObjectMissing);
            var scene = MapSceneBuilder.Build(map.Settings, SizeF.Empty, maps.State, view, maps.References);
            Assert.Equal(map.Settings.Items.Count, scene.Items.Length);
            Assert.All(scene.Items, i => Assert.NotEqual("", i.Label.Text));
        }

        // Có mẫu cho từng cách hiện đặc biệt
        var items = maps.State.Maps.Values.SelectMany(m => m.Settings.Items).ToList();
        Assert.Contains(items, i => i.Fence is not null && maps.References.HasFlashRule(i.Object) == true);
        Assert.Contains(maps.State.Maps.Values.SelectMany(m => maps.Review(m.Settings).Warnings), w => w.Kind == MapWarningKind.FenceWithoutFlashRule);
        Assert.Contains(maps.State.Maps.Values.SelectMany(m => maps.Review(m.Settings).Warnings), w => w.Kind == MapWarningKind.ObjectDeleted);
        Assert.Contains(items, i => i.Label.Hidden);
        Assert.Contains(items, i => i.Object.Kind == MapObjectKind.Map);
        Assert.Contains(items, i => view.Of(i.Object) == MapVisual.Disabled);
        Assert.Contains(maps.State.Maps.Values, m => m.Settings.Image is null);
        var geo = Assert.Single(maps.State.Maps.Values, m => m.Settings.Kind == MapKind.Geo);
        Assert.True(geo.Settings.Items.Count >= 6);
        Assert.Equal(MapGeoSettings.SuggestedUrl, maps.State.Geo.TileBaseUrl);   // nền lấy từ Map Server của máy dev
    }

    [Fact]
    public void Sample_maps_work_with_a_single_device()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false, deviceCount: 1);
        var maps = demo.Services.Maps;
        Assert.Equal(6, maps.State.Maps.Count);   // 5 mặt bằng + GIS "Toàn quốc" (GIS-03)
        Assert.All(maps.State.Maps.Values, m => Assert.DoesNotContain(maps.Review(m.Settings).Warnings, w => w.Kind == MapWarningKind.ObjectMissing));
    }

    [Fact]
    public async Task Sample_pictures_decode_to_the_size_on_record()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var images = demo.Services.Maps.State.Maps.Values.Select(m => m.Settings.Image).OfType<MapImageInfo>().ToList();
        Assert.Equal(3, images.Count);
        foreach (var info in images)
        {
            var content = (await demo.Services.Maps.LoadImageAsync(info.Id, default))!;
            Assert.Equal((info, info.ByteLength), (content.Info, (long)content.Data.Length));
            Assert.Null(MapRules.CheckImage(content.Data.Span, out _));
            using var background = MapBackground.Load(content.Data);
            Assert.Equal(new SizeF(info.Width, info.Height), background.Size);
        }
    }

    [Fact]
    public async Task A_site_with_a_map_cannot_be_deleted()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var devices = demo.Services.Devices;
        var site = (await devices.CreateSiteAsync("Chỉ có bản đồ", string.Empty, Editor, default)).Ids[0];
        var saved = await demo.Services.Maps.SaveAsync(null, 0, MapDraft.Create("Bản đồ của site", site), MapImageChange.Keep, Editor, default);
        Assert.True(saved.Succeeded);
        Assert.Equal(DeviceIssue.SiteNotEmpty, Assert.Single((await devices.DeleteSiteAsync(site, Editor, default)).Problems).Problem.Issue);
        Assert.Contains(demo.Services.Audit.GetSince(0), a => a.Action == "Thêm bản đồ");
        Assert.True((await demo.Services.Maps.DeleteAsync(saved.Ids[0], Editor, default)).Succeeded);
        Assert.True((await devices.DeleteSiteAsync(site, Editor, default)).Succeeded);
    }

    [Fact]
    public void Sample_maps_are_never_mixed_with_real_devices()
    {
        using var temp = new TempDirectory();
        var device = new DeviceRecord(Guid.NewGuid(), 1, DeviceStoreCatalogTests.Draft("10.9.0.1", null), false, DeviceConnectionState.Unknown, null);
        var legacy = new LegacyDeviceCatalog("cmsalarm_next", [device], [new ChannelRecord(device.Id, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyOpen, null, null)], []);
        using var copy = DemoEnvironment.Create(preferencesPath: temp.File("a.json"), startBackgroundLog: false, legacyDevices: legacy);
        Assert.True(copy.Services.Maps.Versions.MapsLoaded);
        Assert.Empty(copy.Services.Maps.State.Maps);
        Assert.Equal("Cửa", copy.Services.Maps.References.Channel(MapObject.Input(device.Id, 0)).Value!.ChannelName);
        Assert.Equal(MapVisual.Unknown, copy.Services.Maps.CreateStateView().Of(MapObject.Input(device.Id, 0)));

        var store = new FakeMaps();
        using var database = DemoEnvironment.Create(preferencesPath: temp.File("b.json"), startBackgroundLog: false, mapStores: new MapStores(store, store));
        Assert.Equal(("giả", false, 0), (database.Services.Maps.SourceName, database.Services.Maps.Versions.MapsLoaded, database.Services.Maps.State.Maps.Count));
    }

    // ───────────── Sở thích

    [Fact]
    public void Map_choices_are_kept_when_another_page_saves()
    {
        using var temp = new TempDirectory();
        var store = new JsonUiPreferencesStore(temp.File("prefs.json"));
        Assert.Null(store.Load().Map);
        var map = new MapPagePreferences(Guid.NewGuid(), AutoJump: false, ShowLabels: false, HoldSeconds: 90);
        store.Save(new UiPreferences("vi", Map: map));
        store.Save(new UiPreferences("en", Rules: new RulesPagePreferences(SortColumn: "name")));
        Assert.Equal(("en", map, "name"), (store.Load().Language, store.Load().Map, store.Load().Rules!.SortColumn));
        store.Save(new UiPreferences("vi", new DevicesPagePreferences(), new CamerasPagePreferences(), new RulesPagePreferences(SortColumn: "name")));
        Assert.Equal(map, store.Load().Map);   // chỉ thiếu phần Bản đồ cũng phải giữ
        store.Save(new UiPreferences("en", Map: map with { LastMap = null }));
        Assert.Equal(("name", (Guid?)null), (store.Load().Rules!.SortColumn, store.Load().Map!.LastMap));
        Assert.Equal((true, true, 60), (new MapPagePreferences().AutoJump, new MapPagePreferences().ShowLabels, new MapPagePreferences().HoldSeconds));
    }

    private MapLiveSource Live() => new(_fake.Devices, () => _fake.DevicesLoaded, _fake.Cameras);

    private static CatalogActor Actor => new(Editor.Login, Editor.Permissions);

    private AlarmCatalogs Alarms(IRuleStore store) => new(
        store, null, new DevicePointDirectory(_fake.Devices, () => true), new RuleCameraDirectory(_fake.Cameras), (_, _) => { }, _errors, TimeProvider.System);

    private static AlarmRuleDraft Rule(string name, int index, bool enabled, bool flash) =>
        new(name, new InputRef(DeviceId, index), 1, enabled, ArmCondition.WhenArmed, AlarmRuleDraft.DefaultRearmSeconds, ActiveTime.AllDay, RuleActions.None with { FlashMap = flash }, string.Empty);

    private static MapAlarmSignal Signal(MapObject input) => new(input, Guid.NewGuid(), 1, false, null, false, DateTimeOffset.UtcNow);

    private static AdminUser User(params string[] permissions) =>
        new("nguoi-dung", "Người dùng") { Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, permissions)]) };

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new Bitmap(width, height);
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>Danh mục bản đồ nối với thiết bị / camera giả.</summary>
    private sealed class Setup : IAsyncDisposable
    {
        public Setup(MapCatalogsTests test, MapStores? stores, TimeProvider? time = null)
        {
            Alarms = test.Alarms(new MemoryRuleStore(RuleCatalogState.Empty));
            Maps = new MapCatalogs(stores, test._fake.Devices, () => test._fake.DevicesLoaded, test._fake.Cameras, new FakeSites(null), Alarms.Rules,
                (_, entry) => test._audit.Add(entry.Text), test._errors, time ?? TimeProvider.System);
            Catalog = new MapCatalog(Maps, Alarms, test._fake.Devices, () => test._fake.DevicesLoaded, test._fake.Cameras);
        }

        public AlarmCatalogs Alarms { get; }

        public MapCatalogs Maps { get; }

        public IMapCatalog Catalog { get; }

        public async ValueTask DisposeAsync()
        {
            await Maps.DisposeAsync();
            await Alarms.DisposeAsync();
        }
    }

    /// <summary>Danh mục thiết bị và camera giả: chỉ trả những gì bản đồ cần, thứ khác ném lỗi.</summary>
    private sealed class FakeCatalogs
    {
        public static readonly Guid SiteId = Guid.NewGuid();

        public FakeCatalogs()
        {
            Devices = Stub.Create<IDeviceCatalog>(new()
            {
                ["get_ConfigurationVersion"] = () => DeviceVersion,
                ["get_LiveVersion"] = () => DeviceLive,
                ["GetDevices"] = () => DeviceRecords,
                ["GetChannels"] = () => Channels,
            });
            Cameras = Stub.Create<ICameraCatalog>(new()
            {
                ["get_IsLoaded"] = () => CamerasLoaded,
                ["get_ConfigurationVersion"] = () => CameraVersion,
                ["get_LiveVersion"] = () => CameraLive,
                ["GetCameras"] = () => CameraRecords,
                ["GetStatuses"] = () => Statuses,
            });
        }

        public IDeviceCatalog Devices { get; }

        public ICameraCatalog Cameras { get; }

        public bool DevicesLoaded { get; set; } = true;

        public bool CamerasLoaded { get; set; } = true;

        public long DeviceVersion { get; set; } = 1;

        public long DeviceLive { get; set; } = 1;

        public long CameraVersion { get; set; } = 1;

        public long CameraLive { get; set; } = 1;

        public IReadOnlyList<DeviceRecord> DeviceRecords { get; set; } =
            [new(DeviceId, 1, DeviceStoreCatalogTests.Draft("10.0.0.1", SiteId) with { Name = "Kho 1" }, false, DeviceConnectionState.Connected, null)];

        public IReadOnlyList<ChannelRecord> Channels { get; set; } =
        [
            new(DeviceId, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyOpen, null, null),
            new(DeviceId, ChannelKind.DigitalOutput, 0, "Còi", ContactType.NormallyOpen, null, null),
        ];

        public IReadOnlyList<Camera> CameraRecords { get; set; } =
            [new(CameraId, 1, new CameraDraft("Sân", CameraType.Hikvision, new VendorConnection("10.0.0.2", 554, 1), "admin", SiteId, true, string.Empty), false, false)];

        public Dictionary<Guid, CameraStatus> Statuses { get; set; } = [];
    }

    private class Stub : DispatchProxy
    {
        private Dictionary<string, Func<object?>> _members = [];

        public static T Create<T>(Dictionary<string, Func<object?>> members)
            where T : class
        {
            var proxy = Create<T, Stub>();
            ((Stub)(object)proxy)._members = members;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            _members.TryGetValue(targetMethod!.Name, out var member) ? member() : throw new NotSupportedException(targetMethod.Name);
    }

    private sealed class FakeSites(bool? exists) : ISiteDirectory
    {
        public bool? Exists(Guid siteId) => exists;
    }

    private sealed class FakeRules : IRuleStore
    {
        public bool Fail { get; init; }

        public string Name => "giả";

        public Task<RuleCatalogState> LoadAsync(CancellationToken cancellationToken) =>
            Fail ? Task.FromException<RuleCatalogState>(new TimeoutException()) : Task.FromResult(RuleCatalogState.Empty);

        public Task<RuleProblem?> SaveAsync(RuleChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeMaps : IMapStore, IMapImageStore
    {
        private int _loads;

        public string Name => "giả";

        public int Failures { get; set; }

        public int Loads => Volatile.Read(ref _loads);

        public Task<MapCatalogState> LoadAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _loads);
            return Failures-- > 0 ? Task.FromException<MapCatalogState>(new TimeoutException("CSDL không trả lời")) : Task.FromResult(MapCatalogState.Empty);
        }

        public Task<MapImageContent?> LoadAsync(Guid imageId, CancellationToken cancellationToken) => Task.FromResult<MapImageContent?>(null);

        public Task<MapProblem?> SaveAsync(MapChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>Mọi lần chờ xong ngay.</summary>
    private sealed class ImmediateClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
