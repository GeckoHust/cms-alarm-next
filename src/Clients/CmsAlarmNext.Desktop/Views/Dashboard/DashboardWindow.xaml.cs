using System.Windows.Threading;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Services;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop.Views.Dashboard;

/// <summary>
/// Cửa sổ Tổng quan — chỉ gắn ViewModel. Nhịp 1 giây (chỉ khi cửa sổ mở) gọi <see cref="DashboardViewModel.RefreshClock"/>
/// để thời gian chờ chạy; ViewModel sống theo phiên đăng nhập nên không bị huỷ khi đóng cửa sổ.
/// </summary>
public partial class DashboardWindow : FluentWindow
{
    private readonly DispatcherTimer _clock;

    public DashboardWindow(DashboardViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        _clock = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => viewModel.RefreshClock();
        Loaded += (_, _) =>
        {
            viewModel.RefreshClock();
            _clock.Start();
        };
        Closed += (_, _) => _clock.Stop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UseThemeBackground(this);
    }
}
