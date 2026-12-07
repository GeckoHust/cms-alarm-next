using System.Windows;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.Desktop.Services;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop.Views;

/// <summary>Hộp "Bản đồ Offline" (modal, VMC-2). Chỉ gắn ViewModel và đóng khi lưu xong; Hủy / X / Esc đóng không lưu.</summary>
public partial class OfflineMapWindow : FluentWindow
{
    public OfflineMapWindow(OfflineMapViewModel viewModel)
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

/// <summary>Mở hộp "Bản đồ Offline" trên cửa sổ chính.</summary>
public sealed class OfflineMapDialog : IOfflineMapDialog
{
    public bool Show(OfflineMapViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        var window = new OfflineMapWindow(viewModel) { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true;
    }
}
