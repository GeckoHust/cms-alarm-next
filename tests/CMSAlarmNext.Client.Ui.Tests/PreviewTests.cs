using System.Diagnostics;
using System.IO;
using System.Resources;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Home;
using CMSAlarmNext.Client.Services;
using CMSAlarmNext.Client.Shell;

namespace CMSAlarmNext.Client.Ui.Tests;

// Chạy trên máy dev: dotnet test project này. Chỉ dựng WPF bằng Mock, không Show cửa sổ,
// không socket/thiết bị; ghi PNG vào docs/ui-preview/client-v2/p1 và dữ liệu thử vào .run/client-v2.
public class PreviewTests
{
    [Fact]
    public void Renders_four_screens_in_two_themes_and_languages_and_checks_interactions()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown }; app.InitializeComponent();
            Dispatcher.CurrentDispatcher.BeginInvoke(async () =>
            {
                try { await RunAsync(); }
                catch (Exception e) { error = e; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(6)), "Harness WPF không kết thúc.");
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
    private static async Task RunAsync()
    {
        var repo = FindRepository();
        var output = Path.Combine(repo, "docs", "ui-preview", "client-v2", "p1");
        Directory.CreateDirectory(output);
        var files = new List<object>();
        CheckResources(repo);
        using var provider = App.CreateProvider(Path.Combine(repo, ".run", "client-v2", "ui-tests", Guid.NewGuid().ToString("N")), new FixedClock());
        foreach (var language in new[] { "vi", "en-US" })
        foreach (var dark in new[] { true, false })
        {
            using var vm = provider.GetRequiredService<ClientViewModel>();
            vm.Text.SetLanguage(language); vm.Dark = dark;
            provider.GetRequiredService<ITheme>().SetDark(dark);
            var window = new MainWindow(vm);
            var root = (FrameworkElement)window.FindName("Root");
            var suffix = (dark ? "dark" : "light") + "-" + language;
            Render(root, output, "01-login-" + suffix, 1920, 1080);
            files.Add(new { file = "01-login-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            await vm.LoginAsync("demo");
            Assert.True(vm.IsLoggedIn);
            vm.Text.SetLanguage(language); vm.Dark = dark;
            provider.GetRequiredService<ITheme>().SetDark(dark);
            vm.Open("Home");
            Render(root, output, "03-home-" + suffix, 1920, 1080);
            files.Add(new { file = "03-home-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            await vm.OpenAndLoadAsync("Dashboard");
            Assert.NotNull(vm.Dashboard);
            Assert.Equal(DataState.Current, vm.Dashboard.State);
            Assert.True(vm.Dashboard.HasStatistics);
            Assert.Equal(10, vm.Dashboard.SourceRows.Count); Assert.Equal(10, vm.Dashboard.TypeRows.Count);
            Assert.DoesNotContain(vm.Dashboard.TypeRows, r => r.Label.StartsWith("AlarmType", StringComparison.Ordinal));
            Render(root, output, "04-dashboard-" + suffix, 1920, 1080);
            var dashboardView = Descendants(root).OfType<CMSAlarmNext.Client.Modules.Dashboard.DashboardView>().Single();
            Assert.NotNull(((ComboBox)dashboardView.FindName("ScopePicker")).SelectedItem);
            Assert.NotNull(((ComboBox)dashboardView.FindName("ScenarioPicker")).SelectedItem);
            files.Add(new { file = "04-dashboard-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            Render(root, output, "04-dashboard-" + suffix + "-1366", 1366, 768);
            files.Add(new { file = "04-dashboard-" + suffix + "-1366.png", width = 1366, height = 768, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            if (language == "vi" && dark)
            {
                // Các kỳ khác và trạng thái dữ liệu đặc biệt (V2-03) — chỉ một tổ hợp theme/ngôn ngữ để đỡ ảnh.
                var board = vm.Dashboard;
                foreach (var period in new[] { StatsPeriod.Day, StatsPeriod.Week, StatsPeriod.Month })
                {
                    board.Period = period; await board.RefreshAsync();
                    Assert.True(board.HasStatistics);
                    Assert.Equal(period == StatsPeriod.Week ? 7 : period == StatsPeriod.Month ? 30 : 24, board.TrendPoints.Count);
                    Render(root, output, "04-dashboard-" + period.ToString().ToLowerInvariant() + "-" + suffix, 1920, 1080);
                    files.Add(new { file = "04-dashboard-" + period.ToString().ToLowerInvariant() + "-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
                }
                board.Period = StatsPeriod.Realtime; await board.RefreshAsync();
                // Error sau khi đã có số liệu: giữ số liệu cũ, trạng thái Stale (không xoá biểu đồ).
                foreach (var scenario in new[] { DemoScenario.Error, DemoScenario.Empty, DemoScenario.Unsupported })
                {
                    board.Scenario = scenario; await board.RefreshAsync();
                    if (scenario == DemoScenario.Error) { Assert.Equal(DataState.Stale, board.State); Assert.True(board.HasStatistics); }
                    else Assert.False(board.HasStatistics);
                    Render(root, output, "04-dashboard-" + scenario.ToString().ToLowerInvariant() + "-" + suffix, 1920, 1080);
                    files.Add(new { file = "04-dashboard-" + scenario.ToString().ToLowerInvariant() + "-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
                }
                board.Scenario = DemoScenario.Normal; await board.RefreshAsync();
                Assert.True(board.HasStatistics);
            }
            vm.NotificationsOpen = true;
            Render(root, output, "02-main-shell-" + suffix, 1920, 1080);
            files.Add(new { file = "02-main-shell-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            var count = vm.Dashboard.NewCount;
            vm.Notifications!.MarkAllReadCommand.Execute(null); vm.ToggleMuteCommand.Execute(null); Assert.True(vm.Muted);
            vm.ToggleMuteCommand.Execute(null);
            Assert.Equal(count, vm.Dashboard.NewCount);
            vm.NotificationsOpen = false;
            var dashboard = vm.Dashboard;
            dashboard.Scope = "none"; Assert.Empty(dashboard.Sites);
            dashboard.Scope = "*"; Assert.Equal(12, dashboard.Sites.Count);
            dashboard.Scenario = DemoScenario.Unsupported; await dashboard.RefreshAsync();
            Assert.False(dashboard.HasStatistics); Assert.Equal("—", dashboard.TotalText);
            dashboard.Scenario = DemoScenario.Recover; await dashboard.RefreshAsync();
            var stamp = dashboard.Updated;
            dashboard.Scenario = DemoScenario.Error; await dashboard.RefreshAsync();
            Assert.Equal(DataState.Stale, dashboard.State); Assert.Equal(stamp, dashboard.Updated);
            dashboard.Scenario = DemoScenario.Recover; await dashboard.RefreshAsync();
            dashboard.SelectedSite = dashboard.Sites[0]; dashboard.OpenSiteCommand.Execute(null);
            Assert.True(vm.IsStationDetail); Assert.Equal(dashboard.SelectedSite.Id, ((CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationDetailViewModel)vm.CurrentContent!).SiteId);
            vm.CloseWorkspaceCommand.Execute(vm.Workspaces.Selected);
            vm.Open("Dashboard");
            vm.Collapsed = true; Layout(root, 1366, 768); Assert.Equal(56, vm.SidebarWidth);
            vm.Collapsed = false;
            if (language == "vi" && dark)
            {
                foreach (var size in new[] { (1366,768), (2560,1440), (3840,2160) })
                    Render(root, output, $"layout-{size.Item1}x{size.Item2}", size.Item1, size.Item2);
            }
            vm.Open("Alarms"); vm.Open("Dashboard");
            Render(root, output, "05-workspace-tabs-" + suffix, 1920, 1080);
            // Tab đang chọn ở cuối mà bấm "dời phải": vẫn giữ tab (trước đây ListBox bỏ chọn ⇒ màn "Không có quyền"); thanh tab không hiện thanh cuộn đè chữ.
            var tabs = (ListBox)window.FindName("WorkspaceTabs");
            Assert.Equal(System.Windows.Controls.ScrollBarVisibility.Hidden, ScrollViewer.GetHorizontalScrollBarVisibility(tabs));
            var lastTab = vm.Workspaces.Items[^1]; vm.Workspaces.Selected = lastTab; Layout(root, 1920, 1080);
            vm.MoveRightCommand.Execute(null); Layout(root, 1920, 1080);
            Assert.Same(lastTab, vm.Workspaces.Selected); Assert.Same(lastTab, tabs.SelectedItem);
            vm.Open("Dashboard");
            var closeButtons = Descendants(root).OfType<Button>().Where(b => b.Name == "CloseWorkspaceButton").ToArray();
            var homeClose = closeButtons.Single(b => ((CMSAlarmNext.Client.Presentation.Navigation.Workspace)b.DataContext).Module == "Home");
            Assert.Equal(Visibility.Collapsed, homeClose.Visibility);
            var alarmClose = closeButtons.Single(b => b.DataContext is CMSAlarmNext.Client.Presentation.Navigation.Workspace { Module: "Alarms", Context: "" });
            var alarmTab = (CMSAlarmNext.Client.Presentation.Navigation.Workspace)alarmClose.DataContext;
            var selected = vm.Workspaces.Selected;
            alarmTab.Pinned = true; Layout(root, 1920, 1080); Assert.False(alarmClose.IsEnabled);
            alarmTab.Pinned = false; Layout(root, 1920, 1080); Assert.True(alarmClose.IsEnabled);
            Assert.Same(alarmTab, alarmClose.CommandParameter); Assert.NotNull(alarmClose.Command);
            var peer = new System.Windows.Automation.Peers.ButtonAutomationPeer(alarmClose);
            ((System.Windows.Automation.Provider.IInvokeProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)!).Invoke();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Assert.DoesNotContain(alarmTab, vm.Workspaces.Items); Assert.True(alarmTab.IsDisposed);
            Assert.Same(selected, vm.Workspaces.Selected);
            files.Add(new { file = "05-workspace-tabs-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            // Chỉ còn một module camera (khoá "CameraViewer", hiển thị "Camera"); màn danh mục cũ đã gộp.
            Assert.DoesNotContain(vm.Modules, m => m.Key == "Cameras"); Assert.Null(vm.Open("Cameras"));
            vm.Open("CameraViewer");
            var viewer = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Cameras.CameraViewModel>(vm.CurrentContent);
            Assert.Equal(48, viewer.Cameras.Count); Assert.Equal(vm.Text["CameraViewer"], vm.CurrentTitle);
            foreach (var layout in new[] { 1, 4, 9, 16 })
            {
                viewer.Layout = layout;
                for (var index = 0; index < layout; index++) { viewer.SelectedTile = viewer.Tiles[index]; viewer.SelectedCamera = viewer.Cameras[index]; viewer.AssignCommand.Execute(null); }
                Render(root, output, $"07-camera-viewer-{layout}-" + suffix, 1920, 1080);
                Assert.Equal(layout, viewer.Tiles.Count);
                var cameraView = Descendants(root).OfType<CMSAlarmNext.Client.Modules.Cameras.CameraViewerView>().Single();
                var grid = (ListBox)cameraView.FindName("CameraGrid"); Assert.Equal(layout, grid.Items.Count);
                Assert.All(Descendants(grid).OfType<System.Windows.Controls.Primitives.UniformGrid>(), panel => { Assert.Equal(viewer.Columns, panel.Columns); Assert.Equal(viewer.Columns, panel.Rows); });
                files.Add(new { file = $"07-camera-viewer-{layout}-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            }
            vm.Open("Home"); vm.Open("CameraViewer"); Assert.Same(viewer, vm.CurrentContent); Assert.Equal(16, viewer.Layout);
            if (language == "vi") Render(root, output, "08-camera-viewer-1366-" + suffix, 1366, 768);
            viewer.SelectedTile = viewer.Tiles[0];
            var original = viewer.Tiles.Select(t => t.Camera?.Camera.Id).ToArray();
            viewer.ZoomCommand.Execute(viewer.Tiles[0]); Layout(root, 1920, 1080); Assert.Single(viewer.VisibleTiles);
            viewer.ZoomCommand.Execute(viewer.Tiles[0]); Layout(root, 1920, 1080); Assert.Equal(original, viewer.Tiles.Select(t => t.Camera?.Camera.Id));
            viewer.ViewName = "Gate-" + suffix; viewer.SaveNewViewCommand.Execute(null); Assert.Equal(viewer.ViewName, viewer.SelectedView!.Name);
            viewer.CloseAllCommand.Execute(null); viewer.OpenViewCommand.Execute(null); Assert.Equal(original, viewer.Tiles.Select(t => t.Camera?.Camera.Id));
            vm.NotificationsOpen = true; viewer.IsFullscreen = true; Assert.True(vm.IsCameraFullscreen); Assert.False(vm.IsNotificationsVisible);
            Render(root, output, "09-camera-fullscreen-" + suffix, 1920, 1080);
            files.Add(new { file = "09-camera-fullscreen-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            Assert.Equal(WindowStyle.None, window.WindowStyle);
            viewer.IsFullscreen = false; vm.NotificationsOpen = false; Assert.False(vm.IsCameraFullscreen); Assert.Equal(WindowStyle.SingleBorderWindow, window.WindowStyle);
            viewer.SelectedTile = viewer.Tiles[0];
            viewer.ClearCommand.Execute(null); Assert.Null(viewer.SelectedTile!.Camera);
            vm.Logout(); Assert.False(vm.IsLoggedIn); Assert.Empty(vm.Workspaces.Items); Assert.Null(vm.Popup);
            window.Content = null; window.Close();
        }
        await RenderAlarmsAsync(repo, files);
        await RenderMonitoringAsync(repo, files);
        await RenderMonitoringColorsAsync(repo, files);
        await RenderNotificationsAsync(repo, files);
        File.WriteAllText(Path.Combine(output, "manifest.json"), JsonSerializer.Serialize(new {
            date = "2026-12-11", seed = 42, fixedUtc = "2026-12-10T08:00:00Z",
            runtimeDpiTested = false, multiMonitorTested = false, screenshots = files,
            note = "Ảnh render từ XAML thật; chưa kiểm thao tác cửa sổ thật/DPI đa màn hình; UI chưa duyệt."
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
    // V2-02: Alarm Center + popup. Provider riêng mỗi vòng để lệnh demo (+100 vụ, người khác nhận) không làm lệch ảnh Dashboard.
    private static async Task RenderAlarmsAsync(string repo, List<object> files)
    {
        var output = Path.Combine(repo, "docs", "ui-preview", "client-v2", "p2");
        Directory.CreateDirectory(output);
        foreach (var language in new[] { "vi", "en-US" })
        foreach (var dark in new[] { true, false })
        {
            using var provider = App.CreateProvider(Path.Combine(repo, ".run", "client-v2", "ui-tests", Guid.NewGuid().ToString("N")), new FixedClock());
            using var vm = provider.GetRequiredService<ClientViewModel>();
            var theme = provider.GetRequiredService<ITheme>();
            vm.Text.SetLanguage(language); vm.Dark = dark; theme.SetDark(dark);
            var window = new MainWindow(vm);
            var root = (FrameworkElement)window.FindName("Root");
            var suffix = (dark ? "dark" : "light") + "-" + language;
            void Shot(FrameworkElement element, string name, int width, int height)
            {
                Render(element, output, name + "-" + suffix, width, height);
                files.Add(new { file = "../p2/" + name + "-" + suffix + ".png", width, height, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            }
            await vm.LoginAsync("demo");
            vm.Text.SetLanguage(language); vm.Dark = dark; theme.SetDark(dark);
            Assert.NotNull(vm.Popup); Assert.False(vm.Popup.IsVisible);
            await vm.OpenAndLoadAsync("Alarms");
            var center = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Alarms.AlarmCenterViewModel>(vm.CurrentContent);
            Assert.True(vm.IsAlarms); Assert.Equal(DataState.Current, center.State); Assert.NotEmpty(center.Rows);
            Assert.Equal(6, center.Kpis.Count); Assert.DoesNotContain(center.Kpis, k => k.Value == "—");
            // Drill từ Dashboard dùng lại đúng tab Báo động.
            Assert.Same(center, vm.Open("Alarms", "scope=*;period=Day;filter=state:New")!.Content);
            Assert.Equal("New", center.Filter.State); Assert.All(center.Rows, r => Assert.Equal("New", r.StateKey));
            center.ResetFilterCommand.Execute(null);
            center.SelectedRow = center.Rows[0];
            Shot(root, "10-alarm-center", 1920, 1080);
            if (language == "vi") Shot(root, "10-alarm-center-1366", 1366, 768);
            // Người khác nhận vụ đang chọn ⇒ chi tiết đổi theo, không nhận / đóng thay được.
            center.SelectedRow = center.Rows.First(r => r.StateKey == "New");
            var taken = center.SelectedRow.Id;
            center.DemoTakeCommand.Execute(null);
            Layout(root, 1920, 1080);
            Assert.Equal(taken, center.SelectedRecord!.Id); Assert.Equal("operator-2", center.SelectedRecord.AcknowledgedBy);
            Assert.False(center.CanAcknowledge); Assert.False(center.CanClose);
            Shot(root, "11-alarm-held-by-other", 1920, 1080);
            // Kết quả không rõ ⇒ đọc lại trạng thái, không gửi lại lệnh.
            center.SelectedRow = center.Rows.First(r => r.StateKey == "New");
            center.DemoUnknownCommand.Execute(null);
            await center.AcknowledgeCommand.ExecuteAsync(null);
            Assert.Equal(vm.Text["ReconciledApplied"], center.ResultMessage.Split(" · ")[0]);
            Assert.Equal(IncidentState.Acknowledged, center.SelectedRecord!.State);
            center.SelectedScenario = center.ScenarioOptions.Single(c => c.Key == "Empty"); await center.RefreshAsync();
            Assert.Empty(center.Rows);
            Shot(root, "12-alarm-empty", 1920, 1080);
            center.SelectedScenario = center.ScenarioOptions.Single(c => c.Key == "Error"); await center.RefreshAsync();
            Assert.Equal(DataState.Error, center.State); Assert.Empty(center.Rows); // không còn dữ liệu cũ ⇒ lỗi, không "cũ"
            center.SelectedScenario = center.ScenarioOptions.Single(c => c.Key == "Normal"); await center.RefreshAsync();
            center.SelectedScenario = center.ScenarioOptions.Single(c => c.Key == "Error"); await center.RefreshAsync();
            Assert.Equal(DataState.Stale, center.State); Assert.NotEmpty(center.Rows);
            Shot(root, "12-alarm-stale", 1920, 1080);
            center.SelectedScenario = center.ScenarioOptions.Single(c => c.Key == "Normal"); await center.RefreshAsync();
            // Dồn dập 100 vụ: một popup + hàng đợi; danh sách không nhảy, chỉ báo "N vụ mới".
            center.SelectedRow = center.Rows.First(r => r.StateKey == "New");
            var selected = center.SelectedRow.Id;
            center.DemoBurstCommand.Execute(null);
            Layout(root, 1920, 1080);
            Assert.True(center.PendingCount >= 100); Assert.Equal(selected, center.SelectedRow?.Id);
            var popup = vm.Popup;
            Assert.True(popup.IsVisible); Assert.True(popup.QueueCount > 0); Assert.Equal(4, popup.Current!.Priority);
            Shot(root, "13-alarm-pending", 1920, 1080);
            var frame = new Border { Background = (Brush)Application.Current.FindResource("BackgroundBrush"), Padding = new Thickness(24),
                Child = new CMSAlarmNext.Client.Modules.Alarms.AlarmPopupView { DataContext = popup } };
            Shot(frame, "14-alarm-popup", 500, 280);
            var queued = popup.QueueCount;
            popup.MuteCommand.Execute(null); popup.DismissCommand.Execute(null);
            Assert.Equal(queued - 1, popup.QueueCount);
            vm.Logout(); Assert.Null(vm.Popup); Assert.False(popup.IsVisible);
            window.Content = null; window.Close();
        }
    }
    private static void Layout(FrameworkElement root, int width, int height)
    {
        // Bơm hàng đợi trước khi đo: dữ liệu đổi trong lúc bơm thì layout vẫn khớp chữ được vẽ.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        root.Width = width; root.Height = height;
        root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.Equal(width, root.ActualWidth); Assert.Equal(height, root.ActualHeight);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
    private static async Task RenderMonitoringAsync(string repo, List<object> files)
    {
        var output = Path.Combine(repo, "docs", "ui-preview", "client-v2", "p2");
        Directory.CreateDirectory(output);
        foreach (var language in new[] { "vi", "en-US" })
        foreach (var dark in new[] { true, false })
        {
            using var provider = App.CreateProvider(Path.Combine(repo, ".run", "client-v2", "monitoring-preview", Guid.NewGuid().ToString("N")), new FixedClock());
            using var vm = provider.GetRequiredService<ClientViewModel>();
            await vm.LoginAsync("demo"); vm.Text.SetLanguage(language); vm.Dark = dark; provider.GetRequiredService<ITheme>().SetDark(dark);
            var window = new MainWindow(vm); var root = (FrameworkElement)window.FindName("Root");
            var suffix = (dark ? "dark" : "light") + "-" + language;
            void Shot(string name, int width = 1920, int height = 1080)
            {
                Render(root, output, name + "-" + suffix, width, height);
                files.Add(new { file = "../p2/" + name + "-" + suffix + ".png", width, height, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            }
            await vm.OpenAndLoadAsync("Monitoring");
            var monitor = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Monitoring.MonitoringViewModel>(vm.CurrentContent);
            Assert.Equal(12, monitor.Stations.Count); Assert.Equal(3, monitor.Regions.Count);
            Shot("20-monitoring-grid"); if (language == "vi") Shot("20-monitoring-grid-1366", 1366, 768);
            var selectedId = monitor.Selected!.Id;
            monitor.Mode = "List"; Shot("20-monitoring-list"); Assert.Equal(selectedId, monitor.Selected!.Id);
            if (language == "vi") Shot("20-monitoring-list-1366", 1366, 768);
            monitor.FilterCommand.Execute(monitor.Filters.Single(f => f.Filter == StationQuickFilter.Unknown)); Shot("20-monitoring-unknown");
            Assert.All(monitor.Stations, s => Assert.True(s.Value.Station.Arm == ArmState.Unknown || s.Value.Station.Link == LinkState.Unknown));
            monitor.FilterCommand.Execute(monitor.Filters.Single(f => f.Filter == StationQuickFilter.All)); monitor.Mode = "Grid";
            var timestamp = monitor.Updated; monitor.Scenario = DemoScenario.Stale; await monitor.RefreshAsync(); Assert.Equal(timestamp, monitor.Updated); Shot("20-monitoring-stale");
            monitor.Scenario = DemoScenario.Empty; await monitor.RefreshAsync(); Assert.Empty(monitor.Stations); Shot("20-monitoring-empty");
            monitor.Scenario = DemoScenario.Normal; await monitor.RefreshAsync();
            var site = monitor.Stations.First(s => s.Value.Station.Link == LinkState.Online && s.Value.OpenAlarms > 0);
            monitor.Selected = site; monitor.OpenCommand.Execute(null);
            var detail = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationDetailViewModel>(vm.CurrentContent); await detail.RefreshAsync();
            Assert.Equal(site.Id, detail.SiteId); Assert.All(detail.Devices, d => Assert.Equal(site.Id, d.Value.SiteId));
            var tab = vm.Workspaces.Selected; Assert.Same(tab, vm.Open("Monitoring", "site=" + site.Id));
            Assert.Null(vm.Open("Monitoring", "site=" + Guid.NewGuid()));
            Shot("21-station-overview");
            var view = Descendants(root).OfType<CMSAlarmNext.Client.Modules.Monitoring.StationDetailView>().Single();
            var tabs = (TabControl)view.FindName("DetailTabs");
            tabs.SelectedIndex = 1; Shot("21-station-devices");
            tabs.SelectedIndex = 2; Shot("21-station-alarms");
            tabs.SelectedIndex = 3; Shot("21-station-cameras");
            tabs.SelectedIndex = 4; Shot("21-station-unsupported");
            tabs.SelectedIndex = 0;
            var confirmation = ArmConfirmationService.CreateContent(vm.Text, new(detail.Name, site.Value.Station.Arm, site.Value.Station.Arm == ArmState.Armed ? ArmState.Disarmed : ArmState.Armed));
            Render(confirmation, output, "21-arm-confirmation-" + suffix, 560, 320);
            files.Add(new { file = "../p2/21-arm-confirmation-" + suffix + ".png", width = 560, height = 320, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            var service = provider.GetRequiredService<IMonitoringSimulator>();
            service.ToggleOffline(site.Id); await Task.Delay(400); Assert.False(detail.ArmCommand.CanExecute("Armed")); Shot("21-station-offline");
            var total = monitor.Stations.Sum(s => s.Value.OpenAlarms);
            provider.GetRequiredService<IAlarmSimulator>().RaiseDemo(1);
            await Task.Delay(400);
            Assert.Equal(total + 1, monitor.Stations.Sum(s => s.Value.OpenAlarms)); Assert.Equal(site.Id, monitor.Selected!.Id);
            var incident = detail.Alarms[0]; detail.OpenAlarmCommand.Execute(incident);
            var alarmCenter = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Alarms.AlarmCenterViewModel>(vm.CurrentContent);
            await alarmCenter.RefreshAsync(); Assert.Equal(incident.Value.Id, alarmCenter.SelectedRecord!.Id);
            alarmCenter.OpenStationCommand.Execute(null); Assert.Same(detail, vm.CurrentContent);
            var camera = detail.Cameras[0]; detail.OpenCameraCommand.Execute(camera);
            var viewer = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Cameras.CameraViewModel>(vm.CurrentContent);
            Assert.Contains(viewer.Tiles, tile => tile.Camera?.Camera.Id == camera.Camera.Id);
            vm.Logout(); Assert.Empty(vm.Workspaces.Items); window.Content = null; window.Close();
        }
    }
    // V2-05: Notification Center (drawer Tất cả / Báo động / Hệ thống), badge không phụ thuộc tab Dashboard.
    private static async Task RenderNotificationsAsync(string repo, List<object> files)
    {
        var output = Path.Combine(repo, "docs", "ui-preview", "client-v2", "p2");
        foreach (var language in new[] { "vi", "en-US" })
        foreach (var dark in new[] { true, false })
        {
            using var provider = App.CreateProvider(Path.Combine(repo, ".run", "client-v2", "notification-preview", Guid.NewGuid().ToString("N")), new FixedClock());
            using var vm = provider.GetRequiredService<ClientViewModel>();
            await vm.LoginAsync("demo"); vm.Text.SetLanguage(language); vm.Dark = dark; provider.GetRequiredService<ITheme>().SetDark(dark);
            var window = new MainWindow(vm); var root = (FrameworkElement)window.FindName("Root");
            var suffix = (dark ? "dark" : "light") + "-" + language;
            void Shot(string name)
            {
                Render(root, output, name + "-" + suffix, 1920, 1080);
                files.Add(new { file = "../p2/" + name + "-" + suffix + ".png", width = 1920, height = 1080, dpi = 96, source = "WPF RenderTargetBitmap, không Show" });
            }
            var center = vm.Notifications!; await center.RefreshAsync();
            var badge = vm.NotificationCount; Assert.True(int.TryParse(badge, out _));
            vm.NotificationsOpen = true; Shot("30-notifications-empty"); Assert.True(center.IsEmpty);
            await vm.OpenAndLoadAsync("Monitoring");
            var monitor = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Monitoring.MonitoringViewModel>(vm.CurrentContent);
            var stations = provider.GetRequiredService<IMonitoringSimulator>();
            var online = monitor.Stations.Where(s => s.Value.Station.Link == LinkState.Online).ToArray();
            stations.ToggleOffline(online[0].Id); stations.ChangeArmByOther(online[1].Id);
            provider.GetRequiredService<IAlarmSimulator>().RaiseDemo(3);
            await Task.Delay(400);
            Assert.Equal(5, center.Items.Count); Assert.Equal((int.Parse(badge) + 3).ToString(), vm.NotificationCount);
            vm.Open("Home"); Shot("30-notifications-all");
            center.Filter = NotificationFilter.Alarm; Assert.Equal(3, center.Visible.Count); Shot("30-notifications-alarm");
            center.Filter = NotificationFilter.System; Assert.Equal(2, center.Visible.Count); Shot("30-notifications-system");
            center.Filter = NotificationFilter.All;
            // Badge vẫn đúng khi không có tab Dashboard; đánh dấu đọc không đổi số vụ chưa nhận.
            if (vm.Dashboard is { } dashboardTab) vm.CloseWorkspaceCommand.Execute(vm.Workspaces.Items.First(w => w.Content == dashboardTab));
            Assert.Null(vm.Dashboard); Assert.Equal((int.Parse(badge) + 3).ToString(), vm.NotificationCount);
            center.MarkAllReadCommand.Execute(null); Assert.Equal(0, center.UnreadCount(NotificationFilter.All)); Assert.Equal((int.Parse(badge) + 3).ToString(), vm.NotificationCount);
            var first = center.Visible.First(i => i.Group == NotificationGroup.Alarm);
            center.OpenCommand.Execute(first);
            var alarms = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Alarms.AlarmCenterViewModel>(vm.CurrentContent); await alarms.RefreshAsync();
            Assert.Equal(first.IncidentId, alarms.SelectedRecord!.Id);
            vm.Logout(); Assert.Null(vm.Notifications); Assert.Equal("—", vm.NotificationCount);
            window.Content = null; window.Close();
        }
    }
    // Chụp đúng dữ liệu khởi động mặc định; chỉ thử nhận/đóng vụ sau khi đã xuất ảnh.
    private static async Task RenderMonitoringColorsAsync(string repo, List<object> files)
    {
        var output = Path.Combine(repo, "docs", "ui-preview", "client-v2", "p2");
        foreach (var language in new[] { "vi", "en-US" })
        foreach (var dark in new[] { true, false })
        {
            using var provider = App.CreateProvider(Path.Combine(repo, ".run", "client-v2", "monitoring-colors", Guid.NewGuid().ToString("N")), new FixedClock());
            var backend = provider.GetRequiredService<CMSAlarmNext.Client.Services.Mock.MockBackend>();
            var world = backend.World;
            var sites = backend.Stations.Snapshot().OrderBy(s => s.Name).ToArray();
            using var vm = provider.GetRequiredService<ClientViewModel>();
            await vm.LoginAsync("demo"); vm.Text.SetLanguage(language); vm.Dark = dark; provider.GetRequiredService<ITheme>().SetDark(dark);
            var window = new MainWindow(vm); var root = (FrameworkElement)window.FindName("Root");
            await vm.OpenAndLoadAsync("Monitoring");
            var monitor = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Monitoring.MonitoringViewModel>(vm.CurrentContent);
            var suffix = (dark ? "dark" : "light") + "-" + language;
            void Shot(string mode, int width = 1920, int height = 1080)
            {
                var name = "23-monitoring-default-" + mode + "-" + suffix;
                Render(root, output, name, width, height);
                files.Add(new { file = "../p2/" + name + ".png", width, height, dpi = 96, source = "WPF RenderTargetBitmap; dữ liệu Mock mặc định, chưa thực hiện lệnh; không Show" });
            }
            Assert.Equal(4, monitor.Stations.Select(r => r.VisualState).Distinct().Count());
            var held = monitor.Stations.Single(r => r.Id == sites[2].Id);
            Assert.True(held.Value.NewAlarms > 0); Assert.True(held.Value.AcknowledgedAlarms > 0);
            Assert.Equal(CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationVisualState.Alarm, held.VisualState);
            Assert.Equal(CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationVisualState.Armed, monitor.Stations.Single(r => r.Id == sites[0].Id).VisualState);
            Assert.Equal(CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationVisualState.Disarmed, monitor.Stations.Single(r => r.Id == sites[1].Id).VisualState);
            Assert.Equal(CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationVisualState.Unknown, monitor.Stations.Single(r => r.Id == sites[3].Id).VisualState);
            Assert.Equal(LinkState.Offline, monitor.Stations.Single(r => r.Id == sites[3].Id).Value.Station.Link);
            var chosen = monitor.Selected!.Id;
            Shot("grid");
            var cards = Descendants(root).OfType<Border>().Where(b => b.Name == "StationCard").ToArray();
            Assert.NotEmpty(cards);
            foreach (var card in cards)
            {
                var row = Assert.IsType<CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationRow>(card.DataContext);
                Assert.Equal(((SolidColorBrush)card.FindResource("Mon" + row.VisualState + "FillBrush")).Color, ((SolidColorBrush)card.Background).Color);
                Assert.Equal(((SolidColorBrush)card.FindResource("Mon" + row.VisualState + "StrokeBrush")).Color, ((SolidColorBrush)card.BorderBrush).Color);
            }
            if (language == "vi") Shot("grid-1366", 1366, 768);
            monitor.Mode = "List"; Shot("list"); Assert.Equal(chosen, monitor.Selected!.Id);
            if (language == "vi") Shot("list-1366", 1366, 768);
            // Sau khi chụp: nhận hết vụ rồi kiểm ALARM còn giữ trước khi đóng hết.
            foreach (var alarm in world.Snapshot().Where(a => a.SiteId == held.Id && a.State == IncidentState.New))
                Assert.Equal(CommandOutcome.Succeeded, world.Acknowledge(alarm.Id, alarm.Version, "preview", Guid.NewGuid().ToString("N")).Outcome);
            await Task.Delay(400);
            Assert.Equal(0, monitor.Stations.Single(r => r.Id == held.Id).Value.NewAlarms);
            Assert.Equal(CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationVisualState.Alarm, monitor.Stations.Single(r => r.Id == held.Id).VisualState);
            var treeRow = monitor.Regions.SelectMany(r => r.Stations).Single(r => r.Id == held.Id);
            foreach (var alarm in world.Snapshot().Where(a => a.SiteId == held.Id && a.State != IncidentState.Closed))
                Assert.Equal(CommandOutcome.Succeeded, world.Close(alarm.Id, alarm.Version, alarm.AcknowledgedBy!, CloseCode.Test, null, Guid.NewGuid().ToString("N")).Outcome);
            await Task.Delay(400);
            Assert.Equal(CMSAlarmNext.Client.Presentation.Modules.Monitoring.StationVisualState.Armed, treeRow.VisualState);
            Assert.Same(treeRow, monitor.Regions.SelectMany(r => r.Stations).Single(r => r.Id == held.Id));
            Assert.Equal(treeRow.VisualState, monitor.Stations.Single(r => r.Id == held.Id).VisualState); Assert.Equal(chosen, monitor.Selected!.Id);
            vm.Logout(); window.Content = null; window.Close();
        }
    }
    private static void Render(FrameworkElement root, string output, string name, int width, int height)
    {
        Layout(root, width, height);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var buffer = new MemoryStream(); encoder.Save(buffer);
        Assert.True(buffer.Length > 10000);
        // Ghi thay thế nguyên tử để trình xem ảnh đang mở không khoá thao tác truncate PNG.
        var target = Path.Combine(output, name + ".png");
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temporary, buffer.ToArray());
        File.Move(temporary, target, true);
    }
    private static void CheckResources(string repo)
    {
        var path = Path.Combine(repo, "src", "Clients", "CMSAlarmNext.Client", "Resources");
        var vi = XDocument.Load(Path.Combine(path, "Strings.resx")).Root!.Elements("data").Select(x => (string)x.Attribute("name")!).Order().ToArray();
        var en = XDocument.Load(Path.Combine(path, "Strings.en-US.resx")).Root!.Elements("data").Select(x => (string)x.Attribute("name")!).Order().ToArray();
        Assert.Equal(vi, en);
        // Mọi khoá Text[...] dùng trong XAML phải có trong resx (TextService trả về chính tên khoá khi thiếu, nhìn như chữ thật).
        var xamlKeys = Directory.EnumerateFiles(Path.Combine(repo, "src", "Clients", "CMSAlarmNext.Client"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"Text\[(\w+)\]").Select(m => m.Groups[1].Value)).Distinct();
        Assert.Empty(xamlKeys.Except(vi));
        var text = new TextService();
        foreach (var language in new[] { "vi", "en-US" })
        {
            text.SetLanguage(language);
            foreach (var key in vi) Assert.False(string.IsNullOrWhiteSpace(text[key]));
        }
        var source = Path.Combine(repo, "src", "Clients", "CMSAlarmNext.Client");
        var forbidden = new[] { "CmsAlarmNext.Desktop", "CmsAlarmNext.Server", "CmsAlarmNext.Infrastructure", "DeviceGateway", "Npgsql", "SignalR" };
        foreach (var project in new[] { source, source + ".Presentation", source + ".Services" })
        {
            var content = File.ReadAllText(Path.Combine(project, Path.GetFileName(project) + ".csproj"));
            foreach (var token in forbidden) Assert.DoesNotContain(token, content);
        }
    }
    private static string FindRepository()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "CmsAlarmNext.sln"))) return dir.FullName;
        throw new InvalidOperationException("Không tìm thấy repo.");
    }
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026,12,10,8,0,0,TimeSpan.Zero);
    }
}
