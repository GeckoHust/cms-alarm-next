using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Client.Sdk.Fake;

/// <summary>Nguồn trực ban giả: trả <see cref="SampleWorld"/> sau một độ trễ nhỏ (để thấy trạng thái đang tải như gọi mạng thật).</summary>
public sealed class SampleMonitorFeed(TimeProvider time) : IMonitorFeed
{
    public static readonly TimeSpan Latency = TimeSpan.FromMilliseconds(400);

    public async Task<MonitorSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Latency, time, cancellationToken).ConfigureAwait(false);
        return SampleWorld.Create(time.GetUtcNow());
    }
}
