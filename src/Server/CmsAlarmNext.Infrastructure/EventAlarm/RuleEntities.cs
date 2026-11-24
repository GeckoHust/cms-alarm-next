using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Infrastructure.Notification;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.EventAlarm;

/// <summary>
/// Bảng <c>alarm_rules</c> (LCB-03): mỗi luật đúng một đầu vào, nằm ngay trong bảng (<see cref="DeviceId"/> + "DI" + <see cref="ChannelIndex"/>). Xoá kênh DI ⇒ luật mất theo
/// (khoá ngoại CASCADE). Luật xoá hẳn, không có xoá mềm. Tên duy nhất theo <see cref="NameNormalized"/>.
/// </summary>
public sealed class AlarmRuleEntity
{
    public const string NameUniqueIndex = "ux_alarm_rules_name";

    public const string InputForeignKey = "fk_alarm_rules_device_channels";

    public Guid Id { get; set; }

    public required string Name { get; set; }

    /// <summary><see cref="RuleRules.NameKey"/> của tên.</summary>
    public required string NameNormalized { get; set; }

    public Guid DeviceId { get; set; }

    /// <summary>Luôn "DI" — có cột này để khoá ngoại trỏ đúng kênh vào.</summary>
    public string Kind { get; set; } = DeviceChannelEntity.DigitalInput;

    public int ChannelIndex { get; set; }

    public int Priority { get; set; }

    public bool Enabled { get; set; }

    /// <summary>Mã ổn định (<see cref="ArmConditionCodes"/>).</summary>
    public required string ArmCondition { get; set; }

    public int RearmSeconds { get; set; }

    /// <summary>Giờ máy Server; cả hai null = cả ngày.</summary>
    public TimeOnly? ActiveFrom { get; set; }

    public TimeOnly? ActiveTo { get; set; }

    public bool FlashMap { get; set; }

    public bool PlaySound { get; set; }

    public int? Preset { get; set; }

    public int? Tour { get; set; }

    public int OutputMinSeconds { get; set; }

    public bool KeepOutputUntilNormal { get; set; }

