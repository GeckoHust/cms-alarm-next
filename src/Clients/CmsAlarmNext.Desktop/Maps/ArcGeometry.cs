using System.Windows;
using System.Windows.Media;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>
/// Cung và hình quạt theo quy ước GDI+ (<c>DrawArc</c> / <c>FillPie</c>) để bộ vẽ dùng chung ra cùng hình trên WinForms và WPF (TB-09):
/// góc tính bằng độ, 0° = hướng phải, chiều kim đồng hồ (trục y hướng xuống), quét âm = ngược chiều. Góc đo theo <b>điểm thật trên elip</b>
/// (tia từ tâm cắt elip) chứ không phải góc tham số — hai cách chỉ trùng nhau khi là đường tròn.
/// </summary>
internal static class ArcGeometry
{
    private const double FullTurn = 360;
    private const double FullTolerance = 1e-6;

    /// <summary>Quét từ 360° trở lên: cả elip (GDI+ cắt ở 360°).</summary>
    public static bool IsFull(double sweepAngle) => Math.Abs(sweepAngle) >= FullTurn - FullTolerance;

    /// <summary>Điểm trên elip nội tiếp <paramref name="bounds"/> nằm trên tia từ tâm theo góc <paramref name="angle"/> (độ).</summary>
    public static Point PointAt(Rect bounds, double angle)
    {
        var (a, b) = (bounds.Width / 2, bounds.Height / 2);
        var center = new Point(bounds.X + a, bounds.Y + b);
        var radians = angle * Math.PI / 180;
        var (cos, sin) = (Math.Cos(radians), Math.Sin(radians));
        var scale = a * b / Math.Sqrt((b * b * cos * cos) + (a * a * sin * sin));
        return new Point(center.X + (scale * cos), center.Y + (scale * sin));
    }

    /// <summary>Cung (không tô); null = không có gì để vẽ (khung rỗng, quét 0).</summary>
    public static Geometry? Arc(Rect bounds, double startAngle, double sweepAngle) => Build(bounds, startAngle, sweepAngle, pie: false);

    /// <summary>Hình quạt: tâm → đầu cung → cung → khép về tâm; null = không có gì để vẽ.</summary>
    public static Geometry? Pie(Rect bounds, double startAngle, double sweepAngle) => Build(bounds, startAngle, sweepAngle, pie: true);

    private static Geometry? Build(Rect bounds, double startAngle, double sweepAngle, bool pie)
    {
        if (!(bounds.Width > 0) || !(bounds.Height > 0) || sweepAngle == 0 || !double.IsFinite(startAngle) || !double.IsFinite(sweepAngle))
        {
            return null;
        }

        if (IsFull(sweepAngle))
        {
            var ellipse = new EllipseGeometry(bounds);
            ellipse.Freeze();
            return ellipse;
        }

        var start = PointAt(bounds, startAngle);
        var end = PointAt(bounds, startAngle + sweepAngle);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var center = new Point(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
            context.BeginFigure(pie ? center : start, isFilled: pie, isClosed: pie);
            if (pie)
            {
                context.LineTo(start, isStroked: true, isSmoothJoin: true);
            }

            context.ArcTo(
                end,
                new Size(bounds.Width / 2, bounds.Height / 2),
                rotationAngle: 0,
                isLargeArc: Math.Abs(sweepAngle) > FullTurn / 2,
                sweepAngle > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                isStroked: true,
                isSmoothJoin: true);
        }

        geometry.Freeze();
        return geometry;
    }
}
