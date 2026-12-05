using System.Windows;
using System.Windows.Controls;
using CmsAlarmNext.Desktop.Presentation;

namespace CmsAlarmNext.Desktop.Views;

/// <summary>Trang đăng nhập. PasswordBox không binding được → chuyển mật khẩu sang ViewModel ở đây (chỉ việc của View).</summary>
public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        Loaded += (_, _) => UserNameBox.Focus();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = PasswordBox.Password;
        }
    }
}
