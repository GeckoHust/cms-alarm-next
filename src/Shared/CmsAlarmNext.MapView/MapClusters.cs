using System.Collections.Immutable;
using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>Một cụm mục gần nhau trên màn hình — vẽ thành một dấu tròn có số mục.</summary>
/// <param name="Members">Theo thứ tự vẽ của bố cục; luôn ≥ 2 mục.</param>
/// <param name="Center">Trung bình tâm các mục (px màn hình).</param>
/// <param name="State">Trạng thái nặng nhất trong cụm (<see cref="MapClusters.Severity"/>) — báo động không được nấp trong cụm.</param>
/// <param name="AlarmCount">Số mục đang báo động; &gt; 0 thì cụm nháy.</param>
public sealed record MapCluster(ImmutableArray<ItemLayout> Members, PointF Center, SceneState State, int AlarmCount)
{
    public bool Contains(SceneKey key) => Members.Any(m => m.Item.Key == key);
}

/// <summary>Bấm vào cụm: phóng tới <see cref="Zoom"/>, hoặc xoè cụm tại chỗ (<see cref="Spread"/> = true).</summary>
public readonly record struct ClusterExpansion(bool Spread, double Zoom);

/// <summary>
/// Gom cụm cho bản đồ GIS (GIS-01, kế hoạch GIS 4.3): lưới ô vuông <see cref="DefaultCellSize"/> px (× DPI) gắn với toạ độ thế giới ở mức phóng đang xem — dời bản đồ không đổi
/// cụm, đổi mức phóng thì tính lại. Hàng rào không gom. Thuần, không phụ thuộc GMap.
/// </summary>
public sealed class MapClusters
{
    /// <summary>Cạnh ô lưới (px ở 96 DPI), như VMSPro.</summary>
    public const double DefaultCellSize = 70;

    /// <summary>Các mục cách nhau dưới khoảng này (m) thì xoè cụm thay vì phóng.</summary>
    public const double SpreadDistance = 25;

    private readonly Dictionary<SceneKey, MapCluster> _byKey;

    private MapClusters(IReadOnlyList<MapCluster> clusters)
    {
        Clusters = clusters;
        _byKey = clusters.SelectMany(c => c.Members.Select(m => (m.Item.Key, c))).ToDictionary(p => p.Key, p => p.c);
    }

    /// <summary>Theo thứ tự của mục vẽ sau cùng trong cụm.</summary>
    public IReadOnlyList<MapCluster> Clusters { get; }

    /// <summary>Cụm chứa mục; null = mục đứng riêng (vẽ như thường).</summary>
    public MapCluster? Of(SceneKey key) => _byKey.GetValueOrDefault(key);

    /// <param name="cellSize">Cạnh ô lưới (px ở 96 DPI); nhân <see cref="LayoutOptions.DpiScale"/> của bố cục.</param>
    public static MapClusters Create(MapLayout layout, double cellSize = DefaultCellSize)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var cell = CellPixels(layout, cellSize);
        var world = layout.Viewport.Image.Width * layout.Viewport.Scale;
        var worldY = layout.Viewport.Image.Height * layout.Viewport.Scale;
        var cells = new Dictionary<(long X, long Y), List<ItemLayout>>();
        var last = new Dictionary<(long X, long Y), int>();
        for (var i = 0; i < layout.Items.Count; i++)
        {
            var item = layout.Items[i];
            if (item.HasFence)
            {
                continue;
            }

            var key = ((long)Math.Floor(item.Item.Position.X * world / cell), (long)Math.Floor(item.Item.Position.Y * worldY / cell));
            if (!cells.TryGetValue(key, out var members))
            {
                cells[key] = members = [];
            }

            members.Add(item);
            last[key] = i;
        }

