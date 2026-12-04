using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Identity;

/// <summary>
/// Lưu trữ trang Người dùng trên PostgreSQL (cài đặt <see cref="IUserAdminStore"/>, DN-02). Mỗi lệnh ghi một giao dịch giữ khoá advisory chung với việc tạo
/// quản trị mặc định (<see cref="EfIdentityStore.DefaultAdministratorLockKey"/>): đọc lại trạng thái, xét luật, ghi thay đổi + <c>audit_log</c>, commit.
/// Bộ đếm sai mật khẩu / lần đăng nhập gần nhất do <see cref="EfIdentityStore"/> ghi theo cột riêng — không bị lệnh ở đây ghi đè.
/// Không bật thử lại tự động: thao tác tương tác, lỗi thì báo ngay.
/// </summary>
public sealed class EfUserAdminStore(DatabaseOptions options) : IUserAdminStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions =
        DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);

    public async Task<UserDirectory> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        return await LoadAsync(db, cancellationToken).ConfigureAwait(false);
    }

    public async Task<UserAdminDecision> ExecuteAsync(
        Func<UserDirectory, UserAdminDecision> decide, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decide);
        var utc = now.ToUniversalTime();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({EfIdentityStore.DefaultAdministratorLockKey})", cancellationToken)
            .ConfigureAwait(false);

        var decision = decide(await LoadAsync(db, cancellationToken).ConfigureAwait(false));
        if (decision.Problem is not null || decision.Change is null)
        {
            // Không ghi gì: giao dịch huỷ khi dispose
            return decision;
        }

        await ApplyAsync(db, decision.Change, utc, cancellationToken).ConfigureAwait(false);
        if (decision.Audit is { } audit)
        {
            db.AuditLog.Add(EfAuditLog.ToEntity(audit));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return decision;
    }

    private static async Task<UserDirectory> LoadAsync(CmsDbContext db, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new
            {
                u.Id,
                u.Login,
                u.DisplayName,
                u.IsDisabled,
                u.MustChangePassword,
                u.LockoutEnd,
                u.LastLoginAt,
                RoleIds = u.Roles.Select(r => r.RoleId).ToList(),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var roles = await db.Roles.AsNoTracking()
            .OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.Name, r.Description, r.IsSystem, Permissions = r.Permissions.Select(p => p.Permission).ToList() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new UserDirectory(
            [.. users.Select(u => new UserSummary(u.Id, u.Login, u.DisplayName, u.IsDisabled, u.MustChangePassword, u.LockoutEnd, u.LastLoginAt,
                [.. u.RoleIds.Order()]))],
            [.. roles.Select(r => new RoleSummary(r.Id, r.Name, r.Description, r.IsSystem, r.Permissions))]);
    }

    private static async Task ApplyAsync(CmsDbContext db, UserAdminChange change, DateTimeOffset utc, CancellationToken cancellationToken)
    {
        switch (change)
        {
            case CreateUserChange c:
                var user = new UserEntity
                {
                    Login = c.Login,
                    LoginNormalized = c.LoginNormalized,
                    DisplayName = c.DisplayName,
                    PasswordHash = c.PasswordHash,
                    MustChangePassword = true,
                    PasswordChangedAt = utc,
                    CreatedAt = utc,
                    UpdatedAt = utc,
                };
                user.Roles.AddRange(c.RoleIds.Select(id => new UserRoleEntity { RoleId = id }));
                db.Users.Add(user);
                break;

            case UpdateUserChange c:
                Expect(1, await db.Users.Where(u => u.Id == c.UserId).ExecuteUpdateAsync(s => s
                        .SetProperty(u => u.DisplayName, c.DisplayName)
                        .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
                    .ConfigureAwait(false), c);
                await db.UserRoles.Where(r => r.UserId == c.UserId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                db.UserRoles.AddRange(c.RoleIds.Select(id => new UserRoleEntity { UserId = c.UserId, RoleId = id }));
                break;

            case SetUserDisabledChange c:
                Expect(1, await db.Users.Where(u => u.Id == c.UserId).ExecuteUpdateAsync(s => s
                        .SetProperty(u => u.IsDisabled, c.IsDisabled)
                        .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
                    .ConfigureAwait(false), c);
                break;

            case ResetPasswordChange c:
                Expect(1, await db.Users.Where(u => u.Id == c.UserId).ExecuteUpdateAsync(s => s
                        .SetProperty(u => u.PasswordHash, c.PasswordHash)
                        .SetProperty(u => u.MustChangePassword, true)
                        .SetProperty(u => u.FailedLoginCount, 0)
                        .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                        .SetProperty(u => u.PasswordChangedAt, utc)
                        .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
                    .ConfigureAwait(false), c);
                break;

            case UnlockUserChange c:
                Expect(1, await db.Users.Where(u => u.Id == c.UserId).ExecuteUpdateAsync(s => s
                        .SetProperty(u => u.FailedLoginCount, 0)
                        .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                        .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
                    .ConfigureAwait(false), c);
                break;

            case DeleteUserChange c:
                // user_roles xoá theo khoá ngoại ON DELETE CASCADE
                Expect(1, await db.Users.Where(u => u.Id == c.UserId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false), c);
                break;

            case CreateRoleChange c:
                var role = new RoleEntity
                {
                    Name = c.Name,
                    NameNormalized = c.NameNormalized,
                    Description = c.Description,
                    IsSystem = false,
                    CreatedAt = utc,
                    UpdatedAt = utc,
                };
                role.Permissions.AddRange(c.Permissions.Select(p => new RolePermissionEntity { Permission = p }));
                db.Roles.Add(role);
                break;

            case UpdateRoleChange c:
                // Điều kiện !IsSystem: vai trò Quản trị không bao giờ bị sửa ở đây, kể cả khi luật phía trên sót
                Expect(1, await db.Roles.Where(r => r.Id == c.RoleId && !r.IsSystem).ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.Name, c.Name)
                        .SetProperty(r => r.NameNormalized, c.NameNormalized)
                        .SetProperty(r => r.Description, c.Description)
                        .SetProperty(r => r.UpdatedAt, utc), cancellationToken)
                    .ConfigureAwait(false), c);
                await db.RolePermissions.Where(p => p.RoleId == c.RoleId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                db.RolePermissions.AddRange(c.Permissions.Select(p => new RolePermissionEntity { RoleId = c.RoleId, Permission = p }));
                break;

            case DeleteRoleChange c:
                Expect(1, await db.Roles.Where(r => r.Id == c.RoleId && !r.IsSystem).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false), c);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(change), change.GetType().Name, "Thay đổi người dùng / vai trò chưa hỗ trợ");
        }
    }

    /// <summary>Luật đã xét trên dữ liệu trong cùng giao dịch có khoá — số dòng khác dự kiến là lỗi, huỷ cả giao dịch.</summary>
    private static void Expect(int expected, int actual, UserAdminChange change)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException($"Ghi {change.GetType().Name}: {actual} dòng thay vì {expected} — huỷ giao dịch");
        }
    }
}
