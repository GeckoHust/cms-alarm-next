namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>
/// Driver của một kết nối thiết bị (vd một bộ ADAM qua Modbus TCP).
/// Chỉ vai trò Device Gateway gọi driver; mọi nơi khác gửi lệnh qua Device Gateway.
/// </summary>
public interface IDeviceDriver : IAsyncDisposable
{
    /// <summary>Khoá driver trong bảng đăng ký, vd "adam60xx".</summary>
    string DriverKey { get; }

    bool IsConnected { get; }

    Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken);

    /// <summary>Luồng tín hiệu đọc từ thiết bị cho tới khi huỷ hoặc mất kết nối.</summary>
    IAsyncEnumerable<DriverSignal> ReadSignalsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Thực thi lệnh. Hết thời gian chờ mà không biết kết quả phải trả <see cref="CommandOutcome.Unknown"/>,
    /// không được coi là thất bại — Device Gateway sẽ đọc lại trạng thái thật để đối soát.
    /// </summary>
    Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken cancellationToken);
}
