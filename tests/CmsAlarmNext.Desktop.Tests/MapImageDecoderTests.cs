using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CmsAlarmNext.Desktop.Maps;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>TB-09: ảnh nền xoay theo hướng chụp EXIF như Server UI; ảnh hỏng báo rõ.</summary>
public sealed class MapImageDecoderTests
{
    // Bốn góc của ảnh gốc 80 × 40: trên trái đỏ, trên phải xanh dương, dưới trái xanh lá, dưới phải trắng
    private static readonly Color Red = Colors.Red;
    private static readonly Color Blue = Colors.Blue;
    private static readonly Color Green = Color.FromRgb(0, 255, 0);
    private static readonly Color White = Colors.White;

    [Theory]
    [InlineData(1, 80, 40, "RBGW")]
    [InlineData(2, 80, 40, "BRWG")]   // lật ngang
    [InlineData(3, 80, 40, "WGBR")]   // xoay 180°
    [InlineData(4, 80, 40, "GWRB")]   // lật dọc
    [InlineData(5, 40, 80, "RGBW")]   // đối xứng qua đường chéo chính
    [InlineData(6, 40, 80, "GRWB")]   // xoay 90° theo chiều kim đồng hồ
    [InlineData(7, 40, 80, "WBGR")]   // đối xứng qua đường chéo phụ
    [InlineData(8, 40, 80, "BWRG")]   // xoay 270°
    public void Exif_orientation_turns_the_picture_upright(int orientation, int width, int height, string corners) => Sta.Run(() =>
    {
        var image = MapImageDecoder.Decode(Jpeg(orientation));
        Assert.True(image.IsFrozen);
        Assert.Equal((width, height), (image.PixelWidth, image.PixelHeight));
        var pixels = new Pixels(image);
        var (left, right, top, bottom) = (width / 4, width * 3 / 4, height / 4, height * 3 / 4);
        var actual = new[] { pixels.At(left, top), pixels.At(right, top), pixels.At(left, bottom), pixels.At(right, bottom) };
        Assert.Equal(corners, string.Concat(actual.Select(Name)));
    });

    [Fact]
    public void Pictures_without_exif_keep_their_size_and_broken_bytes_are_reported() => Sta.Run(() =>
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(Quadrants()));
        using var stream = new MemoryStream();
        png.Save(stream);
        var image = MapImageDecoder.Decode(stream.ToArray());
        Assert.Equal((80, 40), (image.PixelWidth, image.PixelHeight));
        Assert.Equal("R", Name(new Pixels(image).At(10, 10)).ToString());

        Assert.Throws<InvalidDataException>(() => MapImageDecoder.Decode(new byte[] { 1, 2, 3, 4, 5 }));
        Assert.Throws<InvalidDataException>(() => MapImageDecoder.Decode(Jpeg(1).AsSpan(0, 200).ToArray()));
        Assert.Null(MapImageDecoder.OrientationTransform(1));
        Assert.Null(MapImageDecoder.OrientationTransform(9));
    });

    private static byte[] Jpeg(int orientation)
    {
        var metadata = new BitmapMetadata("jpg");
        metadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)orientation);
        var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
        encoder.Frames.Add(BitmapFrame.Create(Quadrants(), null, metadata, null));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource Quadrants()
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(Red), null, new Rect(0, 0, 40, 20));
            context.DrawRectangle(new SolidColorBrush(Blue), null, new Rect(40, 0, 40, 20));
            context.DrawRectangle(new SolidColorBrush(Green), null, new Rect(0, 20, 40, 20));
            context.DrawRectangle(new SolidColorBrush(White), null, new Rect(40, 20, 40, 20));
        }

        var bitmap = new RenderTargetBitmap(80, 40, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);
    }

    private static char Name(Color c) => (c.R > 160, c.G > 160, c.B > 160) switch
    {
        (true, false, false) => 'R',
        (false, false, true) => 'B',
        (false, true, false) => 'G',
        (true, true, true) => 'W',
        _ => '?',
    };
}
