using CmsAlarmNext.Core.Directory.Model;

namespace CmsAlarmNext.Server.Ui.Data;

public enum AuthOutcome
{
    Succeeded,
    InvalidCredentials,

    /// <summary>Không xác thực được (lỗi hệ thống, hết giờ…) — coi như từ chối (fail-closed).</summary>
    Unavailable,

    /// <summary>Tài khoản tạm khoá do sai mật khẩu nhiều lần — xem <see cref="AuthResult.LockedUntil"/>.</summary>
    LockedOut,

    /// <summary>Mật khẩu đúng nhưng phải đặt mật khẩu mới trước khi dùng — chưa có phiên.</summary>
    PasswordChangeRequired,
}

/// <summary>
/// Người dùng đã đăng nhập giao diện Server. <see cref="Permissions"/> mặc định rỗng: không khai báo quyền thì không làm được gì (fail-closed).
/// </summary>
public sealed record AdminUser(string Login, string DisplayName)
{
    public PermissionSet Permissions { get; init; } = PermissionSet.None;

    public bool HasPermission(string permission) => Permissions.Has(permission);
}

public sealed record AuthResult(AuthOutcome Outcome, AdminUser? User, string? Detail, DateTimeOffset? LockedUntil = null)
{
    public static AuthResult Success(AdminUser user) => new(AuthOutcome.Succeeded, user, null);

    public static AuthResult Invalid() => new(AuthOutcome.InvalidCredentials, null, null);

    public static AuthResult Unavailable(string? detail) => new(AuthOutcome.Unavailable, null, detail);

    public static AuthResult LockedOut(DateTimeOffset until) => new(AuthOutcome.LockedOut, null, null, until);

    public static AuthResult PasswordChangeRequired() => new(AuthOutcome.PasswordChangeRequired, null, null);
}

public enum PasswordChangeOutcome
{
    Succeeded,
    InvalidCurrentPassword,
    PolicyViolation,
    LockedOut,
    Unavailable,

    /// <summary>Nguồn xác thực không hỗ trợ đổi mật khẩu (bản mẫu).</summary>
    NotSupported,
}

public sealed record PasswordChangeResult(
    PasswordChangeOutcome Outcome,
    IReadOnlyList<PasswordRuleViolation> Violations,
    DateTimeOffset? LockedUntil = null,
    string? Detail = null)
{
    public static PasswordChangeResult Success() => new(PasswordChangeOutcome.Succeeded, []);

    public static PasswordChangeResult InvalidCurrent() => new(PasswordChangeOutcome.InvalidCurrentPassword, []);

    public static PasswordChangeResult Policy(IReadOnlyList<PasswordRuleViolation> violations) => new(PasswordChangeOutcome.PolicyViolation, violations);

    public static PasswordChangeResult LockedOut(DateTimeOffset until) => new(PasswordChangeOutcome.LockedOut, [], until);

    public static PasswordChangeResult Unavailable(string? detail) => new(PasswordChangeOutcome.Unavailable, [], null, detail);

    public static PasswordChangeResult NotSupported() => new(PasswordChangeOutcome.NotSupported, []);
}

public enum SignOutReason
{
    Manual,
    Idle,
    Exit,
}

/// <summary>
/// Xác thực cho giao diện Server. Bản thật: UseCase đăng nhập dùng chung với API (kiểm quyền + ghi nhật ký ở lõi).
/// </summary>
public interface IAdminAuthService
{
    Task<AuthResult> AuthenticateAsync(string login, string password, CancellationToken cancellationToken);

    /// <summary>Đổi mật khẩu (tự đổi, hoặc đổi bắt buộc sau <see cref="AuthOutcome.PasswordChangeRequired"/>).</summary>
    Task<PasswordChangeResult> ChangePasswordAsync(string login, string currentPassword, string newPassword, CancellationToken cancellationToken);

    /// <summary>Báo lõi phiên quản trị đã kết thúc (để ghi nhật ký). Không ném lỗi ra giao diện.</summary>
    void RecordSignOut(AdminUser user, SignOutReason reason);
}
