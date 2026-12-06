using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CmsAlarmNext.Desktop.Maps;
using CmsAlarmNext.MapView;
using DColor = System.Drawing.Color;
using DPointF = System.Drawing.PointF;
using DRectangleF = System.Drawing.RectangleF;
using DSizeF = System.Drawing.SizeF;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>TB-09: mặt vẽ WPF cho bộ vẽ dùng chung — vẽ thử bằng RenderTargetBitmap.</summary>
public sealed class WpfMapCanvasTests
{
    private static readonly DColor Paint = DColor.FromArgb(255, 0, 200, 255);

    [Fact]
    public void Shapes_land_where_gdi_would_put_them() => Sta.Run(() =>
    {
        var pixels = Drawn.With(200, 100, c =>
        {
            c.FillRectangle(new DRectangleF(10, 10, 20, 20), Paint);
            c.FillEllipse(new DRectangleF(50, 10, 20, 20), Paint);
            c.FillPolygon([new DPointF(100, 10), new DPointF(120, 10), new DPointF(110, 30)], Paint);
            c.DrawRectangle(new DRectangleF(140, 10, 40, 40), Paint, 2, false);
        });
        Assert.Equal(Paint.B, pixels.At(20, 20).B);
        Assert.Equal(Paint.B, pixels.At(60, 20).B);
        Assert.Equal(0, pixels.At(51, 11).B);           // góc ngoài hình tròn
        Assert.Equal(Paint.B, pixels.At(110, 15).B);
        Assert.Equal(0, pixels.At(160, 30).B);          // khung không tô
        Assert.Equal(Paint.B, pixels.At(140, 30).B);
    });

    [Fact]
    public void Arc_and_pie_go_clockwise_from_the_right_like_gdi() => Sta.Run(() =>
    {
        // Quạt 0 → 90°: góc dưới phải của hình tròn; cung 180 → 270°: góc trên trái
        var pixels = Drawn.With(220, 100, c =>
        {
            c.FillPie(new DRectangleF(0, 0, 100, 100), 0, 90, Paint);
            c.DrawArc(new DRectangleF(110, 0, 100, 100), 180, 90, Paint, 4);
        });
        Assert.Equal(Paint.B, pixels.At(70, 70).B);
        Assert.Equal(0, pixels.At(30, 30).B);
        Assert.Equal(0, pixels.At(70, 30).B);
        var upperLeft = ArcGeometry.PointAt(new Rect(110, 0, 100, 100), 225);
        var lowerRight = ArcGeometry.PointAt(new Rect(110, 0, 100, 100), 45);
        Assert.Equal(Paint.B, pixels.At((int)upperLeft.X, (int)upperLeft.Y).B);
        Assert.Equal(0, pixels.At((int)lowerRight.X, (int)lowerRight.Y).B);
    });

    [Fact]
    public void Dashed_lines_have_gaps_and_solid_ones_do_not() => Sta.Run(() =>
    {
        var pixels = Drawn.With(200, 40, c =>
        {
            c.DrawLines([new DPointF(10, 10), new DPointF(190, 10)], Paint, 3, dashed: true);
            c.DrawLines([new DPointF(10, 30), new DPointF(190, 30)], Paint, 3, dashed: false);
        });
        int Lit(int y) => Enumerable.Range(20, 160).Count(x => pixels.At(x, y).B > 128);
        Assert.Equal(160, Lit(30));
        Assert.InRange(Lit(10), 60, 120);   // gạch 2,2 / khoảng 1,6 × độ dày
    });

    [Fact]
    public void Text_is_measured_in_points_and_drawn_at_its_top_left() => Sta.Run(() =>
    {
        var cache = new WpfMapCache();
        var size = cache.Measure("Cửa chính", 9, bold: false);
        var bold = cache.Measure("Cửa chính", 9, bold: true);
        Assert.InRange(size.Height, 13, 18);   // một dòng Segoe UI 9 pt = 12 DIP
        Assert.True(bold.Width > size.Width);
        Assert.True(cache.Measure("ab ", 9, false).Width > cache.Measure("ab", 9, false).Width);   // tính khoảng trắng cuối như GDI+
        var pixels = Drawn.With(120, 40, c => c.DrawText("Cửa chính", new DPointF(10, 10), 9, false, DColor.White), cache);
        Assert.True(pixels.Count(new Int32Rect(10, 10, (int)size.Width, (int)size.Height), DColor.White, 60) > 10);
        Assert.Equal(0, pixels.Count(new Int32Rect(0, 0, 120, 9), DColor.White, 60));
    });

    [Fact]
    public void Cached_sprites_are_recorded_once_and_clipped_to_their_size() => Sta.Run(() =>
    {
        var cache = new WpfMapCache();
        var draws = 0;
        void Sprite(IMapCanvas canvas) => canvas.FillRectangle(new DRectangleF(0, 0, 40, 40), Paint);   // vẽ tràn: phải bị cắt còn 10 × 10
        var pixels = Drawn.With(100, 60, c =>
        {
            c.DrawCached("a", new DSizeF(10, 10), new DPointF(10.4f, 10.4f), x => { draws++; Sprite(x); });
            c.DrawCached("a", new DSizeF(10, 10), new DPointF(50, 10), x => { draws++; Sprite(x); });
        }, cache);
        Assert.Equal((1, 1, 1), (draws, cache.SpritesRecorded, cache.SpriteCount));
        Assert.Equal(Paint.B, pixels.At(15, 15).B);
        Assert.Equal(Paint.B, pixels.At(55, 15).B);
        Assert.Equal(0, pixels.At(25, 25).B);

        cache.SetPixelsPerDip(1.5);
        Assert.Equal(0, cache.SpriteCount);   // đổi DPI ⇒ ghi lại
    });

    [Fact]
    public void Custom_icons_keep_their_aspect_and_unknown_ones_fall_back() => Sta.Run(() =>
    {
        var cache = new WpfMapCache();
        var magenta = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 255, 0, 255, 255, 255, 0, 255, 255 }, 8);
        magenta.Freeze();
        cache.SetCustomIcons(new Dictionary<string, ImageSource> { ["custom:1"] = magenta });
        bool? known = null, unknown = null;
        var pixels = Drawn.With(60, 60, c =>
        {
            known = c.DrawCustomIcon("custom:1", new DRectangleF(10, 10, 40, 40));
            unknown = c.DrawCustomIcon("custom:2", new DRectangleF(10, 10, 40, 40));
        }, cache);
        Assert.Equal((true, false), (known, unknown));
        Assert.Equal(255, pixels.At(30, 30).R);   // ảnh 2:1 đặt giữa: cao 20, từ y = 20 tới 40
        Assert.Equal(0, pixels.At(30, 15).R);
    });

    [Fact]
    public void Pens_and_brushes_are_frozen_and_shared() => Sta.Run(() =>
    {
        var cache = new WpfMapCache();
        Assert.Same(cache.Pen(Paint, 2, true), cache.Pen(Paint, 2, true));
        Assert.NotSame(cache.Pen(Paint, 2, true), cache.Pen(Paint, 2, false));
        Assert.True(cache.Pen(Paint, 2, true).IsFrozen && cache.Brush(Paint).IsFrozen);
        Assert.Equal(PenLineCap.Round, cache.Pen(Paint, 2, false).StartLineCap);
        Assert.Equal(PenLineJoin.Round, cache.Pen(Paint, 2, false).LineJoin);
    });
}
