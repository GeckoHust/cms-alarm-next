namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>
/// Nơi Device Gateway đẩy <see cref="DeviceGatewayEvent"/> ra (cài đặt nằm phía Server: hàng đợi vào Ingest của Event &amp; Alarm).
/// </summary>
/// <remarks>
/// Quy ước bắt buộc với cài đặt:
/// <list type="bullet">
/// <item>Được gọi từ luồng của Device Gateway — không xử lý nặng, chỉ đưa vào hàng đợi.</item>
/// <item><b>Không bỏ sự kiện.</b> Hàng đợi đầy thì chờ (áp lực ngược về Device Gateway) và ghi log cảnh báo — báo động không được mất im lặng.</item>
/// <item>Không ném lỗi ra ngoài trừ <see cref="OperationCanceledException"/> khi token huỷ được kích hoạt (Server đang dừng).</item>
/// <item>Thứ tự sự kiện của cùng một kết nối phải được giữ nguyên.</item>
/// </list>
/// </remarks>
public interface IDeviceSignalSink
{
    ValueTask PublishAsync(DeviceGatewayEvent gatewayEvent, CancellationToken cancellationToken);
}
