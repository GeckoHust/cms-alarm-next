using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// Danh bạ người nhận (LCB-04). Đọc trả ngay từ bộ nhớ, ghi qua lõi (kiểm lại quyền <c>notifications.manage</c>, xoá mềm). Có dữ liệu cá nhân: giao diện che khi người xem không
/// có quyền, không đưa vào log.
/// </summary>
public interface IContactCatalog
{
    /// <summary>false = chưa đọc được từ CSDL; mọi thao tác ghi bị từ chối.</summary>
    bool IsLoaded { get; }

    /// <summary>Tăng mỗi lần danh bạ đổi.</summary>
    long ConfigurationVersion { get; }

    /// <summary>Đổi khi số luật đang dùng có thể đổi.</summary>
    long UsageVersion { get; }

    /// <summary>Mọi người nhận, kể cả đã xoá mềm.</summary>
    IReadOnlyList<ContactRow> GetContacts();

    /// <summary>Số luật đang dùng từng người (không có trong bảng = 0); null = chưa biết (danh mục luật chưa nạp) — không được coi là 0.</summary>
    IReadOnlyDictionary<Guid, int>? GetRuleCounts();

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa, kèm <paramref name="expectedRevision"/>.</summary>
    Task<CatalogWriteResult<ContactProblem>> SaveAsync(Guid? id, long expectedRevision, ContactDraft draft, AdminUser actor, CancellationToken cancellationToken);

    Task<CatalogWriteResult<ContactProblem>> SetEnabledAsync(IReadOnlyList<Guid> ids, bool enabled, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xoá mềm. Đang dùng trong luật, hoặc không biết có đang dùng hay không ⇒ từ chối.</summary>
    Task<CatalogWriteResult<ContactProblem>> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    Task<CatalogWriteResult<ContactProblem>> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);
}
