using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;

namespace CmsAlarmNext.Core.Notification.Ports;

/// <summary>Nơi lưu Danh bạ (PostgreSQL, hoặc bộ nhớ ở chế độ mẫu).</summary>
public interface IContactStore : ICatalogStore<ContactCatalogState, ContactChangeSet, ContactProblem>;

/// <summary>Nơi dùng Danh bạ (vai trò Notification không đọc bảng luật).</summary>
public interface IContactUsage
{
    /// <summary>Số luật đang dùng người nhận; null = chưa biết (danh mục luật chưa nạp) — không được coi là 0.</summary>
    int? CountRules(Guid contactId);
}
