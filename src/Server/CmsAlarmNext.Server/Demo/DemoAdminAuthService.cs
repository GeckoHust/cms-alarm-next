using System.Security.Cryptography;
using System.Text;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Xác thực MẪU cho bản mẫu giao diện — một tài khoản cố định ghi trong <c>Demo/README.md</c>.
/// KHÔNG dùng cho bản phát hành: bản thật là UseCase đăng nhập (mật khẩu băm trong CSDL, kiểm quyền, khoá khi sai nhiều lần).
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
            return AuthResult.Success(new AdminUser(DemoLogin, "admin (mẫu)"));
        }

        audit.Record(login, AuditSource.ServerConsole, "Đăng nhập sai", "Giao diện Server");
        return AuthResult.Invalid();
    }

    public void RecordSignOut(AdminUser user, SignOutReason reason) =>
        audit.Record(user.Login, AuditSource.ServerConsole, "Đăng xuất", reason switch
        {
            SignOutReason.Idle => "Tự đăng xuất do không thao tác",
            SignOutReason.Exit => "Thoát giao diện",
            _ => "Đăng xuất tay",
        });
}
