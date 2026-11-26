namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>Thông số kết nối một thiết bị. Server kết nối trực tiếp thiết bị, không qua máy trung gian.</summary>
/// <param name="Host">Địa chỉ IP / tên máy của thiết bị.</param>
/// <param name="Port">Cổng (Modbus TCP thường là 502 — xác nhận theo thiết bị).</param>
/// <param name="PollInterval">Chu kỳ đọc trạng thái.</param>
/// <param name="Options">Tham số riêng của driver theo hồ sơ thiết bị.</param>
public sealed record ConnectionSettings(
    string Host,
    int Port,
    TimeSpan PollInterval,
    IReadOnlyDictionary<string, string>? Options = null);
