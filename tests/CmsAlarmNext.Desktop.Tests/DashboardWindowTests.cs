using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.Desktop.Views.Dashboard;
using CmsAlarmNext.Desktop.Views.Operator;
using Microsoft.Extensions.Logging.Abstractions;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>
/// TQ-01: cửa sổ Tổng quan dựng được từ XAML thật (theme, resx), hiện đúng số. TQ-01b: cùng nội dung <see cref="DashboardView"/> trong tab giữa
/// màn trực ban, hẹp ⇒ bố cục gọn. Không hiện cửa sổ lên màn hình — lấy phần nội dung ra vẽ riêng. Ảnh harness VI / EN: đặt <c>CMS_UI_PREVIEW_DIR</c>.
/// </summary>
public class DashboardWindowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Renders_sample_world_in_both_languages()
    {
        AppThread.Run(() =>
        {
            var localizer = AppThread.Localizer;
            var original = localizer.Language;
            using var vm = new DashboardViewModel(localizer, new FixedTime(Now.AddSeconds(5)));
            vm.Update(SampleWorld.Create(Now));
            try
            {
                foreach (var language in new[] { Languages.Vietnamese, Languages.English })
                {
                    localizer.SetLanguage(language);
                    var root = Build(vm);

                    var texts = Texts(root).ToList();
                    Assert.Contains("17", texts);
                    Assert.Contains("8 / 12", texts);
                    Assert.Contains("1:06:05", texts);
                    Assert.Contains(localizer["Dashboard_Tile_Alarms"], texts);
                    Assert.DoesNotContain(texts, t => t.StartsWith("Dashboard_", StringComparison.Ordinal));

                    var pixels = Render(root, "dashboard-" + language);

                    // Ô "Báo động đang mở" có số đỏ (#EF5350) — màu kèm chữ, không chỉ màu.
                    Assert.True(pixels.Count(new Int32Rect(0, 40, 640, 140), System.Drawing.Color.FromArgb(0xEF, 0x53, 0x50)) > 50);
                }
            }
            finally
            {
                localizer.SetLanguage(original);
            }
        });
    }

    [Fact]
    public void Without_data_shows_dash()
    {
        AppThread.Run(() =>
        {
            using var vm = new DashboardViewModel(AppThread.Localizer, new FixedTime(Now));
            vm.SetUnavailable("Operator_Error_NotSupported");

            var root = Build(vm);
            var texts = Texts(root).ToList();

            // 6 ô số + mốc "cập nhật"
            Assert.Equal(7, texts.Count(t => t == DashboardViewModel.NoValue));
            Assert.Contains(AppThread.Localizer["Operator_Error_NotSupported"], texts);
            Render(root, "dashboard-unavailable");
        });
    }

    [Fact]
    public void View_switches_to_compact_layout_when_narrow()
    {
        AppThread.Run(() =>
        {
            using var vm = new DashboardViewModel(AppThread.Localizer, new FixedTime(Now.AddSeconds(5)));
            vm.Update(SampleWorld.Create(Now));
            var view = new DashboardView { DataContext = vm };

            Layout(view, 1280, 760);
            Assert.False(view.IsCompact);
            Assert.Equal(1, TilesPanel(view).Rows);

            Layout(view, 700, 760);
            Assert.True(view.IsCompact);
            Assert.Equal((2, 3), (TilesPanel(view).Rows, TilesPanel(view).Columns));
            Assert.Contains("1:06:05", Texts(view));
            Render(view, "dashboard-compact");
        });
    }

    [Fact]
    public void Operator_center_tab_shows_the_shared_dashboard()
    {
        AppThread.Run(() =>
        {
            var localizer = AppThread.Localizer;
            var time = new FixedTime(Now.AddSeconds(5));
            using var vm = new OperatorViewModel(
                new SampleMonitorFeed(time),
                localizer,
                new UserSession("trucban1", "trucban1"),
                new OperatorMapViewModel(new UnsupportedMapApi(), new MemoryPreferences(), localizer, time, NullLogger<OperatorMapViewModel>.Instance),
                NullLogger<OperatorViewModel>.Instance,
                time: time);
            AppThread.Wait(vm.LoadAsync(CancellationToken.None));
            vm.CenterTab = CenterTab.Dashboard;

            // Màn trực ban 1400 px: vùng giữa hẹp (≈ 680 px) ⇒ Tổng quan bố cục gọn
            var view = new OperatorView { DataContext = vm };
            Layout(view, 1400, 800);
            var dashboard = Descendants<DashboardView>(view).Single();

            Assert.Same(vm.Dashboard, dashboard.DataContext);
            Assert.True(dashboard.IsCompact);
            Assert.True(dashboard.ActualWidth is > 0 and < DashboardView.CompactWidth);
            Assert.Contains(localizer["Dashboard_Tile_Alarms"], Texts(dashboard));
            Assert.Contains("8 / 12", Texts(dashboard));
            Render(view, "dashboard-operator-tab");
        });
    }

    /// <summary>Tạo cửa sổ (không Show), lấy nội dung ra, gắn tài nguyên + DataContext, bố cục 1280×760.</summary>
    private static FrameworkElement Build(DashboardViewModel vm)
    {
        var window = new DashboardWindow(vm);
        var root = (FrameworkElement)window.Content;
        window.Content = null;
        root.Resources.MergedDictionaries.Add(window.Resources);
        root.DataContext = vm;
        root.Width = 1280;
        root.Height = 760;
        root.Measure(new Size(1280, 760));
        root.Arrange(new Rect(0, 0, 1280, 760));
        root.UpdateLayout();
        AppThread.DoEvents();
        window.Close();
        return root;
    }

    /// <summary>Không mở cửa sổ: đặt cỡ cố định rồi tự đo / xếp (SizeChanged chạy ⇒ <see cref="DashboardView.IsCompact"/> cập nhật).</summary>
    private static void Layout(FrameworkElement view, double width, double height)
    {
        view.Width = width;
        view.Height = height;
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        AppThread.DoEvents();
    }

    /// <summary>Lưới ô số = UniformGrid duy nhất của trang Tổng quan.</summary>
    private static UniformGrid TilesPanel(DashboardView view) => Descendants<UniformGrid>(view).Single();

    private static IEnumerable<T> Descendants<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static Pixels Render(FrameworkElement root, string name)
    {
        var bounds = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(root.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.Black, null, bounds);
            context.DrawRectangle(new VisualBrush(root), null, bounds);
        }

        var pixels = Pixels.Render(visual, (int)bounds.Width, (int)bounds.Height);
        pixels.SaveIfRequested(name);
        return pixels;
    }

    private static IEnumerable<string> Texts(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is TextBlock { Text: { Length: > 0 } text })
            {
                yield return text;
            }

            foreach (var nested in Texts(child))
            {
                yield return nested;
            }
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
