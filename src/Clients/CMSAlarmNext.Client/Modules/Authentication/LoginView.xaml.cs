using System.Windows;
using System.Windows.Controls;
using CMSAlarmNext.Client.Presentation.Modules.Home;
namespace CMSAlarmNext.Client.Modules.Authentication;
public partial class LoginView : UserControl
{
    public LoginView() { InitializeComponent(); Unloaded += (_, _) => ClearPassword(); }
    private async void SignIn(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ClientViewModel vm) return;
        var password = ShowPassword.IsChecked == true ? PlainPassword.Text : Password.Password;
        await vm.LoginAsync(password);
        ClearPassword();
    }
    private void ClearPassword() { Password.Clear(); PlainPassword.Clear(); }
    private void PasswordVisibilityChanged(object sender, RoutedEventArgs e)
    {
        if (Password is null || PlainPassword is null) return;
        var show = ShowPassword.IsChecked == true;
        if (show) PlainPassword.Text = Password.Password; else Password.Password = PlainPassword.Text;
        Password.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        PlainPassword.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
}
