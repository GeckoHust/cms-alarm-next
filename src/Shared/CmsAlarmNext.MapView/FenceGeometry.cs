using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>Hình học đường gấp khúc (thuần).</summary>
public static class FenceGeometry
{
    /// <summary>Điểm giữa theo chiều dài đường — chỗ đặt nhãn.</summary>
    public static PointF Midpoint(ReadOnlySpan<PointF> points)
    {
        if (points.IsEmpty)
        {
            return PointF.Empty;
        }

        double total = 0;
        for (var i = 1; i < points.Length; i++)
        {
            total += Distance(points[i - 1], points[i]);
        }

        var remaining = total / 2;
        for (var i = 1; i < points.Length; i++)
        {
            var length = Distance(points[i - 1], points[i]);
            if (length > 0 && remaining <= length)
            {
                return Lerp(points[i - 1], points[i], remaining / length);
            }

            remaining -= length;
        }

        return points[0];
    }

    public static double Distance(PointF a, PointF b) => Math.Sqrt(Squared(a.X - b.X) + Squared(a.Y - b.Y));

    public static double DistanceToSegment(PointF p, PointF a, PointF b) => Distance(p, Nearest(p, a, b));

    /// <summary>Khoảng cách tới đường; vô cùng khi đường trống.</summary>
    public static double DistanceToLine(PointF p, ReadOnlySpan<PointF> points) => NearestSegment(p, points).Distance;

    /// <summary>Đoạn gần nhất (chỉ số điểm đầu) và khoảng cách tới nó. Đường một điểm: đoạn 0.</summary>
    public static (int Segment, double Distance) NearestSegment(PointF p, ReadOnlySpan<PointF> points)
    {
        if (points.Length == 1)
        {
            return (0, Distance(p, points[0]));
        }

        var best = (Segment: -1, Distance: double.PositiveInfinity);
        for (var i = 1; i < points.Length; i++)
        {
            var distance = DistanceToSegment(p, points[i - 1], points[i]);
            if (distance < best.Distance)
            {
                best = (i - 1, distance);
            }
        }

        return best;
    }

    public static RectangleF Bounds(ReadOnlySpan<PointF> points)
    {
        if (points.IsEmpty)
        {
            return RectangleF.Empty;
        }

        var (left, top, right, bottom) = (points[0].X, points[0].Y, points[0].X, points[0].Y);
        foreach (var p in points)
        {
            (left, top) = (Math.Min(left, p.X), Math.Min(top, p.Y));
            (right, bottom) = (Math.Max(right, p.X), Math.Max(bottom, p.Y));
        }

        return RectangleF.FromLTRB(left, top, right, bottom);
    }

    private static PointF Nearest(PointF p, PointF a, PointF b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var squared = (dx * dx) + (dy * dy);
        return squared <= 0 ? a : Lerp(a, b, Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / squared, 0, 1));
    }

    private static PointF Lerp(PointF a, PointF b, double t) => new((float)(a.X + ((b.X - a.X) * t)), (float)(a.Y + ((b.Y - a.Y) * t)));

    private static double Squared(double v) => v * v;
}
