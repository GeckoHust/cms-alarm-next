using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Maps.Model;

public enum MapImageFormat
{
    Png,
    Jpeg,
    Bmp,
}

/// <summary>Ảnh nền đã lưu — <b>không</b> mang dữ liệu ảnh (danh mục nằm trong bộ nhớ, ảnh tải riêng khi mở bản đồ). Ảnh bất biến: đổi ảnh = ảnh mới.</summary>
public sealed record MapImageInfo(Guid Id, MapImageFormat Format, int Width, int Height, long ByteLength, string Sha256)
{
    public const long MaxBytes = 20L * 1024 * 1024;
    public const long MaxPixels = 40_000_000;
}

/// <summary>Ảnh nền kèm dữ liệu — chỉ đi qua lúc lưu và lúc tải.</summary>
public sealed record MapImageContent(MapImageInfo Info, ReadOnlyMemory<byte> Data)
{
    public override string ToString() => $"{nameof(MapImageContent)} {{ {Info} }}";
}

public enum MapImageAction
{
    Keep,
    Remove,
    Replace,
}

/// <summary>Thay đổi ảnh nền trong một lần lưu bản đồ.</summary>
public sealed record MapImageChange
{
    private MapImageChange(MapImageAction action, ReadOnlyMemory<byte> data)
    {
        Action = action;
        Data = data;
    }

    public static MapImageChange Keep { get; } = new(MapImageAction.Keep, default);

    public static MapImageChange Remove { get; } = new(MapImageAction.Remove, default);

    public MapImageAction Action { get; }

    /// <summary>Nội dung tệp ảnh; chỉ có khi <see cref="MapImageAction.Replace"/>.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <param name="data">Nội dung tệp ảnh, nơi gọi không sửa sau khi gửi. Trống là tệp hỏng (bị từ chối), không phải "bỏ ảnh".</param>
    public static MapImageChange Replace(ReadOnlyMemory<byte> data) => new(MapImageAction.Replace, data);

    public override string ToString() => $"{nameof(MapImageChange)} {{ {Action} }}";
}

/// <summary>
/// Bản đồ mặt bằng — phần người dùng nhập. Một lần lưu là cả bản đồ (thuộc tính và mọi mục).
/// </summary>
/// <param name="SiteId">null = chung toàn hệ thống.</param>
/// <param name="ParentId">null = bản đồ gốc.</param>
/// <param name="Image">Do danh mục đặt theo <see cref="MapImageChange"/>; giá trị nơi gọi gửi lên bị bỏ qua.</param>
public sealed record MapDraft(string Name, Guid? SiteId, Guid? ParentId, int SortOrder, string Note, MapImageInfo? Image, ValueList<MapItem> Items)
{
    public const int MaxNameLength = 100;
    public const int MaxNoteLength = 500;
    public const int MaxItems = 2000;

    public static MapDraft Create(string name, Guid? siteId = null, Guid? parentId = null) => new(name, siteId, parentId, 0, string.Empty, null, []);

    /// <summary>Bản đồ GIS mới, khung mặc định Việt Nam.</summary>
    public static MapDraft CreateGeo(string name, Guid? siteId = null, Guid? parentId = null) =>
        Create(name, siteId, parentId) with { Kind = MapKind.Geo, DefaultView = GeoView.Vietnam, Basemap = GeoBasemap.GoogleMap };

    /// <summary>Loại bản đồ; không đổi được sau khi tạo (GIS-01).</summary>
    public MapKind Kind { get; init; } = MapKind.Floor;

    /// <summary>Khung mặc định — chỉ bản đồ GIS, bắt buộc với bản đồ GIS.</summary>
    public GeoView? DefaultView { get; init; }

    /// <summary>Nền của bản đồ GIS (VMC-2); mặt bằng null. GIS gửi null ⇒ <see cref="MapRules.Normalize"/> đặt Google.</summary>
    public GeoBasemap? Basemap { get; init; }
}

/// <summary>Bản đồ trong danh mục và nơi lưu. Xoá bản đồ là xoá hẳn (như CMS cũ).</summary>
public sealed record MapRow(Guid Id, long Revision, MapDraft Settings);
