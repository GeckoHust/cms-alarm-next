namespace CmsAlarmNext.Server.Ui.Data;

public enum AuthOutcome
{
    Succeeded,
    InvalidCredentials,

    /// <summary>Không xác thực được (lỗi hệ thống, hết giờ…) — coi như từ chối (fail-closed).</summary>
    Unavailable,
}

public sealed record AdminUser(string Login, string DisplayName);

public sealed record AuthResult(AuthOutcome Outcome, AdminUser? User, string? Detail)
{
    public static AuthResult Success(AdminUser user) => new(AuthOutcome.Succeeded, user, null);

    public static AuthResult Invalid() => new(AuthOutcome.InvalidCredentials, null, null);

    public static AuthResult Unavailable(string? detail) => new(AuthOutcome.Unavailable, null, detail);
}

public enum SignOutReason
{
    Manual,
    Idle,
    Exit,
}

/// <summary>
/// Xác thực quản trị cho giao diện Server. Bản thật: UseCase đăng nhập dùng chung với API (kiểm quyền + ghi nhật ký ở lõi).
/// </summary>
public interface IAdminAuthService
{
    Task<AuthResult> AuthenticateAsync(string login, string password, CancellationToken cancellationToken);

    /// <summary>Báo lõi phiên quản trị đã kết thúc (để ghi nhật ký). Không ném lỗi ra giao diện.</summary>
    void RecordSignOut(AdminUser user, SignOutReason reason);
}
