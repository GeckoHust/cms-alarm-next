using System.Globalization;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;

namespace CmsAlarmNext.Core.Directory.UseCases;

public enum AuthenticationStatus
{
    Succeeded,
    InvalidCredentials,
    LockedOut,

    /// <summary>Mật khẩu đúng nhưng phải đổi trước khi dùng (tài khoản mặc định) — chưa tạo phiên.</summary>
    PasswordChangeRequired,
}

public sealed record AuthenticatedUser(long Id, string Login, string DisplayName, PermissionSet Permissions);

public sealed record AuthenticationResult(AuthenticationStatus Status, AuthenticatedUser? User = null, DateTimeOffset? LockedUntil = null);

public enum PasswordChangeStatus
{
    Succeeded,
    InvalidCurrentPassword,
    LockedOut,
    PolicyViolation,
}

public sealed record PasswordChangeResult(
    PasswordChangeStatus Status,
    IReadOnlyList<PasswordRuleViolation> Violations,
    DateTimeOffset? LockedUntil = null);

/// <summary>
/// UseCase đăng nhập, đổi mật khẩu, tạo quản trị mặc định (kế hoạch đăng nhập mục 3.4, 3.5). Dùng chung cho giao diện Server và API (G1-A6).
/// Lỗi lưu trữ / nhật ký không bắt ở đây: ném ra để nơi gọi trả "không xác thực được" (fail-closed).
/// Băm mật khẩu tốn CPU — nơi gọi từ luồng giao diện phải chuyển sang thread pool.
/// </summary>
public sealed class AuthenticationService
{
    // Kiểm với chuỗi băm giả khi không có / không dùng được tài khoản: thời gian trả lời như khi sai mật khẩu
    private const string DummyPassword = "cmsnext-dummy-password-9f1c";

    private readonly IIdentityStore _store;
    private readonly IPasswordHasher _hasher;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;
    private readonly LockoutPolicy _lockout;
    private readonly Action<string>? _warning;
    private readonly Lazy<string> _dummyHash;

