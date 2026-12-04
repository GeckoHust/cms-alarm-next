using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.Core.EventAlarm.Ports;

/// <summary>Nơi lưu trạng thái ARM theo nhóm (PostgreSQL, hoặc bộ nhớ ở chế độ mẫu) — GD-05b.</summary>
public interface IArmStateStore
{
    /// <summary>Tên hiện trên giao diện (tên CSDL).</summary>
    string Name { get; }

    Task<ArmCatalogState> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Ghi trạng thái mới của một nhóm kèm dòng nhật ký trong cùng giao dịch, chỉ khi nhóm còn đúng <paramref name="expectedRevision"/> (0 = chưa có dòng).
    /// Trả null = đã lưu; trả lỗi nghiệp vụ = không lưu gì (<see cref="ArmIssue.ModifiedElsewhere"/>, <see cref="ArmIssue.SiteNotFound"/>). Lỗi hạ tầng ném ngoại lệ —
    /// khi đó <b>không biết</b> đã lưu hay chưa.
    /// </summary>
    Task<ArmProblem?> SaveAsync(
        ArmGroup group, long expectedRevision, ArmGroupState next, string actorLogin, CatalogAuditEntry audit, CancellationToken cancellationToken);
}

/// <summary>Site nhìn từ vai trò Event &amp; Alarm (không đọc bảng site). Trả ngay từ bộ nhớ; chưa nạp ⇒ <see cref="LookupState.Unknown"/>.</summary>
public interface IArmSiteDirectory
{
    /// <summary>Tên site.</summary>
    Lookup<string> FindSite(Guid siteId);
}
