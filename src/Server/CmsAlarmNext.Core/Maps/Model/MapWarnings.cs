using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Kênh vào / ra nhìn từ bản đồ.</summary>
public sealed record MapChannelInfo(string DeviceName, string ChannelName, Guid? SiteId, bool DeviceDeleted);

/// <summary>Camera nhìn từ bản đồ.</summary>
public sealed record MapCameraInfo(string Name, Guid? SiteId, bool Deleted);

/// <summary>Site nhìn từ bản đồ (GIS-04). Site xoá hẳn, không xoá mềm.</summary>
public sealed record MapSiteInfo(string Name);

/// <summary>Cách tra các tham chiếu của bản đồ. Trả ngay từ bộ nhớ; chưa nạp ⇒ chưa rõ.</summary>
/// <param name="HasFlashRule">Đầu vào có luật đang bật nào tích "Nhấp nháy và nhảy tới bản đồ" không; null = chưa rõ (danh mục luật chưa nạp).</param>
public sealed record MapReferences(
    Func<MapObject, Lookup<MapChannelInfo>> Channel,
    Func<Guid, Lookup<MapCameraInfo>> Camera,
    Func<Guid, bool?> SiteExists,
    Func<MapObject, bool?> HasFlashRule)
{
    /// <summary>Tên site cho mục Site (GIS-04); mặc định chưa rõ.</summary>
    public Func<Guid, Lookup<MapSiteInfo>> Site { get; init; } = _ => Lookup<MapSiteInfo>.Unknown;
}

/// <summary>Vì sao bản đồ "Cần xem lại" (chữ "MapWarning_&lt;mã&gt;"). Chỉ hiện khi sửa.</summary>
public enum MapWarningKind
{
    ImageMissing,
    ObjectMissing,
    ObjectDeleted,

    /// <summary>Hàng rào mà không luật đang bật nào tích nhấp nháy bản đồ: báo động cũng không nháy (khác CMS cũ — B2).</summary>
    FenceWithoutFlashRule,
}

public sealed record MapWarning(MapWarningKind Kind, MapObject? Object = null);

/// <param name="Complete">false = có tham chiếu chưa kiểm được (danh mục chưa nạp) — "chưa kiểm hết", không phải "không có vấn đề".</param>
public sealed record MapReview(IReadOnlyList<MapWarning> Warnings, bool Complete)
{
    public bool NeedsReview => Warnings.Count > 0;
}

/// <summary>"Cần xem lại" của một bản đồ, tính từ trạng thái hiện tại, không lưu.</summary>
public static class MapWarnings
{
    public static MapReview Review(MapDraft map, MapCatalogState state, MapReferences references)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(references);
        var warnings = new List<MapWarning>();
        var complete = true;
        // Bản đồ GIS không có ảnh nền (nền là ô bản đồ) ⇒ không báo thiếu ảnh
        if (map.Kind != MapKind.Geo && map.Image is null)
        {
            warnings.Add(new MapWarning(MapWarningKind.ImageMissing));
        }

        foreach (var item in map.Items)
        {
            switch (Find(item.Object, state, references))
            {
                case null:
                    complete = false;
                    break;
                case MapReferenceState.Missing:
                    warnings.Add(new MapWarning(MapWarningKind.ObjectMissing, item.Object));
                    break;
                case MapReferenceState.Deleted:
                    warnings.Add(new MapWarning(MapWarningKind.ObjectDeleted, item.Object));
                    break;
                default:
                    if (item.Fence is not null)
                    {
                        var flashes = references.HasFlashRule(item.Object);
                        complete &= flashes is not null;
                        if (flashes == false)
                        {
                            warnings.Add(new MapWarning(MapWarningKind.FenceWithoutFlashRule, item.Object));
                        }
                    }

                    break;
            }
        }

        return new MapReview(warnings, complete);
    }

    /// <summary>Đối tượng còn dùng được không; null = chưa rõ (danh mục chưa nạp).</summary>
    public static MapReferenceState? Find(MapObject item, MapCatalogState state, MapReferences references)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(references);
        return item.Kind switch
        {
            MapObjectKind.Input or MapObjectKind.Output => From(references.Channel(item), c => c.DeviceDeleted),
            MapObjectKind.Camera => From(references.Camera(item.Id), c => c.Deleted),
            MapObjectKind.Map => state.Maps.ContainsKey(item.Id) ? MapReferenceState.Usable : MapReferenceState.Missing,
            MapObjectKind.Site => From(references.Site(item.Id), _ => false),
            _ => MapReferenceState.Missing,
        };
    }

    private static MapReferenceState? From<T>(Lookup<T> lookup, Func<T, bool> isDeleted)
        where T : class => lookup.State switch
        {
            LookupState.Unknown => null,
            LookupState.Missing => MapReferenceState.Missing,
            _ => isDeleted(lookup.Value!) ? MapReferenceState.Deleted : MapReferenceState.Usable,
        };
}

public enum MapReferenceState
{
    Missing,

    /// <summary>Đã xoá mềm — mục đang có vẫn giữ, không thêm mới.</summary>
    Deleted,

    Usable,
}
