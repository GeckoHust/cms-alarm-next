using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Sites;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-05c: số liệu trang Tổng quan hệ thống theo site (thuần) và thẻ site trên trang (dữ liệu mẫu trong bộ nhớ, không host / CSDL / thiết bị).</summary>
public sealed class SiteOverviewTests
{
    private static readonly Guid SiteA = new("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid SiteB = new("00000000-0000-0000-0000-0000000000b1");
    private static readonly DeviceSite[] Sites = [new(SiteA, "Kho A", "Tầng 1", 1), new(SiteB, "Kho B", string.Empty, 1)];

    [Fact]
    public void Counts_devices_and_cameras_per_site_and_ignores_deleted_ones()
    {
        var devices = new[]
        {
            Device(SiteA, DeviceConnectionState.Connected),
            Device(SiteA, DeviceConnectionState.Disconnected),
            Device(SiteA, DeviceConnectionState.Unknown),
            Device(SiteA, DeviceConnectionState.Disabled),
            Device(SiteA, DeviceConnectionState.Disconnected, deleted: true),
            Device(SiteB, DeviceConnectionState.Connected),
        };
        var cameraOk = Camera(SiteA);
        var cameraLost = Camera(SiteA);
        var cameraNoStatus = Camera(SiteA);
        var cameraOff = Camera(SiteA, enabled: false);
        var statuses = new Dictionary<Guid, CameraStatus>
        {
            [cameraOk.Id] = new(CameraConnectionState.Connected),
            [cameraLost.Id] = new(CameraConnectionState.Disconnected),
            [cameraOff.Id] = new(CameraConnectionState.Connected),
        };

        var overview = Build(devices, [cameraOk, cameraLost, cameraNoStatus, cameraOff, Camera(SiteB, deleted: true)], statuses);

        var a = Card(overview, SiteA);
        Assert.Equal(new ConnectionCounts(4, 1, 1, 1, 1), a.Devices);
        Assert.Equal(3, a.Devices!.Active);
        // Camera chưa có trạng thái = chưa rõ (không phải mất); camera tắt trong CMS = tắt dù trạng thái cũ là kết nối
        Assert.Equal(new ConnectionCounts(4, 1, 1, 1, 1), a.Cameras);
        Assert.Equal(ConnectionCounts.Empty, Card(overview, SiteB).Cameras);
        Assert.Equal(SiteHealth.Trouble, a.Health);
        Assert.Equal(SiteHealth.Ok, Card(overview, SiteB).Health);

        // GD-05f: site Local luôn có, đứng đầu, kể cả khi không có thiết bị / camera nào; số site tính cả Local
        Assert.Equal(3, overview.SiteCount);
        Assert.Equal(new ConnectionCounts(5, 2, 1, 1, 1), overview.Devices);
        Assert.Equal(SiteSelection.Local, overview.Sites[0].Selection);
        Assert.Equal(("Local", "Máy này"), (overview.Sites[0].Name, overview.Sites[0].Description));
        Assert.Equal(ConnectionCounts.Empty, overview.Sites[0].Devices);
        Assert.Equal(SiteHealth.Idle, overview.Sites[0].Health);
    }

    [Fact]
    public void Alarms_and_rules_follow_the_device_site_including_deleted_devices()
    {
        var deviceA = Device(SiteA, DeviceConnectionState.Connected);
        var deletedA = Device(SiteA, DeviceConnectionState.Connected, deleted: true);
        var loose = Device(null, DeviceConnectionState.Connected);
        var unknownDevice = Guid.NewGuid();
        var rules = new[] { Rule(deviceA.Id), Rule(deletedA.Id), Rule(loose.Id), Rule(unknownDevice) };
        var alarms = new[]
        {
            Alarm(MapObject.Input(deviceA.Id, 0)), Alarm(MapObject.Input(deletedA.Id, 1)), Alarm(MapObject.Input(loose.Id, 0)),
            Alarm(MapObject.Input(unknownDevice, 0)), Alarm(MapObject.Camera(Guid.NewGuid())),
        };
        MapRow[] maps = [Map(SiteA), Map(SiteA), Map(null)];

        var overview = Build([deviceA, deletedA, loose], [], new Dictionary<Guid, CameraStatus>(), maps, rules, alarms);

        var a = Card(overview, SiteA);
        Assert.Equal(2, a.Rules);
        Assert.Equal(2, a.Alarms);
        Assert.Equal(2, a.Maps);
        Assert.Equal(SiteHealth.Alarm, a.Health);
        Assert.Equal(0, Card(overview, SiteB).Alarms);
        Assert.Equal(0, Card(overview, SiteB).Maps);

        // Thiết bị không gắn site = site Local (thẻ đầu); bản đồ của Local = bản đồ chung
        var local = overview.Sites[0];
        Assert.Equal(SiteSelection.Local, local.Selection);
        Assert.Equal(1, local.Rules);
        Assert.Equal(1, local.Alarms);
        Assert.Equal(1, local.Maps);

        // Tổng đếm cả báo động của thiết bị không tra được, không đếm camera
        Assert.Equal(4, overview.Alarms);
    }

    [Fact]
    public void Catalogs_not_loaded_are_unknown_not_zero()
    {
        var overview = SiteOverviewBuilder.Build(new SiteOverviewInput(Sites, null, null, null, null, null, [Alarm(MapObject.Input(Guid.NewGuid(), 0))]), "Local");

        var a = Card(overview, SiteA);
        Assert.Null(a.Devices);
        Assert.Null(a.Cameras);
        Assert.Null(a.Maps);
        Assert.Null(a.Rules);
        Assert.Null(a.Alarms);
        Assert.Equal(SiteHealth.Unknown, a.Health);
        Assert.Null(overview.Devices);
        Assert.True(overview.SitesLoaded);

        Assert.Null(overview.Sites[0].Devices);
        Assert.Equal(SiteHealth.Unknown, overview.Sites[0].Health);

        // Danh mục site chưa nạp: chỉ còn thẻ Local, số liệu chưa rõ
        var noSites = SiteOverviewBuilder.Build(new SiteOverviewInput(null, null, null, null, null, null, []), "Local");
        Assert.False(noSites.SitesLoaded);
        Assert.Equal(SiteSelection.Local, Assert.Single(noSites.Sites).Selection);
    }

    [Fact]
    public void Arm_state_follows_each_site_and_unknown_when_not_loaded()
    {
        // GD-05b trên thẻ: nhóm ARM của Local = ArmGroup(null); nhóm chưa có dòng / chưa nạp ⇒ chưa rõ, không bao giờ DISARM
        var arms = new ArmCatalogState(System.Collections.Immutable.ImmutableDictionary<ArmGroup, ArmGroupState>.Empty
            .Add(new ArmGroup(null), new ArmGroupState(ArmState.Armed, 1, DateTimeOffset.UnixEpoch, "admin"))
            .Add(new ArmGroup(SiteA), new ArmGroupState(ArmState.Disarmed, 2, DateTimeOffset.UnixEpoch, "admin")));
        var loaded = SiteOverviewBuilder.Build(new SiteOverviewInput(Sites, [], [], new Dictionary<Guid, CameraStatus>(), [], [], [], arms), "Local");
        Assert.Equal([ArmState.Armed, ArmState.Disarmed, ArmState.Unknown], loaded.Sites.Select(c => c.Arm));

        var notLoaded = SiteOverviewBuilder.Build(new SiteOverviewInput(Sites, [], [], new Dictionary<Guid, CameraStatus>(), [], [], []), "Local");
        Assert.All(notLoaded.Sites, c => Assert.Equal(ArmState.Unknown, c.Arm));

        Sta.Run(() =>
        {
            UiText.SetCulture(UiText.Vietnamese);
            using var card = new SiteCard(loaded.Sites[1]);
            Assert.Equal(UiText.Get("SiteCard_Disarmed"), card.ArmText);
            card.Show(loaded.Sites[2]);
            Assert.Equal(UiText.Get("SiteCard_ArmUnknown"), card.ArmText);
        });
    }

    [Fact]
    public void Site_without_devices_or_cameras_is_idle()
    {
        var overview = Build([], [], new Dictionary<Guid, CameraStatus>());

        Assert.All(overview.Sites, s => Assert.Equal(SiteHealth.Idle, s.Health));
        Assert.Equal(ConnectionCounts.Empty, overview.Devices);
    }

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Overview_page_shows_a_card_per_site_and_opens_the_site(string language) => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
        var navigated = new List<string>();
        var context = new PageContext(demo.Services, session, new AdminGate(session), navigated.Add);
        UiText.SetCulture(UiText.FromLanguageCode(language));
        try
        {
            using var page = new OverviewPage(context);
            page.Localize();
            page.OnStatusSnapshot(demo.Services.Status.GetSnapshot());

            var sites = demo.Services.Devices.GetSites();
            var cards = page.SiteCards;
            // GD-05f: thẻ Local ★ đứng đầu, rồi các site theo tên
            Assert.Equal(["Local ★", .. sites.Select(s => s.Name)], cards.Select(c => c.Summary.Name));
            Assert.Equal(UiText.Get("Site_LocalDescription"), cards[0].Summary.Description);
            Assert.Equal(cards.Count, page.Overview!.Sites.Count);

            var devices = demo.Services.Devices.GetDevices().Where(d => !d.Deleted).ToArray();
            Assert.Equal(devices.Length, page.Overview.Devices!.Total);
            var first = cards[1];
            Assert.Equal(
                UiFormat.Number(devices.Count(d => d.Settings.SiteId == sites[0].Id)),
                first.MetricText("devices"));
            Assert.Equal(CardPainter.ForHealth(first.Summary.Health), first.HealthColor);

            first.PerformOpen();
            Assert.Equal(SiteSelection.Of(sites[0].Id), context.Scope.Current);
            Assert.Equal([OverviewPage.SiteHomePage], navigated);

            cards[0].PerformOpen();
            Assert.Equal(SiteSelection.Local, context.Scope.Current);
        }
        finally
        {
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Fact]
    public void Cards_are_updated_in_place_and_rebuilt_when_sites_change() => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
        using var page = new OverviewPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }));
        page.Localize();
        page.OnStatusSnapshot(demo.Services.Status.GetSnapshot());
        var before = page.SiteCards;

        page.RefreshSites(force: true);
        Assert.Equal(before, page.SiteCards);

        var admin = new AdminUser("admin", "admin");
        Assert.True(Task.Run(() => demo.Services.Devices.CreateSiteAsync("AAA mới", string.Empty, admin, default)).GetAwaiter().GetResult().Succeeded);
        page.RefreshSites();
        Assert.Equal(before.Count + 1, page.SiteCards.Count);
        Assert.Contains(page.SiteCards, c => c.Summary.Name == "AAA mới" && c.Summary.Health == SiteHealth.Idle);
    });

    private static SystemOverview Build(
        IReadOnlyList<DeviceRecord> devices, IReadOnlyList<Camera> cameras, IReadOnlyDictionary<Guid, CameraStatus> statuses,
        IReadOnlyList<MapRow>? maps = null, IReadOnlyList<AlarmRuleRow>? rules = null, IReadOnlyList<MapAlarm>? alarms = null) =>
        SiteOverviewBuilder.Build(new SiteOverviewInput(Sites, devices, cameras, statuses, maps ?? [], rules ?? [], alarms ?? []), "Local", "Máy này");

    private static SiteSummary Card(SystemOverview overview, Guid site) => Assert.Single(overview.Sites, s => s.Selection == SiteSelection.Of(site));

    private static DeviceRecord Device(Guid? site, DeviceConnectionState state, bool deleted = false) =>
        new(Guid.NewGuid(), 1, new DeviceDraft("TB", "ADAM-6060", "10.0.0.1", 502, 1, site, state != DeviceConnectionState.Disabled, 500, string.Empty), deleted, state, null);

    private static Camera Camera(Guid? site, bool enabled = true, bool deleted = false) =>
        new(Guid.NewGuid(), 1, new CameraDraft("Cam", CameraType.Hikvision, new VendorConnection("10.0.0.2", 554, 1), "admin", site, enabled, string.Empty), false, deleted);

    private static MapRow Map(Guid? site) => new(Guid.NewGuid(), 1, MapDraft.Create("BĐ", site));

    private static AlarmRuleRow Rule(Guid device) => new(Guid.NewGuid(), 1, new AlarmRuleDraft(
        "AL", new InputRef(device, 0), 2, true, ArmCondition.WhenArmed, AlarmRuleDraft.DefaultRearmSeconds, ActiveTime.AllDay, RuleActions.None, string.Empty));

    private static MapAlarm Alarm(MapObject input) => new(input, 1, false, DateTimeOffset.UnixEpoch);
}
