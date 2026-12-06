using System.Collections.Immutable;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Toàn bộ bản đồ và icon tự thêm, không có dữ liệu ảnh nền. Bất biến: mọi thay đổi tạo trạng thái mới.</summary>
public sealed record MapCatalogState(ImmutableDictionary<Guid, MapRow> Maps, ImmutableDictionary<Guid, MapIconRow> Icons)
{
    public static MapCatalogState Empty { get; } = new(ImmutableDictionary<Guid, MapRow>.Empty, ImmutableDictionary<Guid, MapIconRow>.Empty);

    public static MapCatalogState Create(IEnumerable<MapRow> maps, IEnumerable<MapIconRow> icons) =>
        new(maps.ToImmutableDictionary(m => m.Id), icons.ToImmutableDictionary(i => i.Id));

    /// <summary>Cấu hình nền GIS (GIS-02).</summary>
    public MapGeoSettings Geo { get; init; } = MapGeoSettings.Default;

    public IEnumerable<MapRow> MapsWith(MapObject item) => Maps.Values.Where(m => m.Settings.Items.Any(i => i.Object == item));

    /// <summary>Số mục của các thiết bị này trên mọi bản đồ (hộp xoá thiết bị).</summary>
    public int CountItemsOfDevices(IReadOnlySet<Guid> deviceIds) =>
        Maps.Values.Sum(m => m.Settings.Items.Count(i => i.Object.IsChannel && deviceIds.Contains(i.Object.Id)));

    /// <summary>Số mục của các đối tượng này trên mọi bản đồ (hộp xoá kênh, camera).</summary>
    public int CountItems(IReadOnlySet<MapObject> objects) => Maps.Values.Sum(m => m.Settings.Items.Count(i => objects.Contains(i.Object)));

    public int CountIconUses(Guid iconId)
    {
        var key = MapIconKeys.CustomKey(iconId);
        return Maps.Values.Sum(m => m.Settings.Items.Count(i => i.IconKey == key));
    }

    /// <summary>Site còn bản đồ thì không xoá được.</summary>
    /// <summary>Có bản đồ thuộc site, hoặc site đang đặt trên bản đồ (GIS-04) — như khoá ngoại RESTRICT ở CSDL.</summary>
    public bool IsSiteInUse(Guid siteId) =>
        Maps.Values.Any(m => m.Settings.SiteId == siteId || m.Settings.Items.Any(i => i.Object == MapObject.Site(siteId)));
}

/// <summary>
/// Thay đổi cần lưu. <c>Old</c> và <see cref="MapsRemoved"/> mang số phiên bản lúc đọc — nơi lưu chỉ sửa / xoá khi bản ghi còn đúng phiên bản đó. Ảnh mới lưu trước bản đồ, ảnh thừa
/// xoá sau, tất cả trong một giao dịch.
/// </summary>
public sealed record MapChangeSet(
    IReadOnlyList<MapRow> MapsAdded,
    IReadOnlyList<(MapRow Old, MapRow New)> MapsChanged,
    IReadOnlyList<MapRow> MapsRemoved,
    IReadOnlyList<MapIconRow> IconsAdded,
    IReadOnlyList<MapIconRow> IconsRemoved,
    IReadOnlyList<MapImageContent> ImagesAdded,
    IReadOnlyList<Guid> ImagesRemoved)
{
    /// <summary>Cấu hình nền GIS đổi: <c>Old</c> mang revision lúc đọc — nơi lưu chỉ ghi khi còn đúng revision đó.</summary>
    public (MapGeoSettings Old, MapGeoSettings New)? GeoChanged { get; init; }

    public bool IsEmpty => MapsAdded.Count + MapsChanged.Count + MapsRemoved.Count + IconsAdded.Count + IconsRemoved.Count == 0 && GeoChanged is null;

    /// <param name="newImage">Dữ liệu ảnh của thao tác đang chạy; null = không có ảnh mới.</param>
    public static MapChangeSet Diff(MapCatalogState before, MapCatalogState after, MapImageContent? newImage)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (after.Icons.Values.Any(i => before.Icons.TryGetValue(i.Id, out var old) && old != i))
        {
            throw new InvalidOperationException("Icon tự thêm chỉ thêm và xoá — không được sửa");
        }

        var (imagesBefore, imagesAfter) = (Images(before), Images(after));
        var added = imagesAfter.Keys.Where(id => !imagesBefore.ContainsKey(id)).ToList();
        if (added.Exists(id => id != newImage?.Info.Id))
        {
            throw new InvalidOperationException("Bản đồ trỏ ảnh nền mới mà không có dữ liệu ảnh");
        }

        return new MapChangeSet(
            [.. after.Maps.Values.Where(m => !before.Maps.ContainsKey(m.Id))],
            [.. after.Maps.Values.Where(m => before.Maps.TryGetValue(m.Id, out var old) && old != m).Select(m => (before.Maps[m.Id], m))],
            [.. before.Maps.Values.Where(m => !after.Maps.ContainsKey(m.Id))],
            [.. after.Icons.Values.Where(i => !before.Icons.ContainsKey(i.Id))],
            [.. before.Icons.Values.Where(i => !after.Icons.ContainsKey(i.Id))],
            added.Count == 0 ? [] : [newImage!],
            [.. imagesBefore.Keys.Where(id => !imagesAfter.ContainsKey(id))])
        {
            GeoChanged = before.Geo == after.Geo ? null : (before.Geo, after.Geo),
        };
    }

    private static Dictionary<Guid, MapImageInfo> Images(MapCatalogState state) =>
        state.Maps.Values.Select(m => m.Settings.Image).OfType<MapImageInfo>().ToDictionary(i => i.Id);
}

/// <summary>Mục thêm / gỡ / sửa giữa hai bản của một bản đồ (để ghi nhật ký thao tác).</summary>
public sealed record MapItemChanges(IReadOnlyList<MapObject> Added, IReadOnlyList<MapObject> Removed, IReadOnlyList<MapObject> Changed)
{
    public static MapItemChanges Between(IEnumerable<MapItem> before, IEnumerable<MapItem> after)
    {
        var old = before.ToDictionary(i => i.Object);
        var now = after.ToDictionary(i => i.Object);
        return new MapItemChanges(
            [.. now.Keys.Where(o => !old.ContainsKey(o))],
            [.. old.Keys.Where(o => !now.ContainsKey(o))],
            [.. now.Values.Where(i => old.TryGetValue(i.Object, out var was) && was != i).Select(i => i.Object)]);
    }
}
