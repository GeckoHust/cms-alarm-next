using System.Globalization;
using System.Resources;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Identity;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using UiPasswordChangeResult = CmsAlarmNext.Server.Ui.Data.PasswordChangeResult;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>DN-01: phiên + quyền theo thao tác (fail-closed), đổi mật khẩu, chữ VI / EN.</summary>
public sealed class AdminSessionPermissionTests
{
    private readonly FakeAuthService _auth = new();
    private readonly RecordingErrorReporter _errors = new();

    [Fact]
    public async Task Locked_out_and_password_change_required_do_not_sign_in()
    {
        var session = new AdminSession(_auth, _errors);
        var until = DateTimeOffset.UtcNow.AddMinutes(15);

        _auth.Authenticate = (_, _) => AuthResult.LockedOut(until);
        var locked = await session.LoginAsync("admin", "x", CancellationToken.None);
        _auth.Authenticate = (_, _) => AuthResult.PasswordChangeRequired();
        var mustChange = await session.LoginAsync("admin", "x", CancellationToken.None);

        Assert.Equal(AuthOutcome.LockedOut, locked.Outcome);
        Assert.Equal(until, locked.LockedUntil);
        Assert.Equal(AuthOutcome.PasswordChangeRequired, mustChange.Outcome);
        Assert.False(session.IsLoggedIn);
    }

    [Fact]
    public void Nothing_is_allowed_when_not_logged_in()
    {
        var session = new AdminSession(_auth, _errors);

        Assert.All(UiOperation.All, op => Assert.False(session.Can(op)));
    }

    [Fact]
    public async Task Operations_follow_the_user_permissions()
    {
        var user = new AdminUser("trucban1", "Trực ban 1")
        {
            Permissions = PermissionSet.FromRoles([new RoleGrant("Trực ban", false, [Permissions.ArmingControl])]),
        };
        _auth.Authenticate = (_, _) => AuthResult.Success(user);
        var session = new AdminSession(_auth, _errors);
        await session.LoginAsync("trucban1", "x", CancellationToken.None);

        Assert.True(session.Can(UiOperation.Login));
        Assert.True(session.Can(UiOperation.Arm));
        Assert.True(session.Can(UiOperation.Disarm));
        Assert.False(session.Can(UiOperation.DeviceAdd));
        Assert.False(session.Can(UiOperation.Exit));
        Assert.False(session.Can(UiOperation.ExportSupport));
    }

    [Fact]
    public async Task User_without_declared_permissions_can_only_log_in()
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(new AdminUser("viewer", "Viewer"));
        var session = new AdminSession(_auth, _errors);
        await session.LoginAsync("viewer", "x", CancellationToken.None);

        Assert.All(UiOperation.All.Where(op => op != UiOperation.Login), op => Assert.False(session.Can(op)));
    }

    [Fact]
    public async Task Administrator_can_do_every_operation()
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(new AdminUser("admin", "admin") { Permissions = PermissionSet.Administrator });
        var session = new AdminSession(_auth, _errors);
        await session.LoginAsync("admin", "x", CancellationToken.None);

        Assert.All(UiOperation.All, op => Assert.True(session.Can(op)));
    }

    [Theory]
    [InlineData("", "old")]
    [InlineData("  ", "old")]
    [InlineData("admin", "")]
    public async Task Change_password_with_empty_login_or_current_password_does_not_call_the_service(string login, string current)
    {
        var called = false;
        _auth.ChangePassword = (_, _, _) =>
        {
            called = true;
            return UiPasswordChangeResult.Success();
        };

        var result = await new AdminSession(_auth, _errors).ChangePasswordAsync(login, current, "New-pass-2026", CancellationToken.None);

        Assert.Equal(PasswordChangeOutcome.InvalidCurrentPassword, result.Outcome);
        Assert.False(called);
    }

    [Fact]
    public async Task Change_password_error_is_fail_closed_and_reported()
    {
        _auth.ThrowOnChangePassword = new TimeoutException("CSDL không phản hồi");

        var result = await new AdminSession(_auth, _errors).ChangePasswordAsync("admin", "old", "New-pass-2026", CancellationToken.None);

        Assert.Equal(PasswordChangeOutcome.Unavailable, result.Outcome);
        Assert.Single(_errors.Reports);
    }
}

public sealed class UiOperationTests
{
    private static readonly ResourceManager Resources = new("CmsAlarmNext.Server.Ui.Resources.Strings", typeof(UiText).Assembly);

