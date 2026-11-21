using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>Bảng <c>system_info</c>: thông tin hệ thống dạng khoá / giá trị (vd thời điểm tạo lược đồ). Bảng nghiệp vụ thuộc G1-A2.</summary>
public sealed class SystemInfo
{
    public const string SchemaCreatedAtKey = "schema_created_at";

    public required string Key { get; set; }

    public required string Value { get; set; }

    /// <summary>UTC (<c>timestamptz</c>).</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// DbContext của Server (chỉ PostgreSQL — ADR 0003). Quy ước: bảng / cột <c>snake_case</c> chữ thường, thời gian <c>timestamptz</c> (UTC).
/// Mỗi vai trò về sau cấu hình bảng của mình qua <c>IEntityTypeConfiguration</c> trong thư mục riêng.
/// </summary>
public sealed class CmsDbContext(DbContextOptions<CmsDbContext> options) : DbContext(options)
{
    public DbSet<SystemInfo> SystemInfo => Set<SystemInfo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SystemInfo>(entity =>
        {
            entity.ToTable("system_info");
            entity.HasKey(e => e.Key).HasName("pk_system_info");
            entity.Property(e => e.Key).HasColumnName("key").HasMaxLength(100);
            entity.Property(e => e.Value).HasColumnName("value").HasMaxLength(4000);
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
        });
    }
}
