using System.ComponentModel;
using System.Windows;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Services;
using CmsAlarmNext.Desktop.Views;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop;

/// <summary>Cửa sổ chính (Fluent) — chỉ gắn ViewModel, không chứa logic.</summary>
public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private LoginWindow? _loginWindow;
    private bool _closed;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => QueueLogin();
        viewModel.PropertyChanged += OnPageChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            viewModel.PropertyChanged -= OnPageChanged;
        };
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.CurrentPage))
        {
            return;
        }

        if (_viewModel.CurrentPage is LoginViewModel)
        {
            QueueLogin();
        }
        else
        {
            _loginWindow?.Complete();
        }
    }

    private void QueueLogin() => Dispatcher.BeginInvoke(new Action(ShowLogin));

    private void OnOpenLogin(object sender, RoutedEventArgs e) => ShowLogin();

    private void ShowLogin()
    {
        if (_closed || _loginWindow is not null || _viewModel.CurrentPage is not LoginViewModel login)
        {
            return;
        }

        _loginWindow = new LoginWindow(login) { Owner = this };
        try
        {
            _loginWindow.ShowDialog();
        }
        finally
        {
            _loginWindow = null;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UseThemeBackground(this);
    }
}
