using System.Windows;
using System.Windows.Media;
using CmsAlarmNext.Desktop.Maps;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>TB-09: cung / quạt theo quy ước GDI+ (góc theo điểm thật trên elip, 0° = phải, chiều kim đồng hồ).</summary>
public sealed class ArcGeometryTests
{
    private static readonly Rect Circle = new(0, 0, 100, 100);

    [Theory]
    [InlineData(0, 100, 50)]
    [InlineData(90, 50, 100)]      // chiều kim đồng hồ: 90° là xuống dưới
    [InlineData(180, 0, 50)]
    [InlineData(-90, 50, 0)]
    [InlineData(450, 50, 100)]
    public void Angles_go_clockwise_from_the_right(double angle, double x, double y)
    {
        var point = ArcGeometry.PointAt(Circle, angle);
        Assert.Equal(x, point.X, 6);
        Assert.Equal(y, point.Y, 6);
    }

    [Fact]
    public void On_a_flat_ellipse_the_angle_is_that_of_the_real_point_not_the_parametric_one()
    {
        // Elip 200 × 100, tâm (100, 50), góc 45°: điểm nằm trên đường y = x qua tâm ⇒ t² / 100² + t² / 50² = 1
        var point = ArcGeometry.PointAt(new Rect(0, 0, 200, 100), 45);
        var t = 1 / Math.Sqrt((1 / 10000.0) + (1 / 2500.0));
        Assert.Equal(100 + t, point.X, 6);
        Assert.Equal(50 + t, point.Y, 6);
        Assert.NotEqual(100 + (100 * Math.Cos(Math.PI / 4)), point.X, 1);   // góc tham số cho điểm khác
    }

    [Fact]
    public void Arc_bounds_follow_the_sweep_direction_and_size()
    {
        AssertBounds(new Rect(50, 50, 50, 50), ArcGeometry.Arc(Circle, 0, 90));
        AssertBounds(new Rect(50, 0, 50, 50), ArcGeometry.Arc(Circle, 0, -90));          // quét âm: ngược chiều
        AssertBounds(new Rect(0, 0, 100, 100), ArcGeometry.Arc(Circle, 0, 270));          // cung lớn
        AssertBounds(new Rect(0, 50, 100, 50), ArcGeometry.Arc(Circle, 0, 180));
        Assert.IsType<EllipseGeometry>(ArcGeometry.Arc(Circle, 30, 360));
        Assert.IsType<EllipseGeometry>(ArcGeometry.Arc(Circle, 30, -400));
        Assert.Null(ArcGeometry.Arc(Circle, 30, 0));
        Assert.Null(ArcGeometry.Arc(new Rect(0, 0, 0, 10), 0, 90));
        Assert.Null(ArcGeometry.Arc(Circle, double.NaN, 90));
    }

    [Fact]
    public void Pie_is_the_wedge_from_the_center()
    {
        var pie = ArcGeometry.Pie(Circle, -45, 90)!;   // nón hướng phải, rộng 90°
        Assert.True(pie.FillContains(new Point(90, 50)));
        Assert.True(pie.FillContains(new Point(60, 50)));
        Assert.False(pie.FillContains(new Point(40, 50)));
        Assert.False(pie.FillContains(new Point(50, 90)));
        Assert.True(pie.IsFrozen);
        Assert.True(ArcGeometry.Pie(Circle, 0, 360)!.FillContains(new Point(10, 50)));
    }

    // Cung WPF dựng bằng Bézier: lệch dưới 0,005 DIP
    private static void AssertBounds(Rect expected, Geometry? geometry)
    {
        Assert.NotNull(geometry);
        var bounds = geometry.Bounds;
        Assert.Equal(expected.X, bounds.X, 2);
        Assert.Equal(expected.Y, bounds.Y, 2);
        Assert.Equal(expected.Width, bounds.Width, 2);
        Assert.Equal(expected.Height, bounds.Height, 2);
    }
}
