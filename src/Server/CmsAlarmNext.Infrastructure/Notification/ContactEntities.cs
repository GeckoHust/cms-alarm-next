using CmsAlarmNext.Core.Notification.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.Notification;

/// <summary>
/// Bảng <c>contacts</c> (LCB-03): Danh bạ người nhận, chỉ xoá mềm. Có dữ liệu cá nhân (số điện thoại, email, Zalo ID) — không đưa vào log, nhật ký thao tác. Tên không bắt buộc
/// duy nhất. Không có unique trên dữ liệu cá nhân nên lỗi CSDL không nêu giá trị.
/// </summary>
public sealed class ContactEntity
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Trống = không có.</summary>
    public required string Phone { get; set; }

    public required string Email { get; set; }

    public required string ZaloId { get; set; }

    public bool Enabled { get; set; }

    public required string Note { get; set; }

    public long Revision { get; set; }

    /// <summary>Xoá mềm (ẩn, khôi phục được).</summary>
    public bool Deleted { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class ContactEntityConfiguration : IEntityTypeConfiguration<ContactEntity>
{
    public void Configure(EntityTypeBuilder<ContactEntity> entity)
    {
        entity.ToTable("contacts", t => t.HasCheckConstraint("ck_contacts_address", "phone <> '' OR email <> '' OR zalo_id <> ''"));
        entity.HasKey(e => e.Id).HasName("pk_contacts");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(ContactDraft.MaxNameLength);
        entity.Property(e => e.Phone).HasColumnName("phone").HasMaxLength(ContactDraft.MaxPhoneLength);
        entity.Property(e => e.Email).HasColumnName("email").HasMaxLength(ContactDraft.MaxEmailLength);
        entity.Property(e => e.ZaloId).HasColumnName("zalo_id").HasMaxLength(ContactDraft.MaxZaloIdLength);
        entity.Property(e => e.Enabled).HasColumnName("enabled");
        entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(ContactDraft.MaxNoteLength);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.Deleted).HasColumnName("deleted");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}
