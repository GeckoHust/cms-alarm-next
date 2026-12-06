using System.Windows;
using System.Windows.Media;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>Nút vị trí của bản đồ GIS (như VMSPro): đang ở khung mặc định / đang vừa mọi mục / người dùng tự dời.</summary>
internal enum GeoLocationState
{
    Home,
    FitItems,
    Manual,
}

/// <summary>Đường cong chuyển động của bản đồ.</summary>
internal static class MapEasing
{
    /// <summary>Ease-in-out cubic (như <c>EaseInOutCubic</c> của VMSPro): 0 → 0, 1 → 1, chậm hai đầu.</summary>
    public static double InOutCubic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow((-2 * t) + 2, 3) / 2);
    }
}

/// <summary>Ctrl + kéo xong một vùng: các mục có tâm trong vùng.</summary>
internal sealed class MapSelectionEventArgs(IReadOnlyList<SceneKey> items) : EventArgs
{
    public IReadOnlyList<SceneKey> Items { get; } = items;
}

/// <summary>Một điểm trong control (DIP).</summary>
internal sealed class MapPointEventArgs(Point location) : EventArgs
{
    public Point Location { get; } = location;
}

/// <summary>
/// Ctrl + kéo chọn vùng trên bản đồ (VMC-1, như VMSPro): khung kéo, ngưỡng <see cref="MinDrag"/> điểm — kéo ngắn hơn coi như Ctrl + bấm.
/// </summary>
internal sealed class MapSelection
{
    /// <summary>Kéo dưới chừng này (DIP, cả hai chiều) = Ctrl + bấm (như <c>MinSelectionDrag</c> của VMSPro).</summary>
    internal const double MinDrag = 5;

    private static readonly SolidColorBrush Fill = Frozen(new SolidColorBrush(Color.FromArgb(40, 59, 130, 246)));
    private static readonly Pen Border = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(59, 130, 246))), 1.5) { DashStyle = DashStyles.Dash });

    private Point? _start;
    private Point _current;

    public bool IsActive => _start is not null;

    /// <summary>Khung đang kéo (DIP); rỗng khi không kéo.</summary>
    public Rect Bounds => _start is { } start ? new Rect(start, _current) : Rect.Empty;

    public void Begin(Point at) => (_start, _current) = (at, at);

    public void Move(Point at) => _current = at;

    public void Cancel() => _start = null;

    /// <summary>Thả chuột: vùng đã chọn, hoặc null khi kéo quá ngắn (Ctrl + bấm).</summary>
    public Rect? End(Point at)
    {
        _current = at;
        var bounds = Bounds;
        _start = null;
        return bounds.IsEmpty || (bounds.Width < MinDrag && bounds.Height < MinDrag) ? null : bounds;
    }

    public void Draw(DrawingContext context)
    {
        if (IsActive)
        {
            context.DrawRectangle(Fill, Border, Bounds);
        }
    }

    /// <summary>Mục của bố cục có tâm (điểm trên màn hình) trong vùng, theo thứ tự bố cục.</summary>
    public static IReadOnlyList<SceneKey> ItemsIn(MapLayout layout, Rect area) =>
        [.. layout.Items.Where(i => area.Contains(new Point(i.Center.X, i.Center.Y))).Select(i => i.Item.Key)];

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}

/// <summary>
/// Vòng đỏ đánh dấu mục vừa nhảy tới (VMC-1, như <c>DrawFocusRing</c> của VMSPro): nháy <see cref="GeoMapView.FocusPulseCount"/> nhịp (co từ 1,6 lần về 1) rồi đứng yên.
/// </summary>
internal static class FocusRing
{
    private const double PulseFrom = 1.6;

    private static readonly SolidColorBrush Fill = Frozen(new SolidColorBrush(Color.FromArgb(40, 239, 68, 68)));
    private static readonly Pen Stroke = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(239, 68, 68))), 3));

    /// <summary>Hệ số phóng của vòng sau <paramref name="elapsed"/> kể từ lúc bắt đầu nháy (1 = đứng yên).</summary>
    public static double Scale(TimeSpan elapsed)
    {
        var pulse = GeoMapView.FocusPulse;
        if (elapsed < TimeSpan.Zero || elapsed >= pulse * GeoMapView.FocusPulseCount)
        {
            return 1;
        }

        var t = (elapsed.Ticks % pulse.Ticks) / (double)pulse.Ticks;
        return PulseFrom + ((1 - PulseFrom) * t);
    }

    public static void Draw(DrawingContext context, Point center, double size, TimeSpan elapsed)
    {
        var radius = size / 2 * Scale(elapsed);
        context.DrawEllipse(Fill, Stroke, center, radius, radius);
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
