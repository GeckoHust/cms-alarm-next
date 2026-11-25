using CmsAlarmNext.Core.Maps.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>MAP-01: định dạng và kích thước ảnh đọc từ đầu tệp; tệp giả, tệp cắt, ảnh quá lớn.</summary>
public sealed class ImageHeaderTests
{
    [Fact]
    public void Reads_png_bmp_and_jpeg()
    {
        Assert.Equal(new ImageHeader(MapImageFormat.Png, 4000, 3000), ImageHeader.Read(ImageBytes.Png(4000, 3000)));
        Assert.Equal(new ImageHeader(MapImageFormat.Bmp, 640, 480), ImageHeader.Read(ImageBytes.Bmp(640, 480)));
        Assert.Equal(new ImageHeader(MapImageFormat.Bmp, 640, 480), ImageHeader.Read(ImageBytes.Bmp(640, -480)));   // lưu từ trên xuống
        Assert.Equal(new ImageHeader(MapImageFormat.Bmp, 60000, 2), ImageHeader.Read(ImageBytes.OldBmp(60000, 2)));
        Assert.Equal(new ImageHeader(MapImageFormat.Jpeg, 1920, 1080), ImageHeader.Read(ImageBytes.Jpeg(1920, 1080)));
    }

    [Theory]
    [InlineData(0xC0)]
    [InlineData(0xC1)]
    [InlineData(0xC2)]   // JPEG tiến dần
    [InlineData(0xCF)]
    public void Every_jpeg_frame_type_is_read(byte marker) =>
        Assert.Equal(new ImageHeader(MapImageFormat.Jpeg, 800, 600), ImageHeader.Read(ImageBytes.Jpeg(800, 600, marker)));

    [Theory]
    [InlineData(0xC4)]   // bảng Huffman, không phải khung ảnh
    [InlineData(0xC8)]
    [InlineData(0xCC)]
    public void Markers_between_frame_types_are_not_frames(byte marker)
    {
        var data = ImageBytes.Jpeg(800, 600, 0xC0, ImageBytes.Segment(marker, 12));
        Assert.Equal(new ImageHeader(MapImageFormat.Jpeg, 800, 600), ImageHeader.Read(data));
        Assert.Null(ImageHeader.Read(ImageBytes.Jpeg(800, 600, marker)));
    }

    [Fact]
    public void Jpeg_frame_after_large_metadata_and_fill_bytes_is_found()
    {
        byte[] before = [.. ImageBytes.Segment(0xE0, 14), .. ImageBytes.Segment(0xE1, 40_000), 0xFF, 0x01, 0xFF, 0xD0, 0xFF];   // byte đệm 0xFF trước dấu khung
        Assert.Equal(new ImageHeader(MapImageFormat.Jpeg, 640, 360), ImageHeader.Read(ImageBytes.Jpeg(640, 360, 0xC0, before)));
    }

    [Fact]
    public void Size_hidden_in_a_thumbnail_is_not_used()
    {
        // EXIF mang ảnh nhỏ có khung riêng: phải nhảy qua cả đoạn, không dò byte
        var thumbnail = ImageBytes.Jpeg(160, 120);
        byte[] exif = [0xFF, 0xE1, 0, (byte)(thumbnail.Length + 2), .. thumbnail];
        Assert.Equal(new ImageHeader(MapImageFormat.Jpeg, 4000, 3000), ImageHeader.Read(ImageBytes.Jpeg(4000, 3000, 0xC0, exif)));
    }

