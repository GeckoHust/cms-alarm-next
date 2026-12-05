using CmsAlarmNext.Desktop.Presentation;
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
}
