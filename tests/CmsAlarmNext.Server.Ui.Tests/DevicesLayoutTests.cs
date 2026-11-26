using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DevicesLayoutTests
{
    [Theory]
    [InlineData(1280, "vi")]
    [InlineData(1024, "vi")]
    [InlineData(1920, "en")]
    [InlineData(1024, "en")]
    public void Filters_and_grouped_channels_fit_in_both_languages(int width, string language)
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
                tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.Devices];
                var page = Assert.Single(form.Pages.OfType<DevicesPage>());
                page.DeviceGrid.Rows[0].Selected = true;
                var filters = Assert.Single(Descendants(page), c => c.Name == "deviceFilters");
                foreach (Control field in filters.Controls)
                {
                    Assert.True(filters.ClientRectangle.Contains(field.Bounds), $"Bộ lọc tràn: {field.Bounds}, khung {filters.ClientRectangle}");
                }
                var groups = Descendants(page).OfType<FlowLayoutPanel>().Where(c => c.Name.StartsWith("detailDigital", StringComparison.Ordinal)).ToArray();
                Assert.Equal(2, groups.Length);
                foreach (var group in groups)
                {
                    var chips = group.Controls.OfType<StatusChip>().ToArray();
                    Assert.Equal(6, chips.Length);
                    Assert.Single(chips.Select(c => c.Width).Distinct());
                    Assert.All(chips, c => Assert.True(c.Visible && c.Height >= c.Font.Height, $"Ô kênh không thấy được: '{c.Text}' cao {c.Height}"));
                    Assert.True(chips[0].Width >= chips[0].LogicalToDeviceUnits(220), $"Ô kênh hẹp hơn 220 px: {chips[0].Width}");
                    foreach (var chip in chips)
                    {
                        Assert.True(group.ClientRectangle.Contains(chip.Bounds), $"Kênh tràn nhóm: {chip.Text}");
                    }
                }
                Assert.True(page.DeviceGrid.Height > 100, "Khung kênh hoặc bộ lọc chiếm hết chiều cao bảng.");
                var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    using var bitmap = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    bitmap.Save(Path.Combine(directory, $"devices-{language}-{width}.png"), ImageFormat.Png);
                }
            }
            finally
            {
                form.Close();
                UiText.SetCulture(UiText.Vietnamese);
            }
        });
    }

    /// <summary>D1 (Claude kiểm 2026-11-25): mỗi lần đổi thiết bị bỏ sót nhóm DO và tooltip giữ chip cũ ⇒ rò 8 cửa sổ con, GC không dọn được.</summary>
    [Fact]
    public void Changing_the_device_many_times_keeps_no_old_channel_controls() => Sta.Run(() =>
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        using var form = OpenDevices(demo, new Size(1280, 900), out var page);
        try
        {
            for (var i = 0; i < 6; i++)
            {
                Pick(page, i % 2);
            }

            var before = UserObjects();
            var old = ChannelChipsOf(page);
            for (var i = 0; i < 40; i++)
            {
                Pick(page, i % 2);
            }

            Assert.InRange(UserObjects() - before, int.MinValue, 30);
            Assert.NotEmpty(old);
            Assert.All(old, chip => Assert.False(chip.IsAlive, "Chip kênh cũ còn bị giữ tham chiếu"));
        }
        finally
        {
            form.Close();
        }
    });

    /// <summary>D2: tên dài vẫn thấy mức tín hiệu (không chỉ màu chấm); các ô trong nhóm bằng nhau, không tràn, kể cả sau khi đổi tên hay đổi cỡ cửa sổ.</summary>
    [Theory]
    [InlineData(1280)]
    [InlineData(1024)]
    public void Long_channel_names_never_hide_the_level(int width) => Sta.Run(() =>
    {
        const string longName = "Cửa cuốn kho nguyên liệu số 2 phía Đông";
        var veryLong = string.Join(' ', Enumerable.Repeat("Hồng ngoại hàng rào", 15));
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        using var form = OpenDevices(demo, new Size(width, 700), out var page);
        try
        {
            Pick(page, 0);
            var narrow = Groups(page)[0].Controls.OfType<StatusChip>().First().Width;
            var name = (string)page.DeviceGrid.Rows[0].Cells["name"].Value!;
            var device = demo.Services.Devices.GetDevices().First(d => d.Settings.Name == name).Id;
            Assert.True(demo.Services.Devices.UpdateChannelsAsync(
                [new ChannelUpdate(device, ChannelKind.DigitalInput, 0, longName, null), new ChannelUpdate(device, ChannelKind.DigitalOutput, 1, veryLong, null)],
                DeviceStoreCatalogTests.Manager, default).GetAwaiter().GetResult().Succeeded);
            page.Poll();
            Application.DoEvents();
            Check();
            Assert.True(Groups(page)[0].Controls.OfType<StatusChip>().First().Width > narrow);   // đổi tên: cả nhóm giãn theo
            form.ClientSize = new Size(width + 300, 900);
            Application.DoEvents();
            Check();
            form.ClientSize = new Size(width, 700);
            Application.DoEvents();
            Check();
        }
        finally
        {
            form.Close();
        }

        void Check()
        {
            var groups = Groups(page);
            Assert.Equal(2, groups.Count);
            foreach (var group in groups)
            {
                var chips = group.Controls.OfType<StatusChip>().ToList();
                Assert.Equal(6, chips.Count);
                Assert.Single(chips.Select(c => c.Width).Distinct());
                Assert.All(chips, c => Assert.True(c.Visible && c.Height >= c.Font.Height, $"Ô kênh không thấy được: '{c.Text}' cao {c.Height}"));
                foreach (var chip in chips)
                {
                    Assert.True(group.ClientRectangle.Contains(chip.Bounds), $"Kênh tràn nhóm: {chip.Text}");
                    Assert.EndsWith("· " + UiText.Get("Dev_Level0"), chip.Text, StringComparison.Ordinal);
                    using var probe = new StatusChip { Font = chip.Font, DotColor = chip.DotColor };
                    probe.SetText(chip.Text);
                    Assert.True(chip.Width >= probe.Width, $"Ô {chip.Width} px cắt chữ '{chip.Text}' ({probe.Width} px)");
                    Assert.True(chip.Width >= chip.LogicalToDeviceUnits(220), $"Ô hẹp hơn 220 px: {chip.Width}");
                    if (!chip.Text.Contains('\u2026', StringComparison.Ordinal))
                    {
                        // Bề rộng đã tính sẵn cho mức dài nhất: kênh mất tín hiệu ("Chưa rõ") không làm ô giãn hay cắt chữ
                        probe.SetText(chip.Text.Replace(UiText.Get("Dev_Level0"), UiText.Get("DevState_Unknown"), StringComparison.Ordinal));
                        Assert.True(chip.Width >= probe.Width, $"Ô {chip.Width} px không đủ cho '{probe.Text}' ({probe.Width} px)");
                    }
                }
            }

            Assert.Contains(groups[0].Controls.OfType<StatusChip>(), c => c.Text.Contains(longName, StringComparison.Ordinal));
            Assert.Contains(groups[1].Controls.OfType<StatusChip>(), c => c.Text.Contains("\u2026", StringComparison.Ordinal));
        }
    });

    private static PreviewMainForm OpenDevices(DemoEnvironment demo, Size size, out DevicesPage page)
    {
        var form = new PreviewMainForm(demo.Services)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-20000, -20000),
            ShowInTaskbar = false,
            ClientSize = size,
        };
        form.Show();
        UiText.SetCulture(UiText.Vietnamese);
        form.Localize();
        var tabs = Assert.Single(Descendants(form).OfType<TabControl>(), c => c.Name == "tabControl");
        tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.Devices];
        page = Assert.Single(form.Pages.OfType<DevicesPage>());
        return form;
    }

    private static void Pick(DevicesPage page, int row)
    {
        page.DeviceGrid.ClearSelection();
        page.DeviceGrid.Rows[row].Selected = true;
        Application.DoEvents();
    }

    private static List<FlowLayoutPanel> Groups(DevicesPage page) =>
        [.. Descendants(page).OfType<FlowLayoutPanel>().Where(c => c.Name.StartsWith("detailDigital", StringComparison.Ordinal)).OrderBy(c => c.Top)];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> ChannelChipsOf(DevicesPage page) =>
        [.. Groups(page).SelectMany(g => g.Controls.OfType<StatusChip>()).Select(c => new WeakReference(c))];

    private static int UserObjects()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Application.DoEvents();
        }

        return GetGuiResources(Process.GetCurrentProcess().Handle, 1);
    }

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(nint process, int flags);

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
