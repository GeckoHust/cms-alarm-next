using System.Drawing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>MAP-03: toạ độ màn hình ↔ bản đồ khi phóng, dời, đổi cỡ.</summary>
public sealed class ViewportTests
{
    private static readonly Viewport Fit = Viewport.Fit(new SizeF(1000, 500), new SizeF(800, 800));

    [Fact]
    public void Fit_keeps_the_ratio_and_centers_the_picture()
    {
        Assert.Equal((0.8, 0.0, 200.0, true), (Fit.Scale, Fit.OffsetX, Fit.OffsetY, Fit.IsFit));
        Assert.Equal(new RectangleF(0, 200, 800, 400), Fit.ImageBounds);
        Near(new PointF(400, 400), Fit.ToScreen(new MapVec(0.5, 0.5)));
        Near(new PointF(0, 200), Fit.ToScreen(default));
        Near(new PointF(800, 600), Fit.ToScreen(new MapVec(1, 1)));
    }

    [Fact]
    public void Screen_and_map_coordinates_round_trip_after_zoom_and_pan()
    {
        var viewport = Fit.ZoomAt(new PointF(123, 345), 3.7).Pan(-55, 20);
        foreach (var p in new[] { new MapVec(0, 0), new MapVec(1, 1), new MapVec(0.123, 0.987), new MapVec(-0.2, 1.4) })
        {
            Near(p, viewport.ToMap(viewport.ToScreen(p)), 1e-4);
        }
    }

    [Theory]
    [InlineData(1.2)]
    [InlineData(5)]
    public void Zooming_keeps_the_point_under_the_cursor(double factor)
    {
        var cursor = new PointF(300, 390);
        var before = Fit.ZoomAt(new PointF(400, 400), 2);
        Near(before.ToMap(cursor), before.ZoomAt(cursor, factor).ToMap(cursor), 1e-6);
        Near(before.ToMap(cursor), before.ZoomAt(cursor, factor).ZoomAt(cursor, 1 / factor).ToMap(cursor), 1e-6);
    }

    [Fact]
    public void Zoom_is_limited_both_ways()
    {
        Assert.Equal(8, Fit.ZoomAt(new PointF(0, 0), 1e9).Scale);
        Assert.Equal(0.4, Fit.ZoomAt(new PointF(0, 0), 1e-9).Scale, 12);
        var tiny = Viewport.Fit(new SizeF(10, 10), new SizeF(1000, 1000));
        Assert.Equal(400, tiny.ZoomAt(new PointF(0, 0), 1e9).Scale);   // ảnh nhỏ vẫn phóng được gấp 4 lần vừa khung
        foreach (var bad in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Same(Fit, Fit.ZoomAt(new PointF(1, 1), bad));
        }
    }

    [Fact]
    public void Panning_never_loses_the_picture()
    {
        var zoomed = Fit.ZoomAt(new PointF(400, 400), 4);
        foreach (var (dx, dy) in new[] { (1e6, 1e6), (-1e6, -1e6), (1e6, -1e6) })
        {
            var overlap = RectangleF.Intersect(zoomed.Pan(dx, dy).ImageBounds, new RectangleF(0, 0, 800, 800));
            Assert.True(overlap.Width >= 599 && overlap.Height >= 599, overlap.ToString());
        }

        Assert.Equal(Fit, Fit.Pan(100, 100));   // ảnh nhỏ hơn khung: nằm giữa, không dời
    }

    [Fact]
    public void Resizing_stays_fitted_or_keeps_the_middle()
    {
        Assert.Equal(Viewport.Fit(new SizeF(1000, 500), new SizeF(1000, 200)), Fit.Resize(new SizeF(1000, 200)));
        var zoomed = Fit.ZoomAt(new PointF(400, 400), 4);
        var resized = zoomed.Resize(new SizeF(600, 700));
        Assert.Equal(zoomed.Scale, resized.Scale);
        Near(zoomed.ToMap(new PointF(400, 400)), resized.ToMap(new PointF(300, 350)), 1e-6);
    }

    [Fact]
    public void Resizing_keeps_the_zoom_limits_of_the_new_view()
    {
        Assert.Equal(2, Fit.ZoomTo(0.4).Resize(new SizeF(4000, 4000)).Scale);   // khung lớn hẳn lên: không nhỏ hơn nửa mức vừa khung
        Assert.Equal(40, Viewport.Fit(new SizeF(10, 10), new SizeF(1000, 1000)).ZoomTo(400).Resize(new SizeF(100, 100)).Scale);
    }

    [Fact]
    public void Empty_view_is_tolerated_and_empty_picture_is_refused()
    {
        Assert.True(double.IsFinite(Viewport.Fit(new SizeF(1000, 500), SizeF.Empty).Scale));
        Assert.True(Fit.Resize(SizeF.Empty).Resize(new SizeF(800, 800)).IsFit);   // thu nhỏ cửa sổ rồi mở lại
        foreach (var bad in new[] { SizeF.Empty, new SizeF(10, 0), new SizeF(float.NaN, 5) })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Viewport.Fit(bad, new SizeF(10, 10)));
        }
    }

    [Fact]
    public void Centering_moves_the_point_to_the_middle_and_can_zoom_in()
    {
        var centered = Fit.CenterOn(new MapVec(0.5, 0.5), 2);
        Assert.Equal(2, centered.Scale);
        Near(new PointF(400, 400), centered.ToScreen(new MapVec(0.5, 0.5)));
        Assert.Equal(4, Fit.ZoomTo(4).CenterOn(new MapVec(0.4, 0.5), 2).Scale);   // đang phóng to hơn thì giữ
        Assert.Equal(1.5, Fit.ZoomTo(1.5).Scale, 9);
        Assert.Equal(new SizeF(80, -80), Fit.ToScreenOffset(new MapVec(0.1, -0.2)));
        Assert.Equal(Fit, Fit.ZoomTo(3).FitToView());
    }
}
