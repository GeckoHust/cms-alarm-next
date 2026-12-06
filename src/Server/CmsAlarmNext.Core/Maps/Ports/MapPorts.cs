using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;

namespace CmsAlarmNext.Core.Maps.Ports;

/// <summary>Nơi lưu danh mục bản đồ (PostgreSQL, hoặc bộ nhớ ở chế độ mẫu). <c>LoadAsync</c> không đọc dữ liệu ảnh nền.</summary>
public interface IMapStore : ICatalogStore<MapCatalogState, MapChangeSet, MapProblem>;

/// <summary>Dữ liệu ảnh nền, tải riêng khi mở bản đồ.</summary>
public interface IMapImageStore
{
    /// <summary>null = ảnh không còn (bản đồ vừa đổi ảnh). Lỗi hạ tầng ném ngoại lệ — không được coi là "không có ảnh".</summary>
    Task<MapImageContent?> LoadAsync(Guid imageId, CancellationToken cancellationToken);
}

/// <summary>Kênh, camera, site của vai trò khác (bản đồ không đọc bảng của chúng). Trả ngay từ bộ nhớ; chưa nạp ⇒ chưa rõ.</summary>
public interface IMapObjectDirectory
{
    /// <param name="channel">Đầu vào hoặc đầu ra.</param>
    Lookup<MapChannelInfo> FindChannel(MapObject channel);

    Lookup<MapCameraInfo> FindCamera(Guid cameraId);

    /// <summary>true / false = có / không; null = chưa biết ⇒ để khoá ngoại ở CSDL quyết định.</summary>
    bool? SiteExists(Guid siteId);

    /// <summary>Site cho mục Site (GIS-04); chưa nạp ⇒ chưa rõ.</summary>
    Lookup<MapSiteInfo> FindSite(Guid siteId);
}

/// <summary>Luật cảnh báo nhìn từ bản đồ.</summary>
public interface IMapRuleUsage
{
    /// <summary>Đầu vào có luật <b>đang bật</b> nào tích "Nhấp nháy và nhảy tới bản đồ" không; null = chưa biết (danh mục luật chưa nạp).</summary>
    bool? HasFlashRule(MapObject input);
}

/// <summary>Trạng thái sống của kênh, camera. Trả ngay từ bộ nhớ; chưa nạp ⇒ chưa rõ.</summary>
public interface IMapLiveSource
{
    /// <param name="channel">Đầu vào hoặc đầu ra.</param>
    Lookup<MapChannelLive> FindChannel(MapObject channel);

    Lookup<MapCameraLive> FindCamera(Guid cameraId);

    /// <summary>Thiết bị và ARM của một site (GIS-04); chưa nạp ⇒ chưa rõ.</summary>
    Lookup<MapSiteLive> FindSite(Guid siteId);
}

/// <summary>Báo động đang giữ cho bản đồ. Giao diện hỏi định kỳ, trả ngay từ bộ nhớ.</summary>
public interface IMapAlarmSource
{
    /// <summary>Tăng khi danh sách đổi (kể cả khi một báo động hết giờ giữ).</summary>
    long Version { get; }

    /// <summary>Mỗi đầu vào một dòng: ưu tiên cao trước, rồi mới nhất.</summary>
    ValueList<MapAlarm> GetActive();
}
