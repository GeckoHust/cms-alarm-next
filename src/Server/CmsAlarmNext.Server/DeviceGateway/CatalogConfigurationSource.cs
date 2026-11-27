using System.Runtime.CompilerServices;
using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.Server.Ui.Data;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Server.DeviceGateway;

/// <summary>
/// Nguồn cấu hình Device Gateway từ danh mục thiết bị (DG-02): chỉ phát sau khi danh mục nạp xong (danh mục rỗng lúc đang nạp không được hiểu là
/// "không còn thiết bị" — sẽ dừng mọi kết nối); phát bản mới khi <see cref="IDeviceCatalog.ConfigurationVersion"/> đổi.
/// Engine tự so nội dung nên sửa tên / kênh không làm kết nối khởi động lại.
/// </summary>
internal sealed class CatalogConfigurationSource(
    IDeviceCatalog catalog, Func<bool> isLoaded, ILogger logger, TimeProvider? time = null, TimeSpan? pollInterval = null)
    : IDeviceGatewayConfigurationSource
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly TimeSpan _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);

    // Thiết bị đã cảnh báo "mã hiệu chưa có driver" (id + mã hiệu) — chỉ cảnh báo một lần
    private readonly HashSet<(Guid, string)> _warned = [];

    public ValueTask<DeviceGatewayConfiguration> GetCurrentAsync(CancellationToken cancellationToken) =>
        ValueTask.FromResult(Build());

    public async IAsyncEnumerable<DeviceGatewayConfiguration> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long? published = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (isLoaded() && catalog.ConfigurationVersion != published)
            {
                var configuration = Build();
                published = configuration.Version;
                yield return configuration;
            }

            await Task.Delay(_pollInterval, _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private DeviceGatewayConfiguration Build()
    {
        // Đọc phiên bản trước danh sách: danh sách mới hơn phiên bản thì lần sau phát lại (thừa, vô hại); ngược lại sẽ sót thay đổi
        var version = catalog.ConfigurationVersion;
        var result = DeviceGatewayConfigurationMapper.Map(version, catalog.GetDevices());
        lock (_warned)
        {
            foreach (var device in result.Unsupported.Where(d => d.Settings.Enabled))
            {
                if (_warned.Add((device.Id, device.Settings.ProfileId)))
                {
                    logger.LogWarning("Thiết bị {Device} ({Host}:{Port}): mã hiệu '{Profile}' chưa có driver — không kết nối",
                        device.Settings.Name, device.Settings.Host, device.Settings.Port, device.Settings.ProfileId);
                }
            }
        }

        return result.Configuration;
    }
}
