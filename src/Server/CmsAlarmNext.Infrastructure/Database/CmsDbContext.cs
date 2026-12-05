using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.EventAlarm;
using CmsAlarmNext.Infrastructure.Identity;
using CmsAlarmNext.Infrastructure.Maps;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Infrastructure.Notification;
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

    // [1] Directory — người dùng, vai trò, quyền (kế hoạch đăng nhập mục 3.6)
    public DbSet<UserEntity> Users => Set<UserEntity>();

    public DbSet<RoleEntity> Roles => Set<RoleEntity>();

    public DbSet<RolePermissionEntity> RolePermissions => Set<RolePermissionEntity>();

    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();

    public DbSet<AuditLogEntity> AuditLog => Set<AuditLogEntity>();

    // Danh mục thiết bị (DB-02): site, thiết bị, kênh — theo trường của trang Thiết bị
    public DbSet<SiteEntity> Sites => Set<SiteEntity>();

    public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();

    public DbSet<DeviceChannelEntity> DeviceChannels => Set<DeviceChannelEntity>();

    // [5] Media — camera, máy chủ VMS Pro (CAM-02, kế hoạch camera mục 4)
    public DbSet<VmsServerEntity> VmsServers => Set<VmsServerEntity>();

    public DbSet<CameraEntity> Cameras => Set<CameraEntity>();

    // [4] Notification — danh bạ; [3] Event & Alarm — luật cảnh báo (LCB-03, kế hoạch luật cảnh báo mục 3.6)
    public DbSet<ContactEntity> Contacts => Set<ContactEntity>();

    public DbSet<AlarmRuleEntity> AlarmRules => Set<AlarmRuleEntity>();

    public DbSet<AlarmRuleOutputEntity> AlarmRuleOutputs => Set<AlarmRuleOutputEntity>();

    public DbSet<AlarmRuleCameraEntity> AlarmRuleCameras => Set<AlarmRuleCameraEntity>();

    public DbSet<AlarmRuleRecipientEntity> AlarmRuleRecipients => Set<AlarmRuleRecipientEntity>();

    // [3] Event & Alarm — trạng thái ARM theo site (GD-05b)
    public DbSet<ArmStateEntity> ArmStates => Set<ArmStateEntity>();

    // [1] Directory — bản đồ (MAP-02, kế hoạch bản đồ mục 3.3). MapImages có cột dữ liệu lớn: chỉ truy vấn cột cần
    public DbSet<MapEntity> Maps => Set<MapEntity>();

    public DbSet<MapItemEntity> MapItems => Set<MapItemEntity>();

    public DbSet<MapImageEntity> MapImages => Set<MapImageEntity>();

    public DbSet<MapIconEntity> MapIcons => Set<MapIconEntity>();

    public DbSet<MapSettingsEntity> MapSettings => Set<MapSettingsEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new SiteEntityConfiguration());
        modelBuilder.ApplyConfiguration(new DeviceEntityConfiguration());
        modelBuilder.ApplyConfiguration(new DeviceChannelEntityConfiguration());
        modelBuilder.ApplyConfiguration(new VmsServerEntityConfiguration());
        modelBuilder.ApplyConfiguration(new CameraEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ContactEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlarmRuleEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlarmRuleOutputEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlarmRuleCameraEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AlarmRuleRecipientEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ArmStateEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MapEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MapImageEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MapItemEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MapIconEntityConfiguration());
        modelBuilder.ApplyConfiguration(new MapSettingsEntityConfiguration());
        modelBuilder.ApplyConfiguration(new UserEntityConfiguration());
        modelBuilder.ApplyConfiguration(new RoleEntityConfiguration());
        modelBuilder.ApplyConfiguration(new RolePermissionEntityConfiguration());
        modelBuilder.ApplyConfiguration(new UserRoleEntityConfiguration());
        modelBuilder.ApplyConfiguration(new AuditLogEntityConfiguration());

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
