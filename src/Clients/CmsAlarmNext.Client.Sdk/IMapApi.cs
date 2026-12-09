using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Client.Sdk;

/// <summary>
/// Dữ liệu bản đồ trực ban (TB-10). Cài đặt thật sau này: <c>GET /api/v1/maps</c>, <c>/maps/live</c>, <c>/maps/images/{id}</c>, <c>/maps/icons/{id}</c>;
/// TB-05 thay việc hỏi lại <see cref="GetLiveAsync"/> bằng luồng realtime.
/// </summary>
public interface IMapApi
{
    Task<MapCatalogDto> GetCatalogAsync(CancellationToken cancellationToken);

    Task<MapLiveDto> GetLiveAsync(CancellationToken cancellationToken);

    /// <summary>Tệp ảnh nền gốc (PNG / JPEG…); client tự giải mã và xoay theo EXIF.</summary>
    /// <exception cref="MapResourceNotFoundException">Ảnh không còn.</exception>
    Task<byte[]> GetImageAsync(Guid imageId, CancellationToken cancellationToken);

    /// <summary>Tệp ảnh icon tự thêm.</summary>
    /// <exception cref="MapResourceNotFoundException">Icon không còn.</exception>
    Task<byte[]> GetIconAsync(Guid iconId, CancellationToken cancellationToken);

    /// <summary>Nguồn có lệnh "Thử báo động" (chỉ dữ liệu mẫu / chạy thử) — không bao giờ phát báo động thật.</summary>
    bool CanTestAlarm { get; }

    /// <exception cref="ServerNotSupportedException">Nguồn không có lệnh thử.</exception>
    Task TestAlarmAsync(MapObjectRef input, CancellationToken cancellationToken);

    /// <summary>
    /// Phiên hiện tại lưu được khung mặc định của bản đồ GIS (VMC-3): nguồn hỗ trợ và người dùng có quyền sửa bản đồ (<c>map.edit</c>).
    /// false khi không rõ (fail-closed) — Server vẫn kiểm lại khi ghi.
    /// </summary>
    bool CanSaveGeoView { get; }

    /// <summary>Lưu tâm + zoom (lẻ được) làm khung mặc định của bản đồ GIS; không đổi nền / zoom tối đa. Trả bản đồ sau khi lưu.</summary>
    /// <param name="expectedRevision"><see cref="MapDto.Revision"/> client đang giữ — lệch ⇒ <see cref="MapConflictException"/>.</param>
    /// <exception cref="MapConflictException">Bản đồ vừa được sửa nơi khác.</exception>
    /// <exception cref="MapResourceNotFoundException">Bản đồ không còn.</exception>
    /// <exception cref="ServerNotSupportedException">Nguồn không hỗ trợ / không có quyền.</exception>
    /// <exception cref="ArgumentException">Không phải bản đồ GIS, toạ độ / zoom ngoài giới hạn.</exception>
    Task<MapDto> SaveGeoViewAsync(Guid mapId, long expectedRevision, double latitude, double longitude, double zoom, CancellationToken cancellationToken);
}

/// <summary>Mặc định khi Server chưa có API bản đồ: luôn báo chưa hỗ trợ (không có bản đồ ngầm).</summary>
public sealed class UnsupportedMapApi : IMapApi
{
    public bool CanTestAlarm => false;

    public Task<MapCatalogDto> GetCatalogAsync(CancellationToken cancellationToken) => Fail<MapCatalogDto>();

    public Task<MapLiveDto> GetLiveAsync(CancellationToken cancellationToken) => Fail<MapLiveDto>();

    public Task<byte[]> GetImageAsync(Guid imageId, CancellationToken cancellationToken) => Fail<byte[]>();

    public Task<byte[]> GetIconAsync(Guid iconId, CancellationToken cancellationToken) => Fail<byte[]>();

    public Task TestAlarmAsync(MapObjectRef input, CancellationToken cancellationToken) => Fail<bool>();

    public bool CanSaveGeoView => false;

    public Task<MapDto> SaveGeoViewAsync(Guid mapId, long expectedRevision, double latitude, double longitude, double zoom, CancellationToken cancellationToken) =>
        Fail<MapDto>();

    private static Task<T> Fail<T>() => Task.FromException<T>(new ServerNotSupportedException("Server chưa hỗ trợ API bản đồ."));
}

/// <summary>Bản đồ đã bị sửa nơi khác (revision lệch) — client nạp lại danh mục, không tự ghi đè.</summary>
public sealed class MapConflictException : Exception
{
    public MapConflictException()
        : base("Bản đồ vừa được sửa nơi khác.")
    {
    }

    public MapConflictException(string message)
        : base(message)
    {
    }

    public MapConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Ảnh / icon được tham chiếu nhưng không còn — không thử lại.</summary>
public sealed class MapResourceNotFoundException : Exception
{
    public MapResourceNotFoundException()
        : base("Không còn ảnh / icon bản đồ.")
    {
    }

    public MapResourceNotFoundException(string message)
        : base(message)
    {
    }

    public MapResourceNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
