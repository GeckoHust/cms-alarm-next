using System.Collections.Immutable;
using System.Drawing;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>Mặt vẽ ghi lại mọi lệnh. Chữ giả: rộng 0,6 cỡ chữ mỗi ký tự, cao 1,5 cỡ chữ (× DPI).</summary>
internal sealed class RecordingCanvas(float dpiScale = 1) : IMapCanvas
{
    private readonly List<object> _cacheKeys = [];
    private bool _inCache;

    public List<Command> Commands { get; } = [];

    public IReadOnlyList<object> CacheKeys => _cacheKeys;

    public HashSet<string> CustomIcons { get; } = [];

    /// <summary>false = không vẽ nội dung hình đệm (chỉ ghi khoá).</summary>
    public bool ExpandCached { get; init; } = true;

    public SizeF Measure(string text, double fontSize, bool bold) => new((float)(text.Length * fontSize * 0.6 * dpiScale), (float)(fontSize * 1.5 * dpiScale));

    public void DrawLines(ReadOnlySpan<PointF> points, Color color, float width, bool dashed) => Add("lines", color, width, dashed, FenceGeometry.Bounds(points), points.ToArray());

    public void FillPolygon(ReadOnlySpan<PointF> points, Color color) => Add("polygon", color, 0, false, FenceGeometry.Bounds(points), points.ToArray());

    public void DrawRectangle(RectangleF bounds, Color color, float width, bool dashed) => Add("rectangle", color, width, dashed, bounds);

    public void FillRectangle(RectangleF bounds, Color color) => Add("fill-rectangle", color, 0, false, bounds);

    public void DrawEllipse(RectangleF bounds, Color color, float width, bool dashed) => Add("ellipse", color, width, dashed, bounds);

    public void FillEllipse(RectangleF bounds, Color color) => Add("fill-ellipse", color, 0, false, bounds);

    public void DrawArc(RectangleF bounds, float startAngle, float sweepAngle, Color color, float width) => Add("arc", color, width, false, bounds);

    public void FillPie(RectangleF bounds, float startAngle, float sweepAngle, Color color) => Add("pie", color, 0, false, bounds);

    public void DrawText(string text, PointF location, double fontSize, bool bold, Color color) =>
        Commands.Add(new Command("text", color, 0, false, new RectangleF(location, Measure(text, fontSize, bold)), [], text, _inCache));

    public bool DrawCustomIcon(string icon, RectangleF bounds)
    {
        if (!CustomIcons.Contains(icon))
        {
            return false;
        }

        Commands.Add(new Command("custom", Color.Empty, 0, false, bounds, [], icon, _inCache));
        return true;
    }

    public void DrawCached(object key, SizeF size, PointF location, Action<IMapCanvas> draw)
    {
        _cacheKeys.Add(key);
        Commands.Add(new Command("cached", Color.Empty, 0, false, new RectangleF(location, size), [], string.Empty, false));
        if (ExpandCached)
        {
            _inCache = true;
            draw(this);
            _inCache = false;
        }
    }

    public IEnumerable<Command> Of(string kind) => Commands.Where(c => c.Kind == kind);

    private void Add(string kind, Color color, float width, bool dashed, RectangleF bounds, PointF[]? points = null) =>
        Commands.Add(new Command(kind, color, width, dashed, bounds, points ?? [], string.Empty, _inCache));

    internal sealed record Command(string Kind, Color Color, float Width, bool Dashed, RectangleF Bounds, PointF[] Points, string Text, bool Cached);
}

internal static class Samples
{
    public static readonly SizeF Image = new(1000, 500);
    public static readonly SizeF View = new(1000, 500);

    public static SceneKey Key(int n, SceneItemKind kind = SceneItemKind.Input) => new(kind, new Guid(n, (short)kind, 0, new byte[8]), 0);

    public static SceneItem Icon(int n, double x, double y, SceneState state = SceneState.Normal, string label = "", SceneItemKind kind = SceneItemKind.Input) =>
        new(Key(n, kind), new MapVec(x, y), new SceneLabel(label, false, 10, null), state, IconShapes.DefaultOf(kind), 20);

    public static SceneItem Fence(int n, SceneState state, string label, params (double X, double Y)[] points) =>
        new(Key(n), new MapVec(0.5, 0.5), new SceneLabel(label, false, 10, null), state, "beam", 20,
            new SceneFence([.. points.Select(p => new MapVec(p.X, p.Y))], 4, null));

    public static MapScene Scene(params SceneItem[] items) => new(Image, [.. items]);

    public static MapLayout Layout(MapScene scene, Viewport? viewport = null, double dpi = 1, bool labels = true, bool editing = false) =>
        MapLayout.Create(scene, viewport ?? Viewport.Fit(Image, View), new RecordingCanvas((float)dpi), new LayoutOptions(dpi, labels, editing));

    public static void Near(PointF expected, PointF actual, double tolerance = 0.01)
    {
        Assert.True(FenceGeometry.Distance(expected, actual) <= tolerance, $"mong {expected}, có {actual}");
    }

    public static void Near(MapVec expected, MapVec actual, double tolerance = 1e-9)
    {
        Assert.True(Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance, $"mong {expected}, có {actual}");
    }

    public static ImmutableArray<MapVec> Points(params (double X, double Y)[] points) => [.. points.Select(p => new MapVec(p.X, p.Y))];
}
