using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.Desktop.Views.Operator;
using CmsAlarmNext.MapView;
using Microsoft.Extensions.Logging.Abstractions;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>
/// Tab Bản đồ trực ban (TB-10) với dữ liệu mẫu: view nối ViewModel với control vẽ — cảnh, ảnh nền giải mã, nhảy báo động. Chạy trên một luồng giao diện có
/// <see cref="Application"/> và tài nguyên như app thật (XAML dùng <c>StaticResource</c>).
/// </summary>
public class OperatorMapViewTests
{
    [Fact]
    public void Shows_the_sample_map_with_its_background_and_jumps_on_a_test_alarm()
    {
        AppThread.Run(() =>
        {
            var preferences = new MemoryPreferences();
            using var vm = new OperatorMapViewModel(new SampleMapApi(TimeProvider.System, TimeSpan.Zero), preferences, AppThread.Localizer, TimeProvider.System,
                NullLogger<OperatorMapViewModel>.Instance);
            AppThread.Wait(vm.RefreshAsync(CancellationToken.None));

            // Không mở cửa sổ (không hiện gì lên màn hình máy chủ dự án): tự đo / xếp như trong cửa sổ
            var view = new OperatorMapView { DataContext = vm };
            Layout(view);
            AppThread.Until(() => !view.IsDecoding && view.BackgroundImage is not null);

            Assert.Equal(SampleMaps.Overview, vm.Current?.Id);
            Assert.Same(vm.Scene, view.Canvas.Scene);
            Assert.Equal(1600, view.BackgroundImage!.PixelWidth);
            Assert.True(view.Canvas.ActualWidth > 0);
            Save(view, "tb10-overview");

            // Đầu vào chỉ có trên "Kho 1" ⇒ tự chuyển sang Kho 1, đưa đầu vào vào giữa
            var motion = new SceneKey(SceneItemKind.Input, SampleWorld.DeviceId(2), 2);
            AppThread.Wait(vm.TestAlarmAsync(motion));
            AppThread.Until(() => !view.IsDecoding && vm.ImageStatus == MapImageStatus.Ready && view.BackgroundImage is not null);
            Layout(view);

            Assert.Equal(SampleMaps.Store1, vm.Current?.Id);
            Assert.Equal(SceneState.Alarm, view.Canvas.Scene.Items.Single(i => i.Key == motion).State);
            Assert.False(view.CenterPending);   // đã đưa mục vào giữa (sau khi giải mã xong ảnh nền)
            Assert.Null(preferences.Current.LastMapId);
            Save(view, "tb10-jump-store1");
        });
    }

    [Fact]
    public void Geo_map_shows_sites_jumps_to_an_alarm_and_reports_a_failing_background()
    {
        AppThread.Run(() =>
        {
            using var vm = new OperatorMapViewModel(new SampleMapApi(TimeProvider.System, TimeSpan.Zero), new MemoryPreferences(), AppThread.Localizer, TimeProvider.System,
                NullLogger<OperatorMapViewModel>.Instance);
            AppThread.Wait(vm.RefreshAsync(CancellationToken.None));
            var view = new OperatorMapView { DataContext = vm };
            Layout(view);
            vm.Open(SampleMaps.Nationwide);
            Layout(view);

            Assert.True(vm.IsGeo);
            Assert.Equal(Visibility.Visible, view.GeoHost.Visibility);
            Assert.Equal(Visibility.Collapsed, view.MapHost.Visibility);
            Assert.Same(vm.Scene, view.Geo.Scene);
            Assert.True(view.Geo.ActualWidth > 0);
            Assert.NotEmpty(view.Geo.ClusterMarks);
            Save(view, "gis05-nationwide");

            // Đầu vào chỉ có trên GIS: báo động ⇒ phóng tới đó (≥ zoom 16), không còn trong cụm
            var panic = ClientSceneBuilder.ToKey(SampleMaps.TellerPanic);
            AppThread.Wait(vm.TestAlarmAsync(panic));
            Layout(view);
            Assert.Equal(SampleMaps.Nationwide, vm.Current?.Id);
            Assert.False(view.CenterPending);
            Assert.True(view.Geo.Viewport.Zoom >= Maps.GeoMapView.AlarmZoom);
            Assert.Equal(SceneState.Alarm, view.Geo.Scene.Items.Single(i => i.Key == panic).State);
            var at = view.Geo.SceneLayout.Find(panic)!.Center;
            Assert.InRange(at.X, (view.Geo.ActualWidth / 2) - 40, (view.Geo.ActualWidth / 2) + 40);
            Assert.InRange(at.Y, (view.Geo.ActualHeight / 2) - 40, (view.Geo.ActualHeight / 2) + 40);
            Save(view, "gis05-jump");

            // Map Server không tới được: dải báo, điểm vẫn hiện
            view.Geo.SetTileSource("http://127.0.0.1:9", Maps.GeoTileStyle.Dark, SampleMaps.Attribution);
            for (var i = 0; i < CmsAlarmNext.MapView.TileHealth.FailureThreshold; i++)
            {
                view.Geo.Health.ReportFailure();
            }

            AppThread.Until(() => view.TileBanner.Visibility == Visibility.Visible);
            Assert.Contains("http://127.0.0.1:9", view.TileBannerText.Text, StringComparison.Ordinal);
            Save(view, "gis05-tiles-failed");
            view.Geo.SetTileSource(null, Maps.GeoTileStyle.Dark, null);
            AppThread.Until(() => view.TileBanner.Visibility == Visibility.Collapsed);

            // Bấm đúp mục Site: site có mặt bằng ⇒ mở; không có ⇒ báo
            vm.OpenItem(ClientSceneBuilder.ToKey(MapObjectRef.Site(SampleWorld.MyDinh.Value)));
            Assert.True(vm.HasNotice);
            vm.OpenItem(ClientSceneBuilder.ToKey(MapObjectRef.Site(SampleWorld.LongBien.Value)));
            Assert.Equal(SampleMaps.Overview, vm.Current?.Id);
            Layout(view);
            Assert.Equal(Visibility.Visible, view.MapHost.Visibility);
        });
    }

