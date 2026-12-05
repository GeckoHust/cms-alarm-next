using System.Drawing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>GIS-01: Web Mercator chuẩn hoá và khung nhìn GIS (thế giới 256 px ở zoom 0, tỉ lệ 2^zoom, không kẹp).</summary>
public sealed class GeoViewportTests
{
    private const double HanoiLat = 21.0285;
    private const double HanoiLon = 105.8542;
    private static readonly SizeF View = new(1200, 800);

    // Công thức EPSG:3857 theo mét — độc lập với cách viết trong WebMercator
    private static MapVec Reference(double latitude, double longitude)
    {
        const double r = 6378137;
        var metersX = r * longitude * Math.PI / 180;
        var metersY = r * Math.Log(Math.Tan((Math.PI / 4) + (latitude * Math.PI / 360)));
        var half = Math.PI * r;
        return new MapVec((metersX + half) / (2 * half), (half - metersY) / (2 * half));
    }

    [Theory]
    [InlineData(HanoiLat, HanoiLon)]
    [InlineData(16.0544, 108.2022)]   // Đà Nẵng
    [InlineData(10.7769, 106.7009)]   // TP.HCM
    [InlineData(-33.8688, 151.2093)]
    [InlineData(0, 0)]
    [InlineData(60, -179.9)]
    public void Projection_matches_epsg_3857_and_round_trips(double latitude, double longitude)
    {
        var point = WebMercator.ToVec(latitude, longitude);

        Near(Reference(latitude, longitude), point, 1e-12);
        var (lat, lon) = WebMercator.ToLatLon(point);
        Assert.Equal(latitude, lat, 1e-9);
        Assert.Equal(longitude, lon, 1e-9);
    }

    [Fact]
    public void Projection_edges_and_clamping()
    {
        Near(new MapVec(0.5, 0.5), WebMercator.ToVec(0, 0));
        Near(new MapVec(0, 0), WebMercator.ToVec(WebMercator.MaxLatitude, -180), 1e-12);
        Near(new MapVec(1, 1), WebMercator.ToVec(-WebMercator.MaxLatitude, 180), 1e-12);
        Assert.Equal(WebMercator.ToVec(WebMercator.MaxLatitude, 10), WebMercator.ToVec(89.9, 10));   // ngoài ±85,05° kẹp
        Assert.Equal(0, WebMercator.ToVec(90, 0).Y, 1e-12);
        Assert.Equal(1, WebMercator.ToVec(-90, 0).Y, 1e-12);
        Assert.Equal(WebMercator.MaxLatitude, WebMercator.ToLatLon(new MapVec(0.5, 0)).Latitude, 1e-9);
    }

    [Fact]
    public void Ground_distance_is_close_to_the_great_circle_for_short_spans()
    {
        // 0,001° kinh độ ở Hà Nội ≈ 111 320 × cos(21,0285°) × 0,001 ≈ 103,9 m
        var a = WebMercator.ToVec(HanoiLat, HanoiLon);
        var b = WebMercator.ToVec(HanoiLat, HanoiLon + 0.001);
        Assert.Equal(103.9, WebMercator.Distance(a, b), 0.2);

        // 0,0002° vĩ độ ≈ 22,3 m
        var c = WebMercator.ToVec(HanoiLat + 0.0002, HanoiLon);
        Assert.Equal(22.3, WebMercator.Distance(a, c), 0.2);
    }

