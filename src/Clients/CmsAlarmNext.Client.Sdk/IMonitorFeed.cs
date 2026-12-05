using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Client.Sdk;

/// <summary>
/// Nguồn dữ liệu trực ban. TB-02: chỉ ảnh chụp; TB-03 thêm luồng thay đổi (<c>SubscribeAsync(epoch, afterSequence)</c>).
/// Cài đặt thật sau này: <c>GET /api/v1/monitor/snapshot</c> + SignalR <c>/hubs/monitor</c>.
/// </summary>
public interface IMonitorFeed
{
    Task<MonitorSnapshot> GetSnapshotAsync(CancellationToken cancellationToken);
}

/// <summary>Mặc định khi Server chưa có API trực ban: luôn báo chưa hỗ trợ (không có dữ liệu ngầm).</summary>
public sealed class UnsupportedMonitorFeed : IMonitorFeed
{
    public Task<MonitorSnapshot> GetSnapshotAsync(CancellationToken cancellationToken) =>
        Task.FromException<MonitorSnapshot>(new ServerNotSupportedException());
}

/// <summary>Server chưa có API cho chức năng này.</summary>
public sealed class ServerNotSupportedException : Exception
{
    public ServerNotSupportedException()
        : base("Server chưa hỗ trợ API trực ban.")
    {
    }

    public ServerNotSupportedException(string message)
        : base(message)
    {
    }

    public ServerNotSupportedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
