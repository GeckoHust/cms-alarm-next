using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

// Test tích hợp dùng chung một CSDL thử → không chạy song song
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CmsAlarmNext.Infrastructure.Tests;

public sealed class DatabaseOptionsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Host=localhost;Username=postgres")]
    [InlineData("Host=localhost;Database=monitoringdb;Username=postgres")]
    [InlineData("Host=localhost;Database= CMSALARM_NEXT ;Username=postgres")]
    [InlineData("Host=localhost;Database=postgres;Username=postgres")]
    [InlineData("Host=localhost;Database=cmsnext;Username=postgres;Password=x")]
    [InlineData("Host=localhost;Database=cmsnext;Khong=hop-le")]
    [InlineData("Host=localhost;Database=cmsnext;Username=postgres;Minimum Pool Size=50")]   // > MaxPoolSize mặc định 20 (review Q1)
    public void Invalid_or_forbidden_configuration_is_refused(string connectionString) =>
        Assert.Throws<DatabaseConfigurationException>(() => DatabaseOptions.Create(connectionString));

    [Fact]
    public void Valid_configuration_gets_timeouts_pool_and_endpoint()
    {
        var options = DatabaseOptions.Create("Host=db1;Port=5433;Database=cmsnext;Username=postgres", connectTimeoutSeconds: 0, maxPoolSize: 1000);
        var builder = new NpgsqlConnectionStringBuilder(options.ConnectionString);

        Assert.Equal(("cmsnext", "db1:5433"), (options.Database, options.Endpoint));
        Assert.Equal(1, builder.Timeout);        // kẹp về giới hạn dưới
        Assert.Equal(200, builder.MaxPoolSize);   // kẹp về giới hạn trên
        Assert.Equal("CmsAlarmNext.Server", builder.ApplicationName);
    }
}

public sealed class DatabaseHealthCheckTests
{
    [Fact]
    public async Task Unreachable_server_is_unhealthy()
    {
        // Cổng không có ai nghe (không tắt PostgreSQL dùng chung)
        var check = new DatabaseHealthCheck(DatabaseOptions.Create("Host=127.0.0.1;Port=1;Database=cmsnext;Username=postgres"));

        var report = await check.CheckAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(DatabaseHealthState.Unhealthy, report.State);
        Assert.NotNull(report.Error);
        Assert.Equal("127.0.0.1:1", report.Endpoint);
    }

    [Fact]
    public async Task Cancelled_check_is_unknown_not_healthy_or_unhealthy()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var check = new DatabaseHealthCheck(DatabaseOptions.Create("Host=127.0.0.1;Port=1;Database=cmsnext;Username=postgres"));

        var report = await check.CheckAsync(cancellationToken: cancelled.Token);

        Assert.Equal(DatabaseHealthState.Unknown, report.State);
    }
}

