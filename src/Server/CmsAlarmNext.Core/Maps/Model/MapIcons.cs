using System.Collections.Frozen;
using System.Security.Cryptography;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>
/// Khoá icon của một mục: trống = mặc định theo loại, <c>builtin:&lt;tên&gt;</c> = icon có sẵn (bộ vẽ vẽ bằng đường), <c>custom:&lt;guid&gt;</c> = icon PNG tự thêm.
/// </summary>
public static class MapIconKeys
{
    public const string BuiltinPrefix = "builtin:";
    public const string CustomPrefix = "custom:";

    /// <summary>Tên icon có sẵn — cùng bộ với CMS cũ (<c>MapIconLibrary</c>).</summary>
    public static IReadOnlyList<string> Builtin { get; } =
    [
        "sensor", "pir", "beam", "door", "magnetic", "smoke", "heat", "vibration", "glass", "panic", "siren", "strobe", "relay", "camera",
    ];

    private static readonly FrozenSet<string> BuiltinNames = Builtin.ToFrozenSet(StringComparer.Ordinal);

    public static string BuiltinKey(string name) => BuiltinPrefix + name;

    public static string CustomKey(Guid iconId) => CustomPrefix + iconId.ToString("N");

    public static bool IsBuiltin(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.StartsWith(BuiltinPrefix, StringComparison.Ordinal) && BuiltinNames.Contains(key[BuiltinPrefix.Length..]);
    }

    /// <summary>Id icon tự thêm; null khi không phải khoá icon tự thêm hợp lệ.</summary>
    public static Guid? CustomId(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.StartsWith(CustomPrefix, StringComparison.Ordinal) && Guid.TryParseExact(key[CustomPrefix.Length..], "N", out var id) && id != Guid.Empty ? id : null;
    }

    /// <summary>Cắt khoảng trắng, về chữ thường.</summary>
    public static string Normalize(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Trim().ToLowerInvariant();
    }
}

/// <summary>Ảnh PNG nhỏ của một icon tự thêm. So bằng nhau theo nội dung.</summary>
public sealed class MapIconImage : IEquatable<MapIconImage>
{
    public const int MaxSide = 128;
    public const int MaxBytes = 128 * 1024;

    private MapIconImage(byte[] data, int width, int height)
    {
        Data = data;
        Width = width;
        Height = height;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(data));
    }

    public ReadOnlyMemory<byte> Data { get; }

    public int Width { get; }

    public int Height { get; }

    public string Sha256 { get; }

    /// <summary>null = không phải PNG, rỗng, hoặc lớn hơn giới hạn (giao diện thu nhỏ trước khi gửi).</summary>
    public static MapIconImage? TryCreate(ReadOnlyMemory<byte> data)
    {
        if (data.Length is 0 or > MaxBytes || ImageHeader.Read(data.Span) is not { Format: MapImageFormat.Png } header
            || header.Width > MaxSide || header.Height > MaxSide)
        {
            return null;
        }

        return new MapIconImage(data.ToArray(), header.Width, header.Height);
    }

    public bool Equals(MapIconImage? other) => other is not null && other.Sha256 == Sha256;

    public override bool Equals(object? obj) => Equals(obj as MapIconImage);

    public override int GetHashCode() => Sha256.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => $"{nameof(MapIconImage)} {{ {Width} × {Height} }}";
}

/// <summary>Icon tự thêm, dùng chung mọi bản đồ. Không sửa được — chỉ thêm và xoá.</summary>
public sealed record MapIconRow(Guid Id, string Name, MapIconImage Image)
{
    public const int MaxNameLength = 100;
    public const int MaxIcons = 500;
}
