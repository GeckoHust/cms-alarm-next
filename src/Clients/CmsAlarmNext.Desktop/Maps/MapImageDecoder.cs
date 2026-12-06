using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>
/// Giải mã ảnh nền bản đồ cho client WPF (TB-09): xoay theo hướng chụp EXIF như Server UI (ảnh chụp điện thoại lưu nằm ngang kèm hướng xoay — WPF không tự xoay),
/// giới hạn số điểm ảnh như lõi. Ảnh trả về đã <c>Freeze</c>: giải mã ở luồng nền rồi đưa cho giao diện được.
/// </summary>
internal static class MapImageDecoder
{
    /// <summary>Cùng giới hạn với lõi (<c>MapDraft.MaxPixels</c>) — client chỉ đi qua API nên không tham chiếu Core.</summary>
    public const long MaxPixels = 40_000_000;

    private const string JpegOrientationQuery = "/app1/ifd/{ushort=274}";
    private const string TiffOrientationQuery = "/ifd/{ushort=274}";

    /// <summary>Giải mã ở luồng nền.</summary>
    /// <exception cref="InvalidDataException">Không giải mã được, hoặc quá lớn.</exception>
    public static Task<BitmapSource> DecodeAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) =>
        Task.Run(() => Decode(data, cancellationToken), cancellationToken);

    /// <exception cref="InvalidDataException">Không giải mã được, hoặc quá lớn.</exception>
    public static BitmapSource Decode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        try
        {
            using var stream = new MemoryStream(data.ToArray(), writable: false);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                throw new InvalidDataException("Ảnh nền không có khung hình");
            }

            var frame = decoder.Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > MaxPixels)
            {
                throw new InvalidDataException($"Ảnh nền {frame.PixelWidth} × {frame.PixelHeight} vượt giới hạn");
            }

            cancellationToken.ThrowIfCancellationRequested();
            BitmapSource result = OrientationTransform(ReadOrientation(frame)) is { } transform ? new TransformedBitmap(frame, transform) : frame;
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or OverflowException or InvalidOperationException
            or System.Runtime.InteropServices.COMException)
        {
            throw new InvalidDataException("Ảnh nền không giải mã được", ex);
        }
    }

    /// <summary>Hướng chụp EXIF (1–8); không có / không đọc được ⇒ 1 (giữ nguyên).</summary>
    internal static int ReadOrientation(BitmapFrame frame)
    {
        if (frame.Metadata is not BitmapMetadata metadata)
        {
            return 1;
        }

        foreach (var query in new[] { JpegOrientationQuery, TiffOrientationQuery })
        {
            try
            {
                if (metadata.ContainsQuery(query) && metadata.GetQuery(query) is ushort value)
                {
                    return value;
                }
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                // Định dạng không có khối này (PNG, BMP)
            }
        }

        return 1;
    }

    /// <summary>
    /// Phép biến đổi đưa ảnh về đúng chiều, cùng bảng với <c>RotateFlipType</c> của Server UI (xoay theo chiều kim đồng hồ rồi lật ngang); null = giữ nguyên.
    /// <see cref="TransformedBitmap"/> tự dời ảnh về gốc toạ độ.
    /// </summary>
    internal static Transform? OrientationTransform(int orientation)
    {
        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => Group(new RotateTransform(90), new ScaleTransform(-1, 1)),
            6 => new RotateTransform(90),
            7 => Group(new RotateTransform(270), new ScaleTransform(-1, 1)),
            8 => new RotateTransform(270),
            _ => null,
        };
        transform?.Freeze();
        return transform;
    }

    private static TransformGroup Group(params Transform[] children)
    {
        var group = new TransformGroup();
        foreach (var child in children)
        {
            group.Children.Add(child);
        }

        return group;
    }
}
