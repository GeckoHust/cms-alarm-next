using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CmsAlarmNext.MapView;
using DColor = System.Drawing.Color;
using DPointF = System.Drawing.PointF;
using DRectangleF = System.Drawing.RectangleF;
using DSizeF = System.Drawing.SizeF;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>
/// Thứ dùng lại giữa các lần vẽ của client WPF (TB-09): bút / cọ đã đóng băng, cỡ chữ đã đo, hình nhỏ đã ghi (<see cref="DrawingGroup"/>), ảnh icon tự thêm.
/// Một bản cho mỗi control, chỉ dùng trên luồng giao diện. Toạ độ DIP (1 = 1/96 inch); WPF tự phóng theo DPI màn hình.
/// </summary>
internal sealed class WpfMapCache : ITextMeasurer
{
    // Đầy thì bỏ hết ghi lại: 2 000 nhãn + biểu tượng hai pha vẫn vừa (như Server UI)
    private const int MaxEntries = 6000;
    private const double DipPerPoint = 96.0 / 72;

    // Mẫu nét đứt của GDI+ (bội số độ dày nét)
    private static readonly DoubleCollection DashPattern = Frozen(new DoubleCollection { 2.2, 1.6 });
    private static readonly Typeface Regular = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private readonly Dictionary<DColor, SolidColorBrush> _brushes = [];
    private readonly Dictionary<(DColor Color, float Width, bool Dashed), Pen> _pens = [];
    private readonly Dictionary<(string Text, double Size, bool Bold), DSizeF> _sizes = [];
    private readonly Dictionary<object, DrawingGroup> _sprites = [];
    private readonly Dictionary<string, ImageSource> _customIcons = new(StringComparer.Ordinal);

    public WpfMapCache(double pixelsPerDip = 1)
    {
        PixelsPerDip = pixelsPerDip;
    }

    /// <summary>Tỉ lệ px thật / DIP — chữ được dựng hình theo lưới px của màn hình.</summary>
    public double PixelsPerDip { get; private set; }

    public int SpriteCount => _sprites.Count;

    /// <summary>Số lần ghi hình nhỏ (test: dùng lại thì không ghi thêm).</summary>
    public int SpritesRecorded { get; private set; }

    /// <summary>Đổi DPI màn hình: chữ đo lại, hình nhỏ ghi lại.</summary>
    public void SetPixelsPerDip(double pixelsPerDip)
    {
        if (pixelsPerDip > 0 && pixelsPerDip != PixelsPerDip)
        {
            PixelsPerDip = pixelsPerDip;
            _sizes.Clear();
            _sprites.Clear();
        }
    }

    /// <summary>Thay toàn bộ ảnh icon tự thêm (ảnh đã <c>Freeze</c>).</summary>
    public void SetCustomIcons(IReadOnlyDictionary<string, ImageSource> icons)
    {
        ArgumentNullException.ThrowIfNull(icons);
        _customIcons.Clear();
        foreach (var (key, image) in icons)
        {
            _customIcons[key] = image;
        }

        _sprites.Clear();
    }

    public ImageSource? CustomIcon(string icon) => _customIcons.GetValueOrDefault(icon);

    public SolidColorBrush Brush(DColor color)
    {
        if (!_brushes.TryGetValue(color, out var brush))
        {
            brush = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            brush.Freeze();
            _brushes[color] = brush;
        }

        return brush;
    }

    public Pen Pen(DColor color, float width, bool dashed)
    {
        if (!_pens.TryGetValue((color, width, dashed), out var pen))
        {
            if (_pens.Count > MaxEntries)
            {
                _pens.Clear();
            }

            // Bo tròn đầu và khớp như GDI+; đầu từng gạch của nét đứt để phẳng (GDI+ mặc định DashCap.Flat)
            pen = new Pen(Brush(color), width)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round, DashCap = PenLineCap.Flat,
            };
            if (dashed)
            {
                pen.DashStyle = new DashStyle(DashPattern, 0);
            }

            pen.Freeze();
            _pens[(color, width, dashed)] = pen;
        }

        return pen;
    }

    /// <summary>Chữ một dòng; cỡ pt như GDI+ (1 pt = 96 / 72 DIP).</summary>
    public FormattedText Text(string text, double size, bool bold, DColor color) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Bold : Regular, size * DipPerPoint, Brush(color), PixelsPerDip);

    public DSizeF Measure(string text, double size, bool bold)
    {
        if (!_sizes.TryGetValue((text, size, bold), out var measured))
        {
            if (_sizes.Count > MaxEntries)
            {
                _sizes.Clear();
            }

            // Tính cả khoảng trắng cuối, chiều cao = một dòng (như GDI+ GenericTypographic + MeasureTrailingSpaces)
            var formatted = Text(text, size, bold, DColor.Black);
            measured = new DSizeF((float)formatted.WidthIncludingTrailingWhitespace, (float)formatted.Height);
            _sizes[(text, size, bold)] = measured;
        }

        return measured;
    }

    /// <summary>Hình nhỏ đã ghi (ghi một lần cho mỗi khoá), cắt theo <paramref name="size"/> như ảnh bitmap của GDI+.</summary>
    public DrawingGroup Sprite(object key, DSizeF size, Action<IMapCanvas> draw)
    {
        if (_sprites.TryGetValue(key, out var sprite))
        {
            return sprite;
        }

        if (_sprites.Count >= MaxEntries)
        {
            _sprites.Clear();
        }

        sprite = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, Math.Max(1, size.Width), Math.Max(1, size.Height))) };
        using (var context = sprite.Open())
        {
            draw(new WpfMapCanvas(context, this));
        }

        sprite.Freeze();
        _sprites[key] = sprite;
        SpritesRecorded++;
        return sprite;
    }

    private static DoubleCollection Frozen(DoubleCollection values)
    {
        values.Freeze();
        return values;
    }
}

