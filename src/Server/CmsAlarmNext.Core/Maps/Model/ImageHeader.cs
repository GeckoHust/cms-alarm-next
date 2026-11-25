using System.Buffers.Binary;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>
/// Định dạng và kích thước đọc từ <b>đầu tệp</b> (không theo đuôi tệp, không giải mã ảnh). Dùng để chặn tệp giả và ảnh quá lớn trước khi lưu; ảnh có giải mã được hay không do giao
/// diện thử trước khi gửi.
/// </summary>
public readonly record struct ImageHeader(MapImageFormat Format, int Width, int Height)
{
    public long Pixels => (long)Width * Height;

    /// <summary>null = không phải PNG / JPEG / BMP, đầu tệp bị cắt, hoặc kích thước không hợp lệ.</summary>
    public static ImageHeader? Read(ReadOnlySpan<byte> data)
    {
        var header = ReadPng(data) ?? ReadBmp(data) ?? ReadJpeg(data);
        return header is { Width: > 0, Height: > 0 } ? header : null;
    }

    private static ImageHeader? ReadPng(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        if (data.Length < 24 || !data.StartsWith(signature) || !data[12..16].SequenceEqual("IHDR"u8))
        {
            return null;
        }

        return new ImageHeader(MapImageFormat.Png, BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
    }

    private static ImageHeader? ReadBmp(ReadOnlySpan<byte> data)
    {
        if (data.Length < 26 || !data.StartsWith("BM"u8))
        {
            return null;
        }

        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(data[14..]);
        if (headerSize == 12)
        {
            return new ImageHeader(MapImageFormat.Bmp, BinaryPrimitives.ReadUInt16LittleEndian(data[18..]), BinaryPrimitives.ReadUInt16LittleEndian(data[20..]));
        }

        if (headerSize < 40)
        {
            return null;
        }

        // Cao âm = ảnh lưu từ trên xuống
        var height = BinaryPrimitives.ReadInt32LittleEndian(data[22..]);
        return height == int.MinValue ? null : new ImageHeader(MapImageFormat.Bmp, BinaryPrimitives.ReadInt32LittleEndian(data[18..]), Math.Abs(height));
    }

    private static ImageHeader? ReadJpeg(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return null;
        }

        var position = 2;
        while (position + 4 <= data.Length)
        {
            if (data[position] != 0xFF)
            {
                return null;
            }

            var marker = data[position + 1];
            if (marker == 0xFF)
            {
                // Byte đệm trước dấu
                position++;
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD8))
            {
                // Dấu không có phần dữ liệu
                position += 2;
                continue;
            }

            // Hết ảnh hoặc vào phần dữ liệu nén mà chưa thấy khung ảnh
            if (marker is 0xD9 or 0xDA)
            {
                return null;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
            if (length < 2)
            {
                return null;
            }

            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return position + 9 <= data.Length
                    ? new ImageHeader(MapImageFormat.Jpeg, BinaryPrimitives.ReadUInt16BigEndian(data[(position + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(position + 5)..]))
                    : null;
            }

            position += 2 + length;
        }

        return null;
    }
}
