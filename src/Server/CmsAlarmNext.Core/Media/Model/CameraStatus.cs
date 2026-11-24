namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Trạng thái kết nối camera. <see cref="Unknown"/> không bao giờ được coi là "mất kết nối".</summary>
public enum CameraConnectionState
{
    Unknown,
    Connected,
    Disconnected,

    /// <summary>Tắt trong CMS.</summary>
    Disabled,

    /// <summary>Bị tắt bên VMS Pro.</summary>
    DisabledOnVms,
}

/// <summary>Vì sao có trạng thái đó (chữ "CamReason_&lt;mã&gt;"). Trạng thái Chưa rõ luôn có lý do.</summary>
public enum CameraStatusReason
{
    None,

    /// <summary>Chưa kiểm lần nào.</summary>
    NotChecked,

    /// <summary>Chế độ dữ liệu mẫu — không mở kết nối.</summary>
    SampleData,

    /// <summary>Máy chủ VMS chưa có mật khẩu dùng được.</summary>
    VmsPasswordMissing,
    VmsUnreachable,
    VmsTimeout,
    VmsLoginRefused,
    VmsBusy,
    VmsSessionRejected,
    VmsRejected,
    VmsNotSupported,
    VmsInvalidResponse,

    /// <summary>VMS không liệt kê camera này (đã xoá bên VMS hoặc tài khoản mất quyền).</summary>
    NotListedOnVms,

    /// <summary>Bị tắt bên VMS Pro (kết quả kiểm tra kết nối).</summary>
    VmsDisabled,
    VmsStarting,
    VmsLicenseLimited,

    /// <summary>VMS báo mất kết nối camera.</summary>
    VmsOffline,

    /// <summary>VMS Core không chạy.</summary>
    CoreNotRunning,

    /// <summary>Lâu không lấy được danh sách luồng từ VMS Core.</summary>
    CoreDataStale,

    /// <summary>Vừa đăng ký, chưa đủ thời gian để kết luận.</summary>
    Registering,
    PasswordUnreadable,
    StreamUnauthorized,
    StreamNotFound,
    StreamRefused,
    StreamTimeout,
    StreamFailed,

    /// <summary>Đã có hình rồi mất — VMS Core đang tự kéo lại.</summary>
    StreamLost,
}

/// <summary>Trạng thái sống của một camera (chỉ trong bộ nhớ).</summary>
/// <param name="ChannelName">Tên kênh trên VMS Pro; trống nếu chưa biết hoặc camera trực tiếp.</param>
/// <param name="Recording">VMS Pro đang ghi hình.</param>
public sealed record CameraStatus(
    CameraConnectionState State,
    CameraStatusReason Reason = CameraStatusReason.None,
    string Codec = "",
    int Width = 0,
    int Height = 0,
    string ChannelName = "",
    bool Recording = false)
{
    public static CameraStatus NotChecked { get; } = new(CameraConnectionState.Unknown, CameraStatusReason.NotChecked);

    public static CameraStatus Disabled { get; } = new(CameraConnectionState.Disabled);

    /// <summary>Lý do khi VMS Core không kéo được luồng.</summary>
    public static CameraStatusReason ReasonOf(StreamFailure? failure) => failure switch
    {
        StreamFailure.Unauthorized => CameraStatusReason.StreamUnauthorized,
        StreamFailure.NotFound => CameraStatusReason.StreamNotFound,
        StreamFailure.Refused => CameraStatusReason.StreamRefused,
        StreamFailure.Timeout => CameraStatusReason.StreamTimeout,
        _ => CameraStatusReason.StreamFailed,
    };
}