/// <summary>Mặt vẽ WPF trên <see cref="DrawingContext"/> (TB-09). Không giữ <see cref="DrawingContext"/> — nơi mở đóng lại.</summary>
internal sealed class WpfMapCanvas(DrawingContext context, WpfMapCache cache) : IMapCanvas
{
    public DSizeF Measure(string text, double fontSize, bool bold) => cache.Measure(text, fontSize, bold);

    public void DrawLines(ReadOnlySpan<DPointF> points, DColor color, float width, bool dashed)
    {
        if (points.Length >= 2)
        {
            context.DrawGeometry(null, cache.Pen(color, width, dashed), Polyline(points, closed: false));
        }
    }

    public void FillPolygon(ReadOnlySpan<DPointF> points, DColor color)
    {
        if (points.Length >= 3)
        {
            context.DrawGeometry(cache.Brush(color), null, Polyline(points, closed: true));
        }
    }

    public void DrawRectangle(DRectangleF bounds, DColor color, float width, bool dashed) =>
        context.DrawRectangle(null, cache.Pen(color, width, dashed), ToRect(bounds));

    public void FillRectangle(DRectangleF bounds, DColor color) => context.DrawRectangle(cache.Brush(color), null, ToRect(bounds));

    public void DrawEllipse(DRectangleF bounds, DColor color, float width, bool dashed) =>
        context.DrawGeometry(null, cache.Pen(color, width, dashed), Ellipse(bounds));

    public void FillEllipse(DRectangleF bounds, DColor color) => context.DrawGeometry(cache.Brush(color), null, Ellipse(bounds));

    public void DrawArc(DRectangleF bounds, float startAngle, float sweepAngle, DColor color, float width)
    {
        if (ArcGeometry.Arc(ToRect(bounds), startAngle, sweepAngle) is { } arc)
        {
            context.DrawGeometry(null, cache.Pen(color, width, dashed: false), arc);
        }
    }

    public void FillPie(DRectangleF bounds, float startAngle, float sweepAngle, DColor color)
    {
        if (ArcGeometry.Pie(ToRect(bounds), startAngle, sweepAngle) is { } pie)
        {
            context.DrawGeometry(cache.Brush(color), null, pie);
        }
    }

    public void DrawText(string text, DPointF location, double fontSize, bool bold, DColor color) =>
        context.DrawText(cache.Text(text, fontSize, bold, color), new Point(location.X, location.Y));

    public bool DrawCustomIcon(string icon, DRectangleF bounds)
    {
        if (cache.CustomIcon(icon) is not { } image || !(image.Width > 0) || !(image.Height > 0))
        {
            return false;
        }

        var scale = Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
        var (width, height) = (image.Width * scale, image.Height * scale);
        context.DrawImage(image, new Rect(bounds.X + ((bounds.Width - width) / 2), bounds.Y + ((bounds.Height - height) / 2), width, height));
        return true;
    }

    public void DrawCached(object key, DSizeF size, DPointF location, Action<IMapCanvas> draw)
    {
        var sprite = cache.Sprite(key, size, draw);
        // Làm tròn về DIP như GDI+ làm tròn về px: cùng hình thì cùng cách khử răng cưa
        var offset = new TranslateTransform(Math.Round(location.X), Math.Round(location.Y));
        offset.Freeze();
        context.PushTransform(offset);
        context.DrawDrawing(sprite);
        context.Pop();
    }

    internal static Rect ToRect(DRectangleF bounds) => new(bounds.X, bounds.Y, Math.Max(0, bounds.Width), Math.Max(0, bounds.Height));

    private static EllipseGeometry Ellipse(DRectangleF bounds)
    {
        var ellipse = new EllipseGeometry(ToRect(bounds));
        ellipse.Freeze();
        return ellipse;
    }

    private static StreamGeometry Polyline(ReadOnlySpan<DPointF> points, bool closed)
    {
        var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };   // = FillMode.Alternate của GDI+
        using (var stream = geometry.Open())
        {
            stream.BeginFigure(new Point(points[0].X, points[0].Y), isFilled: closed, isClosed: closed);
            for (var i = 1; i < points.Length; i++)
            {
                stream.LineTo(new Point(points[i].X, points[i].Y), isStroked: true, isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        return geometry;
    }
}
