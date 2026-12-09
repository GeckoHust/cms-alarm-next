using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Operator;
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

    [Fact]
    public void Floating_layout_follows_vmspro_breadcrumb_buttons_zoom_label_hint_and_selection()
    {
        AppThread.Run(() =>
        {
            var preferences = new MemoryPreferences();
            using var vm = new OperatorMapViewModel(new SampleMapApi(TimeProvider.System, TimeSpan.Zero), preferences, AppThread.Localizer, TimeProvider.System,
                NullLogger<OperatorMapViewModel>.Instance);
            AppThread.Wait(vm.RefreshAsync(CancellationToken.None));
            var view = new OperatorMapView { DataContext = vm };
            Layout(view);

            // GIS: gợi ý thao tác hiện khi mở, mức phóng "Zoom: 6", nút vị trí sẽ "vừa mọi mục"
            vm.Open(SampleMaps.Nationwide);
            Layout(view);
            Assert.Equal(Visibility.Visible, view.NavHint.Visibility);
            Assert.Equal(1, view.NavHint.Opacity, 3);   // hiện ngay, chưa mờ
            Assert.Equal(Visibility.Visible, view.LocationButton.Visibility);
            Assert.Equal(Visibility.Collapsed, view.StretchButton.Visibility);
            Assert.Equal(DisplayFormat.Format(AppThread.Localizer, "Map_ZoomLevel", "6"), view.ZoomText.Text);
            Assert.Equal(AppThread.Localizer["Map_LocationFit"], view.LocationButton.ToolTip);
            view.Geo.ZoomIn();
            Assert.Equal(DisplayFormat.Format(AppThread.Localizer, "Map_ZoomLevel", "6.5"), view.ZoomText.Text);
            view.Geo.FitToView();
            view.Geo.ToggleLocation();
            Assert.Equal(AppThread.Localizer["Map_LocationHome"], view.LocationButton.ToolTip);

            // Ctrl + kéo chọn vùng cả khung: ô kết quả hiện, bấm dòng ⇒ bay tới (vòng đỏ)
            vm.ShowSelection(Maps.MapSelection.ItemsIn(view.Geo.BaseLayout, new Rect(0, 0, view.Geo.ActualWidth, view.Geo.ActualHeight)));
            Layout(view);
            Assert.Equal(Visibility.Visible, view.SelectionPanel.Visibility);
            Save(view, "vmc1-gis-selection");
            vm.GoToItemCommand.Execute(vm.SelectedItems[0]);
            Layout(view);
            Assert.Equal(vm.SelectedItems[0].Key, view.Geo.FocusedItem);
            vm.CloseSelectionCommand.Execute(null);
            Save(view, "vmc1-gis-focus");

            // Mặt bằng con: đường dẫn có bản đồ cha bấm được; nút kéo giãn nhớ theo máy; mức phóng theo phần trăm
            vm.Open(SampleMaps.Store1);
            AppThread.Until(() => !view.IsDecoding && vm.ImageStatus == MapImageStatus.Ready && view.BackgroundImage is not null);
            Layout(view);
            Assert.True(vm.Breadcrumb.Count >= 2);
            Assert.Equal(vm.Breadcrumb.Count, view.Crumbs.Items.Count);
            Assert.Equal(Visibility.Visible, view.StretchButton.Visibility);
            Assert.Equal(Visibility.Collapsed, view.NavHint.Visibility);
            Assert.Equal("100%", view.ZoomText.Text);
            Save(view, "vmc1-floor");
            vm.FloorStretch = true;
            Layout(view);
            Assert.True(view.Canvas.Stretch);
            Assert.True(preferences.Current.MapFloorStretch);
            Save(view, "vmc1-floor-stretch");
        });
    }

    [Fact]
    public void Geo_map_cursor_bar_copies_coordinates_find_centers_items_and_machine_tile_settings_apply()
    {
        AppThread.Run(() =>
        {
            var preferences = new MemoryPreferences();
            using var vm = new OperatorMapViewModel(new SampleMapApi(TimeProvider.System, TimeSpan.Zero, "http://server-says:15020"), preferences, AppThread.Localizer,
                TimeProvider.System, NullLogger<OperatorMapViewModel>.Instance);
            AppThread.Wait(vm.RefreshAsync(CancellationToken.None));
            var view = new OperatorMapView { DataContext = vm };
            Layout(view);
            vm.Open(SampleMaps.Nationwide);
            Layout(view);

            // Nguồn nền (VMC-2): "Toàn quốc" mặc định Google; máy chọn Map Server ⇒ địa chỉ Server trả, nền tối;
            // ghi đè của máy + nền sáng áp ngay (không gọi mạng: control không có cửa sổ, GMap không chạy)
            Assert.Equal(MapBasemaps.GoogleMap, view.Geo.Basemap);
            Assert.True(view.Geo.HasTileSource);
            vm.BasemapChoice = MapBasemaps.MapServer;
            Assert.Equal(MapBasemaps.MapServer, view.Geo.Basemap);
            Assert.Equal("http://server-says:15020", view.Geo.TileBaseUrl);
            Assert.Equal(Maps.GeoTileStyle.Dark, Maps.VmsTileProvider.Source?.Style);
            preferences.Update(p => p with { MapServerUrl = "http://my-machine:15020", MapBrightTiles = true });
            Assert.Equal("http://my-machine:15020", view.Geo.TileBaseUrl);
            Assert.Equal(Maps.GeoTileStyle.Bright, Maps.VmsTileProvider.Source?.Style);
            preferences.Update(p => p with { MapServerUrl = null, MapBrightTiles = false });
            Assert.Equal("http://server-says:15020", view.Geo.TileBaseUrl);
            Assert.Equal(Maps.GeoTileStyle.Dark, Maps.VmsTileProvider.Source?.Style);

            // Thanh toạ độ: điểm giữa khung = tâm bản đồ; Ctrl + bấm chép đúng chữ đó
            var middle = new Point(view.Geo.ActualWidth / 2, view.Geo.ActualHeight / 2);
            var (latitude, longitude) = WebMercator.ToLatLon(view.Geo.Viewport.Center);
            view.ShowCursor(middle);
            Assert.Equal(GeoText.Format(latitude, longitude), view.CursorText.Text);
            var copied = new List<string>();
            view.CopyText = copied.Add;
            view.CopyLatLon(middle);
            Assert.Equal([GeoText.Format(latitude, longitude)], copied);
            Assert.Contains(copied[0], view.CursorText.Text, StringComparison.Ordinal);
            Assert.NotEqual(copied[0], view.CursorText.Text);   // "Đã chép …"
            view.CopyText = _ => throw new System.Runtime.InteropServices.ExternalException("clipboard bận");
            view.CopyLatLon(middle);
            Assert.Equal(AppThread.Localizer["Map_CopyFailed"], view.CursorText.Text);

            // Tìm mục: "cau giay" (không dấu) ⇒ site Cầu Giấy vào giữa, ra khỏi cụm
            vm.FindText = "cau giay";
            vm.FindCommand.Execute(null);
            Layout(view);
            var site = ClientSceneBuilder.ToKey(MapObjectRef.Site(SampleWorld.CauGiay.Value));
            var at = view.Geo.SceneLayout.Find(site)!.Center;
            Assert.InRange(at.X, (view.Geo.ActualWidth / 2) - 40, (view.Geo.ActualWidth / 2) + 40);
            Assert.InRange(at.Y, (view.Geo.ActualHeight / 2) - 40, (view.Geo.ActualHeight / 2) + 40);
            Assert.DoesNotContain(view.Geo.ClusterMarks.Values, c => c.Contains(site));
            view.ShowCursor(new Point(at.X + 60, at.Y + 40));
            Save(view, "gis05b-find-cursor");

            vm.FindText = "không có mục này";
            vm.FindCommand.Execute(null);
            Assert.True(vm.HasNotice);
            Save(view, "gis05b-find-none");

            // Địa điểm tìm được (VMC-2): bay tới, phóng ít nhất tới mức địa điểm
            view.Geo.FlyDuration = TimeSpan.Zero;
            view.Geo.FlyTo(16.0544, 108.2022);
            var (flyLat, flyLon) = WebMercator.ToLatLon(view.Geo.Viewport.Center);
            Assert.Equal(16.0544, flyLat, 3);
            Assert.Equal(108.2022, flyLon, 3);
            Assert.True(view.Geo.Viewport.Zoom >= Maps.GeoMapView.PlaceZoom);
            view.Geo.SetTileSource(null, Maps.GeoTileStyle.Dark, null);
        });
    }

    [Fact]
    public void Clearing_the_tile_cache_only_touches_the_client_cache_folder()
    {
        AppThread.Run(() =>
        {
            _ = new Maps.GeoMapView();
            var removed = Maps.GeoMapView.ClearTileCache();

            Assert.True(removed >= 0);
            var disk = Assert.IsType<GMap.NET.CacheProviders.SQLitePureImageCache>(GMap.NET.GMaps.Instance.PrimaryCache);
            Assert.Equal(System.IO.Path.GetFullPath(Maps.GeoMapView.CacheFolder), System.IO.Path.GetFullPath(disk.CacheLocation), ignoreCase: true);
            Assert.StartsWith(System.IO.Path.GetTempPath(), disk.CacheLocation, StringComparison.OrdinalIgnoreCase);   // test: thư mục tạm, không phải của máy
        });
    }

    [Fact]
    public void Saving_the_current_view_makes_it_home_and_the_pin_hides_without_permission()
    {
        AppThread.Run(() =>
        {
            var api = new SampleMapApi(TimeProvider.System, TimeSpan.Zero);
            using var vm = new OperatorMapViewModel(api, new MemoryPreferences(), AppThread.Localizer, TimeProvider.System,
                NullLogger<OperatorMapViewModel>.Instance, confirm: new YesConfirm());
            AppThread.Wait(vm.RefreshAsync(CancellationToken.None));
            var view = new OperatorMapView { DataContext = vm };
            Layout(view);
            vm.Open(SampleMaps.Nationwide);
            Layout(view);
            Assert.Equal(Visibility.Visible, view.SaveViewButton.Visibility);

            // Dời + phóng ⇒ không còn ở khung mặc định; lưu ⇒ khung đang xem thành khung mặc định, nút vị trí về trạng thái "đang ở khung mặc định"
            view.Geo.FlyDuration = TimeSpan.Zero;
            view.Geo.FlyTo(16.0544, 108.2022);
            Assert.NotEqual(Maps.GeoLocationState.Home, view.Geo.LocationState);
            var (latitude, longitude, zoom) = view.Geo.CurrentView();
            Assert.True(AppThread.Wait(vm.SaveGeoViewAsync(latitude, longitude, zoom)));
            Layout(view);

            Assert.Equal(Maps.GeoLocationState.Home, view.Geo.LocationState);
            var home = vm.Current!.Geo!;
            Assert.Equal((latitude, longitude, zoom), (home.Latitude, home.Longitude, home.Zoom));
            view.Geo.FitItems();
            view.Geo.FitToView();   // về khung mặc định = khung vừa lưu
            Assert.Equal(zoom, view.Geo.Viewport.Zoom, 6);

            // Nguồn không cho lưu (chưa có quyền / API) ⇒ không có nút
            using var readOnly = new OperatorMapViewModel(new ReadOnlyMapApi(api), new MemoryPreferences(), AppThread.Localizer, TimeProvider.System,
                NullLogger<OperatorMapViewModel>.Instance, confirm: new YesConfirm());
            AppThread.Wait(readOnly.RefreshAsync(CancellationToken.None));
            view.DataContext = readOnly;
            readOnly.Open(SampleMaps.Nationwide);
            Layout(view);
            Assert.Equal(Visibility.Collapsed, view.SaveViewButton.Visibility);
            Save(view, "vmc3-no-pin");
        });
    }

    [Fact]
    public void Offline_map_dialog_harness()
    {
        AppThread.Run(() =>
        {
            var preferences = new MemoryPreferences();
            preferences.Update(p => p with { MapBrightTiles = true });
            using var offline = new Presentation.Operator.Maps.OfflineMapViewModel(AppThread.Localizer, preferences, new CountingCache());
            var window = new Views.OfflineMapWindow(offline);
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            content.DataContext = offline;   // tách khỏi cửa sổ (không hiện cửa sổ) ⇒ đặt lại DataContext
            Layout(content);
            offline.MapServerText = "192.168.1.10:15020";
            offline.ClearTileCacheCommand.Execute(null);
            Layout(content);

            Assert.True(offline.HasMapServerError);
            Assert.False(offline.SaveCommand.CanExecute(null));
            Assert.False(offline.TestCommand.CanExecute(null));   // không có bộ thử + địa chỉ sai
            var radios = FindAll<System.Windows.Controls.RadioButton>(content);
            Assert.Equal([false, true], radios.Select(r => r.IsChecked == true));
            radios[0].IsChecked = true;
            Assert.False(offline.MapBrightTiles);
            radios[1].IsChecked = true;
            Assert.True(offline.MapBrightTiles);
            Save(content, "vmc2-offline-map");
            window.Close();
        });
    }

    private static List<T> FindAll<T>(DependencyObject parent)
        where T : DependencyObject
    {
        var found = new List<T>();
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                found.Add(match);
            }

            found.AddRange(FindAll<T>(child));
        }

        return found;
    }

    private static T? FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                return found;
            }

            if (FindChild<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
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

    public static T Wait<T>(Task<T> task)
    {
        Until(() => task.IsCompleted);
        return task.GetAwaiter().GetResult();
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
                // Bay tới mục: nhảy thẳng (test bước bay tự đặt thời gian riêng cho control của nó)
                Maps.GeoMapView.DefaultFlyDuration = TimeSpan.Zero;
                Maps.FloorMapView.DefaultFlyDuration = TimeSpan.Zero;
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
    public event EventHandler? Changed;

    public ClientPreferences Current { get; private set; } = ClientPreferences.Default;

    public void Update(Func<ClientPreferences, ClientPreferences> change)
    {
        Current = change(Current);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Bộ nền giả cho hộp Cài đặt trong test (không đổi tài nguyên của app).</summary>
internal sealed class StillTheme : Presentation.Appearance.IThemeService
{
    public Presentation.Appearance.BackgroundTheme Current { get; private set; } = Presentation.Appearance.BackgroundThemes.Default;

    public void Apply(Presentation.Appearance.BackgroundTheme theme) => Current = theme;
}

/// <summary>Bộ đệm nền giả: không đụng tệp bộ đệm thật.</summary>
/// <summary>Luôn trả lời "Có" (VMC-3).</summary>
internal sealed class YesConfirm : Presentation.IConfirmDialog
{
    public bool Confirm(string title, string message) => true;
}

/// <summary>Nguồn mẫu nhưng không cho lưu khung (như người dùng không có quyền sửa bản đồ).</summary>
internal sealed class ReadOnlyMapApi(CmsAlarmNext.Client.Sdk.IMapApi inner) : CmsAlarmNext.Client.Sdk.IMapApi
{
    public bool CanTestAlarm => inner.CanTestAlarm;

    public bool CanSaveGeoView => false;

    public Task<MapCatalogDto> GetCatalogAsync(CancellationToken cancellationToken) => inner.GetCatalogAsync(cancellationToken);

    public Task<MapLiveDto> GetLiveAsync(CancellationToken cancellationToken) => inner.GetLiveAsync(cancellationToken);

    public Task<byte[]> GetImageAsync(Guid imageId, CancellationToken cancellationToken) => inner.GetImageAsync(imageId, cancellationToken);

    public Task<byte[]> GetIconAsync(Guid iconId, CancellationToken cancellationToken) => inner.GetIconAsync(iconId, cancellationToken);

    public Task TestAlarmAsync(MapObjectRef input, CancellationToken cancellationToken) => inner.TestAlarmAsync(input, cancellationToken);

    public Task<MapDto> SaveGeoViewAsync(Guid mapId, long expectedRevision, double latitude, double longitude, double zoom, CancellationToken cancellationToken) =>
        Task.FromException<MapDto>(new CmsAlarmNext.Client.Sdk.ServerNotSupportedException("không có quyền"));
}

internal sealed class CountingCache : Presentation.Settings.IMapTileCache
{
    public int Clear() => 128;
}
