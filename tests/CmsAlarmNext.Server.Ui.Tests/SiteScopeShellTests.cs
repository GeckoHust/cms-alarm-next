using System.Drawing.Imaging;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// GD-05a: site đang làm việc (<see cref="SiteScope"/>), menu trái tự vẽ chia nhóm, ô chọn site trên dải trạng thái.
/// Chỉ dựng giao diện với dữ liệu mẫu trong bộ nhớ (không host, không CSDL, không thiết bị); sở thích ghi vào thư mục tạm.
/// </summary>
public sealed class SiteScopeShellTests
{
    private static readonly AdminUser Admin = new("admin", "admin");

    [Fact]
    public void Selection_key_round_trips_and_unknown_key_means_all()
    {
        var id = Guid.NewGuid();
        Assert.Equal(SiteSelection.Of(id), SiteSelection.FromKey(SiteSelection.Of(id).ToKey()));
        Assert.Equal(SiteSelection.Local, SiteSelection.FromKey(SiteSelection.Local.ToKey()));
        Assert.Equal(SiteSelection.All, SiteSelection.FromKey(SiteSelection.All.ToKey()));
        Assert.Equal(SiteSelection.All, SiteSelection.FromKey(null));
        Assert.Equal(SiteSelection.All, SiteSelection.FromKey("rác"));
        Assert.Equal(SiteSelection.All, SiteSelection.FromKey(Guid.Empty.ToString()));
    }

