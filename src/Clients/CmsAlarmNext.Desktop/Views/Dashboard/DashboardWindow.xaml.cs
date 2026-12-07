using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Services;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop.Views.Dashboard;

/// <summary>
/// Cửa sổ Tổng quan riêng (kéo sang màn hình phụ) — chỉ gắn ViewModel; nội dung là <see cref="DashboardView"/> dùng chung với tab.
/// ViewModel sống theo phiên đăng nhập nên không bị huỷ khi đóng cửa sổ.
/// </summary>
public partial class DashboardWindow : FluentWindow
{
    public DashboardWindow(DashboardViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UseThemeBackground(this);
    }
}
