using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// GD-05e: trang Thiết bị, Camera, Luật cảnh báo, Bản đồ bám site đang làm việc của cửa sổ chính. Dữ liệu mẫu trong bộ nhớ (không host / CSDL / thiết bị).
/// </summary>
public sealed class SiteScopePagesTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;
    private readonly PageContext _context;

    public SiteScopePagesTests()
    {
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);
        var session = new AdminSession(_demo.Services.Auth, new RecordingErrorReporter());
        _context = new PageContext(_demo.Services, session, new AdminGate(session), _ => { });
    }

    public void Dispose()
    {
        _demo.Dispose();
        _temp.Dispose();
    }

    private DeviceSite FirstSite => _demo.Services.Devices.GetSites()[0];

    [Fact]
    public void Devices_page_shows_only_the_working_site_and_unlocks_for_all_sites() => Sta.Run(() =>
    {
        using var page = new DevicesPage(_context);
        page.Localize();
        var active = _demo.Services.Devices.GetDevices().Where(d => !d.Deleted).ToArray();
        Assert.Equal(active.Length, page.VisibleDeviceCount);
        Assert.False(page.SiteFilterLocked);

        _context.Scope.Select(SiteSelection.Of(FirstSite.Id));
        page.Poll();
        Assert.True(page.SiteFilterLocked);
        Assert.Equal(active.Count(d => d.Settings.SiteId == FirstSite.Id), page.VisibleDeviceCount);
        // Chip đếm trong site, không đếm cả hệ thống
        Assert.Equal(
            (page.VisibleDeviceCount, active.Count(d => d.Settings.SiteId == FirstSite.Id && d.State == DeviceConnectionState.Disconnected)),
            page.ChipCounts);
        var siteDevices = active.Where(d => d.Settings.SiteId == FirstSite.Id).Select(d => d.Id).ToHashSet();
        Assert.All(page.VisibleChannels, c => Assert.Contains(c.DeviceId, siteDevices));

        _context.Scope.Select(SiteSelection.Local);
        page.Poll();
        Assert.Equal(active.Count(d => d.Settings.SiteId is null), page.VisibleDeviceCount);

        _context.Scope.Select(SiteSelection.All);
        page.Poll();
        Assert.False(page.SiteFilterLocked);
        Assert.Equal(active.Length, page.VisibleDeviceCount);
        Assert.Equal(active.Length, page.ChipCounts.All);
    });

    [Fact]
    public void Devices_page_created_after_the_site_was_chosen_starts_filtered() => Sta.Run(() =>
    {
        _context.Scope.Select(SiteSelection.Of(FirstSite.Id));
        using var page = new DevicesPage(_context);
        page.Localize();

        Assert.True(page.SiteFilterLocked);
        Assert.Equal(_demo.Services.Devices.GetDevices().Count(d => !d.Deleted && d.Settings.SiteId == FirstSite.Id), page.VisibleDeviceCount);
    });

    [Fact]
    public void Cameras_page_follows_the_working_site() => Sta.Run(() =>
    {
        using var page = new CamerasPage(_context);
        page.Localize();
        page.Poll();
        var active = _demo.Services.Cameras.GetCameras().Where(c => !c.Deleted).ToArray();
        Assert.Equal(active.Length, page.VisibleCount);

        _context.Scope.Select(SiteSelection.Local);
        page.Poll();
        Assert.True(page.SiteFilterLocked);
        Assert.Equal(active.Count(c => c.Settings.SiteId is null), page.VisibleCount);
        Assert.All(page.VisibleCameras, c => Assert.Null(c.Settings.SiteId));
        Assert.Equal(page.VisibleCount, page.ChipAllCount);

        _context.Scope.Select(SiteSelection.All);
        page.Poll();
        Assert.False(page.SiteFilterLocked);
        Assert.Equal(active.Length, page.VisibleCount);
    });

    [Fact]
    public void Rules_page_follows_the_working_site() => Sta.Run(() =>
    {
        using var page = (RulesPage)PageCatalog.All.Single(p => p.Key == PageCatalog.Rules).Create(_context);
        page.Localize();
        var panel = page.Rules;
        panel.Poll();
        var all = panel.VisibleRules.Count;
        Assert.True(all > 0);

        _context.Scope.Select(SiteSelection.Of(FirstSite.Id));
        panel.Poll();
        Assert.True(panel.SiteFilterLocked);
        Assert.NotEmpty(panel.VisibleRules);
        Assert.True(panel.VisibleRules.Count < all);
        Assert.All(panel.VisibleRules, r => Assert.Equal(FirstSite.Id, r.Point.Value?.SiteId));
        Assert.Equal(panel.VisibleRules.Count, panel.ChipCounts.All);

        _context.Scope.Select(SiteSelection.All);
        panel.Poll();
        Assert.Equal(all, panel.VisibleRules.Count);
    });

    [Fact]
    public void Map_tree_shows_common_maps_and_the_working_site_only_and_moves_off_other_sites() => Sta.Run(() =>
    {
        var maps = _demo.Services.Maps.State.Maps.Values.ToArray();
        var siteMap = maps.First(m => m.Settings.SiteId is not null && m.Settings.ParentId is null);
        var otherSite = _demo.Services.Devices.GetSites().First(s => s.Id != siteMap.Settings.SiteId);
        using var page = new MapPage(_context);
        page.Localize();
        page.Poll();
        page.OpenMap(siteMap.Id);
        Assert.Equal(siteMap.Id, page.CurrentMap);
        var allGroups = Groups(page);
        Assert.Contains(UiText.Get("Map_SiteCommon"), allGroups);
        Assert.True(allGroups.Count >= 2);

        // Site khác: còn nhóm "(Chung)"; bản đồ đang xem thuộc site cũ ⇒ chuyển sang bản đồ trong phạm vi
        _context.Scope.Select(SiteSelection.Of(otherSite.Id));
        Assert.DoesNotContain(_demo.Services.Devices.GetSites().Single(s => s.Id == siteMap.Settings.SiteId).Name, Groups(page));
        Assert.Contains(UiText.Get("Map_SiteCommon"), Groups(page));
        Assert.NotEqual(siteMap.Id, page.CurrentMap);
        Assert.True(page.CurrentMap is not { } now || MapTreePanel.InScope(_demo.Services.Maps.State.Maps[now], _context.Scope.Current));

        // Chọn đúng site của bản đồ: mở bản đồ gốc của site trước bản đồ chung
        _context.Scope.Select(SiteSelection.Of(siteMap.Settings.SiteId!.Value));
        Assert.Equal(siteMap.Settings.SiteId, _demo.Services.Maps.State.Maps[page.CurrentMap!.Value].Settings.SiteId);

        _context.Scope.Select(SiteSelection.All);
        Assert.Equal(allGroups, Groups(page));
    });

    private static List<string> Groups(MapPage page) => [.. page.TreePanel.Tree.Nodes.Cast<TreeNode>().Select(n => n.Text)];
}
