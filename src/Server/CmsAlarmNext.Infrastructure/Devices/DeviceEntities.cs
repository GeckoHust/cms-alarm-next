using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.Devices;

/// <summary>
/// Bảng <c>sites</c> (DB-02): danh mục nhóm thiết bị. Đợt này một cấp — <see cref="ParentId"/> luôn null, để sẵn mở rộng cây kiểu VMS
/// (kế hoạch giao diện mục 17). Tên duy nhất trong cùng cha, không phân biệt hoa / thường (<see cref="NameNormalized"/> chữ thường).
/// </summary>
public sealed class SiteEntity
{
    public const string NameUniqueIndex = "ux_sites_parent_name";

    public Guid Id { get; set; }

    public Guid? ParentId { get; set; }

    public required string Name { get; set; }

    public required string NameNormalized { get; set; }

    public string? Description { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Quy tắc chuẩn hoá tên (cùng quy tắc so tên ở danh mục: bỏ khoảng trắng hai đầu, không phân biệt hoa / thường).</summary>
    public static string Normalize(string name) => name.Trim().ToLowerInvariant();
}

/// <summary>
/// Bảng <c>devices</c> (DB-02) — đúng các trường của hộp Thêm / Sửa thiết bị. Chủng loại suy từ mã hiệu (không lưu). Không lưu trạng thái
/// sống (kết nối, lần đọc cuối) — việc của Device Gateway. Hai thiết bị chưa xoá không được cùng IP + cổng + unit (một bộ ADAM, một kết nối).
/// </summary>
public sealed class DeviceEntity
{
    public const string AddressUniqueIndex = "ux_devices_address";

    public const string SiteForeignKey = "fk_devices_sites";

    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required string ProfileId { get; set; }

    public required string Host { get; set; }

    public int Port { get; set; }

    public int UnitId { get; set; }

    public Guid? SiteId { get; set; }

    public bool Enabled { get; set; }

    public int PollIntervalMs { get; set; }

    public required string Note { get; set; }

    public long Revision { get; set; }

    /// <summary>Xoá mềm (ẩn, giữ lịch sử, khôi phục được).</summary>
    public bool Deleted { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Bảng <c>device_channels</c> (DB-02): kênh do người dùng thêm (GD-02c). <see cref="Kind"/> "DI" / "DO", <see cref="Contact"/> "NO" / "NC".
/// Không có vùng (GD-02g — gắn vùng ở tab Vùng, GD-03). Xoá kênh là xoá hẳn; xoá hẳn thiết bị kéo theo kênh (thiết bị chỉ xoá mềm).
/// </summary>
public sealed class DeviceChannelEntity
{
    public const string DigitalInput = "DI";
    public const string DigitalOutput = "DO";
    public const string NormallyOpen = "NO";
    public const string NormallyClosed = "NC";

    public Guid DeviceId { get; set; }

    public required string Kind { get; set; }

    public int ChannelIndex { get; set; }

    public required string Name { get; set; }

    public required string Contact { get; set; }
}

internal sealed class SiteEntityConfiguration : IEntityTypeConfiguration<SiteEntity>
{
    public void Configure(EntityTypeBuilder<SiteEntity> entity)
    {
        entity.ToTable("sites");
        entity.HasKey(e => e.Id).HasName("pk_sites");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.ParentId).HasColumnName("parent_id");
        entity.HasOne<SiteEntity>().WithMany().HasForeignKey(e => e.ParentId).HasConstraintName("fk_sites_parent").OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(100);
        entity.Property(e => e.NameNormalized).HasColumnName("name_normalized").HasMaxLength(100);
        // Duy nhất trong cùng cha; NULLS NOT DISTINCT: các site gốc (parent_id null) cũng không được trùng tên (PostgreSQL 15+)
        entity.HasIndex(e => new { e.ParentId, e.NameNormalized }).IsUnique().AreNullsDistinct(false).HasDatabaseName(SiteEntity.NameUniqueIndex);
        entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(500);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}

internal sealed class DeviceEntityConfiguration : IEntityTypeConfiguration<DeviceEntity>
{
    public void Configure(EntityTypeBuilder<DeviceEntity> entity)
    {
        entity.ToTable("devices");
        entity.HasKey(e => e.Id).HasName("pk_devices");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(200);
        entity.Property(e => e.ProfileId).HasColumnName("profile_id").HasMaxLength(50);
        entity.Property(e => e.Host).HasColumnName("host").HasMaxLength(64);
        entity.Property(e => e.Port).HasColumnName("port");
        entity.Property(e => e.UnitId).HasColumnName("unit_id");
        entity.HasIndex(e => new { e.Host, e.Port, e.UnitId }).IsUnique().HasFilter("NOT deleted").HasDatabaseName(DeviceEntity.AddressUniqueIndex);
        entity.Property(e => e.SiteId).HasColumnName("site_id");
        entity.HasIndex(e => e.SiteId).HasDatabaseName("ix_devices_site_id");
        entity.HasOne<SiteEntity>().WithMany().HasForeignKey(e => e.SiteId).HasConstraintName(DeviceEntity.SiteForeignKey)
            .OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.Enabled).HasColumnName("enabled");
        entity.Property(e => e.PollIntervalMs).HasColumnName("poll_interval_ms");
        entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(1000);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.Deleted).HasColumnName("deleted");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}

internal sealed class DeviceChannelEntityConfiguration : IEntityTypeConfiguration<DeviceChannelEntity>
{
    public void Configure(EntityTypeBuilder<DeviceChannelEntity> entity)
    {
        entity.ToTable("device_channels", t =>
        {
            t.HasCheckConstraint("ck_device_channels_kind", "kind IN ('DI', 'DO')");
            t.HasCheckConstraint("ck_device_channels_contact", "contact IN ('NO', 'NC')");
            t.HasCheckConstraint("ck_device_channels_index", "channel_index >= 0");
        });
        entity.HasKey(e => new { e.DeviceId, e.Kind, e.ChannelIndex }).HasName("pk_device_channels");
        entity.Property(e => e.DeviceId).HasColumnName("device_id");
        entity.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(2);
        entity.Property(e => e.ChannelIndex).HasColumnName("channel_index");
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(100);
        entity.Property(e => e.Contact).HasColumnName("contact").HasMaxLength(2);
        entity.HasOne<DeviceEntity>().WithMany().HasForeignKey(e => e.DeviceId).HasConstraintName("fk_device_channels_devices")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
