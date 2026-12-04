using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>
/// Trang Người dùng (DN-02) với PostgreSQL thật — chỉ chạy khi đặt <c>CMSNEXT_TEST_DB</c> (CSDL <c>cmsnext_test_*</c>), xem <see cref="DatabaseIntegrationTests"/>.
/// CẢNH BÁO: XOÁ SẠCH schema public của CSDL đó.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class UserAdminStoreIntegrationTests
{
    private const string TempPassword = "Tam-thoi-2026";
    private static readonly UserAdminActor Admin = new("admin", AccessChannel.ServerConsole);

    [Fact]
    public async Task Users_and_roles_round_trip_with_audit_in_the_same_transaction()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var (auth, admin) = await CreateServicesAsync(options);
        var roleResult = await admin.SaveRoleAsync(Admin, null, new RoleDraft("Kỹ thuật", "Lắp đặt", [Permissions.DevicesManage]), CancellationToken.None);
        Assert.True(roleResult.Succeeded);
        var directory = await admin.LoadAsync(CancellationToken.None);
        var role = Assert.Single(directory.Roles, r => !r.IsSystem);
        Assert.Equal([Permissions.DevicesManage], role.Permissions);

        var create = await admin.CreateUserAsync(Admin, new UserDraft("KyThuat1", "Kỹ thuật 1", [role.Id]), TempPassword, CancellationToken.None);
        Assert.True(create.Succeeded);
        directory = await admin.LoadAsync(CancellationToken.None);
        var user = Assert.Single(directory.Users, u => u.Login == "KyThuat1");
        Assert.True(user.MustChangePassword);
        Assert.Equal([role.Id], user.RoleIds);

        // Lần đăng nhập đầu: phải đổi mật khẩu; đổi xong thì có đúng quyền của vai trò
        var first = await auth.AuthenticateAsync("kythuat1", TempPassword, AccessChannel.ServerConsole, CancellationToken.None);
        Assert.Equal(AuthenticationStatus.PasswordChangeRequired, first.Status);
        await auth.ChangePasswordAsync("kythuat1", TempPassword, "Mat-khau-moi-1", AccessChannel.ServerConsole, CancellationToken.None);
        var login = await auth.AuthenticateAsync("kythuat1", "Mat-khau-moi-1", AccessChannel.ServerConsole, CancellationToken.None);
        Assert.Equal(AuthenticationStatus.Succeeded, login.Status);
        Assert.True(login.User!.Permissions.Has(Permissions.DevicesManage));
        Assert.False(login.User.Permissions.Has(Permissions.RulesManage));

        // Xoá vai trò đang dùng bị chặn; sửa, vô hiệu, đặt lại mật khẩu, xoá người dùng
        Assert.Equal(UserAdminProblem.RoleInUse, (await admin.DeleteRoleAsync(Admin, role.Id, CancellationToken.None)).Problem);
        Assert.True((await admin.UpdateUserAsync(Admin, user.Id, new UserDraft("", "Kỹ thuật ca đêm", []), CancellationToken.None)).Succeeded);
        Assert.True((await admin.SetUserDisabledAsync(Admin, user.Id, true, CancellationToken.None)).Succeeded);
        Assert.Equal(AuthenticationStatus.InvalidCredentials,
            (await auth.AuthenticateAsync("kythuat1", "Mat-khau-moi-1", AccessChannel.ServerConsole, CancellationToken.None)).Status);
        Assert.True((await admin.ResetPasswordAsync(Admin, user.Id, TempPassword, CancellationToken.None)).Succeeded);
        Assert.True((await admin.SaveRoleAsync(Admin, role.Id, new RoleDraft("Kỹ thuật", null, [Permissions.CamerasManage]), CancellationToken.None))
            .Succeeded);
        Assert.True((await admin.DeleteUserAsync(Admin, user.Id, CancellationToken.None)).Succeeded);
        Assert.True((await admin.DeleteRoleAsync(Admin, role.Id, CancellationToken.None)).Succeeded);

        directory = await admin.LoadAsync(CancellationToken.None);
        Assert.Equal("admin", Assert.Single(directory.Users).Login);
        Assert.True(Assert.Single(directory.Roles).IsSystem);
        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        Assert.False(await db.UserRoles.AnyAsync(r => r.UserId == user.Id));
        var audits = (await db.AuditLog.OrderBy(a => a.Id).ToListAsync())
            .Where(a => a.Action.StartsWith("user_", StringComparison.Ordinal) || a.Action.StartsWith("role_", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(
            [
                IdentityAuditActions.RoleCreated, IdentityAuditActions.UserCreated, IdentityAuditActions.UserUpdated, IdentityAuditActions.UserDisabled,
                IdentityAuditActions.UserPasswordReset, IdentityAuditActions.RoleUpdated, IdentityAuditActions.UserDeleted, IdentityAuditActions.RoleDeleted,
            ],
            audits.Select(a => a.Action));
        Assert.All(audits, a => Assert.Equal("admin", a.ActorLogin));
        Assert.All(audits, a => Assert.Equal(EfAuditLog.SourceName(AccessChannel.ServerConsole), a.Source));
        Assert.DoesNotContain(audits, a => $"{a.Target} {a.Detail}".Contains(TempPassword, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_administrators_disabling_each_other_at_the_same_time_leave_one_active()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var (_, admin) = await CreateServicesAsync(options);
        var systemRole = Assert.Single((await admin.LoadAsync(CancellationToken.None)).Roles, r => r.IsSystem).Id;
        Assert.True((await admin.CreateUserAsync(Admin, new UserDraft("admin2", "", [systemRole]), TempPassword, CancellationToken.None)).Succeeded);
        var directory = await admin.LoadAsync(CancellationToken.None);
        var first = directory.Users.Single(u => u.Login == "admin").Id;
        var second = directory.Users.Single(u => u.Login == "admin2").Id;

        for (var round = 0; round < 5; round++)
        {
            // Không có khoá + kiểm lại trong giao dịch: cả hai cùng thấy "còn người kia" ⇒ cả hai bị vô hiệu
            var results = await Task.WhenAll(
                Task.Run(() => admin.SetUserDisabledAsync(Admin, second, true, CancellationToken.None)),
                Task.Run(() => admin.SetUserDisabledAsync(new UserAdminActor("admin2", AccessChannel.ServerConsole), first, true, CancellationToken.None)));

            Assert.Single(results, r => r.Succeeded);
            var after = await admin.LoadAsync(CancellationToken.None);
            Assert.True(AdministratorRules.HasActiveAdministrator(after.AdminStates()));

            // Kích hoạt lại người bị vô hiệu cho vòng sau (người còn hoạt động làm)
            var active = after.Users.Single(u => !u.IsDisabled);
            var disabled = after.Users.Single(u => u.IsDisabled);
            Assert.True((await admin.SetUserDisabledAsync(new UserAdminActor(active.Login, AccessChannel.ServerConsole), disabled.Id, false,
                CancellationToken.None)).Succeeded);
        }
    }

    [Fact]
    public async Task Administrator_role_is_never_changed_even_if_a_change_slips_through()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var (_, admin) = await CreateServicesAsync(options);
        var systemRole = Assert.Single((await admin.LoadAsync(CancellationToken.None)).Roles, r => r.IsSystem).Id;
        var store = new EfUserAdminStore(options);

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ExecuteAsync(
            _ => UserAdminDecision.Apply(new DeleteRoleChange(systemRole), new AuditRecord(DateTimeOffset.UtcNow, "x", AccessChannel.ServerConsole,
                IdentityAuditActions.RoleDeleted, "x", "x")),
            DateTimeOffset.UtcNow, CancellationToken.None));

        Assert.Contains((await admin.LoadAsync(CancellationToken.None)).Roles, r => r.Id == systemRole);
        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == IdentityAuditActions.RoleDeleted));
    }

    /// <summary>Tạo quản trị mặc định (như lúc Server khởi động) rồi dựng UseCase trang Người dùng trên cùng CSDL.</summary>
    private static async Task<(AuthenticationService Auth, UserAdministrationService Admin)> CreateServicesAsync(DatabaseOptions options)
    {
        var hasher = new Pbkdf2PasswordHasher(iterations: 500);
        var auth = new AuthenticationService(new EfIdentityStore(options), hasher, new EfAuditLog(options), TimeProvider.System);
        Assert.True(await auth.EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None));
        return (auth, new UserAdministrationService(new EfUserAdminStore(options), hasher, TimeProvider.System));
    }
}
