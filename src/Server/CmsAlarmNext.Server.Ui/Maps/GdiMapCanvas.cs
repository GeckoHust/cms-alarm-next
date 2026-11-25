using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>
/// Thứ dùng lại giữa các lần vẽ: phông, cỡ chữ đã đo, hình nhỏ đã vẽ sẵn (biểu tượng, nhãn), ảnh icon tự thêm. Một bản cho mỗi control, chỉ dùng trên luồng giao diện.
/// </summary>
internal sealed class GdiMapCache : IDisposable
{
    // Đầy thì bỏ hết vẽ lại: 2 000 nhãn + biểu tượng hai pha vẫn vừa
    private const int MaxSprites = 6000;
    private const string FontFamily = "Segoe UI";
    private const float PointsPerInch = 72;

    private readonly Dictionary<(double Size, bool Bold), Font> _fonts = [];
    private readonly Dictionary<(string Text, double Size, bool Bold), SizeF> _sizes = [];
    private readonly Dictionary<object, Bitmap> _sprites = [];
    private readonly Dictionary<string, Bitmap> _customIcons = new(StringComparer.Ordinal);
    private readonly Bitmap _measureSurface = new(1, 1, PixelFormat.Format32bppPArgb);
    private readonly Graphics _measure;
    private readonly StringFormat _format;

    public GdiMapCache(float dpi)
    {
        Dpi = dpi;
        _measure = Graphics.FromImage(_measureSurface);
        _measure.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        // Không có lề thừa của GDI+ (mặc định thêm khoảng 1/6 em mỗi bên)
        _format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces };
    }

    public float Dpi { get; private set; }

    public int SpriteCount => _sprites.Count;

    public StringFormat Format => _format;

    /// <summary>Đổi DPI: bỏ mọi thứ đã vẽ theo DPI cũ (giữ ảnh icon tự thêm).</summary>
    public void SetDpi(float dpi)
    {
        if (dpi != Dpi)
        {
            Dpi = dpi;
            ClearSprites();
            _sizes.Clear();
            DisposeAll(_fonts);
        }
    }

    /// <summary>Thay toàn bộ ảnh icon tự thêm. Ảnh thuộc bộ nhớ này từ đây.</summary>
    public void SetCustomIcons(IReadOnlyDictionary<string, Bitmap> icons)
    {
        ArgumentNullException.ThrowIfNull(icons);
        DisposeAll(_customIcons);
        foreach (var (key, image) in icons)
        {
            _customIcons[key] = image;
        }

        ClearSprites();
    }

    public Bitmap? CustomIcon(string icon) => _customIcons.GetValueOrDefault(icon);

    public Font FontOf(double size, bool bold)
    {
        if (!_fonts.TryGetValue((size, bold), out var font))
        {
            // Cỡ theo px: không phụ thuộc độ phân giải của mặt vẽ (màn hình, ảnh đệm)
            font = new Font(FontFamily, (float)(size * Dpi / PointsPerInch), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            _fonts[(size, bold)] = font;
        }

        return font;
    }

    public SizeF Measure(string text, double size, bool bold)
    {
        if (!_sizes.TryGetValue((text, size, bold), out var measured))
        {
            if (_sizes.Count > MaxSprites)
            {
                _sizes.Clear();
            }

            measured = _measure.MeasureString(text, FontOf(size, bold), PointF.Empty, _format);
            _sizes[(text, size, bold)] = measured;
        }

        return measured;
    }

    public Bitmap Sprite(object key, SizeF size, float targetDpi, Action<IMapCanvas> draw)
    {
        if (_sprites.TryGetValue(key, out var sprite))
        {
            return sprite;
        }

        if (_sprites.Count >= MaxSprites)
        {
            ClearSprites();
        }

        sprite = new Bitmap(Math.Max(1, (int)Math.Ceiling(size.Width)), Math.Max(1, (int)Math.Ceiling(size.Height)), PixelFormat.Format32bppPArgb);
        try
        {
            // DrawImageUnscaled vẽ theo kích thước vật lý: cùng độ phân giải với mặt đích thì mới đúng 1:1
            sprite.SetResolution(targetDpi, targetDpi);
            using var graphics = Graphics.FromImage(sprite);
            draw(new GdiMapCanvas(graphics, this));
        }
        catch
        {
            sprite.Dispose();
            throw;
        }

        _sprites[key] = sprite;
        return sprite;
    }

    public void Dispose()
    {
        ClearSprites();
        DisposeAll(_fonts);
        DisposeAll(_customIcons);
        _measure.Dispose();
        _measureSurface.Dispose();
        _format.Dispose();
    }

    private void ClearSprites() => DisposeAll(_sprites);

    private static void DisposeAll<TKey, TValue>(Dictionary<TKey, TValue> items)
        where TKey : notnull
        where TValue : IDisposable
    {
        foreach (var item in items.Values)
        {
            item.Dispose();
        }

        items.Clear();
    }
}

