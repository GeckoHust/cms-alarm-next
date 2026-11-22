using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Identity;

/// <summary>
/// Xác thực khi tệp cấu hình CSDL có nhưng không dùng được (DB-01): luôn "không xác thực được" — KHÔNG rơi về tài khoản mẫu (fail-closed).
/// Người dùng sửa cấu hình qua hộp Cấu hình CSDL (mở không cần đăng nhập khi CSDL không kết nối được).
/// </summary>
internal sealed class UnavailableAuthService(string reason) : IAdminAuthService
{
    public Task<AuthResult> AuthenticateAsync(string login, string password, CancellationToken cancellationToken) =>
        Task.FromResult(AuthResult.Unavailable(reason));

    public Task<PasswordChangeResult> ChangePasswordAsync(string login, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
        Task.FromResult(PasswordChangeResult.Unavailable(reason));

    public void RecordSignOut(AdminUser user, SignOutReason reason)
    {
        // Không thể có phiên đăng nhập khi CSDL chưa dùng được
    }
}
