using System.Drawing.Imaging;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Sites;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// Server chỉ có site Local — như một server độc lập của CMS cũ (thử 2026-12-04). Dữ liệu mẫu trong bộ nhớ: đưa mọi thiết bị / camera / bản đồ về Local rồi xoá
/// các site khác. Không host / CSDL / thiết bị. Đặt <c>CMS_UI_PREVIEW_DIR</c> để lưu ảnh.
/// </summary>
public sealed class LocalOnlyServerTests
{
    private static readonly AdminUser Admin = new("admin", "admin") { Permissions = PermissionSet.Administrator };

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Local_only_server_hides_the_site_picker_and_names_shared_maps_local(string language) => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        MakeLocalOnly(demo.Services);
        using var form = Open(demo.Services);
        try
        {
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            form.RefreshNow();

            // Chỉ Local: ô chọn site ẩn
            Assert.False(form.SitePickerShown);
            var overview = Assert.Single(form.Pages.OfType<OverviewPage>());
            overview.OnStatusSnapshot(demo.Services.Status.GetSnapshot());
            var card = Assert.Single(overview.SiteCards);
            Assert.Equal(SiteSelection.Local, card.Summary.Selection);
            AssertRatiosFit(card);
            Save(form, $"local-only-{language}-overview");

            // "Mở bảng điều khiển" của Local: không để các trang bị khoá ô lọc theo Local (không còn ô chọn để bỏ) ⇒ Tất cả = Local
            card.PerformOpen();
            Assert.Equal(SiteSelection.All, form.Scope.Current);
            var devices = Assert.Single(form.Pages.OfType<DevicesPage>());
            devices.Poll();
            Assert.False(devices.SiteFilterLocked);
            Assert.Equal(demo.Services.Devices.GetDevices().Count(d => !d.Deleted), devices.VisibleDeviceCount);

            // Bản đồ: nhóm bản đồ không gắn site mang tên Local thay "(Chung)"
            var map = Assert.Single(form.Pages.OfType<MapPage>());
            map.Poll();
            Assert.Equal([SitePicker.LocalText], map.TreePanel.Tree.Nodes.Cast<TreeNode>().Select(n => n.Text));
            Menu(form).PerformClick(PageCatalog.Map);
            Save(form, $"local-only-{language}-map");

            // Thêm site thứ hai ⇒ ô chọn hiện lại, bản đồ chung lại là "(Chung)"
            Assert.True(Task.Run(() => demo.Services.Devices.CreateSiteAsync("Chi nhánh mới", string.Empty, Admin, default)).GetAwaiter().GetResult().Succeeded);
            form.RefreshNow();
            Assert.True(form.SitePickerShown);
            map.Poll();
            Assert.Equal(UiText.Get("Map_SiteCommon"), map.TreePanel.Tree.Nodes[0].Text);
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Theory]
    [InlineData(116, 111)]
    [InlineData(1116, 1111)]
    public void Site_card_ratio_is_never_cut(int total, int connected) => Sta.Run(() =>
    {
        // Lỗi thấy khi thử server chỉ có Local: từ 100 thiết bị, tỉ lệ thành "111 / 1…"
        UiText.SetCulture(UiText.English);
        try
        {
            var counts = new ConnectionCounts(total, connected, total - connected, 0, 0);
            using var card = new SiteCard(new SiteSummary(SiteSelection.Local, "Local ★", "This server", counts, counts, 5, 24, 0));
            card.Size = card.LogicalToDeviceUnits(new Size(300, SiteCard.LogicalHeight));
            card.PerformLayout();
            foreach (Control child in card.Controls)
            {
                child.PerformLayout();
            }

            AssertRatiosFit(card);
            foreach (var label in All(card).OfType<Label>().Where(l => l.Name.StartsWith("metric_", StringComparison.Ordinal)))
            {
                Assert.True(label.GetPreferredSize(Size.Empty).Width <= label.Width, $"Số '{label.Text}' bị cắt.");
            }
        }
        finally
        {
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    private static void AssertRatiosFit(SiteCard card)
    {
        var ratios = All(card).OfType<Label>().Where(l => l.Name == "ratio").ToList();
        Assert.Equal(2, ratios.Count);
        foreach (var ratio in ratios)
        {
            var cell = ratio.Parent!;
            Assert.True(cell.ClientRectangle.Contains(ratio.Bounds), $"Tỉ lệ '{ratio.Text}' tràn ô: {ratio.Bounds} / {cell.ClientRectangle}.");
            Assert.True(ratio.GetPreferredSize(Size.Empty).Width <= ratio.Width, $"Tỉ lệ '{ratio.Text}' bị cắt.");
        }
    }

    /// <summary>Đưa mọi thiết bị / camera / bản đồ về Local rồi xoá các site khác (luồng nền: không chặn luồng giao diện).</summary>
    private static void MakeLocalOnly(UiServices s) => Task.Run(async () =>
    {
        var devices = s.Devices.GetDevices().Where(d => !d.Deleted && d.Settings.SiteId is not null).Select(d => d.Id).ToList();
        Assert.True((await s.Devices.UpdateManyAsync(devices, new DevicePatch(new SiteChange(null)), Admin, default)).Succeeded);
        var deleted = s.Devices.GetDevices().Where(d => d.Deleted && d.Settings.SiteId is not null).Select(d => d.Id).ToList();
        if (deleted.Count > 0)
        {
            await s.Devices.RestoreAsync(deleted, Admin, default);
            Assert.True((await s.Devices.UpdateManyAsync(deleted, new DevicePatch(new SiteChange(null)), Admin, default)).Succeeded);
            await s.Devices.DeleteAsync(deleted, Admin, default);
        }

        var cameras = s.Cameras.GetCameras().Where(c => c.Settings.SiteId is not null).Select(c => c.Id).ToList();
        if (cameras.Count > 0)
        {
            Assert.True((await s.Cameras.UpdateCamerasAsync(cameras, new CameraPatch(new CameraSiteChange(null)), Admin, default)).Succeeded);
        }

        // Mục Site trên bản đồ GIS (GIS-04) cũng giữ site: gỡ ra trước khi xoá site
        foreach (var map in s.Maps.State.Maps.Values.Where(m => m.Settings.SiteId is not null || m.Settings.Items.Any(i => i.Object.Kind == MapObjectKind.Site)).ToList())
        {
            var settings = map.Settings with { SiteId = null, Items = [.. map.Settings.Items.Where(i => i.Object.Kind != MapObjectKind.Site)] };
            Assert.True((await s.Maps.SaveAsync(map.Id, map.Revision, settings, MapImageChange.Keep, Admin, default)).Succeeded);
        }

        foreach (var site in s.Devices.GetSites().ToList())
        {
            Assert.True((await s.Devices.DeleteSiteAsync(site.Id, Admin, default)).Succeeded);
        }

        Assert.Empty(s.Devices.GetSites());
    }).GetAwaiter().GetResult();

    private static PreviewMainForm Open(UiServices services)
    {
        var form = new PreviewMainForm(services)
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(1280, 800),
        };
        form.Show();
        return form;
    }

    private static NavMenu Menu(Form form) => (NavMenu)All(form).Single(c => c.Name == "navMenu");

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
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }
}
