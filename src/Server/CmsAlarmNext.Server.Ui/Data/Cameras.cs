using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// Danh sách kênh của một máy chủ VMS Pro, đã đối chiếu danh mục camera. Không lấy được ⇒ có <paramref name="Error"/> hoặc <paramref name="Problem"/> —
/// không bao giờ là "máy chủ không có camera".
/// </summary>
public sealed record VmsChannelList(IReadOnlyList<VmsChannelChoice> Choices, CameraStatusReason? Error = null, CameraProblem? Problem = null)
{
    public bool Succeeded => Error is null && Problem is null;
}

/// <summary>Kết quả nút Kiểm tra của máy chủ VMS Pro: đăng nhập được và thấy bao nhiêu camera.</summary>
public sealed record VmsServerTestResult(int Channels, CameraStatusReason? Error = null, CameraProblem? Problem = null)
{
    public bool Succeeded => Error is null && Problem is null;
}

/// <summary>
/// Kết quả kiểm tra kết nối một camera. <see cref="ConnectionTestOutcome.Unknown"/> = chưa kiểm được (VMS Core không chạy, VMS không trả lời, hết giờ, thiếu mật khẩu…).
/// </summary>
public sealed record CameraTestResult(
    ConnectionTestOutcome Outcome,
    CameraStatusReason Reason = CameraStatusReason.None,
    CameraProblem? Problem = null,
    VmsCoreFault? CoreFault = null,
    string Codec = "",
    int Width = 0,
    int Height = 0);

/// <summary>VMS Core cho tab VMS Core.</summary>
/// <param name="Managed">false = chế độ dữ liệu mẫu, không chạy VMS Core.</param>
/// <param name="ConfiguredRtspPort">Cổng đã cấu hình; 0 = tự chọn.</param>
/// <param name="ConfigError">Tệp cấu hình cổng hỏng.</param>
/// <param name="EnabledCameras">Camera trực tiếp đang bật.</param>
/// <param name="FailedCameras">Camera Core không kéo được hoặc không giải mã được mật khẩu.</param>
/// <param name="Streams">Số luồng (chính + phụ) Core đang có hình.</param>
public sealed record VmsCoreView(
    bool Managed,
    VmsCoreStatus Status,
    int ConfiguredRtspPort,
    string? ConfigError,
    int EnabledCameras,
    int FailedCameras,
    int Streams);

/// <summary>
/// Danh mục camera cho trang Camera (kế hoạch camera mục 4). Đọc: giao diện hỏi số phiên bản mỗi giây trên luồng giao diện → phải trả ngay từ bộ nhớ. Ghi: luật, quyền
/// (<c>cameras.manage</c>) và nhật ký nằm ở lõi (<c>CameraCatalogService</c>). Mật khẩu chỉ đi vào, không bao giờ đọc ra.
/// </summary>
public interface ICameraCatalog
{
    /// <summary>Tên CSDL; null = dữ liệu mẫu.</summary>
    string? SourceName { get; }

    /// <summary>false = chưa đọc được danh mục (chưa kết nối / chưa cập nhật lược đồ) — chưa cho ghi.</summary>
    bool IsLoaded { get; }

    /// <summary>Tăng khi camera hoặc máy chủ VMS đổi.</summary>
    long ConfigurationVersion { get; }

    /// <summary>Tăng khi trạng thái sống đổi.</summary>
    long LiveVersion { get; }

    /// <summary>Mọi camera, kể cả đã xoá mềm.</summary>
    IReadOnlyList<Camera> GetCameras();

    /// <summary>Máy chủ VMS Pro chưa xoá, xếp theo tên.</summary>
    IReadOnlyList<VmsServer> GetVmsServers();

    /// <summary>Trạng thái theo id camera; camera vắng = chưa kiểm.</summary>
    IReadOnlyDictionary<Guid, CameraStatus> GetStatuses();

    VmsCoreView GetCore();

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa một camera.</summary>
    Task<CameraWriteResult> SaveCameraAsync(
        Guid? id, long expectedRevision, CameraDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Thêm nhiều camera không kèm mật khẩu (kênh VMS Pro), nguyên khối.</summary>
    Task<CameraWriteResult> AddCamerasAsync(IReadOnlyList<CameraDraft> drafts, AdminUser actor, CancellationToken cancellationToken);

    Task<CameraWriteResult> UpdateCamerasAsync(IReadOnlyList<Guid> ids, CameraPatch patch, AdminUser actor, CancellationToken cancellationToken);

    Task<CameraWriteResult> DeleteCamerasAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    Task<CameraWriteResult> RestoreCamerasAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xem trước nhập tệp (CAM-07) — khớp camera theo luồng, không ghi gì.</summary>
    CameraImportPlan PreviewImport(IReadOnlyList<CameraImportRow> rows);

    /// <summary>Áp dụng nhập nguyên khối: kiểm lại toàn bộ, một dòng lỗi ⇒ không lưu gì. Không có mật khẩu trong tệp.</summary>
    Task<CameraWriteResult> ApplyImportAsync(IReadOnlyList<CameraImportRow> rows, AdminUser actor, CancellationToken cancellationToken);

    Task<CameraWriteResult> SaveVmsServerAsync(
        Guid? id, long expectedRevision, VmsServerDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken);

    Task<CameraWriteResult> DeleteVmsServerAsync(Guid id, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Kênh của máy chủ VMS đã lưu; dùng lại kết quả trong 60 s trừ khi <paramref name="refresh"/>.</summary>
    Task<VmsChannelList> GetVmsChannelsAsync(Guid serverId, bool refresh, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Đăng nhập thử một máy chủ VMS (cấu hình đang nhập, có thể chưa lưu).</summary>
    Task<VmsServerTestResult> TestVmsServerAsync(
        Guid? id, VmsServerDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Kiểm tra kết nối một camera (cấu hình đang nhập, có thể chưa lưu).</summary>
    Task<CameraTestResult> TestCameraAsync(
        Guid? id, CameraDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Link RTSP để xem camera trực tiếp từ máy khác (không có tài khoản); null = chưa có (VMS Core không chạy, camera VMS Pro…).</summary>
    string? GetViewUrl(Guid cameraId);

    /// <summary>Đổi cổng RTSP của VMS Core (0 = tự chọn) rồi khởi động lại Core. Không ghi được tệp ⇒ ném lỗi.</summary>
    Task<CameraWriteResult> SetCoreRtspPortAsync(int port, AdminUser actor, CancellationToken cancellationToken);

    Task<CameraWriteResult> RestartCoreAsync(AdminUser actor, CancellationToken cancellationToken);
}