    [Fact]
    public void Geo_viewport_puts_the_center_in_the_middle_with_scale_two_to_the_zoom()
    {
        var viewport = Viewport.Geo(HanoiLat, HanoiLon, 12.5, View);

        Assert.True(viewport.IsGeo);
        Assert.False(viewport.IsFit);
        Assert.Equal(Math.Pow(2, 12.5), viewport.Scale, 1e-9);
        Assert.Equal(12.5, viewport.Zoom, 1e-12);
        Near(new PointF(600, 400), viewport.ToScreen(WebMercator.ToVec(HanoiLat, HanoiLon)), 1e-3);
        Near(WebMercator.ToVec(HanoiLat, HanoiLon), viewport.Center, 1e-12);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(14.3)]
    [InlineData(20)]
    public void Geo_screen_positions_match_world_pixels(double zoom)
    {
        // Px thế giới kiểu GMap: vị trí chuẩn hoá × 256 × 2^zoom; màn hình = px thế giới − px thế giới của tâm + nửa khung
        var viewport = Viewport.Geo(HanoiLat, HanoiLon, zoom, View);
        var world = Viewport.TileSize * Math.Pow(2, zoom);
        var center = WebMercator.ToVec(HanoiLat, HanoiLon);
        var target = WebMercator.ToVec(HanoiLat + 0.003, HanoiLon - 0.004);

        var expected = new PointF((float)(((target.X - center.X) * world) + 600), (float)(((target.Y - center.Y) * world) + 400));
        Near(expected, viewport.ToScreen(target), 0.05);
        Near(target, viewport.ToMap(viewport.ToScreen(target)), 1e-7 / Math.Pow(2, zoom - 10));
    }

    [Fact]
    public void Geo_viewport_is_not_clamped_and_keeps_its_kind()
    {
        var viewport = Viewport.Geo(HanoiLat, HanoiLon, 6, View);

        var zoomed = viewport.ZoomAt(new PointF(100, 100), 1 << 14);
        Assert.True(zoomed.IsGeo);
        Assert.Equal(20, zoomed.Zoom, 1e-9);
        Near(viewport.ToMap(new PointF(100, 100)), zoomed.ToMap(new PointF(100, 100)), 1e-12);   // điểm dưới con trỏ đứng yên

        var panned = viewport.Pan(1e6, -1e6);
        Assert.Equal((viewport.OffsetX + 1e6, viewport.OffsetY - 1e6, true), (panned.OffsetX, panned.OffsetY, panned.IsGeo));

        var resized = viewport.Resize(new SizeF(600, 400));
        Near(viewport.Center, resized.Center, 1e-12);
        Assert.Equal((viewport.Scale, true), (resized.Scale, resized.IsGeo));

        Assert.Same(viewport, viewport.FitToView());
    }

    [Fact]
    public void Centering_on_an_alarm_zooms_in_to_at_least_the_given_level()
    {
        var viewport = Viewport.Geo(16, 106.5, 6, View);
        var target = WebMercator.ToVec(HanoiLat, HanoiLon);

        var jumped = viewport.CenterOn(target, Viewport.ScaleOfZoom(16));
        Assert.Equal((16.0, true), (Math.Round(jumped.Zoom, 9), jumped.IsGeo));
        Near(target, jumped.Center, 1e-12);

        var deeper = Viewport.Geo(16, 106.5, 18, View).CenterOn(target, Viewport.ScaleOfZoom(16));
        Assert.Equal(18, deeper.Zoom, 1e-9);   // không phóng nhỏ lại
    }

    [Fact]
    public void Geo_viewport_rejects_non_finite_input_and_tiny_views()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Viewport.Geo(new MapVec(0.5, 0.5), double.NaN, View));
        Assert.Throws<ArgumentOutOfRangeException>(() => Viewport.Geo(new MapVec(double.NaN, 0.5), 3, View));
        Assert.Equal(new SizeF(1, 1), Viewport.Geo(new MapVec(0.5, 0.5), 3, SizeF.Empty).View);
    }

    [Fact]
    public void Floor_viewport_is_unchanged()
    {
        var fit = Viewport.Fit(new SizeF(1000, 500), new SizeF(800, 800));

        Assert.False(fit.IsGeo);
        Assert.False(fit.Pan(10, 10).IsGeo);
        Assert.Equal(8, fit.ZoomAt(new PointF(0, 0), 1000).Scale);   // vẫn kẹp
        Near(new MapVec(0.5, 0.5), fit.Center, 1e-9);
    }
}
