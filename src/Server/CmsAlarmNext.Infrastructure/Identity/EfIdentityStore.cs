using System.Data;
using System.Data.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Identity;

/// <summary>
/// Lưu trữ người dùng / vai trò trên PostgreSQL (cài đặt <see cref="IIdentityStore"/>). Mỗi lời gọi một DbContext ngắn;
/// không bật thử lại tự động — đăng nhập là thao tác tương tác, CSDL lỗi thì báo ngay (timeout kết nối 5 s theo <see cref="DatabaseOptions"/>).
/// </summary>
public sealed class EfIdentityStore(DatabaseOptions options) : IIdentityStore
{
    /// <summary>Khoá advisory của PostgreSQL cho việc tạo quản trị mặc định ("CMSN" "ID01").</summary>
    internal const long DefaultAdministratorLockKey = 0x434D534E_49443031;

    internal const string DefaultAdministratorCreatedKey = "default_admin_created_at";

    private readonly DbContextOptions<CmsDbContext> _contextOptions =
        DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);

    public async Task<UserAccount?> FindByLoginAsync(string normalizedLogin, CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        var row = await db.Users.AsNoTracking()
            .Where(u => u.LoginNormalized == normalizedLogin)
            .Select(u => new
            {
                u.Id,
                u.Login,
                u.DisplayName,
                u.PasswordHash,
                u.IsDisabled,
                u.MustChangePassword,
                u.FailedLoginCount,
                u.LockoutEnd,
                Roles = u.Roles.Select(r => new
                {
                    r.Role!.Name,
                    r.Role.IsSystem,
                    Permissions = r.Role.Permissions.Select(p => p.Permission).ToList(),
                }).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is null
            ? null
            : new UserAccount(row.Id, row.Login, row.DisplayName, row.PasswordHash, row.IsDisabled, row.MustChangePassword,
                row.FailedLoginCount, row.LockoutEnd,
                row.Roles.Select(r => new RoleGrant(r.Name, r.IsSystem, r.Permissions)).ToArray());
    }

    public async Task<FailedLoginState> RegisterFailedLoginAsync(long userId, LockoutPolicy policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        // Một câu lệnh nguyên tử: hai lần sai đồng thời không mất lần đếm (khoá hàng của PostgreSQL xếp hàng hai UPDATE).
        // Trong SET, cột bên phải là giá trị CŨ của hàng.
        const string sql = """
            UPDATE users SET
                failed_login_count = CASE WHEN failed_login_count + 1 >= @max THEN 0 ELSE failed_login_count + 1 END,
                lockout_end = CASE WHEN failed_login_count + 1 >= @max THEN @until ELSE lockout_end END,
                updated_at = @now
            WHERE id = @id
            RETURNING failed_login_count, lockout_end
            """;
        await using var db = new CmsDbContext(_contextOptions);
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        AddParameter(command, "max", policy.MaxFailedAttempts);
        AddParameter(command, "until", (now + policy.LockoutDuration).ToUniversalTime());
        AddParameter(command, "now", now.ToUniversalTime());
        AddParameter(command, "id", userId);
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // Tài khoản vừa bị xoá giữa hai bước: coi như sai, không khoá
            return new FailedLoginState(0, null);
        }

        var count = reader.GetInt32(0);
        DateTimeOffset? lockoutEnd = await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false)
            ? null
            : reader.GetFieldValue<DateTimeOffset>(1);
        return new FailedLoginState(count, lockoutEnd);
    }

    public async Task RecordSuccessfulLoginAsync(long userId, DateTimeOffset now, string? rehashedPassword, CancellationToken cancellationToken)
    {
        var utc = now.ToUniversalTime();
        await using var db = new CmsDbContext(_contextOptions);
        var users = db.Users.Where(u => u.Id == userId);
        if (rehashedPassword is null)
        {
            await users.ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.FailedLoginCount, 0)
                    .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                    .SetProperty(u => u.LastLoginAt, utc)
                    .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            await users.ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.FailedLoginCount, 0)
                    .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                    .SetProperty(u => u.LastLoginAt, utc)
                    .SetProperty(u => u.PasswordHash, rehashedPassword)
                    .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public async Task UpdatePasswordAsync(long userId, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);
        var utc = now.ToUniversalTime();
        await using var db = new CmsDbContext(_contextOptions);
        var updated = await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.PasswordHash, passwordHash)
                .SetProperty(u => u.MustChangePassword, false)
                .SetProperty(u => u.FailedLoginCount, 0)
                .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                .SetProperty(u => u.PasswordChangedAt, utc)
                .SetProperty(u => u.UpdatedAt, utc), cancellationToken)
            .ConfigureAwait(false);
        if (updated != 1)
        {
            throw new InvalidOperationException($"Không đổi được mật khẩu: không tìm thấy người dùng id={userId}");
        }
    }

    public async Task<bool> IsDefaultAdministratorNeededAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        return await IsDefaultAdministratorNeededAsync(db, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> TryCreateDefaultAdministratorAsync(DefaultAdministratorSeed seed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var utc = now.ToUniversalTime();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // Loại trừ tiến trình khác (giao diện + service, nhiều luồng test) tới hết giao dịch rồi mới kiểm lại điều kiện
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({DefaultAdministratorLockKey})", cancellationToken).ConfigureAwait(false);
        if (!await IsDefaultAdministratorNeededAsync(db, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var role = await db.Roles.SingleOrDefaultAsync(r => r.IsSystem, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            role = new RoleEntity
            {
                Name = seed.SystemRoleName,
                NameNormalized = seed.SystemRoleName.Trim().ToLowerInvariant(),
                IsSystem = true,
                CreatedAt = utc,
                UpdatedAt = utc,
            };
            db.Roles.Add(role);
        }

        var user = new UserEntity
        {
            Login = seed.Login,
            LoginNormalized = LoginName.Normalize(seed.Login) ?? throw new ArgumentException("Tên đăng nhập mặc định không hợp lệ", nameof(seed)),
            DisplayName = seed.DisplayName,
            PasswordHash = seed.PasswordHash,
            MustChangePassword = true,
            PasswordChangedAt = utc,
            CreatedAt = utc,
            UpdatedAt = utc,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        db.UserRoles.Add(new UserRoleEntity { UserId = user.Id, RoleId = role.Id });
        db.SystemInfo.Add(new SystemInfo
        {
            Key = DefaultAdministratorCreatedKey,
            Value = utc.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            UpdatedAt = utc,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static async Task<bool> IsDefaultAdministratorNeededAsync(CmsDbContext db, CancellationToken cancellationToken) =>
        !await db.Users.AnyAsync(cancellationToken).ConfigureAwait(false)
        && !await db.SystemInfo.AnyAsync(s => s.Key == DefaultAdministratorCreatedKey, cancellationToken).ConfigureAwait(false);

    private static void AddParameter(DbCommand command, string name, object value) =>
        command.Parameters.Add(new NpgsqlParameter(name, value));
}
