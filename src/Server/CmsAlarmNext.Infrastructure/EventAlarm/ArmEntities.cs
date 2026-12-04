using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Infrastructure.Devices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.EventAlarm;

/// <summary>
/// Bảng <c>arm_states</c> (GD-05b): trạng thái ARM đã lưu của từng nhóm. Khoá <see cref="GroupId"/> = id site, hoặc <see cref="UnassignedGroupId"/> cho nhóm
/// "Chưa có site". Xoá site ⇒ dòng ARM của site mất theo (khoá ngoại CASCADE, cùng giao dịch xoá site). Không bao giờ lưu "chưa rõ" (CHECK).
/// </summary>
public sealed class ArmStateEntity
{
    public const string SiteForeignKey = "fk_arm_states_sites";

    /// <summary>Khoá của nhóm "Chưa có site" (<see cref="SiteId"/> null).</summary>
    public static readonly Guid UnassignedGroupId = Guid.Empty;

    public Guid GroupId { get; set; }

    /// <summary>null = nhóm "Chưa có site"; khác null thì bằng <see cref="GroupId"/>.</summary>
    public Guid? SiteId { get; set; }

    /// <summary>Mã ổn định (<see cref="ArmStateCodes"/>).</summary>
    public required string State { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    public required string ChangedBy { get; set; }

    public static Guid KeyOf(ArmGroup group) => group.SiteId ?? UnassignedGroupId;
}

/// <summary>Mã trạng thái ARM lưu CSDL — tách khỏi tên enum. <see cref="ArmState.Unknown"/> không có mã: không bao giờ lưu.</summary>
public static class ArmStateCodes
{
    public static string Code(ArmState state) => state switch
    {
        ArmState.Armed => "armed",
        ArmState.Disarmed => "disarmed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Chỉ lưu ARM / DISARM"),
    };

    /// <exception cref="InvalidOperationException">Mã lạ (bản mới hơn ghi) — không đoán, trạng thái ARM không nạp được (⇒ chưa rõ).</exception>
    public static ArmState Parse(string code) => code switch
    {
        "armed" => ArmState.Armed,
        "disarmed" => ArmState.Disarmed,
        _ => throw new InvalidOperationException($"CSDL có trạng thái ARM '{code}' mà bản này không hỗ trợ — cần cập nhật chương trình"),
    };
}

internal sealed class ArmStateEntityConfiguration : IEntityTypeConfiguration<ArmStateEntity>
{
    public void Configure(EntityTypeBuilder<ArmStateEntity> entity)
    {
        entity.ToTable("arm_states", t =>
        {
            t.HasCheckConstraint("ck_arm_states_state", "state IN ('armed', 'disarmed')");
            // Viết rõ IS NOT NULL: biểu thức ra NULL thì CHECK coi là đạt
            t.HasCheckConstraint("ck_arm_states_group",
                "(site_id IS NULL AND group_id = '00000000-0000-0000-0000-000000000000') OR (site_id IS NOT NULL AND site_id = group_id)");
            t.HasCheckConstraint("ck_arm_states_revision", "revision >= 1");
        });
        entity.HasKey(e => e.GroupId).HasName("pk_arm_states");
        entity.Property(e => e.GroupId).HasColumnName("group_id").ValueGeneratedNever();
        entity.Property(e => e.SiteId).HasColumnName("site_id");
        entity.HasIndex(e => e.SiteId).IsUnique().HasDatabaseName("ux_arm_states_site_id");
        entity.HasOne<SiteEntity>().WithMany().HasForeignKey(e => e.SiteId).HasConstraintName(ArmStateEntity.SiteForeignKey)
            .OnDelete(DeleteBehavior.Cascade);
        entity.Property(e => e.State).HasColumnName("state").HasMaxLength(20);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.ChangedAt).HasColumnName("changed_at").HasColumnType("timestamptz");
        entity.Property(e => e.ChangedBy).HasColumnName("changed_by").HasMaxLength(100);
    }
}
