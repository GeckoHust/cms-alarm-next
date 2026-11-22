using System.Security.Cryptography;
using System.Text;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Xác thực MẪU cho bản mẫu giao diện — một tài khoản cố định (toàn quyền) ghi trong <c>Demo/README.md</c>.
/// Chỉ dùng khi chạy không có <c>--db</c>. Đăng nhập thật: <c>Identity/ServerConsoleAuthService</c> (DN-01). Phải gỡ trước khi phát hành.
/// </summary>
internal sealed class DemoAdminAuthService(DemoAuditFeed audit) : IAdminAuthService
{
    internal const string DemoLogin = "admin";
    internal const string DemoPassword = "demo-1234";
    private static readonly byte[] DemoPasswordBytes = Encoding.UTF8.GetBytes(DemoPassword);

    public async Task<AuthResult> AuthenticateAsync(string login, string password, CancellationToken cancellationToken)
    {
        // Giả lập thời gian gọi lõi để thấy trạng thái "đang kiểm tra" trên hộp đăng nhập
        await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken).ConfigureAwait(false);

        var loginOk = string.Equals(login, DemoLogin, StringComparison.OrdinalIgnoreCase);
        var passwordOk = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(password), DemoPasswordBytes);
        if (loginOk && passwordOk)
        {
            audit.Record(DemoLogin, AuditSource.ServerConsole, "Đăng nhập", "Giao diện Server");
            return AuthResult.Success(new AdminUser(DemoLogin, "admin (mẫu)") { Permissions = PermissionSet.Administrator });
        }

        audit.Record(login, AuditSource.ServerConsole, "Đăng nhập sai", "Giao diện Server");
        return AuthResult.Invalid();
    }

    /// <summary>Bản mẫu không lưu mật khẩu — đổi mật khẩu có ở đăng nhập thật (chạy với <c>--db</c>).</summary>
    public Task<PasswordChangeResult> ChangePasswordAsync(string login, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
        Task.FromResult(PasswordChangeResult.NotSupported());

    public void RecordSignOut(AdminUser user, SignOutReason reason) =>
        audit.Record(user.Login, AuditSource.ServerConsole, "Đăng xuất", reason switch
        {
            SignOutReason.Idle => "Tự đăng xuất do không thao tác",
            SignOutReason.Exit => "Thoát giao diện",
            _ => "Đăng xuất tay",
        });
}
