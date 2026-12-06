using System.Windows;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Views.Dashboard;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>
/// Cửa sổ Tổng quan: một bản, chủ là cửa sổ chính (đóng theo). Nhớ vị trí / cỡ / phóng to vào tuỳ chọn máy trạm khi đóng;
/// mở lại ở chỗ cũ nếu chỗ đó còn trên màn hình (rút màn thứ hai ⇒ về giữa cửa sổ chính).
/// </summary>
public sealed class DashboardWindowService : IDashboardWindowService
{
    private readonly IPreferences _preferences;
    private DashboardWindow? _window;

    public DashboardWindowService(IPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
    }

    public void Show(DashboardViewModel dashboard)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        if (_window is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return;
        }

        var window = new DashboardWindow(dashboard) { Owner = Application.Current.MainWindow };
        Restore(window);
        window.Closing += (_, _) => Remember(window);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
            {
                _window = null;
            }
        };
        _window = window;
        window.Show();
    }

    public void Close() => _window?.Close();

    private void Restore(Window window)
    {
        if (_preferences.Current.DashboardWindow is not { } saved
            || !saved.IsVisibleOn(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight))
        {
            return;
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = saved.Left;
        window.Top = saved.Top;
        window.Width = Math.Max(saved.Width, window.MinWidth);
        window.Height = Math.Max(saved.Height, window.MinHeight);
        if (saved.Maximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    private void Remember(Window window)
    {
        // Đang phóng to / thu nhỏ ⇒ nhớ khung thường (RestoreBounds) để lần sau bỏ phóng to vẫn đúng chỗ.
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.Width, window.Height)
            : window.RestoreBounds;
        if (bounds.IsEmpty)
        {
            return;
        }

        var saved = new WindowBounds(bounds.Left, bounds.Top, bounds.Width, bounds.Height, window.WindowState == WindowState.Maximized);
        _preferences.Update(p => p with { DashboardWindow = saved });
    }
}
