using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Tests;

public sealed class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(iterations: 1000);

    [Fact]
    public void Hash_then_verify_round_trips()
    {
        var hash = _hasher.Hash("Mật-khẩu-2026");

        Assert.StartsWith("pbkdf2-sha256$1000$", hash, StringComparison.Ordinal);
        Assert.Equal(PasswordVerification.Success, _hasher.Verify(hash, "Mật-khẩu-2026"));
        Assert.Equal(PasswordVerification.Failed, _hasher.Verify(hash, "mật-khẩu-2026"));
        Assert.Equal(PasswordVerification.Failed, _hasher.Verify(hash, ""));
    }

    [Fact]
    public void Same_password_gets_a_different_salt_each_time()
    {
        Assert.NotEqual(_hasher.Hash("Abcdef12"), _hasher.Hash("Abcdef12"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain-text-password")]
    [InlineData("pbkdf2-sha256$1000$AAAA")]
    [InlineData("pbkdf2-sha256$abc$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("pbkdf2-sha256$0$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("pbkdf2-sha256$999999999$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("pbkdf2-sha256$1000$not-base64!$AAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("md5$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAA==")]
    public void Malformed_hash_fails_without_throwing(string storedHash)
    {
        Assert.Equal(PasswordVerification.Failed, _hasher.Verify(storedHash, "Abcdef12"));
    }

    [Fact]
    public void Hash_with_fewer_iterations_than_current_needs_rehash()
    {
        var old = new Pbkdf2PasswordHasher(iterations: 500).Hash("Abcdef12");

        Assert.Equal(PasswordVerification.SuccessRehashNeeded, _hasher.Verify(old, "Abcdef12"));
        Assert.Equal(PasswordVerification.Success, new Pbkdf2PasswordHasher(iterations: 500).Verify(old, "Abcdef12"));
    }

    [Fact]
    public void Default_iterations_follow_the_plan()
    {
        Assert.Equal(600_000, Pbkdf2PasswordHasher.DefaultIterations);
        Assert.Contains("$600000$", new Pbkdf2PasswordHasher().Hash("Abcdef12"), StringComparison.Ordinal);
    }
}

/// <summary>
/// Tích hợp đăng nhập với PostgreSQL thật — chỉ chạy khi đặt <c>CMSNEXT_TEST_DB</c> (CSDL <c>cmsnext_test_*</c>), xem <see cref="DatabaseIntegrationTests"/>.
/// CẢNH BÁO: XOÁ SẠCH schema public của CSDL đó.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IdentityIntegrationTests
{
    private static readonly TimeProvider Time = TimeProvider.System;

    [Fact]
    public async Task Migration_creates_identity_tables_and_can_go_down_and_up_again()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        await using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        Assert.Equal(["__ef_migrations_history", "audit_log", "role_permissions", "roles", "system_info", "user_roles", "users"],
            await TablesAsync(context));

        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261121115758_Initial");
        Assert.Equal(["__ef_migrations_history", "system_info"], await TablesAsync(context));

        await migrator.MigrateAsync();
        Assert.Contains("users", await TablesAsync(context));
    }

    [Fact]
    public async Task Default_administrator_flow_against_real_database()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var service = CreateService(options);

        // Nhiều tiến trình / luồng cùng khởi động: chỉ một tài khoản, một vai trò hệ thống, một dòng nhật ký
        var created = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => Task.Run(() => service.EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None))));

        Assert.Equal(1, created.Count(c => c));
        await using (var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options)))
        {
            var admin = await db.Users.SingleAsync();
            Assert.Equal("admin", admin.LoginNormalized);
            Assert.True(admin.MustChangePassword);
            Assert.StartsWith("pbkdf2-sha256$", admin.PasswordHash, StringComparison.Ordinal);
            Assert.Equal(1, await db.Roles.CountAsync(r => r.IsSystem));
            Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == IdentityAuditActions.DefaultAdministratorCreated));
            Assert.True(await db.SystemInfo.AnyAsync(s => s.Key == EfIdentityStore.DefaultAdministratorCreatedKey));
        }

        var first = await service.AuthenticateAsync("ADMIN", DefaultAdministrator.Password, AccessChannel.ServerConsole, CancellationToken.None);
        var change = await service.ChangePasswordAsync("admin", DefaultAdministrator.Password, "Doi-mat-khau-1", AccessChannel.ServerConsole,
            CancellationToken.None);
        var login = await service.AuthenticateAsync("admin", "Doi-mat-khau-1", AccessChannel.ServerConsole, CancellationToken.None);
        var oldPassword = await service.AuthenticateAsync("admin", DefaultAdministrator.Password, AccessChannel.ServerConsole, CancellationToken.None);

        Assert.Equal(AuthenticationStatus.PasswordChangeRequired, first.Status);
        Assert.Equal(PasswordChangeStatus.Succeeded, change.Status);
        Assert.Equal(AuthenticationStatus.Succeeded, login.Status);
        Assert.True(login.User!.Permissions.IsAdministrator);
        Assert.Equal(AuthenticationStatus.InvalidCredentials, oldPassword.Status);

        // Xoá hết người dùng bằng SQL: không tự tạo lại tài khoản mặc định
        await using (var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options)))
        {
            await db.Users.ExecuteDeleteAsync();
        }

        Assert.False(await service.EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None));
    }

    [Fact]
    public async Task Logins_differing_only_by_case_are_rejected_by_the_database()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        db.Users.Add(NewUser("Operator"));
        await db.SaveChangesAsync();
        db.Users.Add(NewUser("operator"));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [Fact]
    public async Task Concurrent_failed_logins_are_all_counted()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var userId = await AddUserAsync(options, NewUser("trucban1"));
        var store = new EfIdentityStore(options);
        var now = Time.GetUtcNow();

        var states = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => store.RegisterFailedLoginAsync(userId, LockoutPolicy.Default, now, CancellationToken.None))));

        // 10 lần với ngưỡng 5: đúng hai lần chạm ngưỡng (khoá, đặt về 0), không mất lần nào
        Assert.Equal(2, states.Count(s => s.FailedLoginCount == 0));
        Assert.Equal([1, 1, 2, 2, 3, 3, 4, 4], states.Where(s => s.FailedLoginCount > 0).Select(s => s.FailedLoginCount).Order());
        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var user = await db.Users.SingleAsync();
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Equal(now + LockoutPolicy.Default.LockoutDuration, user.LockoutEnd!.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Lockout_roles_permissions_and_audit_against_real_database()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var hasher = new Pbkdf2PasswordHasher(iterations: 500);
        var role = new RoleEntity
        {
            Name = "Trực ban",
            NameNormalized = "trực ban",
            CreatedAt = Time.GetUtcNow(),
            UpdatedAt = Time.GetUtcNow(),
        };
        role.Permissions.Add(new RolePermissionEntity { Permission = Permissions.ArmingControl });
        role.Permissions.Add(new RolePermissionEntity { Permission = "permission.removed_in_new_version" });
        var user = NewUser("trucban1", hasher.Hash("Ca-truc-2026"));
        await using (var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options)))
        {
            db.Roles.Add(role);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.UserRoles.Add(new UserRoleEntity { UserId = user.Id, RoleId = role.Id });
            await db.SaveChangesAsync();
        }

        var warnings = new List<string>();
        // Hàm băm hiện tại nhiều vòng hơn chuỗi đã lưu → đăng nhập đúng phải băm lại
        var service = new AuthenticationService(new EfIdentityStore(options), new Pbkdf2PasswordHasher(iterations: 1000), new EfAuditLog(options), Time,
            warning: warnings.Add);

        var ok = await service.AuthenticateAsync("TrucBan1", "Ca-truc-2026", AccessChannel.ServerConsole, CancellationToken.None);
        Assert.Equal(AuthenticationStatus.Succeeded, ok.Status);
        Assert.True(ok.User!.Permissions.Has(Permissions.ArmingControl));
        Assert.False(ok.User.Permissions.Has(Permissions.DevicesManage));
        Assert.Single(warnings);

        AuthenticationResult? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await service.AuthenticateAsync("trucban1", "sai-mat-khau-" + i, AccessChannel.ServerConsole, CancellationToken.None);
        }

        var whileLocked = await service.AuthenticateAsync("trucban1", "Ca-truc-2026", AccessChannel.ServerConsole, CancellationToken.None);
        Assert.Equal(AuthenticationStatus.LockedOut, last!.Status);
        Assert.Equal(AuthenticationStatus.LockedOut, whileLocked.Status);

        await using var check = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var stored = await check.Users.SingleAsync();
        Assert.Contains("$1000$", stored.PasswordHash, StringComparison.Ordinal);
        Assert.NotNull(stored.LastLoginAt);
        var actions = await check.AuditLog.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
        Assert.Equal(
        [
            IdentityAuditActions.LoginSucceeded,
            IdentityAuditActions.LoginFailed,
            IdentityAuditActions.LoginFailed,
            IdentityAuditActions.LoginFailed,
            IdentityAuditActions.LoginFailed,
            IdentityAuditActions.LockedOut,
            IdentityAuditActions.RejectedLocked,
        ], actions);
        Assert.All(await check.AuditLog.ToListAsync(), a =>
        {
            Assert.Equal("server_console", a.Source);
            Assert.Equal(TimeSpan.Zero, a.OccurredAt.Offset);
            Assert.DoesNotContain("Ca-truc-2026", a.Detail ?? "", StringComparison.Ordinal);
        });
    }

    private static AuthenticationService CreateService(DatabaseOptions options) =>
        new(new EfIdentityStore(options), new Pbkdf2PasswordHasher(iterations: 1000), new EfAuditLog(options), Time);

    private static UserEntity NewUser(string login, string passwordHash = "pbkdf2-sha256$1$AA==$AA==")
    {
        var now = Time.GetUtcNow();
        return new UserEntity
        {
            Login = login,
            LoginNormalized = LoginName.Normalize(login)!,
            DisplayName = login,
            PasswordHash = passwordHash,
            PasswordChangedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private static async Task<long> AddUserAsync(DatabaseOptions options, UserEntity user)
    {
        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static Task<List<string>> TablesAsync(CmsDbContext context) =>
        context.Database
            .SqlQueryRaw<string>("SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public' ORDER BY 1")
            .ToListAsync();
}

/// <summary>Các lớp test tích hợp cùng xoá / dựng lại một CSDL thử → không được chạy song song.</summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollection
{
    public const string Name = "PostgreSQL cmsnext_test";
}

/// <summary>
/// CSDL thử cho test tích hợp. Hai cách cấu hình (máy dev):
/// <list type="bullet">
/// <item><c>CMSNEXT_TEST_DB</c> = chuỗi kết nối không mật khẩu (mật khẩu qua pgpass / PGPASSWORD).</item>
/// <item><c>CMSNEXT_TEST_DBCONFIG</c> = đường dẫn tệp <c>dbconfig.json</c> (DB-01, mật khẩu mã hoá DPAPI của máy) — dùng máy chủ / tài khoản /
/// mật khẩu trong tệp, đổi CSDL sang <c>CMSNEXT_TEST_DATABASE</c> (mặc định <c>cmsnext_test_a</c>). Người chạy test không cần biết mật khẩu.</item>
/// </list>
/// Luôn chỉ nhận CSDL tên <c>cmsnext_test_*</c> (test xoá sạch schema public).
/// </summary>
internal static class TestDatabase
{
    public static DatabaseOptions? TryGetOptions()
    {
        DatabaseOptions? options = null;
        if (Environment.GetEnvironmentVariable("CMSNEXT_TEST_DB") is { Length: > 0 } connectionString)
        {
            options = DatabaseOptions.Create(connectionString);
        }
        else if (Environment.GetEnvironmentVariable("CMSNEXT_TEST_DBCONFIG") is { Length: > 0 } configPath && OperatingSystem.IsWindows())
        {
            var load = DatabaseConfigFile.Load(configPath);
            Assert.True(load.State == DatabaseConfigLoadState.Loaded, load.Error ?? $"Không có tệp {configPath}");
            var database = Environment.GetEnvironmentVariable("CMSNEXT_TEST_DATABASE") is { Length: > 0 } name ? name : "cmsnext_test_a";
            options = DatabaseOptions.FromSettings(load.Settings! with { Database = database });
        }

        if (options is not null)
        {
            Assert.StartsWith("cmsnext_test_", options.Database, StringComparison.Ordinal);
        }

        return options;
    }

    /// <summary>Null khi chưa cấu hình CSDL thử (máy khác / CI chưa có PostgreSQL) — test bỏ qua.</summary>
    public static async Task<DatabaseOptions?> ResetAndMigrateAsync()
    {
        if (TryGetOptions() is not { } options)
        {
            return null;
        }

        await using (var connection = new NpgsqlConnection(options.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("DROP SCHEMA public CASCADE; CREATE SCHEMA public;", connection);
            await command.ExecuteNonQueryAsync();
        }

        await new DatabaseMigrator(options).MigrateAsync();
        return options;
    }
}
