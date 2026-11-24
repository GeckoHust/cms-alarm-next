namespace CmsAlarmNext.Core.Media.Model;

/// <summary>
/// Dòng camera đọc từ tệp nhập (CAM-07). Trường null = tệp không có cột đó ⇒ camera cũ giữ nguyên, camera mới lấy mặc định; chuỗi rỗng = ô trống trong cột có mặt ⇒ xoá giá trị.
/// Khớp camera đang có theo <b>luồng</b> (<see cref="RtspUrls.StreamIdentity"/>: kênh VMS Pro, hoặc link luồng chính) — cột kết nối không đổi được camera đã có.
/// <b>Không có mật khẩu</b>: đặt bằng Sửa hàng loạt sau khi nhập.
/// </summary>
/// <param name="VmsServer">Máy chủ VMS Pro: <c>địa-chỉ:cổng</c>, địa chỉ, hoặc tên (nếu chỉ có một).</param>
/// <param name="Site">null = tệp không có cột Site; <c>SiteId</c> null = bỏ site.</param>
/// <param name="Problems">Lỗi đọc giá trị của dòng (không phải số, loại lạ, site không có…).</param>
public sealed record CameraImportRow(
    int Row,
    string? Name,
    CameraType? Type,
    string? VmsServer,
    Guid? VmsChannel,
    string? Host,
    int? Port,
    int? Channel,
    string? MainUrl,
    string? SubUrl,
    string? Username,
    CameraSiteChange? Site,
    bool? Enabled,
    string? Note,
    IReadOnlyList<CameraProblem> Problems)
{
    // Link người dùng ghi trong tệp có thể còn user:pass — không để ToString in ra
    public override string ToString() => $"{nameof(CameraImportRow)} {{ dòng {Row}, {Name}, {Type} }}";
}

public enum CameraImportAction
{
    Create,
    Update,
    Unchanged,
    Error,
}

/// <param name="Key">Tên và nơi kết nối để nhận ra dòng (link đã che tài khoản).</param>
public sealed record CameraImportPlanRow(
    int Row,
    string Key,
    CameraImportAction Action,
    IReadOnlyList<CameraField> ChangedFields,
    IReadOnlyList<CameraProblem> Problems);

/// <summary>Xem trước nhập. Còn dòng lỗi thì không cho áp dụng (nguyên khối: lưu hết hoặc không lưu gì).</summary>
public sealed record CameraImportPlan(IReadOnlyList<CameraImportPlanRow> Rows)
{
    public bool CanApply => Rows.Count > 0 && Rows.All(r => r.Action != CameraImportAction.Error);

    public int Count(CameraImportAction action) => Rows.Count(r => r.Action == action);
}
