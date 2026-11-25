using System.Drawing.Imaging;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class CamerasLayoutTests
{
    [Theory]
    [InlineData(1280, "vi")]
    [InlineData(1024, "vi")]
    [InlineData(1920, "en")]
    [InlineData(1024, "en")]
    public void Commands_filters_and_metadata_fit_in_both_languages(int width, string language)
    {
        // Chỉ dữ liệu mẫu trong bộ nhớ, không mở host / thiết bị / CSDL.
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            using var form = new PreviewMainForm(demo.Services)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-20000, -20000),
                ShowInTaskbar = false,
                ClientSize = new Size(width, width == 1024 ? 680 : 900),
            };
            try
            {
                form.Show();
                UiText.SetCulture(UiText.FromLanguageCode(language));
                form.Localize();
                var tabs = Assert.Single(Descendants(form).OfType<TabControl>(), c => c.Name == "tabControl");
                tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.Cameras];
                var page = Assert.Single(form.Pages.OfType<CamerasPage>());
                page.Grid.Rows[0].Selected = true;
                var filters = Assert.Single(Descendants(page), c => c.Name == "cameraFilters");
                foreach (Control field in filters.Controls)
                {
                    Assert.True(filters.ClientRectangle.Contains(field.Bounds), $"Bộ lọc tràn: {field.Bounds}, khung {filters.ClientRectangle}");
                }
                var commands = Assert.Single(Descendants(page), c => c.Name == "cameraCommands");
                foreach (var button in commands.Controls.OfType<Button>())
                {
                    Assert.True(commands.ClientRectangle.Contains(button.Bounds), $"Nút bị tràn: {button.Text}");
                    Assert.True(button.Width >= button.GetPreferredSize(Size.Empty).Width, $"Nút bị cắt chữ: {button.Text}");
                }
                for (var i = 0; i < page.Grid.RowCount; i++)
                {
                    Assert.False(string.IsNullOrWhiteSpace(page.Grid.Rows[i].Cells["channel"].Value?.ToString()));
                    Assert.False(string.IsNullOrWhiteSpace(page.Grid.Rows[i].Cells["codec"].Value?.ToString()));
                }
                var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    using var bitmap = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    bitmap.Save(Path.Combine(directory, $"cameras-{language}-{width}.png"), ImageFormat.Png);
                }
            }
            finally
            {
                form.Close();
                UiText.SetCulture(UiText.Vietnamese);
            }
        });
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

    private sealed class PreviewMainForm(Ui.Data.UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }
}
