using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Services;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop;

/// <summary>Cửa sổ chính (Fluent) — chỉ gắn ViewModel, không chứa logic.</summary>
public partial class MainWindow : FluentWindow
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UseThemeBackground(this);
    }
}
