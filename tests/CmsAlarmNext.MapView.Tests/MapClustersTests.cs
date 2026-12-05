using System.Drawing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>GIS-01: gom cụm trên bản đồ GIS — lưới 70 px gắn thế giới, trạng thái nặng nhất, phóng để tách, xoè.</summary>
public sealed class MapClustersTests
{
    private const double Lat = 21.0285;
    private const double Lon = 105.8542;
    private static readonly SizeF View = new(1200, 800);

    private static SceneItem At(int n, double latitude, double longitude, SceneState state = SceneState.Normal)
    {
        var p = WebMercator.ToVec(latitude, longitude);
        return Icon(n, p.X, p.Y, state);
    }

    private static MapLayout GeoLayout(double zoom, double dpi = 1, params SceneItem[] items) =>
        Layout(Scene(items), Viewport.Geo(Lat, Lon, zoom, View), dpi);

    [Fact]
    public void Items_in_one_grid_cell_form_a_cluster_with_the_worst_state()
    {
        // ~100 m giữa các mục: zoom 12 (≈ 26 px / 100 m) cùng ô, zoom 18 tách hẳn
        SceneItem[] items =
        [
            At(1, Lat, Lon),
            At(2, Lat, Lon + 0.0009, SceneState.Disconnected),
            At(3, Lat + 0.0009, Lon, SceneState.Alarm),
            At(4, Lat + 0.0009, Lon + 0.0009, SceneState.Active),
        ];

        var far = MapClusters.Create(GeoLayout(11, 1, items));
        var cluster = Assert.Single(far.Clusters);
        Assert.Equal(4, cluster.Members.Length);
        Assert.Equal((SceneState.Alarm, 1), (cluster.State, cluster.AlarmCount));
        Assert.Same(cluster, far.Of(items[2].Key));

        var near = MapClusters.Create(GeoLayout(18, 1, items));
        Assert.Empty(near.Clusters);
        Assert.Null(near.Of(items[0].Key));
    }

    [Fact]
    public void Severity_orders_alarm_then_lost_then_unknown_then_active()
    {
        SceneState[] order = [SceneState.Alarm, SceneState.Disconnected, SceneState.Unknown, SceneState.Active, SceneState.Normal];
        for (var i = 1; i < order.Length; i++)
        {
            Assert.True(MapClusters.Severity(order[i - 1]) > MapClusters.Severity(order[i]), $"{order[i - 1]} > {order[i]}");
        }

        Assert.All(Enum.GetValues<SceneState>().Where(s => s != SceneState.Alarm), s => Assert.True(MapClusters.Severity(SceneState.Alarm) > MapClusters.Severity(s)));
    }

    [Fact]
    public void Panning_does_not_change_the_clusters()
    {
        var items = Enumerable.Range(0, 40).Select(i => At(i, Lat + ((i % 7) * 0.0011), Lon + ((i / 7) * 0.0013))).ToArray();
        var layout = GeoLayout(14, 1, items);
        var panned = Layout(Scene(items), layout.Viewport.Pan(137.3, -61.7));

        static string[] Signature(MapClusters c) => [.. c.Clusters.Select(x => string.Join(",", x.Members.Select(m => m.Item.Key.Id)))];
        Assert.Equal(Signature(MapClusters.Create(layout)), Signature(MapClusters.Create(panned)));
    }

    [Fact]
    public void Fences_are_never_clustered_and_dpi_widens_the_cell()
    {
        var a = WebMercator.ToVec(Lat, Lon);
        var fence = Fence(9, SceneState.Alarm, "", (a.X, a.Y), (a.X + 1e-7, a.Y));
        // Hai mục cách ~19 px ở zoom 16 (0,0004° ≈ 41,6 m): cùng ô 140 px (2× DPI)
        var items = new[] { At(1, Lat, Lon), At(2, Lat, Lon + 0.0004), fence };

        var wide = MapClusters.Create(GeoLayout(16, 2, items));
        var single = Assert.Single(wide.Clusters);
        Assert.DoesNotContain(single.Members, m => m.HasFence);
        Assert.Null(wide.Of(fence.Key));
        Assert.Equal(140, MapClusters.CellPixels(GeoLayout(16, 2, items)));
    }

    [Fact]
    public void Separation_zoom_uses_the_chebyshev_distance()
    {
        var a = new MapVec(0.5, 0.5);
        // Cách 70 / (256 × 2^10) theo X ⇒ tách đúng ở zoom 10
        var b = new MapVec(0.5 + (70 / (256.0 * 1024) * (1 + 1e-9)), 0.5);
        Assert.Equal(10, MapClusters.SeparationZoom(a, [b], 70));
        Assert.Equal(11, MapClusters.SeparationZoom(a, [new MapVec(0.5 + (70 / (256.0 * 1500)), 0.5 + 1e-12)], 70));
        Assert.Equal(double.PositiveInfinity, MapClusters.SeparationZoom(a, [a], 70));
        Assert.Equal(double.NegativeInfinity, MapClusters.SeparationZoom(a, [], 70));
    }

    [Fact]
    public void Clicking_a_cluster_zooms_until_its_members_separate()
    {
        SceneItem[] items = [At(1, Lat, Lon), At(2, Lat, Lon + 0.0009), At(3, Lat + 0.0009, Lon)];
        var layout = GeoLayout(11, 1, items);
        var cluster = Assert.Single(MapClusters.Create(layout).Clusters);

        var expand = MapClusters.Expand(cluster, 11, 18, MapClusters.CellPixels(layout));

        Assert.False(expand.Spread);
        Assert.InRange(expand.Zoom, 12, 18);
        Assert.Empty(MapClusters.Create(GeoLayout(expand.Zoom, 1, items)).Clusters);
    }

    [Fact]
    public void Clusters_spread_at_the_max_zoom_or_when_members_are_closer_than_25_m()
    {
        SceneItem[] close = [At(1, Lat, Lon), At(2, Lat, Lon + 0.0001)];   // ≈ 10 m
        var layout = GeoLayout(12, 1, close);
        var cluster = Assert.Single(MapClusters.Create(layout).Clusters);
        Assert.True(MapClusters.Expand(cluster, 12, 20, 70).Spread);

        SceneItem[] apart = [At(1, Lat, Lon), At(2, Lat, Lon + 0.0009)];   // ≈ 94 m
        var other = Assert.Single(MapClusters.Create(GeoLayout(12, 1, apart)).Clusters);
        Assert.False(MapClusters.Expand(other, 12, 18, 70).Spread);
        Assert.True(MapClusters.Expand(other, 12, 13, 70).Spread);   // cần vượt mức tối đa
        Assert.True(MapClusters.Expand(other, 18, 18, 70).Spread);   // đã ở mức tối đa
    }

    [Fact]
    public void Spread_positions_sit_on_a_circle_with_enough_spacing()
    {
        var center = new PointF(300, 200);

        Assert.Empty(MapClusters.SpreadPositions(center, 0, 30));
        foreach (var count in new[] { 2, 5, 12, 40 })
        {
            var points = MapClusters.SpreadPositions(center, count, 30);
            Assert.Equal(count, points.Length);
            Near(new PointF(300, 200 - (float)FenceGeometry.Distance(center, points[0])), points[0], 1e-3);   // bắt đầu ở đỉnh
            var gap = FenceGeometry.Distance(points[0], points[1]);
            Assert.True(gap >= 30 * 0.95 || count == 2, $"{count}: {gap}");
            Assert.All(points, p => Assert.Equal(FenceGeometry.Distance(center, points[0]), FenceGeometry.Distance(center, p), 0.01));
        }
    }
}
