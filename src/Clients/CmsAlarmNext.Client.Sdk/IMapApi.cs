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

    private static Task<T> Fail<T>() => Task.FromException<T>(new ServerNotSupportedException("Server chưa hỗ trợ API bản đồ."));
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
