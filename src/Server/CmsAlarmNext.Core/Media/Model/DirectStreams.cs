namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Camera trực tiếp đang ở bước nào với VMS Core.</summary>
public enum DirectStreamPhase
{
    /// <summary>Chưa gửi được (Core chưa chạy) hoặc đang chờ / đang gửi lần đầu, hoặc kết quả chưa rõ.</summary>
    Registering,

    /// <summary>Core đã nhận; từ đây Core tự kéo lại khi camera mất mạng.</summary>
    Registered,

    /// <summary>Core trả lời không kéo được — đang chờ lần thử lại.</summary>
    Failed,

    /// <summary>Không giải mã được mật khẩu camera — phải nhập lại.</summary>
    PasswordUnreadable,
}

/// <param name="Revision">Phiên bản cấu hình camera lúc đăng ký — khác phiên bản hiện tại thì kết quả đã cũ.</param>
/// <param name="Since">Thời điểm vào bước này.</param>
public sealed record DirectStreamView(Guid CameraId, long Revision, DirectStreamPhase Phase, StreamFailure? Failure, DateTimeOffset Since);

/// <summary>Ảnh chụp camera trực tiếp và VMS Core cho bộ theo dõi trạng thái.</summary>
/// <param name="ListedAt">Lần gần nhất lấy được danh sách luồng; null = chưa lần nào.</param>
/// <param name="ListSequence">Tăng mỗi lần lấy được danh sách — đếm số lần quan sát, không đếm số lần đọc ảnh chụp.</param>
public sealed record DirectStreamSnapshot(
    VmsCoreStatus Core,
    DateTimeOffset? ListedAt,
    long ListSequence,
    IReadOnlyDictionary<string, VmsCoreStream> Streams,
    IReadOnlyDictionary<Guid, DirectStreamView> Cameras)
{
    public static DirectStreamSnapshot Empty { get; } = new(
        VmsCoreStatus.Stopped, null, 0, new Dictionary<string, VmsCoreStream>(), new Dictionary<Guid, DirectStreamView>());
}

public enum DirectTestOutcome
{
    /// <summary>Core kéo được luồng có hình.</summary>
    Succeeded,

    /// <summary>Core trả lời không kéo được — xem lý do.</summary>
    Failed,

    /// <summary>VMS Core không chạy được ⇒ chưa kiểm được camera.</summary>
    CoreUnavailable,

    /// <summary>Không xác định được (hết giờ…) — không phải "thất bại".</summary>
    Unknown,
}

public sealed record DirectTestResult(
    DirectTestOutcome Outcome, StreamFailure? Failure = null, VmsCoreFault? Fault = null, VmsCoreStream? Stream = null);
