using System.Drawing.Imaging;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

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
                // GD-05c: phần máy chủ còn Dịch vụ, CSDL, Tài nguyên + Thông tin máy (thu gọn)
                Assert.Equal(4, cards.Length);
                Assert.Equal(3, cards.Count(c => c.Visible));
                var machine = Assert.Single(cards, c => !c.Visible);
                AssertCardTextFits(cards);
                AssertTilesAndSiteCardsFit(page);

                var headerLeft = Assert.Single(Descendants(form), c => c.Name == "headerLeft");
                var headerRight = Assert.Single(Descendants(form), c => c.Name == "headerRight");
                Assert.False(headerLeft.Bounds.IntersectsWith(headerRight.Bounds), "Hai nhóm trên thanh trạng thái chồng nhau.");
                Assert.DoesNotContain(Descendants(headerLeft), c => c is Button);
                SavePreview(form, $"mainform-{language}-{width}");

                var toggle = Assert.Single(Descendants(page).OfType<Button>(), c => c.Name == "machineToggle");
                toggle.PerformClick();
                Assert.All(cards, c => Assert.True(c.Visible));
                AssertCardTextFits(cards);
                page.ScrollControlIntoView(machine);
                SavePreview(form, $"mainform-{language}-{width}-expanded");
                toggle.PerformClick();
                Assert.Equal(3, cards.Count(c => c.Visible));
                page.AutoScrollPosition = Point.Empty;

                // Nút "Mở bảng điều khiển" của thẻ site đầu: đặt site đang làm việc (ô chọn trên dải trạng thái theo) rồi mở trang của site
                var site = services.Devices.GetSites()[0];
                // Thẻ 0 là Local (GD-05f); thẻ 1 là site đầu
                var open = Assert.Single(Descendants(page.SiteCards[1]).OfType<Button>(), c => c.Name == "openSiteButton");
                open.PerformClick();
                var tabs = Assert.Single(Descendants(form).OfType<TabControl>(), c => c.Name == "tabControl");
                Assert.Equal("tab_" + OverviewPage.SiteHomePage, tabs.SelectedTab?.Name);
                Assert.Equal(SiteSelection.Of(site.Id), form.Scope.Current);
                Assert.Equal(site.Name, Assert.Single(Descendants(form).OfType<ComboBox>(), c => c.Name == "siteCombo").SelectedItem?.ToString());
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

    /// <summary>GD-05c: chữ ô số và thẻ site không tràn; thẻ site không chồng nhau và nằm trong bề ngang trang.</summary>
    private static void AssertTilesAndSiteCardsFit(OverviewPage page)
    {
        foreach (var tile in Descendants(page).OfType<StatTile>())
        {
            foreach (var label in Descendants(tile).OfType<Label>())
            {
                // Nhãn ô số được xuống dòng (cửa sổ 1024 px): đo theo bề ngang thật
                var needed = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue), TextFormatFlags.WordBreak);
                Assert.True(needed.Height <= label.Height && needed.Width <= label.Width, $"Chữ ô số bị cắt: '{label.Text}' ({label.Size}, cần {needed}).");
            }
        }

        var cards = page.SiteCards;
        Assert.NotEmpty(cards);
        var panel = cards[0].Parent!;
        for (var i = 0; i < cards.Count; i++)
        {
            Assert.True(panel.ClientRectangle.Contains(cards[i].Bounds), $"Thẻ site '{cards[i].Summary.Name}' tràn khung: {cards[i].Bounds}.");
            for (var j = i + 1; j < cards.Count; j++)
            {
                Assert.False(cards[i].Bounds.IntersectsWith(cards[j].Bounds), $"Thẻ '{cards[i].Summary.Name}' chồng '{cards[j].Summary.Name}'.");
            }

            foreach (var label in Descendants(cards[i]).OfType<Label>().Where(l => l.Visible && (l.Name.StartsWith("metric_", StringComparison.Ordinal) || l.Name == "ratio")))
            {
                Assert.True(label.GetPreferredSize(Size.Empty).Width <= label.Width, $"Số '{label.Text}' của thẻ '{cards[i].Summary.Name}' bị cắt ({label.Width} px).");
            }

            // Số mất kết nối > 0 phải đỏ (MaterialSkin không được tô lại màu chữ)
            if (cards[i].Summary.Devices?.Disconnected > 0)
            {
                Assert.Equal(UiTheme.StatusAlarm, cards[i].MetricColor("devicesLost"));
            }
        }
    }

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
