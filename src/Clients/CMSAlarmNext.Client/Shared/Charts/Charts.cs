using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Shared.Charts;

// Nền chung cho biểu đồ tự vẽ: màu theo theme (DynamicResource), vùng nhấp / tooltip theo hình đã vẽ, Command khi nhấp (drill).
public abstract class ChartBase : FrameworkElement
{
    private static DependencyProperty Brush(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(ChartBase), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty Brush0Property = Brush(nameof(Brush0));
    public static readonly DependencyProperty Brush1Property = Brush(nameof(Brush1));
    public static readonly DependencyProperty Brush2Property = Brush(nameof(Brush2));
    public static readonly DependencyProperty TextBrushProperty = Brush(nameof(TextBrush));
    public static readonly DependencyProperty MutedBrushProperty = Brush(nameof(MutedBrush));
    public static readonly DependencyProperty GridBrushProperty = Brush(nameof(GridBrush));
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(ChartBase));
    public Brush Brush0 { get => (Brush)GetValue(Brush0Property); set => SetValue(Brush0Property, value); }
    public Brush Brush1 { get => (Brush)GetValue(Brush1Property); set => SetValue(Brush1Property, value); }
    public Brush Brush2 { get => (Brush)GetValue(Brush2Property); set => SetValue(Brush2Property, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush MutedBrush { get => (Brush)GetValue(MutedBrushProperty); set => SetValue(MutedBrushProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    protected readonly List<(Geometry Area, string Key, string Tip)> Regions = [];
    private string? _tip;
    protected ChartBase() { ToolTipService.SetInitialShowDelay(this, 150); ClipToBounds = true; }
    protected Brush Color(int index) => index switch { 0 => Brush0, 1 => Brush1, _ => Brush2 };
    protected static Brush Fade(Brush brush, double opacity) { var b = brush.CloneCurrentValue(); b.Opacity = opacity; b.Freeze(); return b; }
    protected FormattedText Label(string text, double size, Brush brush, bool bold = false) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
            bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected static IReadOnlyList<T> Items<T>(object? value) => value as IReadOnlyList<T> ?? [];
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hit = Hit(e.GetPosition(this));
        var tip = hit?.Tip;
        Cursor = hit is { Key.Length: > 0 } && Command is not null ? Cursors.Hand : null;
        if (tip == _tip) return;
        _tip = tip; ToolTip = string.IsNullOrEmpty(tip) ? null : tip;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (Hit(e.GetPosition(this)) is { Key.Length: > 0 } hit && Command?.CanExecute(hit.Key) == true) { Command.Execute(hit.Key); e.Handled = true; }
    }
    private (Geometry Area, string Key, string Tip)? Hit(Point p)
    {
        for (var i = Regions.Count - 1; i >= 0; i--) if (Regions[i].Area.FillContains(p)) return Regions[i];
        return null;
    }
    protected override void OnRender(DrawingContext dc)
    {
        Regions.Clear();
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // nhận chuột cả vùng trống
        if (RenderSize.Width < 10 || RenderSize.Height < 10) return;
        Draw(dc, RenderSize);
    }
    protected abstract void Draw(DrawingContext dc, Size size);
}

// Vòng donut theo trạng thái, tổng ở giữa.
public sealed class DonutChart : ChartBase
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(nameof(Segments), typeof(object), typeof(DonutChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CenterTextProperty = DependencyProperty.Register(nameof(CenterText), typeof(string), typeof(DonutChart), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CenterLabelProperty = DependencyProperty.Register(nameof(CenterLabel), typeof(string), typeof(DonutChart), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public object? Segments { get => GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public string CenterText { get => (string)GetValue(CenterTextProperty); set => SetValue(CenterTextProperty, value); }
    public string CenterLabel { get => (string)GetValue(CenterLabelProperty); set => SetValue(CenterLabelProperty, value); }
    protected override void Draw(DrawingContext dc, Size size)
    {
        var segments = Items<ChartSegment>(Segments);
        var center = new Point(size.Width / 2, size.Height / 2);
        var outer = Math.Min(size.Width, size.Height) / 2 - 4;
        if (outer < 8) return;
        var thickness = Math.Max(8, outer * 0.22);
        var inner = outer - thickness;
        dc.DrawEllipse(null, new Pen(GridBrush, thickness), center, outer - thickness / 2, outer - thickness / 2);
        var arcs = ChartLayout.Arcs(segments.Select(s => s.Value).ToArray());
        for (var i = 0; i < segments.Count; i++)
        {
            var (start, sweep) = arcs[i];
            if (sweep <= 0) continue;
            var geometry = Ring(center, outer, inner, start, Math.Min(sweep, 359.99));
            dc.DrawGeometry(Color(segments[i].ColorIndex), null, geometry);
            Regions.Add((geometry, segments[i].Key, segments[i].Tooltip));
        }
        var value = Label(CenterText, Math.Max(14, inner * 0.42), TextBrush, true);
        var caption = Label(CenterLabel, Math.Max(10, inner * 0.16), MutedBrush);
        var top = center.Y - (value.Height + caption.Height) / 2;
        dc.DrawText(value, new Point(center.X - value.Width / 2, top));
        dc.DrawText(caption, new Point(center.X - caption.Width / 2, top + value.Height));
    }
    private static Geometry Ring(Point c, double outer, double inner, double startDeg, double sweepDeg)
    {
        static Point At(Point c, double r, double deg) { var a = deg * Math.PI / 180; return new(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)); }
        var large = sweepDeg > 180;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(At(c, outer, startDeg), true, true);
            ctx.ArcTo(At(c, outer, startDeg + sweepDeg), new Size(outer, outer), 0, large, SweepDirection.Clockwise, true, false);
            ctx.LineTo(At(c, inner, startDeg + sweepDeg), true, false);
            ctx.ArcTo(At(c, inner, startDeg), new Size(inner, inner), 0, large, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}

// Vùng chồng 3 nhóm ưu tiên theo giờ / ngày; mốc chưa tới vẽ nét đứt ở 0.
public sealed class StackedAreaChart : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(object), typeof(StackedAreaChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public object? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    protected override void Draw(DrawingContext dc, Size size)
    {
        var points = Items<ChartPoint>(Points);
        if (points.Count == 0) return;
        var max = ChartLayout.NiceMax(points.Max(p => p.Total) * 1.12);
        var axis = Label(max.ToString("N0", CultureInfo.CurrentUICulture), 11, MutedBrush);
        double left = axis.Width + 10, top = 18, right = size.Width - 12, bottom = size.Height - 22;
        double width = right - left, height = bottom - top;
        if (width < 20 || height < 20) return;
        var gridPen = new Pen(GridBrush, 1) { DashStyle = DashStyles.Dot };
        for (var k = 0; k <= 4; k++)
        {
            var v = max * k / 4; var y = ChartLayout.Y(v, max, top, height);
            dc.DrawLine(gridPen, new Point(left, y), new Point(right, y));
            var t = Label(v.ToString("N0", CultureInfo.CurrentUICulture), 11, MutedBrush);
            dc.DrawText(t, new Point(left - 6 - t.Width, y - t.Height / 2));
        }
        var past = points.TakeWhile(p => !p.Future).Count();
        var n = points.Count;
        // Thứ tự chồng từ dưới lên: Cao (0) → Trung bình (1) → Thấp (2).
        var lower = new double[n];
        for (var g = 0; g < 3; g++)
        {
            var upper = new double[n];
            for (var i = 0; i < n; i++) upper[i] = lower[i] + (points[i].Future ? 0 : points[i].Values[g]);
            if (past > 0)
            {
                var area = new StreamGeometry();
                using (var ctx = area.Open())
                {
                    ctx.BeginFigure(new Point(ChartLayout.X(0, n, left, width), ChartLayout.Y(lower[0], max, top, height)), true, true);
                    for (var i = 0; i < past; i++) ctx.LineTo(new Point(ChartLayout.X(i, n, left, width), ChartLayout.Y(upper[i], max, top, height)), true, false);
                    for (var i = past - 1; i >= 0; i--) ctx.LineTo(new Point(ChartLayout.X(i, n, left, width), ChartLayout.Y(lower[i], max, top, height)), true, false);
                }
                area.Freeze();
                dc.DrawGeometry(Fade(Color(g), 0.32), null, area);
                var line = new StreamGeometry();
                using (var ctx = line.Open())
                {
                    ctx.BeginFigure(new Point(ChartLayout.X(0, n, left, width), ChartLayout.Y(upper[0], max, top, height)), false, false);
                    for (var i = 1; i < past; i++) ctx.LineTo(new Point(ChartLayout.X(i, n, left, width), ChartLayout.Y(upper[i], max, top, height)), true, false);
                }
                line.Freeze();
                dc.DrawGeometry(null, new Pen(Color(g), 2) { LineJoin = PenLineJoin.Round }, line);
            }
            lower = upper;
        }
        if (past < n)
        {
            var dash = new Pen(MutedBrush, 1.5) { DashStyle = DashStyles.Dash };
            dc.DrawLine(dash, new Point(ChartLayout.X(Math.Max(0, past - 1), n, left, width), bottom), new Point(ChartLayout.X(n - 1, n, left, width), bottom));
        }
        var widest = points.Max(p => Label(p.Label, 11, MutedBrush).Width);
        var step = ChartLayout.LabelStep(n, width, widest + 10);
        var spacing = n <= 1 ? width : width / (n - 1);
        for (var i = 0; i < n; i++)
        {
            var x = ChartLayout.X(i, n, left, width);
            if (i % step == 0)
            {
                var t = Label(points[i].Label, 11, MutedBrush);
                dc.DrawText(t, new Point(Math.Clamp(x - t.Width / 2, left - 4, right - t.Width + 4), bottom + 4));
            }
            if (!points[i].Future && points[i].Total > 0 && (spacing >= 22 || i % step == 0))
            {
                var y = ChartLayout.Y(points[i].Total, max, top, height);
                dc.DrawEllipse(TextBrush, null, new Point(x, y), 2.2, 2.2);
                var t = Label(points[i].Total.ToString("N0", CultureInfo.CurrentUICulture), 10.5, TextBrush);
                dc.DrawText(t, new Point(Math.Clamp(x - t.Width / 2, left - 4, right - t.Width + 4), y - t.Height - 2));
            }
            var band = new RectangleGeometry(new Rect(x - spacing / 2, top, spacing, height)); band.Freeze();
            Regions.Add((band, "", points[i].Tooltip));
        }
    }
}

// Cột chồng 3 nhóm ưu tiên theo trạng thái.
public sealed class StackedColumnChart : ChartBase
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(nameof(Columns), typeof(object), typeof(StackedColumnChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public object? Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    protected override void Draw(DrawingContext dc, Size size)
    {
        var columns = Items<ChartColumn>(Columns);
        if (columns.Count == 0) return;
        var max = ChartLayout.NiceMax(columns.Max(c => c.Total) * 1.1);
        double left = 4, top = 18, bottom = size.Height - 22, width = size.Width - 8, height = bottom - top;
        if (height < 20) return;
        dc.DrawLine(new Pen(GridBrush, 1), new Point(left, bottom), new Point(left + width, bottom));
        var slot = width / columns.Count;
        var bar = Math.Min(56, slot * 0.5);
        for (var c = 0; c < columns.Count; c++)
        {
            var x = left + slot * c + (slot - bar) / 2;
            var y = bottom;
            foreach (var s in columns[c].Segments)
            {
                if (s.Value <= 0) continue;
                var h = height * s.Value / max;
                var rect = new RectangleGeometry(new Rect(x, y - h, bar, h)); rect.Freeze();
                dc.DrawGeometry(Color(s.ColorIndex), null, rect);
                Regions.Add((rect, s.Key, s.Tooltip));
                y -= h;
            }
            var total = Label(columns[c].Total.ToString("N0", CultureInfo.CurrentUICulture), 11.5, TextBrush, true);
            dc.DrawText(total, new Point(x + bar / 2 - total.Width / 2, y - total.Height - 2));
            var name = Label(columns[c].Label, 11.5, MutedBrush);
            dc.DrawText(name, new Point(x + bar / 2 - name.Width / 2, bottom + 4));
        }
    }
}

// Một thanh ngang (chồng theo nhóm hoặc một màu) cho danh sách Top 10; độ dài theo Fraction so với hàng lớn nhất.
public sealed class StackedBar : ChartBase
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(nameof(Segments), typeof(object), typeof(StackedBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(nameof(Fraction), typeof(double), typeof(StackedBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public object? Segments { get => GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public double Fraction { get => (double)GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public StackedBar() => IsHitTestVisible = false;
    protected override void Draw(DrawingContext dc, Size size)
    {
        var segments = Items<ChartSegment>(Segments);
        var total = segments.Sum(s => s.Value);
        var full = size.Width * Math.Clamp(Fraction, 0, 1);
        dc.DrawRoundedRectangle(GridBrush, null, new Rect(0, 0, size.Width, size.Height), 2, 2);
        if (total <= 0 || full <= 0) return;
        var x = 0d;
        foreach (var s in segments)
        {
            if (s.Value <= 0) continue;
            var w = full * s.Value / total;
            dc.DrawRectangle(Color(s.ColorIndex), null, new Rect(x, 0, w, size.Height));
            x += w;
        }
    }
}
