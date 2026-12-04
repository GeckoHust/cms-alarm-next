using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Infrastructure.Identity;
using CmsAlarmNext.Server.Identity;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Đăng nhập + trang Người dùng của bản mẫu (chạy không <c>--db</c>, DN-02): lõi thật (<see cref="AuthenticationService"/>,
/// <see cref="UserAdministrationService"/>) trên kho trong bộ nhớ. Người dùng tạo ra đăng nhập được, thử được quyền; mất khi thoát.
/// Tài khoản mẫu ghi trong <c>Demo/README.md</c>. Phải gỡ trước khi phát hành (như mọi thứ trong thư mục này).
/// </summary>
internal static class DemoIdentity
{
    internal const string DemoLogin = "admin";
    internal const string DemoPassword = "demo-1234";

    /// <summary>Bản mẫu băm ít vòng (dữ liệu chỉ nằm trong bộ nhớ) cho đăng nhập nhanh; CSDL thật dùng số vòng mặc định.</summary>
    internal const int HashIterations = 10_000;

    internal const string SampleRoleName = "Trực ban";

    public static IdentityServices Create(DemoAuditFeed audit, DemoLogFeed logs, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(logs);
        var hasher = new Pbkdf2PasswordHasher(HashIterations);
        var store = new MemoryIdentityStore();
        var administrators = store.AddRole(DefaultAdministrator.SystemRoleName, isSystem: true, []);
        store.AddRole(SampleRoleName, isSystem: false, [Permissions.ArmingControl, Permissions.MapEdit], "Vai trò mẫu: ARM / DISARM, sửa bản đồ");
        store.AddUser(DemoLogin, "admin (mẫu)", hasher.Hash(DemoPassword), mustChangePassword: false, administrators);

        var authentication = new AuthenticationService(store, hasher, new MirroringAuditLog(null, audit), time,
            warning: message => logs.Write(UiLogLevel.Warning, "Identity", message));
        var users = new UserCatalog(new UserAdministrationService(store, hasher, time), record => MirroringAuditLog.Mirror(audit, record), logs);
        return new IdentityServices(new ServerConsoleAuthService(authentication, logs), users);
    }
}
