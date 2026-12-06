using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;

namespace CmsAlarmNext.Core.Maps.UseCases;

/// <summary>
/// Trạng thái mọi mục tại một thời điểm — dựng mới mỗi lần làm mới, tra có nhớ (một đầu vào trên nhiều bản đồ chỉ tính một lần). Không dùng chung giữa các luồng.
/// </summary>
public sealed class MapStateView
{
    private readonly MapCatalogState _state;
    private readonly IMapLiveSource _live;
    private readonly HashSet<MapObject> _alarmed;
    private readonly Dictionary<MapObject, MapVisual> _visuals = [];
    private readonly Dictionary<Guid, MapSummary> _summaries = [];

    public MapStateView(MapCatalogState state, IMapLiveSource live, IEnumerable<MapAlarm> alarms)
    {
        ArgumentNullException.ThrowIfNull(alarms);
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _live = live ?? throw new ArgumentNullException(nameof(live));
        Alarms = [.. alarms];
        _alarmed = [.. Alarms.Select(a => a.Input)];
        Tree = new MapTree(state);
    }

    public MapTree Tree { get; }

    /// <summary>Báo động đang giữ của cùng ảnh chụp (dải báo động đọc ở đây, không hỏi lại nguồn — một lượt vẽ, một ảnh chụp). Giữ nguyên thứ tự nguồn đưa vào.</summary>
    public IReadOnlyList<MapAlarm> Alarms { get; }

    public MapVisual Of(MapObject item)
    {
        if (!_visuals.TryGetValue(item, out var visual))
        {
            visual = item.Kind switch
            {
                MapObjectKind.Input => MapStates.ForInput(_live.FindChannel(item), _alarmed.Contains(item)),
                MapObjectKind.Output => MapStates.ForOutput(_live.FindChannel(item)),
                MapObjectKind.Camera => MapStates.ForCamera(_live.FindCamera(item.Id)),
                MapObjectKind.Site => MapStates.ForSite(_live.FindSite(item.Id), SiteAlarms(item.Id)),
                _ => _state.Maps.ContainsKey(item.Id) ? Summary(item.Id).Worst : MapVisual.Gone,
            };
            _visuals[item] = visual;
        }

        return visual;
    }

    /// <summary>Số đầu vào thuộc site đang có báo động giữ (GIS-04). Danh mục chưa nạp ⇒ 0 (không biết đầu vào nào thuộc site).</summary>
    public int SiteAlarms(Guid siteId) =>
        _live.FindSite(siteId).Value is { } site ? _alarmed.Count(input => site.Devices.Contains(input.Id)) : 0;

    /// <summary>ARM của site; chưa rõ ⇒ <see cref="MapArm.Unknown"/>.</summary>
    public MapArm SiteArm(Guid siteId) => _live.FindSite(siteId).Value?.Arm ?? MapArm.Unknown;

    /// <summary>Số thiết bị (chưa xoá, đang bật) của site; null = chưa rõ.</summary>
    public int? SiteDevices(Guid siteId) => _live.FindSite(siteId).Value?.Devices.Count;

    /// <summary>Đếm trên chính bản đồ này, không tính liên kết.</summary>
    public MapSummary OwnSummary(Guid mapId) => MapSummary.Of(Objects([mapId]).Select(Of));

    /// <summary>
    /// Đếm trên bản đồ và mọi bản đồ con cháu; đối tượng có trên nhiều bản đồ tính một lần. Liên kết không tính (tránh đếm hai lần, tránh vòng); mục Site cũng không
    /// (đầu vào của site có thể đã nằm trên mặt bằng con).
    /// </summary>
    public MapSummary Summary(Guid mapId)
    {
        if (!_summaries.TryGetValue(mapId, out var summary))
        {
            summary = MapSummary.Of(Objects(Tree.Descendants(mapId).Select(m => m.Id).Prepend(mapId)).Select(Of));
            _summaries[mapId] = summary;
        }

        return summary;
    }

    private HashSet<MapObject> Objects(IEnumerable<Guid> mapIds) =>
    [
        .. mapIds.Select(id => _state.Maps.GetValueOrDefault(id))
            .OfType<MapRow>()
            .SelectMany(m => m.Settings.Items)
            .Select(i => i.Object)
            .Where(o => o.Kind is not (MapObjectKind.Map or MapObjectKind.Site)),
    ];
}
