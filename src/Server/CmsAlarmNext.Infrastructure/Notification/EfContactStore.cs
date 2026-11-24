using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Notification;

/// <summary>
/// Lưu Danh bạ vào PostgreSQL (LCB-03): bảng <c>contacts</c> + dòng <c>audit_log</c> trong cùng giao dịch. Sửa chỉ khi bản ghi còn đúng phiên bản lúc đọc. Không có xoá hẳn.
/// Người đang dùng trong luật không xoá được: kiểm ở <c>ContactCatalogService</c> (vai trò Notification không đọc bảng luật).
/// </summary>
public sealed class EfContactStore : IContactStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions;
    private readonly TimeProvider _time;

    public EfContactStore(DatabaseOptions options, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Giao dịch do code mở ⇒ không dùng chiến lược tự thử lại của EF (không tương thích giao dịch người dùng)
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        _time = time ?? TimeProvider.System;
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<ContactCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        var contacts = await db.Contacts.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return ContactCatalogState.Create(contacts.Select(ToRow));
    }

    public async Task<ContactProblem?> SaveAsync(
        ContactChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(audit);
        var now = _time.GetUtcNow();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var (old, contact) in changes.Changed)
            {
                if (await UpdateAsync(db, old, contact, now, cancellationToken).ConfigureAwait(false) == 0)
                {
                    return new ContactProblem(ContactIssue.ModifiedElsewhere);
                }
            }

            db.Contacts.AddRange(changes.Added.Select(c => ToEntity(c, now)));
            db.AddConsoleAudit(audit, actorLogin, now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (PostgresViolation.Find(ex) is not null)
        {
            // Chỉ có thể là khoá chính trùng (id đã có — nơi khác vừa thêm)
            return new ContactProblem(ContactIssue.ModifiedElsewhere);
        }

        // Thoát sớm bằng return (lỗi nghiệp vụ) ⇒ giao dịch chưa commit bị huỷ khi dispose
    }

    internal static ContactRow ToRow(ContactEntity e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new ContactRow(e.Id, e.Revision, new ContactDraft(e.Name, e.Phone, e.Email, e.ZaloId, e.Enabled, e.Note), e.Deleted);
    }

    internal static ContactEntity ToEntity(ContactRow row, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(row);
        var s = row.Settings;
        return new ContactEntity
        {
            Id = row.Id,
            Name = s.Name,
            Phone = s.Phone,
            Email = s.Email,
            ZaloId = s.ZaloId,
            Enabled = s.Enabled,
            Note = s.Note,
            Revision = row.Revision,
            Deleted = row.Deleted,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private static Task<int> UpdateAsync(CmsDbContext db, ContactRow old, ContactRow contact, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var v = ToEntity(contact, now);
        return db.Contacts.Where(e => e.Id == contact.Id && e.Revision == old.Revision)
            .ExecuteUpdateAsync(u => u
                .SetProperty(e => e.Name, v.Name)
                .SetProperty(e => e.Phone, v.Phone)
                .SetProperty(e => e.Email, v.Email)
                .SetProperty(e => e.ZaloId, v.ZaloId)
                .SetProperty(e => e.Enabled, v.Enabled)
                .SetProperty(e => e.Note, v.Note)
                .SetProperty(e => e.Revision, v.Revision)
                .SetProperty(e => e.Deleted, v.Deleted)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken);
    }
}
