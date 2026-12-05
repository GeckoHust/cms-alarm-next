using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class MainViewModelTests
{
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeAuthentication _auth = new();
    private readonly FakePreferences _preferences = new();
    private readonly FakeThemeService _theme = new();
    private FakeSettingsDialog _dialog = new(_ => false);
    private readonly List<TestPage> _pages = [];

    [Fact]
    public void Starts_at_login_page_not_logged_in()
    {
        using var vm = CreateShell();

        Assert.IsType<LoginViewModel>(vm.CurrentPage);
        Assert.False(vm.IsLoggedIn);
        Assert.False(vm.LogoutCommand.CanExecute(null));
    }

    [Fact]
    public async Task Successful_login_opens_and_loads_home_page_and_logout_returns_to_login()
    {
        using var vm = CreateShell();
        var login = (LoginViewModel)vm.CurrentPage;
        await LoginAsync(login, "trucban", "Trực ban 1");

        var home = Assert.IsType<TestPage>(vm.CurrentPage);
        Assert.Equal("Trực ban 1", home.Session.DisplayName);
        Assert.Equal(1, home.LoadCount);
        Assert.True(vm.IsLoggedIn);
        Assert.True(vm.LogoutCommand.CanExecute(null));

        await vm.LogoutCommand.ExecuteAsync(null);

        Assert.IsType<LoginViewModel>(vm.CurrentPage);
        Assert.NotSame(login, vm.CurrentPage);
        Assert.False(vm.IsLoggedIn);
        Assert.True(home.Disposed);
        Assert.Equal(1, _auth.LogoutCount);
    }

    [Fact]
    public async Task Old_login_page_releases_localizer_after_navigation()
    {
        using var vm = CreateShell();
        var before = _localizer.SubscriberCount;

        await LoginAsync((LoginViewModel)vm.CurrentPage, "a", "a");

        // Trang đăng nhập cũ huỷ đăng ký localizer — không rò khi đăng nhập / đăng xuất nhiều lần.
        Assert.Equal(before - 1, _localizer.SubscriberCount);
    }

    [Fact]
    public void Open_settings_save_keeps_choice_and_releases_localizer()
    {
        var subscribersBefore = _localizer.SubscriberCount;
        using var vm = CreateShell(settings =>
        {
            settings.SelectedTheme = settings.ThemeOptions.Single(o => o.Value == BackgroundThemes.Slate);
            settings.SelectedLanguage = settings.LanguageOptions.Single(o => o.Value == Languages.English);
            settings.SaveCommand.Execute(null);
            return true;
        });
        var subscribersWithShell = _localizer.SubscriberCount;

        vm.OpenSettingsCommand.Execute(null);

        Assert.Single(_dialog.Shown);
        Assert.Equal(BackgroundThemes.Slate, _theme.Current);
        Assert.Equal(Languages.English, _localizer.Language);
        Assert.Equal("slate", _preferences.Current.BackgroundTheme);
        Assert.Equal(Languages.English, _preferences.Current.Language);
        Assert.Equal(1, _preferences.SaveCount);
        // Hộp Cài đặt huỷ đăng ký localizer khi đóng — không rò khi mở nhiều lần.
        Assert.Equal(subscribersWithShell, _localizer.SubscriberCount);
        Assert.True(subscribersWithShell > subscribersBefore);
    }

    [Fact]
    public void Closing_settings_without_save_restores_theme_and_language()
    {
        // Đóng bằng X / Esc: cửa sổ trả false, ViewModel chưa tự Hủy ⇒ shell phải trả lại.
        using var vm = CreateShell(settings =>
        {
            settings.SelectedTheme = settings.ThemeOptions.Single(o => o.Value == BackgroundThemes.Plum);
            settings.SelectedLanguage = settings.LanguageOptions.Single(o => o.Value == Languages.English);
            return false;
        });

        vm.OpenSettingsCommand.Execute(null);

        Assert.Equal(BackgroundThemes.Default, _theme.Current);
        Assert.Equal(new[] { BackgroundThemes.Plum, BackgroundThemes.Default }, _theme.Applied);
        Assert.Equal(Languages.Vietnamese, _localizer.Language);
        Assert.Equal(0, _preferences.SaveCount);
    }

    [Fact]
    public void Fake_flag_comes_from_options()
    {
        using var vm = CreateShell(options: new ClientOptions { UseFakeApi = true });

        Assert.True(vm.IsFakeApi);
        Assert.True(((LoginViewModel)vm.CurrentPage).IsFakeApi);
    }

    private async Task LoginAsync(LoginViewModel login, string userName, string displayName)
    {
        login.UserName = userName;
        login.Password = "secret";
        _auth.NextResult.SetResult(LoginResult.Success(new UserSession(userName, displayName)));
        await login.LoginCommand.ExecuteAsync(null);
    }

    private MainViewModel CreateShell(Func<SettingsViewModel, bool>? interactWithSettings = null, ClientOptions? options = null)
    {
        _dialog = new FakeSettingsDialog(interactWithSettings ?? (_ => false));
        return new(
            _auth,
            _localizer,
            new ServerStatusViewModel(new FakeHealthProbe(), _localizer, new FakeTimeProvider()),
            options ?? new ClientOptions(),
            new ServerEndpoint(new Uri("http://localhost:5080/")),
            _preferences,
            _theme,
            _dialog,
            CreatePage);
    }

    private ObservableObject CreatePage(UserSession session)
    {
        var page = new TestPage(session);
        _pages.Add(page);
        return page;
    }
}
