using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;

namespace CmsAlarmNext.Core.Tests;

public sealed class AuthenticationServiceTests
{
    private const string Password = "Secret-2026";
    private static readonly RoleGrant AdminRole = new("Quản trị", true, []);
    private static readonly RoleGrant OperatorRole = new("Trực ban", false, [Permissions.ArmingControl]);

    private readonly InMemoryIdentityStore _store = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly RecordingAuditLog _audit = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 22, 1, 0, 0, TimeSpan.Zero));
    private readonly List<string> _warnings = [];

    private AuthenticationService CreateService() => new(_store, _hasher, _audit, _time, warning: _warnings.Add);

    private Task<AuthenticationResult> LoginAsync(AuthenticationService service, string login, string password) =>
        service.AuthenticateAsync(login, password, AccessChannel.ServerConsole, CancellationToken.None);

    [Fact]
    public async Task Correct_password_signs_in_with_role_permissions_and_case_insensitive_login()
    {
        var user = _store.Add("TrucBan1", _hasher.Hash(Password), OperatorRole);
        user.FailedLoginCount = 3;
        var service = CreateService();

        var result = await LoginAsync(service, "  trucban1 ", Password);

        Assert.Equal(AuthenticationStatus.Succeeded, result.Status);
        Assert.Equal("TrucBan1", result.User!.Login);
        Assert.False(result.User.Permissions.IsAdministrator);
        Assert.True(result.User.Permissions.Has(Permissions.ArmingControl));
        Assert.False(result.User.Permissions.Has(Permissions.DevicesManage));
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Equal(_time.Now, user.LastLoginAt);
        var record = Assert.Single(_audit.Records);
        Assert.Equal(IdentityAuditActions.LoginSucceeded, record.Action);
        Assert.Equal("TrucBan1", record.ActorLogin);
        Assert.Equal(AccessChannel.ServerConsole, record.Channel);
    }

    [Fact]
    public async Task Administrator_role_has_all_permissions()
    {
        _store.Add("admin", _hasher.Hash(Password), AdminRole);

        var result = await LoginAsync(CreateService(), "admin", Password);

        Assert.True(result.User!.Permissions.IsAdministrator);
    }

    [Fact]
    public async Task User_without_roles_signs_in_with_no_permissions()
    {
        _store.Add("viewer", _hasher.Hash(Password));

        var result = await LoginAsync(CreateService(), "viewer", Password);

        Assert.Equal(AuthenticationStatus.Succeeded, result.Status);
        Assert.Empty(result.User!.Permissions.Granted);
    }

    [Fact]
    public async Task Unknown_permission_in_role_is_not_granted_and_warned()
    {
        _store.Add("tech", _hasher.Hash(Password), new RoleGrant("Kỹ thuật", false, ["devices.old_tool", Permissions.DevicesManage]));

        var result = await LoginAsync(CreateService(), "tech", Password);

        Assert.True(result.User!.Permissions.Has(Permissions.DevicesManage));
        Assert.False(result.User.Permissions.Has("devices.old_tool"));
        Assert.Contains(_warnings, w => w.Contains("devices.old_tool", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unknown_user_is_invalid_still_spends_hash_time_and_is_audited()
    {
        var service = CreateService();

        var result = await LoginAsync(service, "ghost", Password);

        Assert.Equal(AuthenticationStatus.InvalidCredentials, result.Status);
        Assert.Equal(1, _hasher.VerifyCalls);
        var record = Assert.Single(_audit.Records);
        Assert.Equal(IdentityAuditActions.LoginFailed, record.Action);
        Assert.Equal("gh…(5 ký tự)", record.ActorLogin);   // review S1.2: tên không có tài khoản chỉ ghi dạng che
        Assert.DoesNotContain(Password, record.Detail ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Password_typed_into_the_login_box_never_reaches_the_audit_log()
    {
        _store.Add("trucban1", _hasher.Hash(Password), OperatorRole);

        await LoginAsync(CreateService(), "Ca-Truc-Dem-2026", "");
        await LoginAsync(CreateService(), "Ca-Truc-Dem-2026", "anything");

        var record = Assert.Single(_audit.Records);
        Assert.Equal("ca…(16 ký tự)", record.ActorLogin);
        Assert.DoesNotContain("truc-dem", (record.ActorLogin ?? "") + record.Detail + record.Target, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("abcd", "…(4 ký tự)")]
    [InlineData("abcde", "ab…(5 ký tự)")]
    [InlineData("x", "…(1 ký tự)")]
    public void Unknown_login_mask_keeps_only_two_characters_and_length(string login, string expected)
    {
        Assert.Equal(expected, AuthenticationService.MaskUnknownLogin(login));
    }

    [Fact]
    public async Task Existing_account_name_is_still_recorded_in_full()
    {
        _store.Add("trucban1", _hasher.Hash(Password), OperatorRole);

        await LoginAsync(CreateService(), "trucban1", "wrong");

        Assert.Equal("trucban1", Assert.Single(_audit.Records).ActorLogin);
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData("   ", Password)]
    [InlineData("admin", "")]
    public async Task Empty_input_is_invalid_without_touching_the_store(string login, string password)
    {
        _store.ThrowOnFind = new InvalidOperationException("không được gọi");

        var result = await LoginAsync(CreateService(), login, password);

        Assert.Equal(AuthenticationStatus.InvalidCredentials, result.Status);
        Assert.Empty(_audit.Records);
    }

    [Fact]
    public async Task Overlong_password_is_invalid_without_hashing()
    {
        _store.Add("admin", _hasher.Hash(Password), AdminRole);
        var hashesBefore = _hasher.HashCalls;

        var result = await LoginAsync(CreateService(), "admin", new string('x', PasswordPolicy.MaxLength + 1));

        Assert.Equal(AuthenticationStatus.InvalidCredentials, result.Status);
        Assert.Equal(0, _hasher.VerifyCalls);
        Assert.Equal(hashesBefore, _hasher.HashCalls);
    }

    [Fact]
    public async Task Disabled_user_is_reported_as_invalid_credentials()
    {
        var user = _store.Add("old", _hasher.Hash(Password), AdminRole);
        user.IsDisabled = true;

        var result = await LoginAsync(CreateService(), "old", Password);

        Assert.Equal(AuthenticationStatus.InvalidCredentials, result.Status);
        Assert.Equal(IdentityAuditActions.LoginFailed, Assert.Single(_audit.Records).Action);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_fifteen_minutes()
    {
        var user = _store.Add("admin", _hasher.Hash(Password), AdminRole);
        var service = CreateService();

        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(AuthenticationStatus.InvalidCredentials, (await LoginAsync(service, "admin", "wrong-" + i)).Status);
            Assert.Equal(i, user.FailedLoginCount);
        }

        var fifth = await LoginAsync(service, "admin", "wrong-5");

        Assert.Equal(AuthenticationStatus.LockedOut, fifth.Status);
        Assert.Equal(_time.Now.AddMinutes(15), fifth.LockedUntil);
        Assert.Equal(IdentityAuditActions.LockedOut, _audit.Records[^1].Action);
    }

    [Fact]
    public async Task Correct_password_is_rejected_while_locked_and_accepted_after_lock_expires()
    {
        var user = _store.Add("admin", _hasher.Hash(Password), AdminRole);
        user.LockoutEnd = _time.Now.AddMinutes(15);
        var service = CreateService();

        var locked = await LoginAsync(service, "admin", Password);
        _time.Advance(TimeSpan.FromMinutes(15));
        var afterExpiry = await LoginAsync(service, "admin", Password);

        Assert.Equal(AuthenticationStatus.LockedOut, locked.Status);
        Assert.Equal(IdentityAuditActions.RejectedLocked, _audit.Records[0].Action);
        Assert.Equal(AuthenticationStatus.Succeeded, afterExpiry.Status);
        Assert.Null(user.LockoutEnd);
    }

    [Fact]
    public async Task Successful_login_resets_the_failure_counter()
    {
        var user = _store.Add("admin", _hasher.Hash(Password), AdminRole);
        var service = CreateService();
        for (var i = 0; i < 4; i++)
        {
            await LoginAsync(service, "admin", "wrong");
        }

        await LoginAsync(service, "admin", Password);
        var afterReset = await LoginAsync(service, "admin", "wrong");

        Assert.Equal(AuthenticationStatus.InvalidCredentials, afterReset.Status);
        Assert.Equal(1, user.FailedLoginCount);
    }

    [Fact]
    public async Task Must_change_password_returns_change_required_without_session_or_counter_reset()
    {
        var user = _store.Add("admin", _hasher.Hash(Password), AdminRole);
        user.MustChangePassword = true;
        user.FailedLoginCount = 2;

        var result = await LoginAsync(CreateService(), "admin", Password);

        Assert.Equal(AuthenticationStatus.PasswordChangeRequired, result.Status);
        Assert.Null(result.User);
        Assert.Equal(2, user.FailedLoginCount);
        Assert.Null(user.LastLoginAt);
        Assert.Equal(IdentityAuditActions.PasswordChangeRequired, Assert.Single(_audit.Records).Action);
    }

    [Fact]
    public async Task Outdated_hash_is_rehashed_on_successful_login()
    {
        _hasher.Version = 1;
        var user = _store.Add("admin", _hasher.Hash(Password), AdminRole);
        _hasher.Version = 2;

        await LoginAsync(CreateService(), "admin", Password);

        Assert.Equal("fake$2$" + Password, user.PasswordHash);
    }

    [Fact]
    public async Task Store_failure_propagates_so_the_caller_fails_closed()
    {
        _store.Add("admin", _hasher.Hash(Password), AdminRole);
        _store.ThrowOnFind = new TimeoutException("CSDL không phản hồi");

        await Assert.ThrowsAsync<TimeoutException>(() => LoginAsync(CreateService(), "admin", Password));
    }

    [Fact]
    public async Task Audit_failure_propagates_so_the_caller_fails_closed()
    {
        _store.Add("admin", _hasher.Hash(Password), AdminRole);
        _audit.ThrowOnWrite = new InvalidOperationException("không ghi được nhật ký");

        await Assert.ThrowsAsync<InvalidOperationException>(() => LoginAsync(CreateService(), "admin", Password));
    }

    [Fact]
    public async Task Change_password_stores_new_hash_clears_flag_and_allows_login()
    {
        var user = _store.Add("admin", _hasher.Hash(DefaultAdministrator.Password), AdminRole);
        user.MustChangePassword = true;
        var service = CreateService();

        var change = await service.ChangePasswordAsync("ADMIN", DefaultAdministrator.Password, "New-pass-2026", AccessChannel.ServerConsole,
            CancellationToken.None);
        var login = await LoginAsync(service, "admin", "New-pass-2026");

        Assert.Equal(PasswordChangeStatus.Succeeded, change.Status);
        Assert.False(user.MustChangePassword);
        Assert.Equal(AuthenticationStatus.Succeeded, login.Status);
        Assert.Contains(IdentityAuditActions.PasswordChanged, _audit.Actions);
    }

    [Fact]
    public async Task Change_password_checks_policy_before_touching_the_store()
    {
        _store.ThrowOnFind = new InvalidOperationException("không được gọi");

        var result = await CreateService().ChangePasswordAsync("admin", "Old-pass-1", DefaultAdministrator.Password, AccessChannel.ServerConsole,
            CancellationToken.None);

        Assert.Equal(PasswordChangeStatus.PolicyViolation, result.Status);
        Assert.Contains(PasswordRuleViolation.DefaultPassword, result.Violations);
    }

    [Fact]
    public async Task Wrong_current_password_counts_towards_lockout()
    {
        var user = _store.Add("admin", _hasher.Hash(Password), AdminRole);
        var service = CreateService();

        PasswordChangeResult? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await service.ChangePasswordAsync("admin", "wrong", "New-pass-2026", AccessChannel.ServerConsole, CancellationToken.None);
        }

        Assert.Equal(PasswordChangeStatus.LockedOut, last!.Status);
        Assert.NotNull(user.LockoutEnd);
        Assert.Equal("fake$2$" + Password, user.PasswordHash);
        Assert.Contains(IdentityAuditActions.PasswordChangeFailed, _audit.Actions);
    }

    [Fact]
    public async Task Change_password_for_unknown_user_is_invalid_current_password()
    {
        var result = await CreateService().ChangePasswordAsync("ghost", "Old-pass-1", "New-pass-2026", AccessChannel.ServerConsole,
            CancellationToken.None);

        Assert.Equal(PasswordChangeStatus.InvalidCurrentPassword, result.Status);
    }

    [Fact]
    public async Task Default_administrator_is_created_once_with_forced_password_change()
    {
        var service = CreateService();

        var first = await service.EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None);
        var second = await service.EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None);
        var login = await LoginAsync(service, DefaultAdministrator.Login, DefaultAdministrator.Password);

        Assert.True(first);
        Assert.False(second);
        var admin = Assert.Single(_store.Users);
        Assert.True(admin.MustChangePassword);
        Assert.True(admin.Roles.Single().IsSystem);
        Assert.Equal(AuthenticationStatus.PasswordChangeRequired, login.Status);
        Assert.Equal(1, _audit.Actions.Count(a => a == IdentityAuditActions.DefaultAdministratorCreated));
    }

    [Fact]
    public async Task Default_administrator_is_not_recreated_after_users_were_removed()
    {
        _store.DefaultAdministratorMarked = true;

        var created = await CreateService().EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None);

        Assert.False(created);
        Assert.Empty(_store.Users);
    }

    [Fact]
    public async Task Default_administrator_is_not_created_when_users_exist()
    {
        _store.Add("someone", _hasher.Hash(Password));
        var hashesBefore = _hasher.HashCalls;

        var created = await CreateService().EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None);

        Assert.False(created);
        Assert.Equal(hashesBefore, _hasher.HashCalls);   // không băm khi không cần
    }

    [Fact]
    public async Task Sign_out_is_audited()
    {
        await CreateService().RecordSignOutAsync("admin", AccessChannel.ServerConsole, "Tự đăng xuất do không thao tác", CancellationToken.None);

        var record = Assert.Single(_audit.Records);
        Assert.Equal(IdentityAuditActions.LoggedOut, record.Action);
        Assert.Equal("admin", record.ActorLogin);
    }
}
