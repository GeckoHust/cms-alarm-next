using System.Collections.Concurrent;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Client.Sdk.Fake;

/// <summary>
/// Nguồn bản đồ giả (TB-10): <see cref="SampleMaps"/> sau một độ trễ nhỏ như gọi mạng; báo động bản đồ giữ <see cref="Hold"/> rồi tự hết;
/// "Thử báo động" chỉ đổi dữ liệu trong bộ nhớ. Ảnh nền "Kho 2" lỗi mạng ở vài lần tải đầu để thấy client thử lại.
/// </summary>
public sealed class SampleMapApi : IMapApi
{
    public static readonly TimeSpan Latency = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(60);
    public const int TestPriority = 3;

    private readonly TimeProvider _time;
    private readonly TimeSpan _latency;
    private readonly MapCatalogDto _catalog = SampleMaps.Catalog();
    private readonly IReadOnlyDictionary<MapObjectRef, MapPointState> _base = SampleMaps.BaseStates();
    private readonly ConcurrentDictionary<Guid, byte[]?> _images = new();
    private readonly Dictionary<MapObjectRef, (int Priority, DateTimeOffset At)> _alarms = [];
    private readonly Lock _lock = new();
    private int _flakyFailures;

    /// <param name="latency">null = <see cref="Latency"/>; test truyền <see cref="TimeSpan.Zero"/>.</param>
    public SampleMapApi(TimeProvider time, TimeSpan? latency = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        _latency = latency ?? Latency;
        var now = time.GetUtcNow();
        foreach (var (input, priority) in SampleMaps.InitialAlarms())
        {
            _alarms[input] = (priority, now);
        }
    }

    public bool CanTestAlarm => true;

    public async Task<MapCatalogDto> GetCatalogAsync(CancellationToken cancellationToken)
    {
        await Delay(cancellationToken).ConfigureAwait(false);
        return _catalog;
    }

    public async Task<MapLiveDto> GetLiveAsync(CancellationToken cancellationToken)
    {
        await Delay(cancellationToken).ConfigureAwait(false);
        Dictionary<MapObjectRef, (int Priority, DateTimeOffset At)> alarms;
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            foreach (var gone in _alarms.Where(a => now - a.Value.At >= Hold).Select(a => a.Key).ToList())
            {
                _alarms.Remove(gone);
            }

            alarms = new(_alarms);
        }

        MapPointState StateOf(MapObjectRef target) =>
            alarms.ContainsKey(target) ? MapPointState.Alarm : _base.GetValueOrDefault(target, MapPointState.Unknown);

        var summaries = _catalog.Maps.ToDictionary(m => m.Id, m => Summary(m.Id, StateOf));
        var points = new List<MapPointStatusDto>();
        foreach (var target in _catalog.Maps.SelectMany(m => m.Items).Select(i => i.Object).Distinct())
        {
            if (target.Kind == MapObjectKind.Map)
            {
                points.Add(new(target, summaries.GetValueOrDefault(target.Id).Worst));
            }
            else if (alarms.ContainsKey(target) || _base.ContainsKey(target))
            {
                points.Add(new(target, StateOf(target)));
            }
        }

        return new MapLiveDto(
            SampleMaps.CatalogVersion,
            points,
            [.. summaries.Select(s => new MapSummaryDto(s.Key, s.Value.Abnormal))],
            [.. alarms.OrderByDescending(a => a.Value.Priority).ThenByDescending(a => a.Value.At).Select(a => new MapAlarmDto(a.Key, a.Value.Priority, false, a.Value.At))]);
    }

    public async Task<byte[]> GetImageAsync(Guid imageId, CancellationToken cancellationToken)
    {
        await Delay(cancellationToken).ConfigureAwait(false);
        if (imageId == SampleMaps.FlakyImage && Interlocked.Increment(ref _flakyFailures) <= SampleMaps.FlakyImageFailures)
        {
            throw new IOException("Giả lập lỗi mạng khi tải ảnh nền");
        }

        return Copy(_images.GetOrAdd(imageId, SampleMaps.Image)) ?? throw new MapResourceNotFoundException();
    }

    public async Task<byte[]> GetIconAsync(Guid iconId, CancellationToken cancellationToken)
    {
        await Delay(cancellationToken).ConfigureAwait(false);
        return SampleMaps.Icon(iconId) ?? throw new MapResourceNotFoundException();
    }

    public async Task TestAlarmAsync(MapObjectRef input, CancellationToken cancellationToken)
    {
        if (input.Kind != MapObjectKind.Input || !_base.ContainsKey(input))
        {
            throw new ArgumentException("Chỉ thử được đầu vào có trên bản đồ mẫu", nameof(input));
        }

        await Delay(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            // Báo lại trong lúc giữ ⇒ tính giữ lại từ đầu, giữ ưu tiên cao hơn
            var priority = _alarms.TryGetValue(input, out var held) ? Math.Max(held.Priority, TestPriority) : TestPriority;
            _alarms[input] = (priority, _time.GetUtcNow());
        }
    }

    // Đếm như Server: bản đồ + con cháu, mỗi đối tượng một lần, bỏ liên kết
    private (int Abnormal, MapPointState Worst) Summary(Guid mapId, Func<MapObjectRef, MapPointState> stateOf)
    {
        var maps = new HashSet<Guid> { mapId };
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var child in _catalog.Maps.Where(m => m.ParentId is { } p && maps.Contains(p)))
            {
                grew |= maps.Add(child.Id);
            }
        }

        var states = _catalog.Maps.Where(m => maps.Contains(m.Id))
            .SelectMany(m => m.Items)
            .Select(i => i.Object)
            .Where(o => o.Kind is not (MapObjectKind.Map or MapObjectKind.Site))
            .Distinct()
            .Select(stateOf)
            .ToList();
        var abnormal = states.Count(s => s is MapPointState.Alarm or MapPointState.Active);
        MapPointState[] order = [MapPointState.Alarm, MapPointState.Active, MapPointState.Disconnected, MapPointState.Unknown, MapPointState.Normal, MapPointState.Disabled];
        var worst = states.Count == 0 ? MapPointState.Empty : order.FirstOrDefault(states.Contains, MapPointState.Normal);
        return (abnormal, worst);
    }

    private Task Delay(CancellationToken cancellationToken) =>
        _latency > TimeSpan.Zero ? Task.Delay(_latency, _time, cancellationToken) : Task.CompletedTask;

    // Bản sao: client giữ mảng không làm hỏng bộ đệm của nguồn giả
    private static byte[]? Copy(byte[]? data) => data?.ToArray();
}
