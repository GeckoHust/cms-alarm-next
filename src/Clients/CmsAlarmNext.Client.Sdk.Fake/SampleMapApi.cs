using System.Collections.Concurrent;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Client.Sdk.Fake;

/// <summary>
/// Nguồn bản đồ giả (TB-10): <see cref="SampleMaps"/> sau một độ trễ nhỏ như gọi mạng; báo động bản đồ giữ <see cref="Hold"/> rồi tự hết;
/// "Thử báo động" chỉ đổi dữ liệu trong bộ nhớ. Ảnh nền "Kho 2" lỗi mạng ở vài lần tải đầu để thấy client thử lại.
/// Mục Site (GIS-05): trạng thái gộp từ mặt bằng của site + kết nối thiết bị, huy hiệu = số đầu vào của site đang báo động, ARM theo <see cref="SampleWorld"/>.
/// </summary>
public sealed class SampleMapApi : IMapApi
{
    public static readonly TimeSpan Latency = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(60);
    public const int TestPriority = 3;

    private readonly TimeProvider _time;
    private readonly TimeSpan _latency;
    private MapCatalogDto _catalog;
    private readonly IReadOnlyDictionary<MapObjectRef, MapPointState> _base = SampleMaps.BaseStates();
    private readonly Dictionary<Guid, SiteKey> _deviceSites;
    private readonly Dictionary<SiteKey, SiteStatusDto> _siteStatus;
    private readonly ConcurrentDictionary<Guid, byte[]?> _images = new();
    private readonly Dictionary<MapObjectRef, (int Priority, DateTimeOffset At)> _alarms = [];
    private readonly Lock _lock = new();
    private int _flakyFailures;

    /// <param name="latency">null = <see cref="Latency"/>; test truyền <see cref="TimeSpan.Zero"/>.</param>
    /// <param name="tileBaseUrl">Địa chỉ Map Server mẫu cho nền GIS; null = chưa cấu hình.</param>
    public SampleMapApi(TimeProvider time, TimeSpan? latency = null, string? tileBaseUrl = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        _latency = latency ?? Latency;
        var catalog = SampleMaps.Catalog(string.IsNullOrWhiteSpace(tileBaseUrl) ? null : tileBaseUrl);
        _catalog = catalog with { Maps = [.. catalog.Maps.Select(m => m with { Revision = 1 })] };
        var now = time.GetUtcNow();
        var world = SampleWorld.Create(now);
        _deviceSites = world.Devices.ToDictionary(d => d.DeviceId, d => d.Site);
        _siteStatus = world.Status.ToDictionary(s => s.Site);
        foreach (var (input, priority) in SampleMaps.InitialAlarms())
        {
            _alarms[input] = (priority, now);
        }
    }

    public bool CanTestAlarm => true;

    /// <summary>Dữ liệu mẫu cho lưu khung mặc định (VMC-3) — như người dùng có quyền sửa bản đồ.</summary>
    public bool CanSaveGeoView => true;

    public async Task<MapCatalogDto> GetCatalogAsync(CancellationToken cancellationToken)
    {
        await Delay(cancellationToken).ConfigureAwait(false);
        return Volatile.Read(ref _catalog);
    }

    /// <summary>Lưu khung trong bộ nhớ: revision bản đồ + 1, phiên bản danh mục + 1 (client khác thấy qua <see cref="GetLiveAsync"/>).</summary>
    public async Task<MapDto> SaveGeoViewAsync(
        Guid mapId, long expectedRevision, double latitude, double longitude, double zoom, CancellationToken cancellationToken)
    {
        await Delay(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            var catalog = _catalog;
            var map = catalog.Maps.FirstOrDefault(m => m.Id == mapId) ?? throw new MapResourceNotFoundException("Không còn bản đồ");
            if (map is not { Kind: MapKind.Geo, Geo: { } home })
            {
                throw new ArgumentException("Chỉ lưu khung cho bản đồ GIS", nameof(mapId));
            }

            if (!double.IsFinite(latitude) || Math.Abs(latitude) > 85.05112878 || !double.IsFinite(longitude) || Math.Abs(longitude) > 180
                || !double.IsFinite(zoom) || zoom < MapGeoViewDto.MinZoom || zoom > home.MaxZoom)
            {
                throw new ArgumentException("Toạ độ / mức phóng ngoài giới hạn", nameof(zoom));
            }

            if (map.Revision != expectedRevision)
            {
                throw new MapConflictException();
            }

            var saved = map with { Geo = home with { Latitude = latitude, Longitude = longitude, Zoom = zoom }, Revision = map.Revision + 1 };
            Volatile.Write(ref _catalog, catalog with
            {
                Version = catalog.Version + 1,
                Maps = [.. catalog.Maps.Select(m => m.Id == mapId ? saved : m)],
            });
            return saved;
        }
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
            else if (target.Kind == MapObjectKind.Site)
            {
                points.Add(Site(new SiteKey(target.Id), StateOf, alarms));
            }
            else if (alarms.ContainsKey(target) || _base.ContainsKey(target))
            {
                points.Add(new(target, StateOf(target)));
            }
        }

        return new MapLiveDto(
            Volatile.Read(ref _catalog).Version,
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

    // Site: gộp mục trên mặt bằng của site + kết nối; site không có mặt bằng / không có thiết bị theo dõi ⇒ theo kết nối ("?" khi không rõ)
    private MapPointStatusDto Site(
        SiteKey site,
        Func<MapObjectRef, MapPointState> stateOf,
        Dictionary<MapObjectRef, (int Priority, DateTimeOffset At)> alarms)
    {
        var status = _siteStatus.GetValueOrDefault(site);
        var states = _catalog.Maps.Where(m => m.Kind == MapKind.Floor && m.SiteId == site.Value)
            .Select(m => Summary(m.Id, stateOf).Worst)
            .Where(s => s != MapPointState.Empty)
            .ToList();
        states.Add(status?.Link switch
        {
            LinkHealth.Online => MapPointState.Normal,
            LinkHealth.Degraded or LinkHealth.Offline => MapPointState.Disconnected,
            _ => MapPointState.Unknown,
        });
        if (alarms.Keys.Any(a => _deviceSites.GetValueOrDefault(a.Id) == site))
        {
            states.Add(MapPointState.Alarm);
        }

        var badge = alarms.Keys.Count(a => a.Kind == MapObjectKind.Input && _deviceSites.GetValueOrDefault(a.Id) == site);
        var arm = status?.Arm switch
        {
            ArmState.Armed => MapArmState.Armed,
            ArmState.Disarmed => MapArmState.Disarmed,
            _ => MapArmState.Unknown,
        };
        return new(MapObjectRef.Site(site.Value), Worst(states), badge, arm);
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
        return (abnormal, Worst(states));
    }

    private static MapPointState Worst(IReadOnlyCollection<MapPointState> states)
    {
        MapPointState[] order = [MapPointState.Alarm, MapPointState.Active, MapPointState.Disconnected, MapPointState.Unknown, MapPointState.Normal, MapPointState.Disabled];
        return states.Count == 0 ? MapPointState.Empty : order.FirstOrDefault(states.Contains, MapPointState.Normal);
    }

    private Task Delay(CancellationToken cancellationToken) =>
        _latency > TimeSpan.Zero ? Task.Delay(_latency, _time, cancellationToken) : Task.CompletedTask;

    // Bản sao: client giữ mảng không làm hỏng bộ đệm của nguồn giả
    private static byte[]? Copy(byte[]? data) => data?.ToArray();
}
