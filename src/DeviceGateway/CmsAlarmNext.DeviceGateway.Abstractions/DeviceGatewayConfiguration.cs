namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>
/// Toàn bộ cấu hình Device Gateway cần để kết nối thiết bị. Do vai trò Directory cung cấp (Device Gateway không đọc CSDL).
/// </summary>
/// <param name="Version">Tăng mỗi lần cấu hình đổi — Device Gateway so sánh để biết có cần áp lại không.</param>
public sealed record DeviceGatewayConfiguration(long Version, IReadOnlyList<ConnectionDefinition> Connections);

/// <summary>Một kết nối tới thiết bị (vd một bộ ADAM-6060 qua Modbus TCP).</summary>
/// <param name="ConnectionId">Mã kết nối trong Directory — trùng <c>devices.id</c> (DG-01, ADR 0007).</param>
/// <param name="DriverKey">Khoá driver trong bảng đăng ký, vd "adam60xx".</param>
/// <param name="Enabled">False = không kết nối (kết nối bị tắt trong cấu hình).</param>
public sealed record ConnectionDefinition(
    Guid ConnectionId,
    string DriverKey,
    ConnectionSettings Settings,
    IReadOnlyList<NodeDefinition> Nodes,
    bool Enabled = true);

/// <summary>Một node trên kết nối.</summary>
/// <param name="NodeId">Node / địa chỉ thiết bị.</param>
/// <param name="Model">Model theo hồ sơ thiết bị, vd "Adam6060".</param>
public sealed record NodeDefinition(int NodeId, string Model);

/// <summary>Nguồn cấu hình cho Device Gateway (cài đặt phía Server / vai trò Directory).</summary>
public interface IDeviceGatewayConfigurationSource
{
    /// <summary>Cấu hình hiện tại.</summary>
    ValueTask<DeviceGatewayConfiguration> GetCurrentAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Trả cấu hình hiện tại ngay, sau đó trả bản mới mỗi khi cấu hình đổi, tới khi huỷ.
    /// Device Gateway chỉ khởi động lại các kết nối có thay đổi.
    /// </summary>
    IAsyncEnumerable<DeviceGatewayConfiguration> WatchAsync(CancellationToken cancellationToken);
}
