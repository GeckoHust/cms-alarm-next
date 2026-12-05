using System.Windows;
using System.Windows.Controls;
using CmsAlarmNext.Desktop.Presentation;

namespace CmsAlarmNext.Desktop.Views;

/// <summary>Trang đăng nhập. PasswordBox không binding được → chuyển mật khẩu sang ViewModel ở đây (chỉ việc của View).</summary>
public partial class LoginView : UserControl
{
    private bool _syncingPassword;

    public LoginView()
    {
        InitializeComponent();
        Loaded += (_, _) => UserNameBox.Focus();
        Unloaded += (_, _) => ClearPassword();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncingPassword)
        {
            return;
        }

        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = PasswordBox.Password;
        }
    }

    private void OnVisiblePasswordChanged(object sender, TextChangedEventArgs e)
    {
        if (!_syncingPassword && RevealButton.IsChecked == true)
        {
            PasswordBox.Password = VisiblePasswordBox.Text;
        }
    }

    private void OnRevealChanged(object sender, RoutedEventArgs e)
    {
        var reveal = RevealButton.IsChecked == true;
        _syncingPassword = true;
        VisiblePasswordBox.Text = reveal ? PasswordBox.Password : string.Empty;
        _syncingPassword = false;
        PasswordBox.Visibility = reveal ? Visibility.Collapsed : Visibility.Visible;
        VisiblePasswordBox.Visibility = reveal ? Visibility.Visible : Visibility.Collapsed;
        if (reveal)
        {
            VisiblePasswordBox.Focus();
            VisiblePasswordBox.CaretIndex = VisiblePasswordBox.Text.Length;
        }
        else
        {
            PasswordBox.Focus();
        }
    }

    public void ClearPassword()
    {
        _syncingPassword = true;
        PasswordBox.Clear();
        VisiblePasswordBox.Clear();
        _syncingPassword = false;
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = string.Empty;
        }
    }
}
