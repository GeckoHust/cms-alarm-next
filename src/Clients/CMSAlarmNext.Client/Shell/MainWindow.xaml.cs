using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
using CMSAlarmNext.Client.Presentation.Modules.Home;
namespace CMSAlarmNext.Client.Shell;
public partial class MainWindow : Window
{
    private WindowState _previousState;
    private WindowStyle _cameraPreviousStyle;
    private WindowState _cameraPreviousState;
    private bool _cameraFullscreen;
    public MainWindow(ClientViewModel viewModel)
    {
        InitializeComponent(); DataContext = viewModel;
        var popups = new CMSAlarmNext.Client.Services.AlarmPopupHost(viewModel, this);
        viewModel.PropertyChanged += ViewModelChanged;
        PreviewKeyDown += WindowKeyDown;
        Closed += (_, _) => { popups.Dispose(); viewModel.PropertyChanged -= ViewModelChanged; viewModel.Dispose(); };
    }
    private void ViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ClientViewModel.IsCameraFullscreen) || DataContext is not ClientViewModel vm || vm.IsCameraFullscreen == _cameraFullscreen) return;
        _cameraFullscreen = vm.IsCameraFullscreen;
        if (_cameraFullscreen)
        {
            _cameraPreviousStyle = WindowStyle; _cameraPreviousState = WindowState;
            WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized;
        }
        else { WindowStyle = _cameraPreviousStyle; WindowState = _cameraPreviousState; }
    }
    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        // Esc đóng drawer thông báo (drawer không tự đóng khi nhấp ra ngoài — V2-05 Q6).
        if (e.Key == Key.Escape && DataContext is ClientViewModel { IsNotificationsVisible: true } shell) { shell.NotificationsOpen = false; e.Handled = true; return; }
        if (DataContext is not ClientViewModel { CurrentContent: CameraViewModel camera }) return;
        if (e.Key == Key.F11) { camera.IsFullscreen = !camera.IsFullscreen; e.Handled = true; }
        else if (e.Key == Key.Escape)
        {
            if (camera.IsFullscreen) camera.IsFullscreen = false;
            else camera.ExitZoom();
            e.Handled = true;
        }
    }
    // Thanh tab ẩn thanh cuộn (thanh cuộn ngang đè lên chữ tab khi tab tràn): tự cuộn tới tab đang chọn, con lăn chuột cuộn ngang.
    private void WorkspaceTabsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WorkspaceTabs.SelectedItem is { } item) WorkspaceTabs.ScrollIntoView(item);
    }
    private void WorkspaceTabsMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (FindScrollViewer(WorkspaceTabs) is not { } viewer) return;
        viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset - e.Delta);
        e.Handled = true;
    }
    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer) return viewer;
            if (FindScrollViewer(child) is { } nested) return nested;
        }
        return null;
    }
    private void ToggleFullscreen(object sender, RoutedEventArgs e)
    {
        if (WindowStyle == WindowStyle.None) { WindowStyle = WindowStyle.SingleBorderWindow; WindowState = _previousState; }
        else { _previousState = WindowState; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
    }
}