    private static void Layout(FrameworkElement view)
    {
        // Cỡ cố định: không có cửa sổ cha, lần bố cục lại sau (vd GMap đổi zoom) sẽ co view về cỡ nội dung
        view.Width = 1100;
        view.Height = 650;
        view.Measure(new Size(1100, 650));
        view.Arrange(new Rect(0, 0, 1100, 650));
        view.UpdateLayout();
        AppThread.DoEvents();
    }

    // Ảnh harness: nền tối của app phía sau (control không có cửa sổ thì nền trong suốt, chữ sáng khó đọc)
    private static void Save(FrameworkElement view, string name)
    {
        Layout(view);
        var bounds = new Rect(0, 0, view.ActualWidth, view.ActualHeight);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(view.TryFindResource("ApplicationBackgroundBrush") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Black, null, bounds);
            context.DrawRectangle(new System.Windows.Media.VisualBrush(view), null, bounds);
        }

        Pixels.Render(visual, (int)bounds.Width, (int)bounds.Height).SaveIfRequested(name);
    }
}

/// <summary>Một luồng STA sống suốt lượt test, có <see cref="Application"/> nạp theme WPF-UI + <c>AppTheme.xaml</c> + bộ chữ thật (resx) như app.</summary>
internal static class AppThread
{
    private static readonly Lazy<(Dispatcher Dispatcher, ILocalizer Localizer)> Ui = new(Start);

    public static ILocalizer Localizer => Ui.Value.Localizer;

    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        Ui.Value.Dispatcher.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        failure?.Throw();
    }

    /// <summary>Chờ một Task trên luồng giao diện mà vẫn chạy Dispatcher (phần sau await quay về luồng này).</summary>
    public static void Wait(Task task)
    {
        Until(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    public static void Until(Func<bool> condition, int timeoutMs = 10_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > deadline)
            {
                throw new TimeoutException("Hết giờ chờ giao diện");
            }

            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }

    public static void DoEvents() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static (Dispatcher, ILocalizer) Start()
    {
        (Dispatcher, ILocalizer)? result = null;
        ExceptionDispatchInfo? failure = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try
            {
                // Bộ đệm ô GIS của test: thư mục tạm (không đụng bộ đệm của app trên máy)
                Maps.GeoMapView.CacheFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cms-alarm-next-tests", "MapCache");
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Dark });
                app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/CmsAlarmNext.Desktop;component/Themes/AppTheme.xaml", UriKind.Absolute),
                });
                var localizer = new Services.ResxLocalizer();
                app.Resources["Loc"] = localizer;
                result = (Dispatcher.CurrentDispatcher, localizer);
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                ready.Set();
            }

            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        ready.Wait();
        failure?.Throw();
        return result!.Value;
    }
}

/// <summary>Tuỳ chọn trong bộ nhớ (không đụng <c>desktop.json</c> của máy).</summary>
internal sealed class MemoryPreferences : IPreferences
{
    public ClientPreferences Current { get; private set; } = ClientPreferences.Default;

    public void Update(Func<ClientPreferences, ClientPreferences> change) => Current = change(Current);
}
