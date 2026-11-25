using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>Số phiên bản của bốn danh mục trang Luật dựa vào (kèm cờ đã nạp). Khác nhau = phải đọc lại: tên kênh, "Cần xem lại"… có thể đã đổi.</summary>
public readonly record struct RuleVersions(
    long Rules, bool RulesLoaded, long Devices, bool DevicesLoaded, long Cameras, bool CamerasLoaded, long Contacts, bool ContactsLoaded);

/// <summary>Người nhận để chọn vào luật — chỉ tên và có / chưa có địa chỉ, không mang số / email / Zalo ID.</summary>
public sealed record ContactChoice(Guid Id, ContactInfo Info);

/// <summary>
/// Luật cảnh báo (LCB-05). Đọc trả ngay từ bộ nhớ, ghi qua lõi (kiểm lại quyền <c>rules.manage</c>, nguyên khối). "Chưa rõ" ở các hàm tra không bao giờ được coi là "không có".
/// </summary>
public interface IRuleCatalog
{
    RuleVersions Versions { get; }

    RuleCatalogState State { get; }

    /// <summary>Tra kênh, camera, người nhận. Danh mục chưa nạp ⇒ <see cref="LookupState.Unknown"/>.</summary>
    RuleReferences References { get; }

    /// <summary>"Cần xem lại" của một luật theo các danh mục hiện tại.</summary>
    RuleReview Review(AlarmRuleDraft rule);

    /// <summary>Tên gợi ý cho luật mới của một đầu vào; null = chưa biết tên kênh.</summary>
    string? SuggestName(InputRef input);

    /// <summary>Tên sẽ đặt nếu tạo / sao chép cho các đầu vào này ngay lúc này; null = không tạo được cho đầu vào đó.</summary>
    IReadOnlyList<string?> PreviewNames(IReadOnlyList<InputRef> inputs);

    /// <summary>Người nhận chưa xoá; rỗng khi danh bạ chưa nạp (xem <see cref="RuleVersions.ContactsLoaded"/>).</summary>
    IReadOnlyList<ContactChoice> GetContacts();

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa, kèm <paramref name="expectedRevision"/>.</summary>
    Task<CatalogWriteResult<RuleProblem>> SaveAsync(Guid? id, long expectedRevision, AlarmRuleDraft draft, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Mỗi đầu vào một luật cùng nội dung, tên tự đặt. Một dòng lỗi ⇒ không tạo gì.</summary>
    Task<CatalogWriteResult<RuleProblem>> CreateForInputsAsync(
        AlarmRuleDraft template, IReadOnlyList<InputRef> inputs, AdminUser actor, CancellationToken cancellationToken);

    Task<CatalogWriteResult<RuleProblem>> CopyAsync(Guid sourceId, IReadOnlyList<InputRef> inputs, AdminUser actor, CancellationToken cancellationToken);

    Task<CatalogWriteResult<RuleProblem>> UpdateManyAsync(IReadOnlyList<Guid> ids, AlarmRulePatch patch, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xoá hẳn.</summary>
    Task<CatalogWriteResult<RuleProblem>> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);
}
