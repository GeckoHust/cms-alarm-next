namespace CmsAlarmNext.Core.Directory.Ports;

/// <summary>Kênh thao tác: giao diện Server (trong tiến trình) hay API (G1-A6).</summary>
public enum AccessChannel
{
    ServerConsole,
    Api,
}

/// <summary>Một dòng nhật ký thao tác. Không bao giờ chứa mật khẩu. Thời gian UTC.</summary>
public sealed record AuditRecord(
    DateTimeOffset OccurredAt,
    string? ActorLogin,
    AccessChannel Channel,
    string Action,
    string? Target,
    string? Detail);

/// <summary>Ghi nhật ký thao tác bền (bảng <c>audit_log</c>). Lỗi ghi ném ngoại lệ — UseCase đăng nhập coi là không xác thực được.</summary>
public interface IAuditLog
{
    Task WriteAsync(AuditRecord record, CancellationToken cancellationToken);
}

/// <summary>Mã hành động nhật ký của đăng nhập (ổn định, lưu vào CSDL).</summary>
public static class IdentityAuditActions
{
    public const string LoginSucceeded = "login_succeeded";
    public const string LoginFailed = "login_failed";
    public const string LockedOut = "login_locked_out";
    public const string RejectedLocked = "login_rejected_locked";
    public const string PasswordChangeRequired = "login_password_change_required";
    public const string PasswordChanged = "password_changed";
    public const string PasswordChangeFailed = "password_change_failed";
    public const string LoggedOut = "logged_out";
    public const string DefaultAdministratorCreated = "default_admin_created";

    // Trang Người dùng (DN-02)
    public const string UserCreated = "user_created";
    public const string UserUpdated = "user_updated";
    public const string UserDisabled = "user_disabled";
    public const string UserEnabled = "user_enabled";
    public const string UserPasswordReset = "user_password_reset";
    public const string UserUnlocked = "user_unlocked";
    public const string UserDeleted = "user_deleted";
    public const string RoleCreated = "role_created";
    public const string RoleUpdated = "role_updated";
    public const string RoleDeleted = "role_deleted";
}