    [Fact]
    public void Broken_or_foreign_files_are_rejected()
    {
        Assert.Null(ImageHeader.Read([]));
        Assert.Null(ImageHeader.Read("GIF89a"u8));
        Assert.Null(ImageHeader.Read("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8));
        Assert.Null(ImageHeader.Read(new byte[100]));
        Assert.Null(ImageHeader.Read(ImageBytes.Png(0, 10)));
        Assert.Null(ImageHeader.Read(ImageBytes.Png(10, -1)));
        Assert.Null(ImageHeader.Read(ImageBytes.Bmp(10, int.MinValue)));
        Assert.Null(ImageHeader.Read(ImageBytes.Bmp(-10, 10)));
        Assert.Null(ImageHeader.Read(ImageBytes.Jpeg(0, 10)));
        Assert.Null(ImageHeader.Read(ImageBytes.Jpeg(10, 0)));   // cao = 0: kích thước nằm sau ảnh, không hỗ trợ
        Assert.Null(ImageHeader.Read([0xFF, 0xD8, 0xFF, 0xD9]));
        Assert.Null(ImageHeader.Read(ImageBytes.Jpeg(10, 10, 0xC0, ImageBytes.Segment(0xDA, 6))));   // khung ảnh phải đứng trước dữ liệu nén
        Assert.Null(ImageHeader.Read([0xFF, 0xD8, 0x12, 0x34, 0x56, 0x78]));
        Assert.Null(ImageHeader.Read([0xFF, 0xD8, 0xFF, 0xE0, 0, 1, 0xFF, 0xC0]));   // độ dài đoạn < 2 ⇒ không được đứng yên một chỗ
        var bmp = ImageBytes.Bmp(10, 10);
        bmp[14] = 20;   // cỡ phần đầu lạ
        Assert.Null(ImageHeader.Read(bmp));
        var png = ImageBytes.Png(10, 10);
        png[12] = (byte)'X';   // khối đầu không phải IHDR
        Assert.Null(ImageHeader.Read(png));
    }

    [Fact]
    public void Truncation_at_any_byte_never_throws()
    {
        byte[][] files =
        [
            ImageBytes.Png(10, 10),
            ImageBytes.Bmp(10, 10),
            ImageBytes.OldBmp(10, 10),
            ImageBytes.Jpeg(10, 10, 0xC0, [.. ImageBytes.Segment(0xE0, 14), .. ImageBytes.Segment(0xE1, 300)]),
        ];
        foreach (var file in files)
        {
            for (var length = 0; length < file.Length; length++)
            {
                _ = ImageHeader.Read(file.AsSpan(0, length));
            }
        }

        Assert.Null(ImageHeader.Read(ImageBytes.Png(10, 10).AsSpan(0, 23)));
        Assert.Null(ImageHeader.Read(ImageBytes.Bmp(10, 10).AsSpan(0, 25)));
        var jpeg = ImageBytes.Jpeg(10, 10);
        Assert.Null(ImageHeader.Read(jpeg.AsSpan(0, 10)));   // thiếu byte cuối của chiều rộng
        Assert.NotNull(ImageHeader.Read(jpeg.AsSpan(0, 11)));
    }

    [Fact]
    public void Background_limits_are_checked_by_bytes_then_format_then_pixels()
    {
        Assert.Equal(MapIssue.ImageUnsupported, MapRules.CheckImage([], out _)?.Issue);
        Assert.Equal(MapIssue.ImageUnsupported, MapRules.CheckImage("GIF89a"u8, out _)?.Issue);
        Assert.Equal(new MapProblem(MapIssue.ImageTooLarge, MapField.Image), MapRules.CheckImage(new byte[MapImageInfo.MaxBytes + 1], out _));
        Assert.Equal(MapIssue.ImageTooManyPixels, MapRules.CheckImage(ImageBytes.Png(8000, 5001), out _)?.Issue);
        Assert.Equal(MapIssue.ImageTooManyPixels, MapRules.CheckImage(ImageBytes.Png(int.MaxValue, int.MaxValue), out _)?.Issue);   // tích không tràn số

        Assert.Null(MapRules.CheckImage(ImageBytes.Png(8000, 5000), out var header));
        Assert.Equal(new ImageHeader(MapImageFormat.Png, 8000, 5000), header);
        var full = new byte[MapImageInfo.MaxBytes];
        ImageBytes.Png(10, 10).CopyTo(full, 0);
        Assert.Null(MapRules.CheckImage(full, out _));   // đúng 20 MB vẫn nhận
    }

    [Fact]
    public void Custom_icon_must_be_a_small_png_and_compares_by_content()
    {
        var icon = MapIconImage.TryCreate(ImageBytes.Png(128, 128));
        Assert.Equal((128, 128), (icon!.Width, icon.Height));
        Assert.Equal(icon, MapIconImage.TryCreate(ImageBytes.Png(128, 128)));
        Assert.NotEqual(icon, MapIconImage.TryCreate(ImageBytes.Png(128, 128, seed: 1)));
        Assert.Null(MapIconImage.TryCreate(ImageBytes.Png(129, 10)));
        Assert.Null(MapIconImage.TryCreate(ImageBytes.Png(10, 129)));
        Assert.Null(MapIconImage.TryCreate(ImageBytes.Jpeg(16, 16)));
        Assert.Null(MapIconImage.TryCreate(default));
        var big = new byte[MapIconImage.MaxBytes + 1];
        ImageBytes.Png(16, 16).CopyTo(big, 0);
        Assert.Null(MapIconImage.TryCreate(big));

        var source = ImageBytes.Png(16, 16);
        var copy = MapIconImage.TryCreate(source)!;
        source[39] = 9;   // nơi gọi sửa mảng sau khi gửi
        Assert.Equal(0, copy.Data.Span[39]);
    }
}
