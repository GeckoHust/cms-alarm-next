using System.Drawing.Imaging;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class OverviewLayoutTests
{
    [Theory]
    [InlineData(1280, "vi")]
    [InlineData(1024, "vi")]
    [InlineData(1280, "en")]
    [InlineData(1024, "en")]
    public void Overview_keeps_card_text_visible_and_machine_details_expandable(int width, string language)
    {
        // Chỉ dựng giao diện với dữ liệu trong bộ nhớ; không khởi động host hoặc kết nối thiết bị / CSDL.
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            // Tên nguồn dài để kiểm dải trạng thái; các dịch vụ vẫn hoàn toàn là dữ liệu mẫu.
            var services = demo.Services with { DeviceSourceName = "cmsnext-preview-long-source", DeviceSourceWritable = true };
            using var form = new PreviewMainForm(services)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-20000, -20000),
                ShowInTaskbar = false,
                ClientSize = new Size(width, width == 1024 ? 680 : 800),
            };
            try
            {
                form.Show();
                UiText.SetCulture(UiText.FromLanguageCode(language));
                form.Localize();
                var page = Assert.Single(form.Pages.OfType<OverviewPage>());
                page.OnStatusSnapshot(demo.Services.Status.GetSnapshot());
                var cards = Descendants(page).OfType<InfoCard>().ToArray();
                Assert.Equal(8, cards.Length);
                Assert.Equal(7, cards.Count(c => c.Visible));
                var machine = Assert.Single(cards, c => !c.Visible);
                AssertCardTextFits(cards);

                var headerLeft = Assert.Single(Descendants(form), c => c.Name == "headerLeft");
                var headerRight = Assert.Single(Descendants(form), c => c.Name == "headerRight");
                Assert.False(headerLeft.Bounds.IntersectsWith(headerRight.Bounds), "Hai nhóm trên thanh trạng thái chồng nhau.");
                Assert.DoesNotContain(Descendants(headerLeft), c => c is Button);
                var areaStrip = Assert.Single(Descendants(page), c => c.Name == "areaStatusStrip");
                foreach (Control child in areaStrip.Controls)
                {
                    Assert.True(areaStrip.ClientRectangle.Contains(child.Bounds), $"Chữ hoặc nút khu vực bị tràn: {child.Text}");
                }
                SavePreview(form, $"mainform-{language}-{width}");

                var toggle = Assert.Single(Descendants(page).OfType<Button>(), c => c.Name == "machineToggle");
                toggle.PerformClick();
                Assert.All(cards, c => Assert.True(c.Visible));
                AssertCardTextFits(cards);
                page.ScrollControlIntoView(machine);
                SavePreview(form, $"mainform-{language}-{width}-expanded");
                toggle.PerformClick();
                Assert.Equal(7, cards.Count(c => c.Visible));
                page.AutoScrollPosition = Point.Empty;
                var manageAreas = Assert.Single(Descendants(page).OfType<Button>(), c => c.Name == "manageAreasButton");
                manageAreas.PerformClick();
                var tabs = Assert.Single(Descendants(form).OfType<TabControl>(), c => c.Name == "tabControl");
                Assert.Equal("tab_" + PageCatalog.Map, tabs.SelectedTab?.Name);
            }
            finally
            {
                form.Close();
                UiText.SetCulture(UiText.Vietnamese);
            }
        });
    }

    /// <summary>M1 (Claude kiểm 2026-11-25): nhãn ngắn phải hiện đủ; nhãn nguồn dài thì cắt ở 240 px, nội dung đầy đủ ở tooltip.</summary>
    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Sample_data_badge_is_not_cut(string language) => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        foreach (var (services, cut) in new[] { (demo.Services, false), (demo.Services with { DeviceSourceName = "cmsnext-preview-long-source", DeviceSourceWritable = true }, true) })
        {
            using var form = new PreviewMainForm(services) { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(1280, 800) };
            try
            {
                form.Show();
                UiText.SetCulture(UiText.FromLanguageCode(language));
                form.Localize();
                var badge = (Label)Assert.Single(Descendants(form), c => c.Name == "demoBadgeLabel");
                Assert.Equal(cut, badge.Width < badge.GetPreferredSize(Size.Empty).Width);
                Assert.True(badge.Width <= badge.LogicalToDeviceUnits(240));
            }
            finally
            {
                form.Close();
                UiText.SetCulture(UiText.Vietnamese);
            }
        }
    });

    private static void AssertCardTextFits(IEnumerable<InfoCard> cards)
    {
        foreach (var card in cards.Where(c => c.Visible))
        {
            foreach (var label in Descendants(card).OfType<Label>().Where(l => l.Visible))
            {
                var bounds = card.RectangleToClient(label.RectangleToScreen(label.ClientRectangle));
                Assert.True(card.ClientRectangle.Contains(bounds), $"Chữ '{label.Text}' tràn thẻ: {bounds}, thẻ {card.ClientRectangle}.");
            }
        }
    }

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

    private sealed class PreviewMainForm(Ui.Data.UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Cho test đóng hẳn cửa sổ mẫu và giải phóng timer / sự kiện thay vì ẩn xuống khay.
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }
}