/// <summary>
/// Tích hợp với PostgreSQL thật — chỉ chạy trên máy dev khi đặt <c>CMSNEXT_TEST_DB</c> hoặc <c>CMSNEXT_TEST_DBCONFIG</c> (xem <see cref="TestDatabase"/>)
/// (vd "Host=localhost;Database=cmsnext_test_a;Username=postgres") và mật khẩu qua pgpass / PGPASSWORD.
/// CẢNH BÁO: test XOÁ SẠCH schema public của CSDL đó — chỉ chấp nhận tên CSDL bắt đầu bằng "cmsnext_test_".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DatabaseIntegrationTests
{
    [Fact]
    public async Task Migrate_on_empty_database_then_health_is_healthy()
    {
        if (TestDatabase.TryGetOptions() is not { } options)
        {
            return;   // không cấu hình (máy khác / CI chưa có PostgreSQL)
        }

        await ResetSchemaAsync(options);
        var check = new DatabaseHealthCheck(options);
        var migrator = new DatabaseMigrator(options);

        var before = await check.CheckAsync();
        var applied = await migrator.MigrateAsync();
        var again = await migrator.MigrateAsync();
        var after = await check.CheckAsync();

        Assert.Equal(DatabaseHealthState.Degraded, before.State);   // kết nối được, lược đồ chưa có
        Assert.NotEmpty(before.PendingMigrations);
        Assert.Equal(before.PendingMigrations, applied);
        Assert.Empty(again);                                        // chạy lần hai không lỗi, không làm gì
        Assert.Equal(DatabaseHealthState.Healthy, after.State);

        await using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var created = await context.SystemInfo.SingleAsync(s => s.Key == SystemInfo.SchemaCreatedAtKey);
        Assert.Equal(TimeSpan.Zero, created.UpdatedAt.Offset);       // timestamptz đọc ra UTC
        var tables = await context.Database
            .SqlQueryRaw<string>("SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public' ORDER BY 1")
            .ToListAsync();
        Assert.Equal(
            ["__ef_migrations_history", "alarm_rule_cameras", "alarm_rule_outputs", "alarm_rule_recipients", "alarm_rules", "arm_states", "audit_log", "cameras", "contacts",
                "device_channels", "devices", "map_icons", "map_images", "map_items", "maps", "role_permissions", "roles", "sites", "system_info", "user_roles", "users", "vms_servers"],
            tables);
    }

    [Fact]
    public async Task Concurrent_migrators_do_not_fail_on_schema_created_at()
    {
        // Review C1.1: lược đồ đã có nhưng chưa có hàng metadata (như sau `dotnet ef database update`), nhiều migrator chạy cùng lúc
        if (TestDatabase.TryGetOptions() is not { } options)
        {
            return;
        }

        await ResetSchemaAsync(options);
        await new DatabaseMigrator(options).MigrateAsync();
        await using (var connection = new NpgsqlConnection(options.ConnectionString))
        {
            await connection.OpenAsync();
            await using var delete = new NpgsqlCommand("DELETE FROM system_info", connection);
            await delete.ExecuteNonQueryAsync();
        }

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => new DatabaseMigrator(options).MigrateAsync())));

        await using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        Assert.Equal(1, await context.SystemInfo.CountAsync(s => s.Key == SystemInfo.SchemaCreatedAtKey));
    }

    [Fact]
    public async Task Database_of_another_application_is_reported_and_never_migrated()
    {
        // Review S1.3: PostgreSQL dùng chung với VMS — CSDL đã có bảng của ứng dụng khác thì không ghi lược đồ CMS vào
        if (TestDatabase.TryGetOptions() is not { } options)
        {
            return;
        }

        await ResetSchemaAsync(options);
        await using (var connection = new NpgsqlConnection(options.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand("CREATE TABLE tbl_camera (id int PRIMARY KEY)", connection);
            await create.ExecuteNonQueryAsync();
        }

        var report = await new DatabaseHealthCheck(options).CheckAsync();
        var ex = await Assert.ThrowsAsync<DatabaseConfigurationException>(() => new DatabaseMigrator(options).MigrateAsync());

        Assert.Equal(DatabaseHealthState.Unhealthy, report.State);
        Assert.True(report.IsForeignDatabase);
        Assert.Contains(options.Database, ex.Message, StringComparison.Ordinal);
        await using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var tables = await context.Database
            .SqlQueryRaw<string>("SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public' ORDER BY 1")
            .ToListAsync();
        Assert.Equal(["tbl_camera"], tables);   // không tạo bảng nào của CMS
    }

    [Theory]
    [InlineData("_Devices", "sites,devices,device_channels", "_Devices,_Cameras,_AlarmRules,_Maps,_ArmStates,_GeoMaps,_CameraViews,_SiteItems,_GeoBasemaps")]   // DB-02: xoá 3 bảng thiết bị (camera, luật, bản đồ tham chiếu nên đi cùng)
    [InlineData("_Cameras", "cameras,vms_servers", "_Cameras,_AlarmRules,_Maps,_ArmStates,_GeoMaps,_CameraViews,_SiteItems,_GeoBasemaps")]                         // CAM-02
    [InlineData("_AlarmRules", "alarm_rules,alarm_rule_outputs,alarm_rule_cameras,alarm_rule_recipients,contacts", "_AlarmRules,_Maps,_ArmStates,_GeoMaps,_CameraViews,_SiteItems,_GeoBasemaps")]   // LCB-03
    [InlineData("_Maps", "maps,map_items,map_images,map_icons", "_Maps,_ArmStates,_GeoMaps,_CameraViews,_SiteItems,_GeoBasemaps")]   // MAP-02
    [InlineData("_ArmStates", "arm_states", "_ArmStates,_GeoMaps,_CameraViews,_SiteItems,_GeoBasemaps")]   // GD-05b
    public async Task Migration_goes_down_and_up_again(string migration, string itsTables, string reappliedMigrations)
    {
        // Down về ngay trước migration này: bảng của nó mất, bảng tài khoản còn; chạy lại được
        if (TestDatabase.TryGetOptions() is not { } options)
        {
            return;
        }

        await ResetSchemaAsync(options);
        await new DatabaseMigrator(options).MigrateAsync();
        await using (var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options)))
        {
            var previous = context.Database.GetMigrations().TakeWhile(m => !m.EndsWith(migration, StringComparison.Ordinal)).Last();
            await context.Database.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(previous);
            Assert.Equal(["audit_log", "users"], await TablesAsync(context, ["audit_log", "users", .. itsTables.Split(',')]));
        }

        var reapplied = await new DatabaseMigrator(options).MigrateAsync();

        Assert.Equal(reappliedMigrations.Split(','), reapplied.Select(m => m[m.IndexOf('_', StringComparison.Ordinal)..]));
        await using var after = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        Assert.Equal(itsTables.Split(',').Order(StringComparer.Ordinal), await TablesAsync(after, itsTables.Split(',')));
    }

    private static async Task<List<string>> TablesAsync(CmsDbContext context, string[] names) =>
        (await context.Database
            .SqlQueryRaw<string>("SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public' ORDER BY 1")
            .ToListAsync())
        .Where(names.Contains)
        .ToList();

    private static async Task ResetSchemaAsync(DatabaseOptions options)
    {
        await using var connection = new NpgsqlConnection(options.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DROP SCHEMA public CASCADE; CREATE SCHEMA public;", connection);
        await command.ExecuteNonQueryAsync();
    }
}
