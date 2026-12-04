using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// ARM / DISARM theo site (GD-05b). Đọc trả ngay từ bộ đệm trong bộ nhớ — không đọc CSDL trên luồng giao diện. Ghi qua lõi (kiểm lại quyền <c>arming.control</c>, revision,
/// nhật ký). Chưa nạp / đọc lỗi ⇒ <see cref="IsLoaded"/> = false và mọi nhóm <see cref="ArmState.Unknown"/> — không bao giờ hiện là DISARM.
/// <b>Chưa tác động luật</b> cho tới khi luồng sự kiện (G1-A4) dựng <c>RuleContext</c> từ trạng thái này.
/// </summary>
public interface IArmControl
{
    /// <summary>Trạng thái từng nhóm kèm revision (gửi lại khi đổi). Chưa nạp ⇒ trống.</summary>
    ArmCatalogState States { get; }

    bool IsLoaded { get; }

    /// <summary>Tăng mỗi lần <see cref="States"/> đổi — trang chỉ dựng lại khi khác.</summary>
    long Version { get; }

    /// <summary>
    /// Đặt ARM / DISARM. <paramref name="expectedRevision"/> = <see cref="ArmCatalogState.RevisionOf"/> lúc bấm. Trả null = thành công (kể cả đã đúng trạng thái).
    /// Ngoại lệ = lỗi hạ tầng, không biết đã lưu chưa (trạng thái về chưa rõ, nạp lại ở nền).
    /// </summary>
    Task<ArmProblem?> SetAsync(ArmGroup group, ArmState target, long expectedRevision, AdminUser actor, CancellationToken cancellationToken);
}
