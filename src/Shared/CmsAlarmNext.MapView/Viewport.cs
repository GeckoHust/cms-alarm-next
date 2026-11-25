using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>
/// Khung nhìn: ảnh nền (px) ↔ màn hình (px). Bất biến — mọi thao tác trả khung mới. Ảnh nhỏ hơn khung thì nằm giữa; lớn hơn thì dời được nhưng luôn còn phủ phần lớn khung (không kéo mất
/// bản đồ).
/// </summary>
public sealed record Viewport
{
    private const double MaxZoomScale = 8;
    private const double OverscrollFraction = 0.25;

    private Viewport(SizeF image, SizeF view, double scale, double offsetX, double offsetY)
    {
        Image = image;
        View = view;
        Scale = Math.Clamp(scale, MinScaleOf(image, view), MaxScaleOf(image, view));
        OffsetX = ClampOffset(offsetX, image.Width * Scale, view.Width);
        OffsetY = ClampOffset(offsetY, image.Height * Scale, view.Height);
    }

    public SizeF Image { get; }

    public SizeF View { get; }

    /// <summary>Px màn hình trên một px ảnh.</summary>
    public double Scale { get; }

    /// <summary>Góc trên trái của ảnh trên màn hình.</summary>
    public double OffsetX { get; }

    public double OffsetY { get; }

    public double FitScale => FitScaleOf(Image, View);

    /// <summary>Đang vừa khung (đổi cỡ cửa sổ thì vẫn vừa khung).</summary>
    public bool IsFit => Math.Abs(Scale - FitScale) < FitScale * 1e-9;

    /// <summary>Vùng ảnh trên màn hình.</summary>
    public RectangleF ImageBounds => new((float)OffsetX, (float)OffsetY, (float)(Image.Width * Scale), (float)(Image.Height * Scale));

    /// <param name="image">Kích thước ảnh nền, phải &gt; 0.</param>
    /// <param name="view">Kích thước khung; 0 (cửa sổ thu nhỏ) được coi như 1.</param>
    public static Viewport Fit(SizeF image, SizeF view)
    {
        if (!(image.Width > 0) || !(image.Height > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(image), image, "Kích thước ảnh nền phải lớn hơn 0");
        }

        view = AtLeastOne(view);
        return new Viewport(image, view, FitScaleOf(image, view), 0, 0);
    }

    public PointF ToScreen(MapVec p) => new((float)(OffsetX + (p.X * Image.Width * Scale)), (float)(OffsetY + (p.Y * Image.Height * Scale)));

    /// <summary>Vị trí chuẩn hoá của một điểm màn hình — có thể ngoài 0..1 khi điểm nằm ngoài ảnh.</summary>
    public MapVec ToMap(PointF p) => new((p.X - OffsetX) / (Image.Width * Scale), (p.Y - OffsetY) / (Image.Height * Scale));

    /// <summary>Đổi độ lệch chuẩn hoá sang px màn hình.</summary>
    public SizeF ToScreenOffset(MapVec d) => new((float)(d.X * Image.Width * Scale), (float)(d.Y * Image.Height * Scale));

    /// <summary>Phóng quanh một điểm màn hình: điểm bản đồ dưới con trỏ đứng yên (trừ khi chạm mép hoặc giới hạn).</summary>
    public Viewport ZoomAt(PointF anchor, double factor)
    {
        if (!(factor > 0) || double.IsInfinity(factor))
        {
            return this;
        }

        var scale = Math.Clamp(Scale * factor, MinScaleOf(Image, View), MaxScaleOf(Image, View));
        var ratio = scale / Scale;
        return new Viewport(Image, View, scale, anchor.X - ((anchor.X - OffsetX) * ratio), anchor.Y - ((anchor.Y - OffsetY) * ratio));
    }

    /// <summary>Đặt tỉ lệ, giữ tâm khung.</summary>
    public Viewport ZoomTo(double scale) => ZoomAt(new PointF(View.Width / 2, View.Height / 2), scale / Scale);

    public Viewport Pan(double dx, double dy) => new(Image, View, Scale, OffsetX + dx, OffsetY + dy);

    public Viewport FitToView() => Fit(Image, View);

    /// <summary>Đổi cỡ khung: đang vừa khung thì vẫn vừa khung, không thì giữ điểm ở giữa và tỉ lệ.</summary>
    public Viewport Resize(SizeF view)
    {
        view = AtLeastOne(view);
        return IsFit ? Fit(Image, view) : new Viewport(Image, view, Scale, OffsetX + ((view.Width - View.Width) / 2), OffsetY + ((view.Height - View.Height) / 2));
    }

    /// <summary>Đưa một vị trí vào giữa khung; <paramref name="minScale"/>: phóng tới ít nhất tỉ lệ này (nhảy tới báo động).</summary>
    public Viewport CenterOn(MapVec p, double? minScale = null)
    {
        var scale = Math.Clamp(Math.Max(Scale, minScale ?? 0), MinScaleOf(Image, View), MaxScaleOf(Image, View));
        return new Viewport(Image, View, scale, (View.Width / 2) - (p.X * Image.Width * scale), (View.Height / 2) - (p.Y * Image.Height * scale));
    }

    private static SizeF AtLeastOne(SizeF size) => new(Math.Max(1, size.Width), Math.Max(1, size.Height));

    private static double FitScaleOf(SizeF image, SizeF view) => Math.Min((double)view.Width / image.Width, (double)view.Height / image.Height);

    private static double MinScaleOf(SizeF image, SizeF view) => FitScaleOf(image, view) * 0.5;

    // Ảnh nhỏ: vẫn phóng được gấp 4 lần vừa khung
    private static double MaxScaleOf(SizeF image, SizeF view) => Math.Max(MaxZoomScale, FitScaleOf(image, view) * 4);

    private static double ClampOffset(double offset, double content, double view)
    {
        if (content <= view)
        {
            return (view - content) / 2;
        }

        var margin = view * OverscrollFraction;
        return Math.Clamp(offset, view - content - margin, margin);
    }
}
