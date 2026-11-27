using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Drivers.Adam;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.DeviceGateway;

/// <summary>
/// Chuyển danh mục thiết bị (bảng <c>devices</c>) thành cấu hình Device Gateway (DG-02). Hàm thuần — không đọc CSDL, không log.
/// Thiết bị xoá mềm không có trong cấu hình; thiết bị tắt có mặt với <c>Enabled = false</c> (engine dừng worker).
/// </summary>
internal static class DeviceGatewayConfigurationMapper
{
    /// <summary>Mã hiệu (hồ sơ thiết bị) → driver + model. Mã hiệu không có ở đây = chưa có driver.</summary>
    private static readonly Dictionary<string, (string DriverKey, string Model)> Drivers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ADAM-6060"] = (AdamDriverInfo.DriverKey, "Adam6060"),
    };

    /// <summary>Kết quả: cấu hình + các thiết bị bị bỏ qua vì mã hiệu chưa có driver (để nơi gọi log cảnh báo).</summary>
    public sealed record Result(DeviceGatewayConfiguration Configuration, IReadOnlyList<DeviceRecord> Unsupported);

    public static Result Map(long version, IEnumerable<DeviceRecord> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var connections = new List<ConnectionDefinition>();
        var unsupported = new List<DeviceRecord>();
        foreach (var device in devices)
        {
            if (device.Deleted)
            {
                continue;
            }

            if (!Drivers.TryGetValue(device.Settings.ProfileId.Trim(), out var driver))
            {
                unsupported.Add(device);
                continue;
            }

            var settings = device.Settings;
            var options = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["model"] = driver.Model,
                // Unit ID trong khung Modbus và mã node của ảnh chụp / lệnh: cùng là unit của thiết bị
                ["unitId"] = settings.UnitId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["nodeId"] = settings.UnitId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            connections.Add(new ConnectionDefinition(
                device.Id,
                driver.DriverKey,
                new ConnectionSettings(settings.Host.Trim(), settings.Port, TimeSpan.FromMilliseconds(settings.PollIntervalMs), options),
                [new NodeDefinition(settings.UnitId, driver.Model)],
                settings.Enabled));
        }

        return new Result(new DeviceGatewayConfiguration(version, connections), unsupported);
    }
}
