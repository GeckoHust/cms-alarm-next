using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>
/// Ảnh nền đã giải mã, kèm hai mức nhỏ (1/2, 1/4). Giải mã và dựng mức nhỏ xong ở luồng nền rồi mới đưa cho giao diện — <see cref="Bitmap"/> GDI+ không dùng được từ hai luồng cùng lúc.
/// Đang kéo thì vẽ nhanh, dừng tay thì vẽ mịn từ mức nhỏ gần nhất (đo ở phiếu MAP-03).
/// </summary>
internal sealed class MapBackground : IDisposable
{
    private const int ExifOrientation = 0x0112;

    private readonly Bitmap _full;
    private readonly Bitmap _half;
    private readonly Bitmap _quarter;
    private readonly ImageAttributes _edges;

    private MapBackground(Bitmap full)
    {
        _full = full;
        _half = Shrink(full);
        _quarter = Shrink(_half);
        // Mép ảnh: lặp gương thay vì trộn với trong suốt (viền tối quanh ảnh)
        _edges = new ImageAttributes();
        _edges.SetWrapMode(WrapMode.TileFlipXY);
    }

    /// <summary>Kích thước ảnh sau khi xoay theo hướng chụp — kích thước chuẩn hoá vị trí của các mục.</summary>
    public SizeF Size => _full.Size;

    /// <summary>Giải mã ở luồng nền.</summary>
    /// <exception cref="InvalidDataException">Không giải mã được, hoặc quá lớn.</exception>
    public static Task<MapBackground> LoadAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) => Task.Run(() => Load(data, cancellationToken), cancellationToken);

    /// <exception cref="InvalidDataException">Không giải mã được, hoặc quá lớn.</exception>
    public static MapBackground Load(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        try
        {
            using var stream = new MemoryStream(data.ToArray(), writable: false);
            using var source = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            if ((long)source.Width * source.Height > MapImageInfo.MaxPixels)
            {
                throw new InvalidDataException($"Ảnh nền {source.Width} × {source.Height} vượt giới hạn");
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (Rotation(source) is var rotation and not RotateFlipType.RotateNoneFlipNone)
            {
                source.RotateFlip(rotation);
            }

            var full = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
            try
            {
                using (var graphics = Graphics.FromImage(full))
                {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    graphics.DrawImage(source, new Rectangle(0, 0, full.Width, full.Height));
                }

                cancellationToken.ThrowIfCancellationRequested();
                return new MapBackground(full);
            }
            catch
            {
                full.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException)
        {
            // GDI+ báo ảnh hỏng bằng ArgumentException, có khi bằng OutOfMemoryException
            throw new InvalidDataException("Ảnh nền không giải mã được", ex);
        }
    }

    /// <param name="fast">Đang kéo / phóng: vẽ nhanh, chưa cần mịn.</param>
    public void Draw(Graphics graphics, Viewport viewport, bool fast)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(viewport);
        var bounds = viewport.ImageBounds;
        var visible = RectangleF.Intersect(bounds, new RectangleF(PointF.Empty, viewport.View));
        if (visible.Width <= 0 || visible.Height <= 0)
        {
            return;
        }

        var level = viewport.Scale <= 0.25 ? _quarter : viewport.Scale <= 0.5 ? _half : _full;
        // Chỉ co phần đang thấy; nới một chút để phép nội suy ở mép khung lấy đúng điểm bên cạnh
        visible = RectangleF.Intersect(bounds, RectangleF.Inflate(visible, 4, 4));
        var (scaleX, scaleY) = (level.Width / bounds.Width, level.Height / bounds.Height);
        var source = new RectangleF((visible.X - bounds.X) * scaleX, (visible.Y - bounds.Y) * scaleY, visible.Width * scaleX, visible.Height * scaleY);
        var saved = graphics.Save();
        graphics.CompositingMode = CompositingMode.SourceOver;
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.InterpolationMode = fast ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        PointF[] target = [visible.Location, new PointF(visible.Right, visible.Top), new PointF(visible.Left, visible.Bottom)];
        graphics.DrawImage(level, target, source, GraphicsUnit.Pixel, fast ? null : _edges);
        graphics.Restore(saved);
    }

    public void Dispose()
    {
        _full.Dispose();
        _half.Dispose();
        _quarter.Dispose();
        _edges.Dispose();
    }

    private static Bitmap Shrink(Bitmap source)
    {
        var target = new Bitmap(Math.Max(1, source.Width / 2), Math.Max(1, source.Height / 2), PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(target);
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(source, new Rectangle(0, 0, target.Width, target.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
        return target;
    }

    // Ảnh chụp điện thoại lưu nằm ngang kèm hướng xoay; GDI+ không tự xoay
    private static RotateFlipType Rotation(Image image)
    {
        if (!image.PropertyIdList.Contains(ExifOrientation) || image.GetPropertyItem(ExifOrientation) is not { Value.Length: >= 2 } item)
        {
            return RotateFlipType.RotateNoneFlipNone;
        }

        return item.Value[0] switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.RotateNoneFlipY,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone,
        };
    }
}