    public required string Note { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Bảng <c>alarm_rule_outputs</c>: output luật bật. Xoá kênh DO ⇒ dòng mất theo, luật còn.</summary>
public sealed class AlarmRuleOutputEntity
{
    public const string ChannelForeignKey = "fk_alarm_rule_outputs_device_channels";

    public Guid RuleId { get; set; }

    public Guid DeviceId { get; set; }

    /// <summary>Luôn "DO".</summary>
    public string Kind { get; set; } = DeviceChannelEntity.DigitalOutput;

    public int ChannelIndex { get; set; }
}

/// <summary>Bảng <c>alarm_rule_cameras</c>. Camera chỉ xoá mềm nên khoá ngoại RESTRICT không cản trở.</summary>
public sealed class AlarmRuleCameraEntity
{
    public const string CameraForeignKey = "fk_alarm_rule_cameras_cameras";

    public Guid RuleId { get; set; }

    public Guid CameraId { get; set; }
}

/// <summary>Bảng <c>alarm_rule_recipients</c>: người nhận và các kênh gửi (ít nhất một).</summary>
public sealed class AlarmRuleRecipientEntity
{
    public const string ContactForeignKey = "fk_alarm_rule_recipients_contacts";

    public Guid RuleId { get; set; }

    public Guid ContactId { get; set; }

    public bool Email { get; set; }

    public bool Sms { get; set; }

    public bool Zalo { get; set; }
}

/// <summary>Mã điều kiện ARM lưu CSDL — tách khỏi tên enum để đổi tên trong mã không làm hỏng dữ liệu.</summary>
public static class ArmConditionCodes
{
    public static string Code(ArmCondition condition) => condition switch
    {
        ArmCondition.WhenArmed => "when_armed",
        ArmCondition.Always => "always",
        _ => throw new ArgumentOutOfRangeException(nameof(condition), condition, "Điều kiện ARM chưa có mã lưu CSDL"),
    };

    /// <exception cref="InvalidOperationException">Mã lạ (bản mới hơn ghi) — không đoán, danh mục không nạp được.</exception>
    public static ArmCondition Parse(string code)
    {
        foreach (var condition in Enum.GetValues<ArmCondition>())
        {
            if (Code(condition) == code)
            {
                return condition;
            }
        }

        throw new InvalidOperationException($"CSDL có điều kiện ARM '{code}' mà bản này không hỗ trợ — cần cập nhật chương trình");
    }
}

internal sealed class AlarmRuleEntityConfiguration : IEntityTypeConfiguration<AlarmRuleEntity>
{
    public void Configure(EntityTypeBuilder<AlarmRuleEntity> entity)
    {
        entity.ToTable("alarm_rules", t =>
        {
            t.HasCheckConstraint("ck_alarm_rules_kind", "kind = 'DI'");
            t.HasCheckConstraint("ck_alarm_rules_priority", "priority BETWEEN 0 AND 4");
            t.HasCheckConstraint("ck_alarm_rules_arm_condition", "arm_condition IN ('when_armed', 'always')");
            t.HasCheckConstraint("ck_alarm_rules_rearm", "rearm_seconds BETWEEN 1 AND 100");
            // Từ = Đến hoặc thiếu một đầu: CMS cũ hiểu là không bao giờ báo (L-06) — không cho lưu
            t.HasCheckConstraint("ck_alarm_rules_active",
                "(active_from IS NULL AND active_to IS NULL) OR (active_from IS NOT NULL AND active_to IS NOT NULL AND active_from <> active_to)");
            t.HasCheckConstraint("ck_alarm_rules_preset", "preset IS NULL OR preset BETWEEN 1 AND 20");
            t.HasCheckConstraint("ck_alarm_rules_tour", "tour IS NULL OR tour BETWEEN 1 AND 8");
            t.HasCheckConstraint("ck_alarm_rules_output_time", "output_min_seconds BETWEEN 30 AND 86400");
        });
        entity.HasKey(e => e.Id).HasName("pk_alarm_rules");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(AlarmRuleDraft.MaxNameLength);
        entity.Property(e => e.NameNormalized).HasColumnName("name_normalized").HasMaxLength(AlarmRuleDraft.MaxNameLength);
        entity.HasIndex(e => e.NameNormalized).IsUnique().HasDatabaseName(AlarmRuleEntity.NameUniqueIndex);
        entity.Property(e => e.DeviceId).HasColumnName("device_id");
        entity.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(2);
        entity.Property(e => e.ChannelIndex).HasColumnName("channel_index");
        entity.HasIndex(e => new { e.DeviceId, e.Kind, e.ChannelIndex }).HasDatabaseName("ix_alarm_rules_input");
        entity.HasOne<DeviceChannelEntity>().WithMany().HasForeignKey(e => new { e.DeviceId, e.Kind, e.ChannelIndex })
            .HasConstraintName(AlarmRuleEntity.InputForeignKey).OnDelete(DeleteBehavior.Cascade);
        entity.Property(e => e.Priority).HasColumnName("priority");
        entity.Property(e => e.Enabled).HasColumnName("enabled");
        entity.Property(e => e.ArmCondition).HasColumnName("arm_condition").HasMaxLength(20);
        entity.Property(e => e.RearmSeconds).HasColumnName("rearm_seconds");
        entity.Property(e => e.ActiveFrom).HasColumnName("active_from");
        entity.Property(e => e.ActiveTo).HasColumnName("active_to");
        entity.Property(e => e.FlashMap).HasColumnName("flash_map");
        entity.Property(e => e.PlaySound).HasColumnName("play_sound");
        entity.Property(e => e.Preset).HasColumnName("preset");
        entity.Property(e => e.Tour).HasColumnName("tour");
        entity.Property(e => e.OutputMinSeconds).HasColumnName("output_min_seconds");
        entity.Property(e => e.KeepOutputUntilNormal).HasColumnName("keep_output_until_normal");
        entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(AlarmRuleDraft.MaxNoteLength);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}

internal sealed class AlarmRuleOutputEntityConfiguration : IEntityTypeConfiguration<AlarmRuleOutputEntity>
{
    public void Configure(EntityTypeBuilder<AlarmRuleOutputEntity> entity)
    {
        entity.ToTable("alarm_rule_outputs", t => t.HasCheckConstraint("ck_alarm_rule_outputs_kind", "kind = 'DO'"));
        entity.HasKey(e => new { e.RuleId, e.DeviceId, e.Kind, e.ChannelIndex }).HasName("pk_alarm_rule_outputs");
        entity.Property(e => e.RuleId).HasColumnName("rule_id");
        entity.Property(e => e.DeviceId).HasColumnName("device_id");
        entity.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(2);
        entity.Property(e => e.ChannelIndex).HasColumnName("channel_index");
        entity.HasOne<AlarmRuleEntity>().WithMany().HasForeignKey(e => e.RuleId).HasConstraintName("fk_alarm_rule_outputs_alarm_rules")
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(e => new { e.DeviceId, e.Kind, e.ChannelIndex }).HasDatabaseName("ix_alarm_rule_outputs_channel");
        entity.HasOne<DeviceChannelEntity>().WithMany().HasForeignKey(e => new { e.DeviceId, e.Kind, e.ChannelIndex })
            .HasConstraintName(AlarmRuleOutputEntity.ChannelForeignKey).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AlarmRuleCameraEntityConfiguration : IEntityTypeConfiguration<AlarmRuleCameraEntity>
{
    public void Configure(EntityTypeBuilder<AlarmRuleCameraEntity> entity)
    {
        entity.ToTable("alarm_rule_cameras");
        entity.HasKey(e => new { e.RuleId, e.CameraId }).HasName("pk_alarm_rule_cameras");
        entity.Property(e => e.RuleId).HasColumnName("rule_id");
        entity.Property(e => e.CameraId).HasColumnName("camera_id");
        entity.HasOne<AlarmRuleEntity>().WithMany().HasForeignKey(e => e.RuleId).HasConstraintName("fk_alarm_rule_cameras_alarm_rules")
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(e => e.CameraId).HasDatabaseName("ix_alarm_rule_cameras_camera_id");
        entity.HasOne<CameraEntity>().WithMany().HasForeignKey(e => e.CameraId).HasConstraintName(AlarmRuleCameraEntity.CameraForeignKey)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AlarmRuleRecipientEntityConfiguration : IEntityTypeConfiguration<AlarmRuleRecipientEntity>
{
    public void Configure(EntityTypeBuilder<AlarmRuleRecipientEntity> entity)
    {
        entity.ToTable("alarm_rule_recipients", t => t.HasCheckConstraint("ck_alarm_rule_recipients_channel", "email OR sms OR zalo"));
        entity.HasKey(e => new { e.RuleId, e.ContactId }).HasName("pk_alarm_rule_recipients");
        entity.Property(e => e.RuleId).HasColumnName("rule_id");
        entity.Property(e => e.ContactId).HasColumnName("contact_id");
        entity.Property(e => e.Email).HasColumnName("email");
        entity.Property(e => e.Sms).HasColumnName("sms");
        entity.Property(e => e.Zalo).HasColumnName("zalo");
        entity.HasOne<AlarmRuleEntity>().WithMany().HasForeignKey(e => e.RuleId).HasConstraintName("fk_alarm_rule_recipients_alarm_rules")
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(e => e.ContactId).HasDatabaseName("ix_alarm_rule_recipients_contact_id");
        entity.HasOne<ContactEntity>().WithMany().HasForeignKey(e => e.ContactId).HasConstraintName(AlarmRuleRecipientEntity.ContactForeignKey)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
