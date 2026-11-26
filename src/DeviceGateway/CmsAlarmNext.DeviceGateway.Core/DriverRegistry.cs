using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>
/// Bảng đăng ký driver theo khoá (thay cho chuỗi if (deviceType == N) của bản cũ).
/// Thêm hãng mới = đăng ký driver + hồ sơ thiết bị, không sửa lõi.
/// </summary>
public sealed class DriverRegistry
{
    private readonly Dictionary<string, Func<IDeviceDriver>> _factories = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> DriverKeys => _factories.Keys;

    public void Register(string driverKey, Func<IDeviceDriver> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(driverKey);
        ArgumentNullException.ThrowIfNull(factory);

        if (!_factories.TryAdd(driverKey, factory))
        {
            throw new InvalidOperationException($"Driver '{driverKey}' đã được đăng ký.");
        }
    }

    /// <summary>Tạo driver mới; trả null nếu khoá chưa đăng ký.</summary>
    public IDeviceDriver? Create(string driverKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(driverKey);
        return _factories.TryGetValue(driverKey, out var factory) ? factory() : null;
    }
}
