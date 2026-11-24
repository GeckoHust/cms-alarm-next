using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Infrastructure.Devices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.Media;

/// <summary>
/// Bảng <c>vms_servers</c> (CAM-02): máy chủ VMS Pro khai báo một lần, nhiều camera dùng chung. <see cref="Host"/> đã là chữ thường.
/// Hai máy chủ chưa xoá không được cùng địa chỉ + cổng API.
/// </summary>
public sealed class VmsServerEntity
{
    public const string EndpointUniqueIndex = "ux_vms_servers_endpoint";

    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required string Host { get; set; }

    public int ApiPort { get; set; }

    public required string Username { get; set; }

    /// <summary>Bản mã <c>ENC1:…</c>; null = không có (máy chủ đã xoá).</summary>
    public string? PasswordProtected { get; set; }

    public long Revision { get; set; }

    public bool Deleted { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Bảng <c>cameras</c> (CAM-02), một bảng cho mọi loại: cột nào có giá trị do <see cref="Type"/> quyết định (CHECK). Không lưu thứ VMS Pro / VMS Core báo
/// (codec, độ phân giải, trạng thái). Hai camera chưa xoá không được cùng luồng (<see cref="StreamKey"/> = SHA-256, không lộ link trong lỗi CSDL).
/// </summary>
public sealed class CameraEntity
{
    public const string StreamUniqueIndex = "ux_cameras_stream_key";

    public const string SiteForeignKey = "fk_cameras_sites";

    public const string VmsServerForeignKey = "fk_cameras_vms_servers";

    public Guid Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Mã ổn định (<see cref="CameraTypeCodes"/>).</summary>
    public required string Type { get; set; }

    public Guid? SiteId { get; set; }

    public bool Enabled { get; set; }

    public required string Note { get; set; }

    // VMS Pro
    public Guid? VmsServerId { get; set; }

    public Guid? VmsChannelId { get; set; }

    // Theo hãng
    public string? Host { get; set; }

    public int? RtspPort { get; set; }

    public int? Channel { get; set; }

    // RTSP tự nhập (không có tài khoản trong link)
    public string? MainUrl { get; set; }

    public string? SubUrl { get; set; }

    // Camera trực tiếp
    public required string Username { get; set; }

    /// <summary>Bản mã <c>ENC1:…</c>; null = không có mật khẩu.</summary>
    public string? PasswordProtected { get; set; }

    public required string StreamKey { get; set; }

    public long Revision { get; set; }

    /// <summary>Xoá mềm (ẩn, giữ lịch sử, khôi phục được).</summary>
    public bool Deleted { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Mã loại camera lưu CSDL — tách khỏi tên enum để đổi tên trong mã không làm hỏng dữ liệu.</summary>
public static class CameraTypeCodes
{
    public const string VmsPro = "vmspro";
    public const string CustomRtsp = "custom_rtsp";

    public static string Code(CameraType type) => type switch
    {
        CameraType.VmsPro => VmsPro,
        CameraType.Hikvision => "hikvision",
        CameraType.Dahua => "dahua",
        CameraType.Uniview => "uniview",
        CameraType.UniviewNvr => "uniview_nvr",
        CameraType.CustomRtsp => CustomRtsp,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Loại camera chưa có mã lưu CSDL"),
    };

    /// <exception cref="InvalidOperationException">Mã lạ (bản mới hơn ghi) — không đoán, danh mục không nạp được.</exception>
    public static CameraType Parse(string code)
    {
        foreach (var type in Enum.GetValues<CameraType>())
        {
            if (Code(type) == code)
            {
                return type;
            }
        }

        throw new InvalidOperationException($"CSDL có loại camera '{code}' mà bản này không hỗ trợ — cần cập nhật chương trình");
    }
}

internal sealed class VmsServerEntityConfiguration : IEntityTypeConfiguration<VmsServerEntity>
{
    public void Configure(EntityTypeBuilder<VmsServerEntity> entity)
    {
        entity.ToTable("vms_servers", t =>
        {
            t.HasCheckConstraint("ck_vms_servers_api_port", "api_port BETWEEN 1 AND 65535");
            // Chặn ghi nhầm mật khẩu để trần
            t.HasCheckConstraint("ck_vms_servers_password", "password_protected IS NULL OR password_protected ~ '^ENC[0-9]+:'");
        });
        entity.HasKey(e => e.Id).HasName("pk_vms_servers");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(VmsServerDraft.MaxNameLength);
        entity.Property(e => e.Host).HasColumnName("host").HasMaxLength(CameraDraft.MaxHostLength);
        entity.Property(e => e.ApiPort).HasColumnName("api_port");
        entity.HasIndex(e => new { e.Host, e.ApiPort }).IsUnique().HasFilter("NOT deleted").HasDatabaseName(VmsServerEntity.EndpointUniqueIndex);
        entity.Property(e => e.Username).HasColumnName("username").HasMaxLength(CameraDraft.MaxUsernameLength);
        entity.Property(e => e.PasswordProtected).HasColumnName("password_protected").HasMaxLength(1000);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.Deleted).HasColumnName("deleted");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}

internal sealed class CameraEntityConfiguration : IEntityTypeConfiguration<CameraEntity>
{
    // Ba nhóm cột theo loại: kênh VMS Pro (không mật khẩu riêng) · link tự nhập · theo hãng (mọi mã còn lại — thêm hãng không phải đổi CHECK)
    internal const string ConnectionCheck =
        "CASE type "
        + "WHEN 'vmspro' THEN vms_server_id IS NOT NULL AND vms_channel_id IS NOT NULL AND host IS NULL AND rtsp_port IS NULL AND channel IS NULL "
        + "AND main_url IS NULL AND sub_url IS NULL AND password_protected IS NULL "
        + "WHEN 'custom_rtsp' THEN main_url IS NOT NULL AND vms_server_id IS NULL AND vms_channel_id IS NULL AND host IS NULL AND rtsp_port IS NULL "
        + "AND channel IS NULL "
        + "ELSE host IS NOT NULL AND rtsp_port IS NOT NULL AND channel IS NOT NULL AND rtsp_port BETWEEN 1 AND 65535 AND channel >= 1 "
        + "AND vms_server_id IS NULL AND vms_channel_id IS NULL AND main_url IS NULL AND sub_url IS NULL END";

    public void Configure(EntityTypeBuilder<CameraEntity> entity)
    {
        entity.ToTable("cameras", t =>
        {
            t.HasCheckConstraint("ck_cameras_connection", ConnectionCheck);
            t.HasCheckConstraint("ck_cameras_password", "password_protected IS NULL OR password_protected ~ '^ENC[0-9]+:'");
        });
        entity.HasKey(e => e.Id).HasName("pk_cameras");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(CameraDraft.MaxNameLength);
        entity.Property(e => e.Type).HasColumnName("type").HasMaxLength(30);
        entity.Property(e => e.SiteId).HasColumnName("site_id");
        entity.HasIndex(e => e.SiteId).HasDatabaseName("ix_cameras_site_id");
        entity.HasOne<SiteEntity>().WithMany().HasForeignKey(e => e.SiteId).HasConstraintName(CameraEntity.SiteForeignKey)
            .OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.Enabled).HasColumnName("enabled");
        entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(CameraDraft.MaxNoteLength);
        entity.Property(e => e.VmsServerId).HasColumnName("vms_server_id");
        entity.HasIndex(e => e.VmsServerId).HasDatabaseName("ix_cameras_vms_server_id");
        entity.HasOne<VmsServerEntity>().WithMany().HasForeignKey(e => e.VmsServerId).HasConstraintName(CameraEntity.VmsServerForeignKey)
            .OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.VmsChannelId).HasColumnName("vms_channel_id");
        entity.Property(e => e.Host).HasColumnName("host").HasMaxLength(CameraDraft.MaxHostLength);
        entity.Property(e => e.RtspPort).HasColumnName("rtsp_port");
        entity.Property(e => e.Channel).HasColumnName("channel");
        entity.Property(e => e.MainUrl).HasColumnName("main_url").HasMaxLength(CameraDraft.MaxUrlLength);
        entity.Property(e => e.SubUrl).HasColumnName("sub_url").HasMaxLength(CameraDraft.MaxUrlLength);
        entity.Property(e => e.Username).HasColumnName("username").HasMaxLength(CameraDraft.MaxUsernameLength);
        entity.Property(e => e.PasswordProtected).HasColumnName("password_protected").HasMaxLength(1000);
        entity.Property(e => e.StreamKey).HasColumnName("stream_key").HasMaxLength(64);
        entity.HasIndex(e => e.StreamKey).IsUnique().HasFilter("NOT deleted").HasDatabaseName(CameraEntity.StreamUniqueIndex);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.Deleted).HasColumnName("deleted");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}
