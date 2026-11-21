using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Security;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class AdminSessionTests
{
    private static readonly AdminUser Admin = new("admin", "Quản trị");

    private readonly FakeAuthService _auth = new();
    private readonly RecordingErrorReporter _errors = new();

    [Fact]
    public async Task Successful_login_signs_in_and_raises_changed()
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(Admin);
        var session = new AdminSession(_auth, _errors);
        var changes = 0;
        session.Changed += (_, _) => changes++;

        var result = await session.LoginAsync(" admin ", "secret", CancellationToken.None);

        Assert.Equal(AuthOutcome.Succeeded, result.Outcome);
        Assert.True(session.IsLoggedIn);
        Assert.Equal(Admin, session.CurrentUser);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task Wrong_password_does_not_sign_in()
    {
        var session = new AdminSession(_auth, _errors);

        var result = await session.LoginAsync("admin", "wrong", CancellationToken.None);

        Assert.Equal(AuthOutcome.InvalidCredentials, result.Outcome);
        Assert.False(session.IsLoggedIn);
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("   ", "x")]
    [InlineData("admin", "")]
    public async Task Empty_credentials_are_rejected_without_calling_the_service(string login, string password)
    {
        var called = false;
        _auth.Authenticate = (_, _) =>
        {
            called = true;
            return AuthResult.Success(Admin);
        };
        var session = new AdminSession(_auth, _errors);

        var result = await session.LoginAsync(login, password, CancellationToken.None);

        Assert.Equal(AuthOutcome.InvalidCredentials, result.Outcome);
        Assert.False(called);
        Assert.False(session.IsLoggedIn);
    }

    [Fact]
    public async Task Service_error_is_fail_closed_and_reported()
    {
        _auth.ThrowOnAuthenticate = new TimeoutException("CSDL không phản hồi");
        var session = new AdminSession(_auth, _errors);

        var result = await session.LoginAsync("admin", "secret", CancellationToken.None);

        Assert.Equal(AuthOutcome.Unavailable, result.Outcome);
        Assert.False(session.IsLoggedIn);
        Assert.Single(_errors.Reports);
    }

    [Fact]
    public async Task Success_without_user_is_treated_as_unavailable()
    {
        _auth.Authenticate = (_, _) => new AuthResult(AuthOutcome.Succeeded, null, null);
        var session = new AdminSession(_auth, _errors);

        var result = await session.LoginAsync("admin", "secret", CancellationToken.None);

        Assert.Equal(AuthOutcome.Unavailable, result.Outcome);
        Assert.False(session.IsLoggedIn);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        _auth.ThrowOnAuthenticate = new OperationCanceledException();
        var session = new AdminSession(_auth, _errors);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.LoginAsync("admin", "secret", cts.Token));
        Assert.False(session.IsLoggedIn);
    }

    [Fact]
    public async Task Logout_records_reason_and_raises_changed_once()
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(Admin);
        var session = new AdminSession(_auth, _errors);
        await session.LoginAsync("admin", "secret", CancellationToken.None);
        var changes = 0;
        session.Changed += (_, _) => changes++;

        session.Logout(SignOutReason.Idle);
        session.Logout(SignOutReason.Manual);

        Assert.False(session.IsLoggedIn);
        Assert.Equal(1, changes);
        Assert.Equal([(Admin, SignOutReason.Idle)], _auth.SignOuts);
    }

    [Fact]
    public async Task Logout_still_signs_out_when_recording_fails()
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(Admin);
        _auth.ThrowOnSignOut = new InvalidOperationException("ghi nhật ký lỗi");
        var session = new AdminSession(_auth, _errors);
        await session.LoginAsync("admin", "secret", CancellationToken.None);

        session.Logout(SignOutReason.Manual);

        Assert.False(session.IsLoggedIn);
        Assert.Single(_errors.Reports);
    }

    [Theory]
    [InlineData(29, 30, false)]
    [InlineData(30, 30, true)]
    [InlineData(45, 30, true)]
    [InlineData(999, 0, false)]
    [InlineData(999, -1, false)]
    public async Task Idle_logout_rule(int idleMinutes, int timeoutMinutes, bool expected)
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(Admin);
        var session = new AdminSession(_auth, _errors) { IdleTimeout = TimeSpan.FromMinutes(timeoutMinutes) };
        await session.LoginAsync("admin", "secret", CancellationToken.None);

        Assert.Equal(expected, session.ShouldLogoutForIdle(TimeSpan.FromMinutes(idleMinutes)));
    }

    [Fact]
    public void Idle_rule_never_fires_when_not_logged_in()
    {
        var session = new AdminSession(_auth, _errors);

        Assert.False(session.ShouldLogoutForIdle(TimeSpan.FromDays(1)));
    }
}
