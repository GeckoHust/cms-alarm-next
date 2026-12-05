using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Services;
using Wpf.Ui.Controls;

namespace CmsAlarmNext.Desktop.Views;

/// <summary>Hộp đăng nhập có chủ sở hữu; đóng chỉ sau khi chuyển trang hoặc khi không đang gửi.</summary>
public partial class LoginWindow : FluentWindow
{
    private readonly LoginViewModel _viewModel;
    private bool _completed;

    public LoginWindow(LoginViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        MaxHeight = SystemParameters.WorkArea.Height;
        // Esc bắt ở KeyDown (nổi lên): danh sách ngôn ngữ đang mở tự xử lý Esc trước (đóng danh sách, Handled) ⇒ không đóng cả hộp.
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !e.Handled)
            {
                Close();
                e.Handled = true;
            }
        };
        Closed += (_, _) => LoginContent.ClearPassword();
    }

    public void Complete()
    {
        _completed = true;
        DialogResult = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Tránh kết quả đăng nhập đến sau khi người dùng đã đóng hộp.
        if (_viewModel.IsBusy && !_completed)
        {
            e.Cancel = true;
        }
        base.OnClosing(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UseThemeBackground(this);
    }
}
