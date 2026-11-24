using System.Collections.Frozen;

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Kết quả một lần hỏi máy chủ VMS Pro, đủ để kết luận trạng thái camera.</summary>
/// <param name="ServerRevision">Phiên bản cấu hình máy chủ lúc hỏi — khác phiên bản hiện tại thì kết quả đã cũ.</param>
/// <param name="Sequence">Tăng mỗi lần hỏi — đếm số lần quan sát, không đếm số lần đọc.</param>
/// <param name="Error">Có ⇒ lần này không lấy được trạng thái (mọi camera của máy chủ: chưa rõ).</param>
/// <param name="Channels">Danh sách kênh gần nhất (tên, codec, tắt / bật bên VMS, license).</param>
/// <param name="Explained">
/// Kênh đang báo -1 hoặc vắng mà danh sách kênh đã được lấy <b>sau</b> lúc bắt đầu như vậy — mới phân biệt được mất kết nối với tắt bên VMS / vượt license.
/// </param>
/// <param name="ListError">Lần lấy danh sách kênh gần nhất bị lỗi.</param>
public sealed record VmsServerObservation(
    long ServerRevision,
    long Sequence,
    DateTimeOffset At,
    CameraStatusReason? Error,
    IReadOnlyDictionary<Guid, VmsChannelState> States,
    IReadOnlyDictionary<Guid, VmsProChannel> Channels,
    IReadOnlySet<Guid> Explained,
    CameraStatusReason? ListError);

/// <summary>
/// Theo dõi một máy chủ VMS Pro (thuần, không gọi mạng; một luồng dùng một lúc). Hỏi định kỳ bằng lệnh nhẹ (trạng thái); danh sách kênh chỉ lấy khi: chưa có, cũ quá
/// <see cref="ListInterval"/>, hoặc có kênh vừa báo -1 / vắng — VMS trả -1 cho cả mất kết nối, tắt bên VMS và vượt license, riêng lệnh nhẹ không phân biệt được.
/// </summary>
public sealed class VmsServerWatch(long serverRevision)
{
    public static readonly TimeSpan ListInterval = TimeSpan.FromMinutes(5);

    /// <summary>Khoảng cách tối thiểu giữa hai lần lấy danh sách (camera chập chờn không làm hỏi danh sách mỗi nhịp).</summary>
    public static readonly TimeSpan ListGap = TimeSpan.FromSeconds(30);

    private IReadOnlyDictionary<Guid, VmsChannelState> _states = FrozenDictionary<Guid, VmsChannelState>.Empty;
    private IReadOnlyDictionary<Guid, VmsProChannel> _channels = FrozenDictionary<Guid, VmsProChannel>.Empty;
    private HashSet<Guid> _unclear = [];
    private HashSet<Guid> _explained = [];
    private DateTimeOffset? _listedAt;
    private DateTimeOffset? _listAttemptAt;
    private CameraStatusReason? _listError;
    private long _sequence;

    public long ServerRevision { get; } = serverRevision;

    /// <summary>Nhận trạng thái vừa hỏi. Trả true = cần lấy danh sách kênh ngay trong lần hỏi này.</summary>
    /// <param name="wanted">Kênh mà camera đang bật của CMS dùng.</param>
    public bool ApplyStates(IReadOnlyDictionary<Guid, VmsChannelState> states, IEnumerable<Guid> wanted, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(wanted);
        _states = states;
        _unclear = [.. wanted.Where(id => !states.TryGetValue(id, out var state) || state == VmsChannelState.Offline)];
        // Kênh đã có lại rồi mất lần nữa ⇒ phải lấy danh sách lần nữa
        _explained.IntersectWith(_unclear);
        if (_listAttemptAt is { } attempt && now - attempt < ListGap)
        {
            return false;
        }

        return _listedAt is not { } listed || now - listed >= ListInterval || _unclear.Any(id => !_explained.Contains(id));
    }

    public void ApplyList(IReadOnlyList<VmsProChannel> channels, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(channels);
        var byId = new Dictionary<Guid, VmsProChannel>();
        foreach (var channel in channels)
        {
            byId.TryAdd(channel.Id, channel);   // VMS có thể trả lặp id lúc kết nối lại
        }

        _channels = byId;
        _explained = [.. _unclear];
        (_listedAt, _listAttemptAt, _listError) = (now, now, null);
    }

    public void ApplyListError(CameraStatusReason reason, DateTimeOffset now) => (_listError, _listAttemptAt) = (reason, now);

    public VmsServerObservation Complete(DateTimeOffset now) =>
        new(ServerRevision, ++_sequence, now, null, _states, _channels, _explained.ToFrozenSet(), _listError);

    /// <summary>Lần hỏi này không lấy được trạng thái.</summary>
    public VmsServerObservation Fail(CameraStatusReason reason, DateTimeOffset now)
    {
        _states = FrozenDictionary<Guid, VmsChannelState>.Empty;
        _explained.Clear();   // không biết trong lúc mất liên lạc camera đã đổi thế nào
        return new VmsServerObservation(ServerRevision, ++_sequence, now, reason, _states, _channels, FrozenSet<Guid>.Empty, _listError);
    }
}
