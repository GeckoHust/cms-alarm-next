using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.DeviceGateway;

/// <summary>Trạng thái sống của một thiết bị (chụp, bất biến). <see cref="Points"/>: mức thô đã biết theo (loại, số kênh) — NO / NC áp ở nơi hiển thị.</summary>
internal sealed record DeviceLiveSnapshot(
    DeviceConnectionState State,
    DateTimeOffset? LastReadAt,
    string? LastError,
    IReadOnlyDictionary<(ChannelKind Kind, int Index), (bool Value, DateTimeOffset ChangedAt)> Points)
{
    /// <summary>
    /// Giá trị kênh để hiển thị: chỉ khi đang kết nối. Mất kết nối / chưa rõ ⇒ null nhưng giá trị đã biết vẫn giữ trong <see cref="Points"/>
    /// để hiện lại khi kết nối lại (KB-08: kết nối lại không có lần đọc nền, kênh không đổi sẽ không có sự kiện).
    /// </summary>
    public (bool? Value, DateTimeOffset? ChangedAt) Channel(ChannelKind kind, int index) =>
        State == DeviceConnectionState.Connected && Points.TryGetValue((kind, index), out var point)
            ? (point.Value, point.ChangedAt)
            : (null, null);
}

/// <summary>
/// Trạng thái sống do Device Gateway đẩy về (DG-02) — chỉ trong bộ nhớ, không ghi CSDL. Là <see cref="IDeviceSignalSink"/>: chỉ cập nhật bộ nhớ,
/// không chặn, không ném lỗi (ADR 0007). Danh mục thiết bị phủ trạng thái này lên <c>GetDevices()</c> / <c>GetChannels()</c>.
/// </summary>
internal sealed class DeviceLiveStore : IDeviceSignalSink
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Entry> _devices = [];
    private long _version;

    /// <summary>Tăng mỗi lần trạng thái sống đổi.</summary>
    public long Version => Interlocked.Read(ref _version);

    public ValueTask PublishAsync(DeviceGatewayEvent gatewayEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gatewayEvent);
        var changed = false;
        lock (_gate)
        {
            switch (gatewayEvent)
            {
                // Trạng thái theo node (bus nhiều node) chưa dùng: ADAM một node / kết nối
                case ConnectionStatusChange { NodeId: null } status:
                    changed = ApplyStatus(EntryFor(status.ConnectionId), status);
                    break;

                case PointChange point:
                    var entry = EntryFor(point.ConnectionId);
                    var kind = point.Kind == PointKind.Input ? ChannelKind.DigitalInput : ChannelKind.DigitalOutput;
                    entry.Points[(kind, point.Index)] = (point.NewValue, point.OccurredAt);
                    entry.LastReadAt = point.OccurredAt;
                    changed = true;
                    break;
            }

            if (changed)
            {
                Interlocked.Increment(ref _version);
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Chụp toàn bộ (để phủ lên danh mục). Thiết bị chưa có sự kiện nào thì không có trong kết quả (= chưa rõ).</summary>
    public IReadOnlyDictionary<Guid, DeviceLiveSnapshot> Capture()
    {
        lock (_gate)
        {
            return _devices.ToDictionary(
                p => p.Key,
                p => new DeviceLiveSnapshot(p.Value.State, p.Value.LastReadAt, p.Value.LastError, new Dictionary<(ChannelKind, int), (bool, DateTimeOffset)>(p.Value.Points)));
        }
    }

    public DeviceLiveSnapshot? Get(Guid deviceId)
    {
        lock (_gate)
        {
            return _devices.TryGetValue(deviceId, out var entry)
                ? new DeviceLiveSnapshot(entry.State, entry.LastReadAt, entry.LastError, new Dictionary<(ChannelKind, int), (bool, DateTimeOffset)>(entry.Points))
                : null;
        }
    }

    private static bool ApplyStatus(Entry entry, ConnectionStatusChange status)
    {
        switch (status.State)
        {
            case ConnectionState.Connecting:
                // Bắt đầu kết nối lần đầu hoặc sau khi định nghĩa đổi (đổi IP / cổng / unit): giá trị cũ là của thiết bị trước đó ⇒ bỏ.
                // "Đang kết nối" hiện là "Chưa rõ" — không bao giờ là mất kết nối
                entry.State = DeviceConnectionState.Unknown;
                entry.LastError = null;
                entry.Points.Clear();
                return true;

            case ConnectionState.Connected:
                entry.State = DeviceConnectionState.Connected;
                entry.LastReadAt = status.OccurredAt;
                entry.LastError = null;
                return true;

            case ConnectionState.Disconnected:
                // Giữ Points: kết nối lại không đọc nền (KB-08)
                entry.State = DeviceConnectionState.Disconnected;
                entry.LastError = status.Detail;
                return true;

            default:
                return false;
        }
    }

    private Entry EntryFor(Guid deviceId)
    {
        if (!_devices.TryGetValue(deviceId, out var entry))
        {
            entry = new Entry();
            _devices.Add(deviceId, entry);
        }

        return entry;
    }

    private sealed class Entry
    {
        public DeviceConnectionState State { get; set; } = DeviceConnectionState.Unknown;

        public DateTimeOffset? LastReadAt { get; set; }

        public string? LastError { get; set; }

        public Dictionary<(ChannelKind Kind, int Index), (bool Value, DateTimeOffset ChangedAt)> Points { get; } = [];
    }
}