        var clusters = cells.Where(c => c.Value.Count >= 2).OrderBy(c => last[c.Key]).Select(c => Build(c.Value)).ToList();
        return new MapClusters(clusters);
    }

    /// <summary>Mức nặng của trạng thái: báo động &gt; mất kết nối &gt; không rõ &gt; kích hoạt &gt; bật &gt; bỏ qua &gt; tắt dùng &gt; bình thường &gt; tắt &gt; trống &gt; đã xoá.</summary>
    public static int Severity(SceneState state) => state switch
    {
        SceneState.Alarm => 10,
        SceneState.Disconnected => 9,
        SceneState.Unknown => 8,
        SceneState.Active => 7,
        SceneState.On => 6,
        SceneState.Bypassed => 5,
        SceneState.Disabled => 4,
        SceneState.Normal => 3,
        SceneState.Off => 2,
        SceneState.Empty => 1,
        _ => 0,
    };

    /// <summary>
    /// Mức phóng GIS (nguyên, làm tròn lên) mà ở đó <paramref name="item"/> không chung ô lưới với mục nào trong <paramref name="others"/>:
    /// khoảng cách Chebyshev × 256 × 2^zoom ≥ cạnh ô. Trùng vị trí ⇒ vô cực.
    /// </summary>
    /// <param name="cellPixels">Cạnh ô lưới (px màn hình, đã nhân DPI).</param>
    public static double SeparationZoom(MapVec item, IEnumerable<MapVec> others, double cellPixels)
    {
        ArgumentNullException.ThrowIfNull(others);
        var nearest = double.PositiveInfinity;
        foreach (var other in others)
        {
            nearest = Math.Min(nearest, Math.Max(Math.Abs(item.X - other.X), Math.Abs(item.Y - other.Y)));
        }

        if (double.IsPositiveInfinity(nearest))
        {
            return double.NegativeInfinity;   // không có mục nào khác: đã tách ở mọi mức
        }

        return nearest > 0 ? Math.Ceiling(Math.Log2(cellPixels / (Viewport.TileSize * nearest))) : double.PositiveInfinity;
    }

    /// <summary>
    /// Bấm vào cụm: phóng tới mức mọi mục trong cụm tách nhau; đã ở mức tối đa, cần vượt mức tối đa, hoặc có hai mục cách nhau dưới <see cref="SpreadDistance"/> m ⇒ xoè.
    /// </summary>
    /// <param name="zoom">Mức phóng đang xem.</param>
    /// <param name="maxZoom">Mức phóng tối đa của bản đồ.</param>
    public static ClusterExpansion Expand(MapCluster cluster, double zoom, double maxZoom, double cellPixels)
    {
        ArgumentNullException.ThrowIfNull(cluster);
        var points = cluster.Members.Select(m => m.Item.Position).ToArray();
        var target = double.NegativeInfinity;
        var closest = double.PositiveInfinity;
        for (var i = 0; i < points.Length; i++)
        {
            target = Math.Max(target, SeparationZoom(points[i], points.Where((_, j) => j != i), cellPixels));
            for (var j = i + 1; j < points.Length; j++)
            {
                closest = Math.Min(closest, WebMercator.Distance(points[i], points[j]));
            }
        }

        if (zoom >= maxZoom || target > maxZoom || closest < SpreadDistance)
        {
            return new ClusterExpansion(true, zoom);
        }

        return new ClusterExpansion(false, Math.Max(target, Math.Floor(zoom) + 1));
    }

    /// <summary>Vị trí xoè: các mục xếp đều trên vòng tròn quanh tâm cụm, bắt đầu ở đỉnh, khoảng cách giữa hai mục ít nhất <paramref name="spacing"/>.</summary>
    public static PointF[] SpreadPositions(PointF center, int count, float spacing)
    {
        if (count <= 0)
        {
            return [];
        }

        var radius = Math.Max(spacing, count * spacing / (2 * MathF.PI));
        var result = new PointF[count];
        for (var i = 0; i < count; i++)
        {
            var angle = (-MathF.PI / 2) + (2 * MathF.PI * i / count);
            result[i] = new PointF(center.X + (radius * MathF.Cos(angle)), center.Y + (radius * MathF.Sin(angle)));
        }

        return result;
    }

    /// <summary>Cạnh ô lưới (px màn hình) của bố cục.</summary>
    public static double CellPixels(MapLayout layout, double cellSize = DefaultCellSize)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return cellSize * layout.Options.DpiScale;
    }

    private static MapCluster Build(List<ItemLayout> members)
    {
        float x = 0, y = 0;
        var state = members[0].Item.State;
        var alarms = 0;
        foreach (var m in members)
        {
            x += m.Center.X;
            y += m.Center.Y;
            if (Severity(m.Item.State) > Severity(state))
            {
                state = m.Item.State;
            }

            if (m.Item.State == SceneState.Alarm)
            {
                alarms++;
            }
        }

        return new MapCluster([.. members], new PointF(x / members.Count, y / members.Count), state, alarms);
    }
}