/// <summary>Mặt vẽ GDI+ (MAP-03). Không giữ <see cref="Graphics"/> — nơi tạo giải phóng.</summary>
internal sealed class GdiMapCanvas : IMapCanvas
{
    private static readonly float[] DashPattern = [2.2f, 1.6f];

    private readonly Graphics _graphics;
    private readonly GdiMapCache _cache;
    private bool _copying;

    public GdiMapCanvas(Graphics graphics, GdiMapCache cache)
    {
        _graphics = graphics;
        _cache = cache;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
    }

    public SizeF Measure(string text, double fontSize, bool bold) => _cache.Measure(text, fontSize, bold);

    public void DrawLines(ReadOnlySpan<PointF> points, Color color, float width, bool dashed)
    {
        if (points.Length >= 2)
        {
            using var pen = NewPen(color, width, dashed);
            Shapes().DrawLines(pen, points);
        }
    }

    public void FillPolygon(ReadOnlySpan<PointF> points, Color color)
    {
        if (points.Length >= 3)
        {
            using var brush = new SolidBrush(color);
            Shapes().FillPolygon(brush, points);
        }
    }

    public void DrawRectangle(RectangleF bounds, Color color, float width, bool dashed)
    {
        using var pen = NewPen(color, width, dashed);
        Shapes().DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    public void FillRectangle(RectangleF bounds, Color color)
    {
        using var brush = new SolidBrush(color);
        Shapes().FillRectangle(brush, bounds);
    }

    public void DrawEllipse(RectangleF bounds, Color color, float width, bool dashed)
    {
        using var pen = NewPen(color, width, dashed);
        Shapes().DrawEllipse(pen, bounds);
    }

    public void FillEllipse(RectangleF bounds, Color color)
    {
        using var brush = new SolidBrush(color);
        Shapes().FillEllipse(brush, bounds);
    }

    public void DrawArc(RectangleF bounds, float startAngle, float sweepAngle, Color color, float width)
    {
        using var pen = NewPen(color, width, dashed: false);
        Shapes().DrawArc(pen, bounds, startAngle, sweepAngle);
    }

    public void FillPie(RectangleF bounds, float startAngle, float sweepAngle, Color color)
    {
        using var brush = new SolidBrush(color);
        Shapes().FillPie(brush, bounds.X, bounds.Y, bounds.Width, bounds.Height, startAngle, sweepAngle);
    }

    public void DrawText(string text, PointF location, double fontSize, bool bold, Color color)
    {
        using var brush = new SolidBrush(color);
        Shapes().DrawString(text, _cache.FontOf(fontSize, bold), brush, location, _cache.Format);
    }

    public bool DrawCustomIcon(string icon, RectangleF bounds)
    {
        if (_cache.CustomIcon(icon) is not { } image)
        {
            return false;
        }

        var scale = Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
        var (width, height) = (image.Width * scale, image.Height * scale);
        var previous = _graphics.InterpolationMode;
        _graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Shapes().DrawImage(image, new RectangleF(bounds.X + ((bounds.Width - width) / 2), bounds.Y + ((bounds.Height - height) / 2), width, height));
        _graphics.InterpolationMode = previous;
        return true;
    }

    public void DrawCached(object key, SizeF size, PointF location, Action<IMapCanvas> draw)
    {
        var sprite = _cache.Sprite(key, size, _graphics.DpiX, draw);
        if (!_copying)
        {
            // Chép 1:1 không cần khử răng cưa — nhanh hơn khoảng 40 % với hàng nghìn hình nhỏ
            _copying = true;
            _graphics.SmoothingMode = SmoothingMode.None;
            _graphics.PixelOffsetMode = PixelOffsetMode.None;
        }

        _graphics.DrawImageUnscaled(sprite, (int)Math.Round(location.X), (int)Math.Round(location.Y));
    }

    private Graphics Shapes()
    {
        if (_copying)
        {
            _copying = false;
            _graphics.SmoothingMode = SmoothingMode.AntiAlias;
            _graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        return _graphics;
    }

    private static Pen NewPen(Color color, float width, bool dashed)
    {
        var pen = new Pen(color, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (dashed)
        {
            pen.DashPattern = DashPattern;
        }

        return pen;
    }
}