    [Fact]
    public void Selection_includes_only_matching_objects()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        Assert.True(SiteSelection.All.Includes(null) && SiteSelection.All.Includes(a));
        Assert.True(SiteSelection.Local.Includes(null));
        Assert.False(SiteSelection.Local.Includes(a));
        Assert.True(SiteSelection.Of(a).Includes(a));
        Assert.False(SiteSelection.Of(a).Includes(b));
        Assert.False(SiteSelection.Of(a).Includes(null));
    }

    [Fact]
    public void Scope_raises_changed_only_on_real_change_and_falls_back_when_site_is_removed()
    {
        var scope = new SiteScope();
        var raised = 0;
        scope.Changed += (_, _) => raised++;
        var site = Guid.NewGuid();

        scope.Select(SiteSelection.All);
        Assert.Equal(0, raised);
        scope.Select(SiteSelection.Of(site));
        scope.Select(SiteSelection.Of(site));
        Assert.Equal(1, raised);

        Assert.False(scope.Reconcile([site, Guid.NewGuid()]));
        Assert.Equal(SiteSelection.Of(site), scope.Current);
        Assert.True(scope.Reconcile([Guid.NewGuid()]));
        Assert.Equal(SiteSelection.All, scope.Current);
        Assert.Equal(2, raised);

        // "Chưa có site" không phụ thuộc danh mục
        scope.Select(SiteSelection.Local);
        Assert.False(scope.Reconcile([]));
        Assert.Throws<ArgumentException>(() => scope.Select(new SiteSelection(SiteScopeKind.Site, null)));
    }

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Menu_shows_group_headers_in_catalog_order_and_follows_the_selected_page(string language) => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        using var form = Open(demo.Services, new Size(1280, 800));
        try
        {
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            var menu = Menu(form);

            // GD-05d: Bảng điều khiển đầu nhóm site, Site đầu nhóm chung
            var expected = new List<string?>
            {
                PageCatalog.Overview, null, PageCatalog.SiteDashboard, PageCatalog.Map, PageCatalog.Devices, PageCatalog.Cameras, PageCatalog.Rules, null,
            };
            expected.AddRange([PageCatalog.Sites, PageCatalog.Notifications, PageCatalog.Users, PageCatalog.System, PageCatalog.License, PageCatalog.Log]);
            Assert.Equal(expected, menu.Entries.Select(e => e.Key));
            Assert.Equal(UiText.Get("Nav_GroupSite"), menu.Entries[1].Text);
            Assert.Equal(UiText.Get("Nav_GroupGeneral"), menu.Entries[7].Text);
            Assert.Equal(UiText.Get("Page_Overview"), menu.Entries[0].Text);
            Assert.Equal(PageCatalog.Overview, menu.SelectedKey);

            menu.PerformClick(PageCatalog.Cameras);
            Assert.Equal("tab_" + PageCatalog.Cameras, Tabs(form).SelectedTab?.Name);
            Assert.Equal(PageCatalog.Cameras, menu.SelectedKey);

            // Chuyển trang từ chỗ khác (vd nhãn sự cố) ⇒ menu tô đúng mục
            var trouble = (Label)Assert.Single(Descendants(form), c => c.Name == "troubleLabel");
            trouble.Visible = true;
            InvokeClick(trouble);
            Assert.Equal(PageCatalog.Map, menu.SelectedKey);

            // Mục cuối vẫn nằm trong vùng vẽ (cuộn được khi cửa sổ thấp)
            Assert.True(menu.DisplayRectangle.Height >= menu.ItemBounds(PageCatalog.Log).Bottom);
            SavePreview(form, $"gd05a-menu-{language}");
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Fact]
    public void Site_picker_lists_sites_sets_the_shared_scope_and_is_remembered() => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        var prefs = temp.File("prefs.json");
        Guid chosen;
        using (var demo = DemoEnvironment.Create(preferencesPath: prefs, startBackgroundLog: false))
        {
            var sites = demo.Services.Devices.GetSites();
            Assert.NotEmpty(sites);
            using var form = Open(demo.Services, new Size(1280, 800));
            try
            {
                UiText.SetCulture(UiText.Vietnamese);
                form.Localize();
                var combo = SiteCombo(form);
                Assert.Equal(
                    [UiText.Get("Header_AllSites"), "Local ★", .. sites.Select(s => s.Name)],
                    combo.Items.Cast<object>().Select(i => i.ToString()));
                Assert.Equal(0, combo.SelectedIndex);

                // Trang nhận đúng phạm vi dùng chung
                var changed = 0;
                form.Scope.Changed += (_, _) => changed++;
                chosen = sites[^1].Id;
                Choose(combo, sites.Count + 1);
                Assert.Equal(SiteSelection.Of(chosen), form.Scope.Current);
                Assert.Equal(1, changed);
                Assert.Equal(sites[^1].Name, combo.Text);

                // Đổi ngôn ngữ không mất lựa chọn
                UiText.SetCulture(UiText.English);
                form.Localize();
                Assert.Equal(sites[^1].Name, SiteCombo(form).SelectedItem?.ToString());
                Assert.Equal(UiText.Get("Header_AllSites"), SiteCombo(form).Items[0]?.ToString());
                SavePreview(form, "gd05a-site-picker-en");
                Assert.Equal(chosen.ToString("D"), new JsonUiPreferencesStore(prefs).Load().Shell?.Site);

                // Id site mẫu sinh mới mỗi lần mở ⇒ kiểm phần nhớ bằng "Chưa có site" (khoá cố định)
                Choose(SiteCombo(form), 1);
                Assert.Equal(SiteSelection.Local, form.Scope.Current);
            }
            finally
            {
                form.Close();
                UiText.SetCulture(UiText.Vietnamese);
            }
        }

        Assert.Equal("local", new JsonUiPreferencesStore(prefs).Load().Shell?.Site);

        // Mở lại: nhớ lựa chọn
        using var again = DemoEnvironment.Create(preferencesPath: prefs, startBackgroundLog: false);
        using var reopened = Open(again.Services, new Size(1280, 800));
        try
        {
            Assert.Equal(SiteSelection.Local, reopened.Scope.Current);
            Assert.Equal("Local ★", SiteCombo(reopened).SelectedItem?.ToString());
        }
        finally
        {
            reopened.Close();
        }
    });

    [Fact]
    public void Removed_site_falls_back_to_all_sites_and_language_save_keeps_the_choice() => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        var prefs = temp.File("prefs.json");
        using var demo = DemoEnvironment.Create(preferencesPath: prefs, startBackgroundLog: false);
        var site = Task.Run(() => demo.Services.Devices.CreateSiteAsync("GD-05a tạm", string.Empty, Admin, default)).GetAwaiter().GetResult().Ids[0];
        using var form = Open(demo.Services, new Size(1280, 800));
        try
        {
            form.RefreshNow();
            var combo = SiteCombo(form);
            Choose(combo, combo.Items.Cast<object>().Select(i => i.ToString()).ToList().IndexOf("GD-05a tạm"));
            Assert.Equal(SiteSelection.Of(site), form.Scope.Current);

            // Lưu ngôn ngữ (chỉ ghi phần ngôn ngữ) không xoá site đã chọn
            demo.Services.Preferences.Save(new UiPreferences("vi"));
            Assert.Equal(site.ToString("D"), demo.Services.Preferences.Load().Shell?.Site);

            Assert.True(Task.Run(() => demo.Services.Devices.DeleteSiteAsync(site, Admin, default)).GetAwaiter().GetResult().Succeeded);
            form.RefreshNow();

            Assert.Equal(SiteSelection.All, form.Scope.Current);
            Assert.Equal(0, SiteCombo(form).SelectedIndex);
            Assert.DoesNotContain("GD-05a tạm", SiteCombo(form).Items.Cast<object>().Select(i => i.ToString()));
        }
        finally
        {
            form.Close();
        }
    });

    [Fact]
    public void Site_picker_fits_the_status_strip_at_minimum_width() => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var services = demo.Services with { DeviceSourceName = "cmsnext-preview-long-source", DeviceSourceWritable = true };
        using var form = Open(services, new Size(1024, 680));
        try
        {
            foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
            {
                UiText.SetCulture(culture);
                form.Localize();
                var left = Assert.Single(Descendants(form), c => c.Name == "headerLeft");
                var right = Assert.Single(Descendants(form), c => c.Name == "headerRight");
                Assert.False(left.Bounds.IntersectsWith(right.Bounds), "Ô chọn site chồng lên nhóm bên phải của dải trạng thái.");
                Assert.True(left.ClientRectangle.Contains(SiteCombo(form).Bounds));
            }
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Choosing_a_site_in_the_status_strip_filters_the_devices_page(string language) => Sta.Run(() =>
    {
        // GD-05e: chọn site ở thanh trên ⇒ trang Thiết bị chỉ còn thiết bị của site, ô lọc site của trang khoá theo site
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        using var form = Open(demo.Services, new Size(1280, 800));
        try
        {
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            var site = demo.Services.Devices.GetSites()[0];
            Choose(SiteCombo(form), 2);
            Menu(form).PerformClick(PageCatalog.Devices);
            var page = Assert.Single(form.Pages.OfType<Ui.Pages.DevicesPage>());
            page.Poll();

            Assert.True(page.SiteFilterLocked);
            Assert.Equal(demo.Services.Devices.GetDevices().Count(d => !d.Deleted && d.Settings.SiteId == site.Id), page.VisibleDeviceCount);
            SavePreview(form, $"gd05e-devices-{language}");
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    private static PreviewMainForm Open(UiServices services, Size size)
    {
        var form = new PreviewMainForm(services)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-20000, -20000),
            ShowInTaskbar = false,
            ClientSize = size,
        };
        form.Show();
        return form;
    }

    private static NavMenu Menu(Form form) => (NavMenu)Assert.Single(Descendants(form), c => c.Name == "navMenu");

    private static TabControl Tabs(Form form) => (TabControl)Assert.Single(Descendants(form), c => c.Name == "tabControl");

    private static ComboBox SiteCombo(Form form) => (ComboBox)Assert.Single(Descendants(form), c => c.Name == "siteCombo");

    /// <summary>Chọn như người dùng: đặt mục rồi phát SelectionChangeCommitted (đặt SelectedIndex bằng mã không phát sự kiện này).</summary>
    private static void Choose(ComboBox combo, int index)
    {
        Assert.InRange(index, 0, combo.Items.Count - 1);
        combo.SelectedIndex = index;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(combo, [EventArgs.Empty]);
    }

    private static void InvokeClick(Control control) =>
        typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(control, [EventArgs.Empty]);

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }

    private static void SavePreview(Form form, string name)
    {
        var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Cho test đóng hẳn cửa sổ mẫu thay vì ẩn xuống khay
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }
}