    /// <param name="warning">Cảnh báo không chặn (vd vai trò có khoá quyền lạ) — nơi cài đặt ghi log.</param>
    public AuthenticationService(
        IIdentityStore store,
        IPasswordHasher hasher,
        IAuditLog audit,
        TimeProvider time,
        LockoutPolicy? lockout = null,
        Action<string>? warning = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _hasher = hasher ?? throw new ArgumentNullException(nameof(hasher));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _lockout = lockout ?? LockoutPolicy.Default;
        _warning = warning;
        _dummyHash = new Lazy<string>(() => _hasher.Hash(DummyPassword), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public LockoutPolicy Lockout => _lockout;

    public async Task<AuthenticationResult> AuthenticateAsync(
        string? login, string? password, AccessChannel channel, CancellationToken cancellationToken)
    {
        var check = await VerifyCredentialsAsync(login, password, channel, IdentityAuditActions.LoginFailed, "Đăng nhập", cancellationToken)
            .ConfigureAwait(false);
        if (check.User is not { } user)
        {
            return new AuthenticationResult(check.LockedUntil is null ? AuthenticationStatus.InvalidCredentials : AuthenticationStatus.LockedOut,
                LockedUntil: check.LockedUntil);
        }

        if (user.MustChangePassword)
        {
            // Chưa tạo phiên, chưa đặt lại bộ đếm: lần đổi mật khẩu ngay sau đó sẽ đặt lại
            await AuditAsync(channel, user.Login, IdentityAuditActions.PasswordChangeRequired, null,
                "Mật khẩu đúng, phải đổi mật khẩu trước khi dùng", cancellationToken).ConfigureAwait(false);
            return new AuthenticationResult(AuthenticationStatus.PasswordChangeRequired);
        }

        var permissions = PermissionSet.FromRoles(user.Roles, (role, permission) =>
            _warning?.Invoke($"Vai trò '{role}' có khoá quyền không có trong danh mục '{permission}' — bỏ qua, không cấp"));
        var rehashed = check.RehashNeeded ? _hasher.Hash(password!) : null;
        await _store.RecordSuccessfulLoginAsync(user.Id, Now, rehashed, cancellationToken).ConfigureAwait(false);
        await AuditAsync(channel, user.Login, IdentityAuditActions.LoginSucceeded, null,
            permissions.IsAdministrator ? "Vai trò quản trị" : $"{permissions.Granted.Count} quyền", cancellationToken).ConfigureAwait(false);
        return new AuthenticationResult(AuthenticationStatus.Succeeded, new AuthenticatedUser(user.Id, user.Login, user.DisplayName, permissions));
    }

    /// <summary>
    /// Đổi mật khẩu: kiểm chính sách trước (không chạm CSDL), sau đó kiểm mật khẩu hiện tại theo đúng luồng đăng nhập
    /// (sai thì tính vào bộ đếm, có thể bị khoá).
    /// </summary>
    public async Task<PasswordChangeResult> ChangePasswordAsync(
        string? login, string? currentPassword, string? newPassword, AccessChannel channel, CancellationToken cancellationToken)
    {
        var violations = PasswordPolicy.Validate(newPassword, login?.Trim() ?? string.Empty, currentPassword);
        if (violations.Count > 0)
        {
            return new PasswordChangeResult(PasswordChangeStatus.PolicyViolation, violations);
        }

        var check = await VerifyCredentialsAsync(login, currentPassword, channel, IdentityAuditActions.PasswordChangeFailed, "Đổi mật khẩu",
            cancellationToken).ConfigureAwait(false);
        if (check.User is not { } user)
        {
            return check.LockedUntil is null
                ? new PasswordChangeResult(PasswordChangeStatus.InvalidCurrentPassword, [])
                : new PasswordChangeResult(PasswordChangeStatus.LockedOut, [], check.LockedUntil);
        }

        var hash = _hasher.Hash(newPassword!);
        await _store.UpdatePasswordAsync(user.Id, hash, Now, cancellationToken).ConfigureAwait(false);
        await AuditAsync(channel, user.Login, IdentityAuditActions.PasswordChanged, user.Login,
            user.MustChangePassword ? "Đổi mật khẩu bắt buộc (lần đăng nhập đầu)" : "Tự đổi mật khẩu", cancellationToken).ConfigureAwait(false);
        return new PasswordChangeResult(PasswordChangeStatus.Succeeded, []);
    }

    /// <summary>
    /// Tạo <c>admin</c> / mật khẩu mặc định (buộc đổi lần đầu) khi CSDL chưa có người dùng và chưa từng tạo. Chạy lại an toàn.
    /// </summary>
    /// <returns>true nếu vừa tạo.</returns>
    public async Task<bool> EnsureDefaultAdministratorAsync(AccessChannel channel, CancellationToken cancellationToken)
    {
        if (!await _store.IsDefaultAdministratorNeededAsync(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var seed = new DefaultAdministratorSeed(DefaultAdministrator.Login, DefaultAdministrator.DisplayName,
            _hasher.Hash(DefaultAdministrator.Password), DefaultAdministrator.SystemRoleName);
        if (!await _store.TryCreateDefaultAdministratorAsync(seed, Now, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await AuditAsync(channel, null, IdentityAuditActions.DefaultAdministratorCreated, DefaultAdministrator.Login,
            "Tạo tài khoản quản trị mặc định — phải đổi mật khẩu ở lần đăng nhập đầu", cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task RecordSignOutAsync(string login, AccessChannel channel, string detail, CancellationToken cancellationToken) =>
        AuditAsync(channel, login, IdentityAuditActions.LoggedOut, null, detail, cancellationToken);

    private DateTimeOffset Now => _time.GetUtcNow();

    private async Task<CredentialCheck> VerifyCredentialsAsync(
        string? login, string? password, AccessChannel channel, string failedAction, string context, CancellationToken cancellationToken)
    {
        var normalized = LoginName.Normalize(login);
        if (normalized is null || string.IsNullOrEmpty(password) || password.Length > PasswordPolicy.MaxLength)
        {
            // Không thể là tài khoản / mật khẩu hợp lệ nào: không chạm CSDL
            return CredentialCheck.Invalid;
        }

        var user = await _store.FindByLoginAsync(normalized, cancellationToken).ConfigureAwait(false);
        var now = Now;
        if (user is null)
        {
            _hasher.Verify(_dummyHash.Value, password);
            await AuditAsync(channel, MaskUnknownLogin(normalized), failedAction, null, $"{context}: không có tài khoản", cancellationToken)
                .ConfigureAwait(false);
            return CredentialCheck.Invalid;
        }

        if (_lockout.IsLockedOut(user.LockoutEnd, now))
        {
            await AuditAsync(channel, user.Login, IdentityAuditActions.RejectedLocked, null,
                $"{context}: tài khoản đang khoá đến {Utc(user.LockoutEnd!.Value)}", cancellationToken).ConfigureAwait(false);
            return CredentialCheck.Locked(user.LockoutEnd!.Value);
        }

        if (user.IsDisabled)
        {
            _hasher.Verify(_dummyHash.Value, password);
            await AuditAsync(channel, user.Login, failedAction, null, $"{context}: tài khoản bị vô hiệu hoá", cancellationToken)
                .ConfigureAwait(false);
            return CredentialCheck.Invalid;
        }

        var verification = _hasher.Verify(user.PasswordHash, password);
        if (verification == PasswordVerification.Failed)
        {
            var state = await _store.RegisterFailedLoginAsync(user.Id, _lockout, now, cancellationToken).ConfigureAwait(false);
            if (_lockout.IsLockedOut(state.LockoutEnd, now))
            {
                await AuditAsync(channel, user.Login, IdentityAuditActions.LockedOut, null,
                    $"{context}: sai mật khẩu {_lockout.MaxFailedAttempts} lần liên tiếp — khoá đến {Utc(state.LockoutEnd!.Value)}",
                    cancellationToken).ConfigureAwait(false);
                return CredentialCheck.Locked(state.LockoutEnd!.Value);
            }

            await AuditAsync(channel, user.Login, failedAction, null,
                $"{context}: sai mật khẩu (lần {state.FailedLoginCount}/{_lockout.MaxFailedAttempts})", cancellationToken).ConfigureAwait(false);
            return CredentialCheck.Invalid;
        }

        return new CredentialCheck(user, null, verification == PasswordVerification.SuccessRehashNeeded);
    }

    private Task AuditAsync(AccessChannel channel, string? actor, string action, string? target, string detail, CancellationToken cancellationToken) =>
        _audit.WriteAsync(new AuditRecord(Now, actor, channel, action, target, detail), cancellationToken);

    /// <summary>
    /// Tên gõ vào mà không có tài khoản nào có thể là MẬT KHẨU gõ nhầm ô (review S1.2) — nhật ký chỉ giữ 2 ký tự đầu và độ dài (ngắn ≤ 4 ký tự: chỉ độ dài),
    /// vẫn đủ để nhận ra dò tên hàng loạt.
    /// </summary>
    internal static string MaskUnknownLogin(string normalizedLogin) =>
        normalizedLogin.Length <= 4
            ? $"…({normalizedLogin.Length} ký tự)"
            : $"{normalizedLogin[..2]}…({normalizedLogin.Length} ký tự)";

    private static string Utc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

    /// <summary>User khác null = mật khẩu đúng; LockedUntil khác null = đang khoá; cả hai null = sai.</summary>
    private sealed record CredentialCheck(UserAccount? User, DateTimeOffset? LockedUntil, bool RehashNeeded)
    {
        public static CredentialCheck Invalid { get; } = new(null, null, false);

        public static CredentialCheck Locked(DateTimeOffset until) => new(null, until, false);
    }
}
