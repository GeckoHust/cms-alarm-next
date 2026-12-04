using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.Audit;

/// <summary>
/// Bảng <c>audit_log</c>: nhật ký thao tác bền (đăng nhập trước, các thao tác cấu hình về sau). Không chứa mật khẩu.
/// Dọn theo thời gian / partition: phiếu dọn dữ liệu GĐ2.
/// </summary>
public sealed class AuditLogEntity
{
    public long Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string? ActorLogin { get; set; }

    public required string Source { get; set; }

    public required string Action { get; set; }

    public string? Target { get; set; }

    public string? Detail { get; set; }
}

internal sealed class AuditLogEntityConfiguration : IEntityTypeConfiguration<AuditLogEntity>
{
    public void Configure(EntityTypeBuilder<AuditLogEntity> entity)
    {
        entity.ToTable("audit_log");
        entity.HasKey(e => e.Id).HasName("pk_audit_log");
        entity.Property(e => e.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        entity.Property(e => e.OccurredAt).HasColumnName("occurred_at").HasColumnType("timestamptz");
        entity.HasIndex(e => e.OccurredAt).HasDatabaseName("ix_audit_log_occurred_at");
        entity.Property(e => e.ActorLogin).HasColumnName("actor_login").HasMaxLength(100);
        entity.Property(e => e.Source).HasColumnName("source").HasMaxLength(30);
        entity.Property(e => e.Action).HasColumnName("action").HasMaxLength(50);
        entity.Property(e => e.Target).HasColumnName("target").HasMaxLength(200);
        entity.Property(e => e.Detail).HasColumnName("detail").HasMaxLength(1000);
    }
}

/// <summary>Ghi nhật ký thao tác vào <c>audit_log</c> (cài đặt <see cref="IAuditLog"/>). Lỗi ghi ném ra cho UseCase xử lý (fail-closed).</summary>
public sealed class EfAuditLog(DatabaseOptions options) : IAuditLog
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions =
        DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);

    public async Task WriteAsync(AuditRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        await using var db = new CmsDbContext(_contextOptions);
        db.AuditLog.Add(ToEntity(record));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dòng <c>audit_log</c> của một bản ghi (cắt chuỗi theo độ dài cột) — dùng khi ghi nhật ký cùng giao dịch với thay đổi (DN-02).</summary>
    internal static AuditLogEntity ToEntity(AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new AuditLogEntity
        {
            OccurredAt = record.OccurredAt.ToUniversalTime(),
            ActorLogin = Truncate(record.ActorLogin, 100),
            Source = SourceName(record.Channel),
            Action = record.Action,
            Target = Truncate(record.Target, 200),
            Detail = Truncate(record.Detail, 1000),
        };
    }

    public static string SourceName(AccessChannel channel) => channel switch
    {
        AccessChannel.ServerConsole => "server_console",
        AccessChannel.Api => "api",
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "Kênh thao tác chưa có tên lưu CSDL"),
    };

    // Tên đăng nhập gõ sai có thể dài bất kỳ: cắt để không làm hỏng lần ghi nhật ký
    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
