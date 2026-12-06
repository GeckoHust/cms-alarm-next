using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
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

    private static void Layout(FrameworkElement view)
    {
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