    [Fact]
    public void Every_Op_text_key_has_an_operation_with_a_known_permission()
    {
        // Thao tác mới thêm chữ Op_* mà quên khai báo quyền → test đỏ (kế hoạch mục 3.2 luật 5)
        var opKeys = UiText.AllKeys().Where(k => k.StartsWith("Op_", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var declared = UiOperation.All.Select(o => o.TextKey).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(opKeys.Except(declared));
        Assert.Empty(declared.Except(opKeys));
        Assert.Equal(declared.Count, UiOperation.All.Count);
        Assert.All(UiOperation.All.Where(o => o != UiOperation.Login), o => Assert.True(Permissions.IsKnown(o.Permission), o.TextKey));
        Assert.Null(UiOperation.Login.Permission);
    }

    [Fact]
    public void Every_password_rule_and_outcome_has_text_in_both_languages()
    {
        foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
        {
            UiText.SetCulture(culture);
            UiText.ResetMissingKeys();
            foreach (var violation in Enum.GetValues<PasswordRuleViolation>())
            {
                var text = ChangePasswordDialog.ViolationText(violation);
                Assert.False(text.StartsWith("Pwd_", StringComparison.Ordinal), $"{violation} ({culture.Name}) chưa có chữ");
            }

            foreach (var outcome in Enum.GetValues<PasswordChangeOutcome>().Where(o => o != PasswordChangeOutcome.Succeeded))
            {
                Assert.False(string.IsNullOrWhiteSpace(ChangePasswordDialog.ErrorText(
                    new UiPasswordChangeResult(outcome, [PasswordRuleViolation.TooShort], DateTimeOffset.UtcNow))));
            }

            foreach (var outcome in Enum.GetValues<AuthOutcome>().Where(o => o is not (AuthOutcome.Succeeded or AuthOutcome.PasswordChangeRequired)))
            {
                Assert.False(string.IsNullOrWhiteSpace(LoginDialog.ErrorText(new AuthResult(outcome, null, null, DateTimeOffset.UtcNow))));
            }

            Assert.Empty(UiText.MissingKeys);
        }

        UiText.SetCulture(UiText.Vietnamese);
    }

    [Fact]
    public void Lockout_message_shows_the_unlock_time()
    {
        UiText.SetCulture(UiText.English);
        try
        {
            var until = new DateTimeOffset(2026, 11, 22, 3, 15, 0, TimeSpan.Zero);

            var text = LoginDialog.ErrorText(AuthResult.LockedOut(until));

            Assert.Contains(UiFormat.Time(until), text, StringComparison.Ordinal);
        }
        finally
        {
            UiText.SetCulture(UiText.Vietnamese);
        }
    }

    [Fact]
    public void English_and_Vietnamese_header_texts_no_longer_say_administrator_only()
    {
        // GD-01b: như VMS — tên đăng nhập + trạng thái + gợi ý bấm
        Assert.Equal("{0} (Signed in) - Click to sign out / change password",
            Resources.GetString("Header_LoggedIn", CultureInfo.GetCultureInfo("en-US")));
        Assert.Equal("{0} (Đã đăng nhập) - Bấm để đăng xuất / đổi mật khẩu",
            Resources.GetString("Header_LoggedIn", CultureInfo.InvariantCulture));
    }
}

/// <summary>Nối giao diện ↔ UseCase Core (không cần CSDL): ánh xạ kết quả, thử lại khởi tạo, nhật ký đăng xuất.</summary>
public sealed class ServerConsoleAuthServiceTests
{
    private const string Password = "Ca-truc-2026";

    private readonly OneUserStore _store = new();
    private readonly PlainHasher _hasher = new();
    private readonly MemoryAuditLog _audit = new();
    private readonly RecordingErrorReporter _errors = new();

    private ServerConsoleAuthService CreateService() =>
        new(new AuthenticationService(_store, _hasher, _audit, TimeProvider.System), _errors);

    [Fact]
    public async Task Successful_login_carries_the_role_permissions_to_the_ui()
    {
        _store.User = NewUser(new RoleGrant("Trực ban", false, [Permissions.ArmingControl]));
        var session = new AdminSession(CreateService(), _errors);

        var result = await session.LoginAsync("TrucBan1", Password, CancellationToken.None);

        Assert.Equal(AuthOutcome.Succeeded, result.Outcome);
        Assert.True(session.Can(UiOperation.Arm));
        Assert.False(session.Can(UiOperation.DeviceDelete));
    }

    [Fact]
    public async Task Lockout_and_forced_change_are_mapped()
    {
        _store.User = NewUser() with { LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(10) };
        var service = CreateService();
        var locked = await service.AuthenticateAsync("trucban1", Password, CancellationToken.None);

        _store.User = NewUser() with { MustChangePassword = true };
        var mustChange = await service.AuthenticateAsync("trucban1", Password, CancellationToken.None);

        Assert.Equal(AuthOutcome.LockedOut, locked.Outcome);
        Assert.NotNull(locked.LockedUntil);
        Assert.Equal(AuthOutcome.PasswordChangeRequired, mustChange.Outcome);
    }

    [Fact]
    public async Task Database_error_makes_login_unavailable_and_initialization_is_retried()
    {
        _store.ThrowOnDefaultCheck = new TimeoutException("CSDL không phản hồi");
        _store.User = NewUser();
        var service = CreateService();
        var session = new AdminSession(service, _errors);

        var failed = await session.LoginAsync("trucban1", Password, CancellationToken.None);
        _store.ThrowOnDefaultCheck = null;
        var retried = await session.LoginAsync("trucban1", Password, CancellationToken.None);

        Assert.Equal(AuthOutcome.Unavailable, failed.Outcome);
        Assert.Single(_errors.Reports);
        Assert.Equal(AuthOutcome.Succeeded, retried.Outcome);
    }

    [Fact]
    public async Task Policy_violation_is_mapped_for_the_dialog()
    {
        _store.User = NewUser();

        var result = await CreateService().ChangePasswordAsync("trucban1", Password, "short", CancellationToken.None);

        Assert.Equal(PasswordChangeOutcome.PolicyViolation, result.Outcome);
        Assert.Contains(PasswordRuleViolation.TooShort, result.Violations);
    }

    [Fact]
    public void Sign_out_is_written_in_the_background_and_can_be_awaited_before_exit()
    {
        _store.User = NewUser();
        var service = CreateService();

        service.RecordSignOut(new AdminUser("trucban1", "Trực ban 1"), SignOutReason.Exit);

        Assert.True(service.WaitForPendingWrites(TimeSpan.FromSeconds(5)));
        var record = Assert.Single(_audit.Records);
        Assert.Equal(IdentityAuditActions.LoggedOut, record.Action);
        Assert.Equal("Thoát giao diện", record.Detail);
    }

    [Fact]
    public async Task Audit_is_mirrored_to_the_operation_log_page_with_readable_labels()
    {
        var feed = new DemoAuditFeed(TimeProvider.System);
        var before = feed.GetSince(0).Count;
        var mirror = new MirroringAuditLog(_audit, feed);

        await mirror.WriteAsync(new AuditRecord(DateTimeOffset.UtcNow, "admin", AccessChannel.ServerConsole, IdentityAuditActions.LockedOut, null,
            "Đăng nhập: sai mật khẩu 5 lần liên tiếp"), CancellationToken.None);

        var entry = feed.GetSince(0)[before];
        Assert.Equal("Khoá tạm tài khoản", entry.Action);
        Assert.Equal(AuditSource.ServerConsole, entry.Source);
        Assert.Single(_audit.Records);
    }

    private UserAccount NewUser(params RoleGrant[] roles) =>
        new(7, "TrucBan1", "Trực ban 1", _hasher.Hash(Password), false, false, 0, null, roles);

    private sealed class PlainHasher : IPasswordHasher
    {
        public string Hash(string password) => "plain$" + password;

        public PasswordVerification Verify(string passwordHash, string password) =>
            passwordHash == "plain$" + password ? PasswordVerification.Success : PasswordVerification.Failed;
    }

    private sealed class MemoryAuditLog : IAuditLog
    {
        public List<AuditRecord> Records { get; } = [];

        public Task WriteAsync(AuditRecord record, CancellationToken cancellationToken)
        {
            lock (Records)
            {
                Records.Add(record);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Lưu trữ một người dùng — đủ để thử phần nối; luật lưu trữ đầy đủ có test ở Core.Tests / Infrastructure.Tests.</summary>
    private sealed class OneUserStore : IIdentityStore
    {
        public UserAccount? User { get; set; }

        public Exception? ThrowOnDefaultCheck { get; set; }

        public Task<UserAccount?> FindByLoginAsync(string normalizedLogin, CancellationToken cancellationToken) =>
            Task.FromResult(User is { } u && u.Login.ToLowerInvariant() == normalizedLogin ? u : null);

        public Task<FailedLoginState> RegisterFailedLoginAsync(long userId, LockoutPolicy policy, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(new FailedLoginState(1, null));

        public Task RecordSuccessfulLoginAsync(long userId, DateTimeOffset now, string? rehashedPassword, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task UpdatePasswordAsync(long userId, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<bool> IsDefaultAdministratorNeededAsync(CancellationToken cancellationToken) =>
            ThrowOnDefaultCheck is null ? Task.FromResult(false) : Task.FromException<bool>(ThrowOnDefaultCheck);

        public Task<bool> TryCreateDefaultAdministratorAsync(DefaultAdministratorSeed seed, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }
}
