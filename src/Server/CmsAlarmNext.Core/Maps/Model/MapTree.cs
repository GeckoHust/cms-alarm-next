using System.Globalization;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>
/// Cây bản đồ cha / con. Dữ liệu hỏng (cha không còn, vòng do sửa tay CSDL) không làm treo: bản đồ không lên được gốc thì coi là gốc, duyệt không đi lại chỗ đã qua.
/// </summary>
public sealed class MapTree
{
    private readonly Dictionary<Guid, MapRow> _maps;
    private readonly Dictionary<Guid, Guid> _parents = [];
    private readonly ILookup<Guid, MapRow> _children;

    public MapTree(MapCatalogState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _maps = state.Maps.ToDictionary();
        foreach (var map in _maps.Values)
        {
            if (map.Settings.ParentId is { } parent && _maps.ContainsKey(parent) && !IsOnCycle(state, map.Id))
            {
                _parents[map.Id] = parent;
            }
        }

        _children = _maps.Values.Where(m => _parents.ContainsKey(m.Id)).ToLookup(m => _parents[m.Id]);
        Roots = Order(_maps.Values.Where(m => !_parents.ContainsKey(m.Id)));
    }

    public IReadOnlyList<MapRow> Roots { get; }

    /// <summary>Bản đồ con trực tiếp, theo thứ tự người dùng đặt rồi theo tên.</summary>
    public IReadOnlyList<MapRow> Children(Guid mapId) => Order(_children[mapId]);

    /// <summary>Mọi bản đồ con cháu, không gồm chính nó.</summary>
    public IEnumerable<MapRow> Descendants(Guid mapId)
    {
        foreach (var child in Children(mapId))
        {
            yield return child;
            foreach (var deeper in Descendants(child.Id))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Từ gốc tới bản đồ (đường dẫn trên trang). Trống khi bản đồ không có.</summary>
    public IReadOnlyList<MapRow> Path(Guid mapId)
    {
        var path = new List<MapRow>();
        for (Guid? id = mapId; id is { } current && _maps.TryGetValue(current, out var map); id = _parents.TryGetValue(current, out var parent) ? parent : null)
        {
            path.Insert(0, map);
        }

        return path;
    }

    /// <summary>Gốc = 0; −1 khi bản đồ không có.</summary>
    public int Depth(Guid mapId) => Path(mapId).Count - 1;

    /// <summary>
    /// Bản đồ để nhảy tới khi đối tượng báo động: sâu nhất có đối tượng đó (gần chỗ xảy ra nhất), cùng mức thì theo tên. null = chưa đặt lên bản đồ nào.
    /// </summary>
    /// <param name="where">Chỉ xét các bản đồ này (vd thuộc site đang làm việc); null = mọi bản đồ.</param>
    public MapRow? FindDeepest(MapObject item, Func<MapRow, bool>? where = null) => _maps.Values
        .Where(m => m.Settings.Items.Any(i => i.Object == item) && (where is null || where(m)))
        .OrderByDescending(m => Depth(m.Id))
        .ThenBy(m => MapRules.NameKey(m.Settings.Name), StringComparer.Ordinal)
        .ThenBy(m => m.Id)
        .FirstOrDefault();

    /// <summary>Đặt <paramref name="newParent"/> làm cha của <paramref name="mapId"/> có thành vòng không. Mọi đường đổi cha phải hỏi hàm này.</summary>
    public static bool WouldCycle(MapCatalogState state, Guid mapId, Guid newParent)
    {
        ArgumentNullException.ThrowIfNull(state);
        var visited = new HashSet<Guid>();
        for (Guid? id = newParent; id is { } current && visited.Add(current); id = state.Maps.GetValueOrDefault(current)?.Settings.ParentId)
        {
            if (current == mapId)
            {
                return true;
            }
        }

        return false;
    }

    // Đi lên từ chính nó mà gặp lại nó
    private static bool IsOnCycle(MapCatalogState state, Guid mapId) =>
        state.Maps[mapId].Settings.ParentId is { } parent && WouldCycle(state, mapId, parent);

    private static List<MapRow> Order(IEnumerable<MapRow> maps) =>
    [
        .. maps.OrderBy(m => m.Settings.SortOrder)
            .ThenBy(m => m.Settings.Name, StringComparer.Create(CultureInfo.InvariantCulture, ignoreCase: true))
            .ThenBy(m => m.Id),
    ];
}
