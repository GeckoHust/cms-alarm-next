using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>
/// Cây bản đồ phía client — chép quy tắc <c>Core/Maps/Model/MapTree</c> (client không tham chiếu Core; đổi một bên thì đổi cả hai, test chép theo).
/// Dữ liệu hỏng (cha không còn, vòng, id trùng) không làm treo: bản đồ không lên được gốc thì coi là gốc.
/// </summary>
public sealed class MapCatalogTree
{
    private static readonly StringComparer NameOrder = StringComparer.Create(CultureInfo.InvariantCulture, ignoreCase: true);

    private readonly Dictionary<Guid, MapDto> _maps = [];
    private readonly Dictionary<Guid, Guid> _parents = [];
    private readonly ILookup<Guid, MapDto> _children;

    public MapCatalogTree(IEnumerable<MapDto> maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        foreach (var map in maps)
        {
            _maps.TryAdd(map.Id, map);   // id trùng: giữ bản đầu
        }

        foreach (var map in _maps.Values)
        {
            if (map.ParentId is { } parent && _maps.ContainsKey(parent) && !IsOnCycle(map.Id))
            {
                _parents[map.Id] = parent;
            }
        }

        _children = _maps.Values.Where(m => _parents.ContainsKey(m.Id)).ToLookup(m => _parents[m.Id]);
        Roots = Order(_maps.Values.Where(m => !_parents.ContainsKey(m.Id)));
    }

    public static MapCatalogTree Empty { get; } = new([]);

    public IReadOnlyList<MapDto> Roots { get; }

    public int Count => _maps.Count;

    public MapDto? Find(Guid mapId) => _maps.GetValueOrDefault(mapId);

    /// <summary>Bản đồ con trực tiếp, theo thứ tự đặt rồi theo tên.</summary>
    public IReadOnlyList<MapDto> Children(Guid mapId) => Order(_children[mapId]);

    /// <summary>Từ gốc tới bản đồ. Trống khi bản đồ không có.</summary>
    public IReadOnlyList<MapDto> Path(Guid mapId)
    {
        var path = new List<MapDto>();
        for (Guid? id = mapId; id is { } current && _maps.TryGetValue(current, out var map); id = _parents.TryGetValue(current, out var parent) ? parent : null)
        {
            path.Insert(0, map);
        }

        return path;
    }

    /// <summary>Gốc = 0; −1 khi bản đồ không có.</summary>
    public int Depth(Guid mapId) => Path(mapId).Count - 1;

    /// <summary>Bản đồ để nhảy tới khi đối tượng báo động: sâu nhất có đối tượng đó, cùng mức thì theo tên. null = chưa đặt lên bản đồ nào.</summary>
    public MapDto? FindDeepest(MapObjectRef target, Func<MapDto, bool>? where = null) => _maps.Values
        .Where(m => m.Items.Any(i => i.Object == target) && (where is null || where(m)))
        .OrderByDescending(m => Depth(m.Id))
        .ThenBy(m => m.Name.Trim().ToLowerInvariant(), StringComparer.Ordinal)
        .ThenBy(m => m.Id)
        .FirstOrDefault();

    /// <summary>
    /// Mặt bằng gốc của site (mục Site trên GIS bấm đúp): mặt bằng thuộc site nằm nông nhất trên cây, cùng tầng theo thứ tự cây — như <c>MapPage.SiteRootMap</c>
    /// của Server UI. null = site chưa có mặt bằng.
    /// </summary>
    public MapDto? SiteRootMap(Guid siteId)
    {
        var seen = new HashSet<Guid>();
        for (IReadOnlyList<MapDto> level = Roots; level.Count > 0; level = [.. level.SelectMany(m => Children(m.Id)).Where(m => seen.Add(m.Id))])
        {
            if (level.FirstOrDefault(m => m.Kind == MapKind.Floor && m.SiteId == siteId) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Bản đồ đầu tiên theo thứ tự cây (gốc trước, rồi con) — mở khi chưa có bản đồ nhớ.</summary>
    public MapDto? First() => Roots.Count > 0 ? Roots[0] : null;

    // Đi lên từ chính nó mà gặp lại nó
    private bool IsOnCycle(Guid mapId)
    {
        var visited = new HashSet<Guid>();
        for (Guid? id = _maps[mapId].ParentId; id is { } current && visited.Add(current); id = _maps.GetValueOrDefault(current)?.ParentId)
        {
            if (current == mapId)
            {
                return true;
            }
        }

        return false;
    }

    private static List<MapDto> Order(IEnumerable<MapDto> maps) =>
    [
        .. maps.OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Name, NameOrder)
            .ThenBy(m => m.Id),
    ];
}
