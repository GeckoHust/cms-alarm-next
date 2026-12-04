using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-05d: Bảng điều khiển site và trang Site. Dữ liệu mẫu trong bộ nhớ (không host / CSDL / thiết bị).</summary>
public sealed class SiteDashboardTests : IDisposable
{
    private static readonly AdminUser Admin = new("admin", "admin") { Permissions = PermissionSet.Administrator };
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;
    private readonly List<string> _navigated = [];
    private readonly PageContext _context;

    public SiteDashboardTests()
    {
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);
        var auth = new FakeAuthService { Authenticate = (_, _) => AuthResult.Success(Admin) };
        var session = new AdminSession(auth, new RecordingErrorReporter());
        Assert.True(session.LoginAsync("admin", "x", CancellationToken.None).GetAwaiter().GetResult().Outcome == AuthOutcome.Succeeded);
        _context = new PageContext(_demo.Services with { Auth = auth }, session, new AdminGate(session), _navigated.Add);
    }

    public void Dispose()
    {
        _demo.Dispose();
        _temp.Dispose();
        SitePicker.Remember(DeviceSite.DefaultLocal);
    }

    [Fact]
    public void Menu_has_dashboard_first_in_site_group_and_sites_first_in_general_group()
    {
        var all = PageCatalog.All;
        var siteGroup = all.Where(p => p.Group == PageGroup.Site).Select(p => p.Key).ToList();
        var general = all.Where(p => p.Group == PageGroup.General).Select(p => p.Key).ToList();
        Assert.Equal(PageCatalog.SiteDashboard, siteGroup[0]);
        Assert.Equal(PageCatalog.Sites, general[0]);
        Assert.Equal(PageCatalog.SiteDashboard, OverviewPage.SiteHomePage);
    }

    [Fact]
    public void Dashboard_asks_to_pick_a_site_when_all_sites_are_shown_then_follows_the_choice() => Sta.Run(() =>
    {
        using var page = new SiteDashboardPage(_context);
        page.Localize();
        Assert.Null(page.ShownSite);

        var site = _demo.Services.Devices.GetSites()[0];
        _context.Scope.Select(SiteSelection.Of(site.Id));
        Assert.Equal(SiteSelection.Of(site.Id), page.ShownSite);
        Assert.Equal(site.Name, page.Summary?.Name);

        // Mặc định chỉ thiết bị mất kết nối; tích "Hiện cả chưa rõ" thì thêm thiết bị chưa rõ (soát giao diện 2026-12-04)
        var devices = _demo.Services.Devices.GetDevices().Where(d => !d.Deleted && d.Settings.SiteId == site.Id).ToList();
        Assert.Equal(
            devices.Where(d => d.State == DeviceConnectionState.Disconnected).Select(d => d.Id).Order(),
            page.ProblemDevices.Select(d => d.Id).Order());
        page.ShowUnknown = true;
        Assert.Equal(
            devices.Where(d => d.State is DeviceConnectionState.Disconnected or DeviceConnectionState.Unknown).Select(d => d.Id).Order(),
            page.ProblemDevices.Select(d => d.Id).Order());
        Assert.All(page.ProblemDevices, d => Assert.Equal(site.Id, d.Settings.SiteId));

        // Ô "chưa rõ" riêng; số bản đồ / luật trên nút lối tắt
        Assert.Equal(UiFormat.Number(devices.Count(d => d.State == DeviceConnectionState.Unknown)), page.TileText("tileDevicesUnknown"));
        Assert.Contains($"({page.Summary!.Rules})", page.ShortcutText(PageCatalog.Rules), StringComparison.Ordinal);

        // Device Gateway tắt ⇒ dòng báo
        Assert.False(page.GatewayNoticeShown);
        var snapshot = _demo.Services.Status.GetSnapshot();
        page.OnStatusSnapshot(snapshot with
        {
            Roles = [.. snapshot.Roles.Select(r => r.Role == ServerRole.DeviceGateway ? r with { State = HealthState.Off } : r)],
        });
        Assert.True(page.GatewayNoticeShown);

        _context.Scope.Select(SiteSelection.Local);
        Assert.Equal(SiteSelection.Local, page.ShownSite);
        Assert.Equal("Local ★", page.Summary?.Name);
    });

    [Fact]
    public void Arm_and_disarm_ask_first_and_report_each_site() => Sta.Run(() =>
    {
        using var page = new SiteDashboardPage(_context);
        page.Localize();
        var site = _demo.Services.Devices.GetSites()[0];
        _context.Scope.Select(SiteSelection.Of(site.Id));
        var asked = new List<string>();
        var notes = new List<string>();
        page.Actions.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return asked.Count > 1;   // lần đầu: người dùng bấm Không
        };
        page.Actions.Notify = (_, text, _) => notes.Add(text);
        var group = new ArmGroup(site.Id);

        var none = page.Actions.SetArmAsync(null, [page.Summary!], ArmState.Disarmed).GetAwaiter().GetResult();
        Assert.Equal(0, none);
        var before = _demo.Services.Arms.States.Find(group)?.State;

        Assert.Equal(1, page.Actions.SetArmAsync(null, [page.Summary!], ArmState.Disarmed).GetAwaiter().GetResult());
        Assert.Equal(ArmState.Disarmed, _demo.Services.Arms.States.Find(group)?.State);
        Assert.Equal(1, page.Actions.SetArmAsync(null, [page.Summary!], ArmState.Armed).GetAwaiter().GetResult());
        Assert.Equal(ArmState.Armed, _demo.Services.Arms.States.Find(group)?.State);
        Assert.Contains(site.Name, asked[^1], StringComparison.Ordinal);
        Assert.Empty(notes);
        Assert.NotEqual(ArmState.Unknown, before ?? ArmState.Armed);
    });

    [Fact]
    public void Sites_page_lists_local_first_and_guards_delete_and_arms_many() => Sta.Run(() =>
    {
        UiText.SetCulture(UiText.Vietnamese);
        using var page = new SitesPage(_context);
        page.Localize();
        page.Show();
        var sites = _demo.Services.Devices.GetSites();
        Assert.Equal(["Local ★", .. sites.Select(s => s.Name)], page.Sites.Select(s => s.Name));

        page.Select(SiteSelection.Local);
        Assert.Equal((true, false, true, true), page.ButtonStates);   // Local: sửa được, không xoá
        page.Select(SiteSelection.Of(sites[0].Id));
        Assert.Equal((true, true, true, true), page.ButtonStates);

        page.Actions.Confirm = (_, _, _) => true;
        var notes = new List<string>();
        page.Actions.Notify = (_, text, _) => notes.Add(text);
        page.SelectAll();
        page.SetArmAsync(ArmState.Disarmed).GetAwaiter().GetResult();
        Assert.Empty(notes);
        Assert.All(page.Sites, s => Assert.Equal(ArmState.Disarmed, s.Arm));

        // Site còn thiết bị: lõi chặn xoá, báo lại, site vẫn còn
        var used = page.Sites.First(s => s.Devices?.Total > 0 && s.Selection.Kind == SiteScopeKind.Site);
        Assert.False(page.Actions.DeleteAsync(null, used).GetAwaiter().GetResult());
        Assert.Single(notes);
        Assert.Contains(page.Sites, s => s.Selection == used.Selection);
        page.Close();
    });

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Dashboard_and_sites_page_render_in_the_main_window(string language) => Sta.Run(() =>
    {
        // Ảnh harness: đặt CMS_UI_PREVIEW_DIR để lưu; không đặt thì chỉ kiểm trang dựng được trong cửa sổ chính
        using var form = new PreviewMainForm(_demo.Services)
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(1280, 800),
        };
        try
        {
            form.Show();
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            form.RefreshNow();
            var site = _demo.Services.Devices.GetSites()[0];
            form.Scope.Select(SiteSelection.Of(site.Id));
            var tabs = (TabControl)All(form).Single(c => c.Name == "tabControl");
            tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.SiteDashboard];
            var dashboard = Assert.Single(form.Pages.OfType<SiteDashboardPage>());
            dashboard.Refresh(force: true);
            Assert.Equal(SiteSelection.Of(site.Id), dashboard.ShownSite);
            Save(form, $"gd05d-dashboard-{language}");

            tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.Sites];
            var sites = Assert.Single(form.Pages.OfType<SitesPage>());
            sites.Refresh(force: true);
            Assert.Equal(_demo.Services.Devices.GetSites().Count + 1, sites.Sites.Count);
            Save(form, $"gd05d-sites-{language}");
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

    private static void Save(Form form, string name)
    {
        var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }

    [Fact]
    public void Local_can_be_renamed_from_the_sites_page_actions() => Sta.Run(() =>
    {
        var actions = new SiteActions(_context);
        var local = actions.Find(SiteSelection.Local)!;

        Assert.True(actions.Save(local, "Trụ sở", "Máy chủ chính")!.GetAwaiter().GetResult().Succeeded);

        Assert.Equal("Trụ sở", _demo.Services.Devices.LocalSite.Name);
        Assert.Equal("Trụ sở ★", SiteData.Read(_demo.Services).Sites[0].Name);
    });
}
