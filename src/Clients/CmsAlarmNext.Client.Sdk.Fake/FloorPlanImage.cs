using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace CmsAlarmNext.Client.Sdk.Fake;

/// <summary>
/// Ảnh mặt bằng MẪU dạng PNG tự vẽ (nền sáng, tường tối, lưới mờ) — đủ để thấy ảnh nền khi chạy F5, không cần tệp ảnh hay gói vẽ.
/// Tường chỉ ngang / dọc, toạ độ chuẩn hoá 0…1.
/// </summary>
public static class FloorPlanImage
{
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Một bức tường từ (X1, Y1) tới (X2, Y2), ngang hoặc dọc.</summary>
    public readonly record struct Wall(double X1, double Y1, double X2, double Y2);

    public static byte[] Create(int width, int height, IEnumerable<Wall> walls, int wallThickness = 8)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentNullException.ThrowIfNull(walls);
        var stride = (width * 3) + 1;
        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                // Lưới 50 px mờ trên nền xám sáng
                var grid = x % 50 == 0 || y % 50 == 0;
                Set(pixels, stride, x, y, grid ? (byte)0xD9 : (byte)0xEC, grid ? (byte)0xDE : (byte)0xEF, grid ? (byte)0xE3 : (byte)0xF2);
            }
        }

        foreach (var wall in walls)
        {
            var (x1, x2) = Order(Scale(wall.X1, width), Scale(wall.X2, width));
            var (y1, y2) = Order(Scale(wall.Y1, height), Scale(wall.Y2, height));
            var half = wallThickness / 2;
            for (var y = Math.Max(0, y1 - half); y <= Math.Min(height - 1, y2 + half); y++)
            {
                for (var x = Math.Max(0, x1 - half); x <= Math.Min(width - 1, x2 + half); x++)
                {
                    Set(pixels, stride, x, y, 0x45, 0x4E, 0x5A);
                }
            }
        }

        using var output = new MemoryStream();
        output.Write(Signature);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;   // 8 bit mỗi kênh
        header[9] = 2;   // RGB
        WriteChunk(output, "IHDR", header);
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            {
                zlib.Write(pixels);   // mỗi dòng bắt đầu bằng byte lọc 0 (đã để sẵn)
            }

            WriteChunk(output, "IDAT", compressed.ToArray());
        }

        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void Set(byte[] pixels, int stride, int x, int y, byte r, byte g, byte b)
    {
        var at = (y * stride) + 1 + (x * 3);
        (pixels[at], pixels[at + 1], pixels[at + 2]) = (r, g, b);
    }

    private static int Scale(double value, int size) => (int)Math.Round(Math.Clamp(value, 0, 1) * (size - 1));

    private static (int Low, int High) Order(int a, int b) => a <= b ? (a, b) : (b, a);

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        output.Write(buffer);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        var crc = Crc(Crc(0xFFFFFFFFu, typeBytes), data) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(buffer, crc);
        output.Write(buffer);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
