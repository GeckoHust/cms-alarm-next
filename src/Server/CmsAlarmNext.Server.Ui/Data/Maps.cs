using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>Số phiên bản các danh mục trang Bản đồ dựa vào (kèm cờ đã nạp). Khác nhau = phải vẽ lại: tên, trạng thái, báo động có thể đã đổi.</summary>
/// <param name="DeviceLive">Trạng thái sống của kênh.</param>
/// <param name="Alarms">Báo động đang giữ (đổi cả khi một báo động hết giờ).</param>
public readonly record struct MapVersions(
    long Maps, bool MapsLoaded, long Devices, bool DevicesLoaded, long DeviceLive, long Cameras, bool CamerasLoaded, long CameraLive, long Rules, bool RulesLoaded, long Alarms);

/// <summary>
/// Bản đồ mặt bằng (MAP-04). Đọc trả ngay từ bộ nhớ (trừ ảnh nền), ghi qua lõi (kiểm lại quyền <c>map.edit</c>, nguyên khối). "Chưa rõ" không bao giờ được coi là "không có".
/// </summary>
public interface IMapCatalog
{
    /// <summary>Tên CSDL; null = bộ nhớ (dữ liệu mẫu).</summary>
    string? SourceName { get; }

    MapVersions Versions { get; }

    MapCatalogState State { get; }

    /// <summary>Tra kênh, camera, site, luật. Danh mục chưa nạp ⇒ <see cref="LookupState.Unknown"/>.</summary>
    MapReferences References { get; }

    /// <summary>Báo động đang giữ.</summary>
    IMapAlarmSource Alarms { get; }

    /// <summary>Giữ nhấp nháy bao lâu sau lần báo cuối — một số cho cả tiến trình (B3). Ngoài 5–3600 giây thì kẹp.</summary>
    TimeSpan AlarmHold { get; set; }

    /// <summary>Có lệnh "Thử báo động" không: chỉ dữ liệu mẫu (nơi lưu trong bộ nhớ). Có CSDL thì không.</summary>
    bool CanTestAlarm { get; }

    /// <summary>Phát một báo động thử lên bản đồ cho đầu vào (MAP-06). false = không thử được (không phải dữ liệu mẫu, không phải đầu vào, kênh không còn).</summary>
    bool TestAlarm(MapObject input);

    /// <summary>Số mục trên mọi bản đồ trỏ tới các đối tượng này; null = danh mục bản đồ chưa nạp (không phải 0).</summary>
    int? CountItems(IReadOnlyCollection<MapObject> objects);

    /// <summary>"Cần xem lại" của một bản đồ theo các danh mục hiện tại.</summary>
    MapReview Review(MapDraft map);

    /// <summary>Trạng thái mọi mục tại lúc gọi. Một lượt vẽ dùng một ảnh chụp.</summary>
    MapStateView CreateStateView();

    /// <summary>null = bản đồ không còn.</summary>
    MapDeleteImpact? PreviewDelete(Guid id);

    /// <summary>null = ảnh không còn (bản đồ vừa đổi ảnh). Lỗi hạ tầng ném ngoại lệ.</summary>
    Task<MapImageContent?> LoadImageAsync(Guid imageId, CancellationToken cancellationToken);

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa cả bản đồ, kèm <paramref name="expectedRevision"/>.</summary>
    Task<CatalogWriteResult<MapProblem>> SaveAsync(
        Guid? id, long expectedRevision, MapDraft draft, MapImageChange image, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xoá hẳn; còn bản đồ con thì không xoá.</summary>
    Task<CatalogWriteResult<MapProblem>> DeleteAsync(Guid id, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Đặt thứ tự cho <b>đủ</b> các bản đồ anh em.</summary>
    Task<CatalogWriteResult<MapProblem>> ReorderAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    Task<CatalogWriteResult<MapProblem>> AddIconAsync(string name, ReadOnlyMemory<byte> png, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xoá icon tự thêm; mục đang dùng về icon mặc định.</summary>
    Task<CatalogWriteResult<MapProblem>> DeleteIconAsync(Guid id, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Lưu địa chỉ Map Server mặc định (GIS-03b) theo <see cref="MapGeoSettings.Revision"/>; trống = bỏ cấu hình.</summary>
    Task<CatalogWriteResult<MapProblem>> SaveGeoSettingsAsync(long expectedRevision, string tileBaseUrl, AdminUser actor, CancellationToken cancellationToken);
}
