namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>
/// Sự kiện Device Gateway đẩy ra cho vai trò Event &amp; Alarm qua <see cref="IDeviceSignalSink"/>.
/// Device Gateway không biết nghiệp vụ: chỉ báo "điểm nào đổi", "kết nối thế nào", "lệnh kết thúc ra sao".
/// </summary>
/// <param name="ConnectionId">Mã kết nối trong Directory — trùng <c>devices.id</c> (DG-01, ADR 0007).</param>
/// <param name="OccurredAt">Thời điểm Server ghi nhận (UTC).</param>
public abstract record DeviceGatewayEvent(Guid ConnectionId, DateTimeOffset OccurredAt);

/// <summary>Loại điểm vật lý.</summary>
public enum PointKind
{
    /// <summary>Đầu vào (DI).</summary>
    Input,

    /// <summary>Đầu ra (DO / relay).</summary>
    Output,
}

/// <summary>
/// Một điểm (kênh) đổi trạng thái — đã qua so sánh với lần đọc trước trong Device Gateway.
/// Đầu vào không lọc nhiễu mặc định: xung ngắn vẫn được phát (ADR 0007, G1-01).
/// </summary>
/// <param name="NodeId">Node / địa chỉ thiết bị trên kết nối.</param>
/// <param name="Kind">Đầu vào hay đầu ra.</param>
/// <param name="Index">Chỉ số kênh, bắt đầu từ 0.</param>
/// <param name="OldValue">
/// Giá trị trước; <c>null</c> = <b>lần đọc nền</b>: lần kết nối thành công đầu tiên của kết nối trong một lần chạy Server, hoặc lần đầu
/// sau khi định nghĩa kết nối đổi (trừ chỉ đổi chu kỳ đọc). Chỉ ghi nhận trạng thái thật, không được coi là chuyển trạng thái
/// (vùng đang mở lúc khởi động = "chưa sẵn sàng", không hú còi — KB-07).
/// Kết nối lại sau lỗi mạng <b>không</b> đọc nền: so với trạng thái đã biết, thay đổi trong lúc mất kết nối là chuyển trạng thái thật (KB-08).
/// </param>
/// <param name="NewValue">Giá trị hiện tại.</param>
/// <param name="Sequence">Số thứ tự tăng dần theo kết nối trong một lần chạy Server — để sắp xếp và truy vết log.</param>
public sealed record PointChange(
    Guid ConnectionId,
    int NodeId,
    PointKind Kind,
    int Index,
    bool? OldValue,
    bool NewValue,
    long Sequence,
    DateTimeOffset OccurredAt) : DeviceGatewayEvent(ConnectionId, OccurredAt)
{
    /// <summary>True khi đây là lần đọc nền (không phải chuyển trạng thái).</summary>
    public bool IsBaseline => OldValue is null;
}

/// <summary>Trạng thái kết nối.</summary>
public enum ConnectionState
{
    /// <summary>Bắt đầu kết nối lần đầu (không phát lại mỗi lần thử kết nối lại).</summary>
    Connecting,

    /// <summary>Đã kết nối và có ảnh chụp trạng thái đầu tiên.</summary>
    Connected,

    /// <summary>
    /// Mất kết nối: kết nối hỏng và không kết nối lại được trong thời gian chờ (mặc định 10 s).
    /// Hụt một lần đọc hoặc kết nối lại nhanh thì không phát.
    /// </summary>
    Disconnected,
}

/// <summary>Kết nối (hoặc một node trên kết nối) đổi trạng thái.</summary>
/// <param name="NodeId"><c>null</c> = cả kết nối; có giá trị = riêng node đó (bus nhiều node).</param>
/// <param name="Detail">Mô tả lỗi để ghi log / hiển thị kỹ thuật, không chứa mật khẩu.</param>
public sealed record ConnectionStatusChange(
    Guid ConnectionId,
    int? NodeId,
    ConnectionState State,
    DateTimeOffset OccurredAt,
    string? Detail = null) : DeviceGatewayEvent(ConnectionId, OccurredAt);

/// <summary>Chuyển tiếp sự kiện do tủ báo động tự báo (RISCO, Genio…).</summary>
public sealed record PanelEventReceived(Guid ConnectionId, PanelEvent Signal)
    : DeviceGatewayEvent(ConnectionId, Signal.ReceivedAt);

/// <summary>Chuyển tiếp dữ liệu đo (radar, cảm biến không dây…).</summary>
public sealed record TelemetryReceived(Guid ConnectionId, Telemetry Signal)
    : DeviceGatewayEvent(ConnectionId, Signal.ReceivedAt);

/// <summary>
/// Kết quả cuối của một lệnh. Lệnh hết giờ trả <see cref="CommandOutcome.Unknown"/> ngay cho người gửi; sau khi Device Gateway
/// đối soát với trạng thái thật (ảnh chụp kế tiếp) sẽ phát thêm sự kiện này với kết quả đã xác định.
/// Chỉ phát cho lệnh đã trả <see cref="CommandOutcome.Unknown"/>. Kết nối mất trước khi đối soát: chờ ảnh chụp sau khi kết nối lại,
/// quá thời gian chờ (mặc định 60 s) vẫn là <see cref="CommandOutcome.Unknown"/> — không đổi thành thất bại.
/// </summary>
public sealed record CommandCompleted(Guid ConnectionId, CommandResult Result, DateTimeOffset OccurredAt)
    : DeviceGatewayEvent(ConnectionId, OccurredAt);
