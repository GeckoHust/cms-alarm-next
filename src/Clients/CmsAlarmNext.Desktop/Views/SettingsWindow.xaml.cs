using CmsAlarmNext.Desktop.Presentation.Settings;
using CmsAlarmNext.Desktop.Services;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop.Views;

/// <summary>
/// Cửa sổ Cài đặt (modal). Chỉ gắn ViewModel và đóng khi lưu xong; Hủy / X / Esc đóng với kết quả "không lưu" —
/// việc trả lại ngôn ngữ / bộ nền do <c>MainViewModel</c> gọi <see cref="SettingsViewModel.Cancel"/>.
/// </summary>
public partial class SettingsWindow : FluentWindow
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        viewModel.Saved += OnSaved;
        Closed += (_, _) => viewModel.Saved -= OnSaved;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UseThemeBackground(this);
    }

    private void OnSaved(object? sender, EventArgs e) => DialogResult = true;
}
