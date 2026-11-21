using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace CmsAlarmNext.Infrastructure.Database;

public static class DatabaseServiceCollectionExtensions
{
    /// <summary>Đăng ký <see cref="CmsDbContext"/> (factory có pool), <see cref="DatabaseHealthCheck"/>, <see cref="DatabaseMigrator"/>.</summary>
    public static IServiceCollection AddCmsDatabase(this IServiceCollection services, DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        services.AddSingleton(options);
        services.AddPooledDbContextFactory<CmsDbContext>(builder => Configure(builder, options, enableRetry: true));
        services.AddSingleton<DatabaseHealthCheck>();
        services.AddSingleton<DatabaseMigrator>();
        return services;
    }

    /// <summary>Cấu hình chung cho DbContext (DI, công cụ dotnet ef, migrator, test).</summary>
    /// <param name="enableRetry">Thử lại lỗi tạm (có giới hạn, có backoff). Tắt cho kiểm sức khoẻ — phải trả lời nhanh.</param>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder, DatabaseOptions options, bool enableRetry)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(options);
        return builder.UseNpgsql(options.ConnectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable("__ef_migrations_history");
            if (enableRetry)
            {
                npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
            }
        });
    }

    public static DbContextOptions<CmsDbContext> CreateContextOptions(DatabaseOptions options, bool enableRetry = true)
    {
        var builder = new DbContextOptionsBuilder<CmsDbContext>();
        Configure(builder, options, enableRetry);
        return builder.Options;
    }
}

/// <summary>
/// Chỉ cho công cụ <c>dotnet ef</c>: sinh migration không cần kết nối CSDL. Lệnh cập nhật CSDL đọc chuỗi kết nối (không mật khẩu) từ biến
/// môi trường <c>CMSNEXT_DB</c>, mặc định <c>cmsnext</c> trên localhost.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CmsDbContext>
{
    public CmsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("CMSNEXT_DB") ?? "Host=localhost;Database=cmsnext;Username=postgres";
        return new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(DatabaseOptions.Create(connectionString)));
    }
}
