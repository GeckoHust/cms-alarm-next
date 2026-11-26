namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>Tín hiệu driver gửi lên Device Gateway.</summary>
/// <param name="NodeId">Node/địa chỉ thiết bị trên kết nối.</param>
/// <param name="ReceivedAt">Thời điểm Server nhận (UTC).</param>
public abstract record DriverSignal(int NodeId, DateTimeOffset ReceivedAt);

/// <summary>Ảnh chụp toàn bộ đầu vào/đầu ra của thiết bị IO thô (ADAM, Korenix…).</summary>
public sealed record PointSnapshot(
    int NodeId,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<bool> Inputs,
    IReadOnlyList<bool> Outputs) : DriverSignal(NodeId, ReceivedAt);

/// <summary>Sự kiện do tủ báo động tự báo (RISCO, Genio…): có mã, partition, vùng hoặc người dùng.</summary>
public sealed record PanelEvent(
    int NodeId,
    DateTimeOffset ReceivedAt,
    string Code,
    int? Partition,
    int? Zone,
    int? User,
    DateTimeOffset? DeviceTime) : DriverSignal(NodeId, ReceivedAt);

/// <summary>Dữ liệu đo (radar có toạ độ, cảm biến không dây có pin/sóng…).</summary>
public sealed record Telemetry(
    int NodeId,
    DateTimeOffset ReceivedAt,
    string Kind,
    IReadOnlyDictionary<string, double> Values) : DriverSignal(NodeId, ReceivedAt);
