using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CmsAlarmNext.Desktop.Presentation.Dashboard;

namespace CmsAlarmNext.Desktop.Views.Dashboard;

/// <summary>
/// Nội dung Tổng quan (tab màn trực ban + cửa sổ riêng). Chỉ việc của giao diện: chọn bố cục gọn theo bề ngang và nhịp đồng hồ 1 giây
/// (chỉ chạy khi đang hiện) gọi <see cref="DashboardViewModel.RefreshClock"/>.
/// </summary>
public partial class DashboardView : UserControl
{
    /// <summary>Bề ngang dưới mức này ⇒ bố cục gọn (ô số 3 × 2, thống kê xuống dưới).</summary>
    public const double CompactWidth = 1000;

    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(DashboardView), new PropertyMetadata(false));

    private readonly DispatcherTimer _clock;

    public DashboardView()
    {
        InitializeComponent();
        _clock = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => RefreshClock();
        SizeChanged += (_, e) => IsCompact = e.NewSize.Width < CompactWidth;

        // Tab không chọn / cửa sổ đóng ⇒ không hiện ⇒ dừng nhịp.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                RefreshClock();
                _clock.Start();
            }
            else
            {
                _clock.Stop();
            }
        };
        Unloaded += (_, _) => _clock.Stop();
    }

    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    private void RefreshClock() => (DataContext as DashboardViewModel)?.RefreshClock();
}
