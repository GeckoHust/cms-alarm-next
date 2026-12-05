namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class LoginViewModelTests
{
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeAuthentication _auth = new();
    private readonly FakePreferences _preferences = new();
    private readonly ServerEndpoint _endpoint = new(new Uri("http://localhost:5080/"));

    [Theory]
    [InlineData("", "secret")]
    [InlineData("   ", "secret")]
    [InlineData("user", "")]
    public async Task Missing_fields_show_error_without_calling_service(string userName, string password)
    {
        using var vm = Create();
        vm.UserName = userName;
        vm.Password = password;

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Empty(_auth.Calls);
        Assert.True(vm.HasError);
        Assert.Equal("[vi] Login_Error_Required", vm.ErrorText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ftp://192.168.1.10/")]
    [InlineData("http://")]
    [InlineData("http://server:5080/?x=1")]
    public async Task Invalid_server_address_shows_error_without_calling_service(string address)
    {
        using var vm = Create();
        vm.ServerAddress = address;
        vm.UserName = "user";
        vm.Password = "secret";

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Empty(_auth.Calls);
        Assert.Equal("[vi] Login_Error_ServerAddress", vm.ErrorText);
        Assert.Equal(new Uri("http://localhost:5080/"), _endpoint.Address);
    }

    [Theory]
    [InlineData(LoginError.InvalidCredentials, "Login_Error_InvalidCredentials")]
    [InlineData(LoginError.ServerUnavailable, "Login_Error_ServerUnavailable")]
    [InlineData(LoginError.NotSupported, "Login_Error_NotSupported")]
    public async Task Failure_shows_matching_error_and_keeps_password_for_retry(LoginError error, string key)
    {
        using var vm = Create();
        vm.UserName = " user ";
        vm.Password = "secret";
        _auth.NextResult.SetResult(LoginResult.Failure(error));
        var loggedIn = false;
        vm.LoggedIn += (_, _) => loggedIn = true;

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.False(loggedIn);
        Assert.Equal($"[vi] {key}", vm.ErrorText);
        Assert.Equal(("user", "secret"), _auth.Calls.Single());
        Assert.Equal("secret", vm.Password);

        // Địa chỉ chưa đăng nhập được thì không nhớ.
        Assert.Null(_preferences.Current.ServerAddress);
    }

    [Fact]
    public async Task Busy_while_sending_blocks_second_submit()
    {
        using var vm = Create();
        vm.UserName = "user";
        vm.Password = "secret";

        var first = vm.LoginCommand.ExecuteAsync(null);

        Assert.True(vm.IsBusy);
        Assert.False(vm.LoginCommand.CanExecute(null));

        _auth.NextResult.SetResult(LoginResult.Success(new UserSession("user", "user")));
        await first;
        Assert.False(vm.IsBusy);
        Assert.Single(_auth.Calls);
    }

    [Fact]
    public async Task Success_raises_logged_in_clears_password_and_remembers_server()
    {
        using var vm = Create(isFakeApi: true);
        vm.ServerAddress = " 192.168.1.10:5080 ";
        vm.UserName = "user";
        vm.Password = "secret";
        UserSession? session = null;
        vm.LoggedIn += (_, s) => session = s;
        _auth.NextResult.SetResult(LoginResult.Success(new UserSession("user", "Người dùng")));

        await vm.LoginCommand.ExecuteAsync(null);

        Assert.Equal("Người dùng", session?.DisplayName);
        Assert.Equal(string.Empty, vm.Password);
        Assert.False(vm.HasError);
        Assert.True(vm.IsFakeApi);
        Assert.Equal("http://192.168.1.10:5080/", vm.ServerAddress);
        Assert.Equal(new Uri("http://192.168.1.10:5080/"), _endpoint.Address);
        Assert.Equal("http://192.168.1.10:5080/", _preferences.Current.ServerAddress);
    }

    [Fact]
    public void Starts_with_current_server_address()
    {
        using var vm = Create();

        Assert.Equal("http://localhost:5080/", vm.ServerAddress);
    }

    [Fact]
    public async Task Error_text_follows_language_switch()
    {
        using var vm = Create();
        await vm.LoginCommand.ExecuteAsync(null);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _localizer.SetLanguage(Languages.English);

        Assert.Contains(nameof(LoginViewModel.ErrorText), raised);
        Assert.Equal("[en] Login_Error_Required", vm.ErrorText);
    }

    [Fact]
    public void Dispose_unsubscribes_from_localizer()
    {
        var vm = Create();
        Assert.Equal(1, _localizer.SubscriberCount);

        vm.Dispose();

        Assert.Equal(0, _localizer.SubscriberCount);
    }

    private LoginViewModel Create(bool isFakeApi = false) => new(_auth, _localizer, isFakeApi, _endpoint, _preferences);

    [Fact]
    public void Language_selection_applies_and_saves_without_remembering_server()
    {
        using var vm = Create();
        vm.ServerAddress = "http://other-server:5080/";
        vm.Language = Languages.English;

        Assert.Equal(Languages.English, _localizer.Language);
        Assert.Equal(Languages.English, _preferences.Current.Language);
        Assert.Null(_preferences.Current.ServerAddress);
        Assert.Empty(_auth.Calls);
        vm.Language = Languages.English;
        Assert.Equal(1, _preferences.SaveCount);
    }

    [Fact]
    public void Invalid_language_is_ignored_and_external_change_updates_binding()
    {
        using var vm = Create();
        vm.Language = "unsupported";
        Assert.Equal(Languages.Vietnamese, vm.Language);
        Assert.Equal(0, _preferences.SaveCount);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        _localizer.SetLanguage(Languages.English);
        Assert.Equal(Languages.English, vm.Language);
        Assert.Contains(nameof(LoginViewModel.Language), raised);
    }
}
