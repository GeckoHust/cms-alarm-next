using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Maps;

/// <summary>
/// Danh mục bản đồ của tiến trình Server (MAP-04): dựng trên nơi lưu đã chọn, nối với thiết bị / camera / site / luật, nạp ở nền, giữ bảng báo động. Không chứa luật nghiệp vụ — luật ở
/// <see cref="MapCatalogService"/>.
/// </summary>
internal sealed class MapCatalogs : IAsyncDisposable
{
    private readonly CatalogLoader _loader;

    /// <param name="stores">null = bộ nhớ, trống. Nơi lưu trong bộ nhớ (chế độ mẫu) nạp xong ngay.</param>
    /// <param name="audited">Gọi sau khi đã lưu — để hiện lên trang Nhật ký thao tác.</param>
    public MapCatalogs(
        MapStores? stores,
        IDeviceCatalog devices,
        Func<bool> devicesLoaded,
        ICameraCatalog cameras,
        ISiteDirectory sites,
        RuleCatalogService rules,
        Action<string, CatalogAuditEntry> audited,
        IUiErrorReporter errors,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (stores is null)
        {
            var empty = new MemoryMapStore(MapCatalogState.Empty, []);
            stores = new MapStores(empty, empty);
        }

        Images = stores.Images;
        IsSample = stores.Catalog is MemoryMapStore;
        Live = new MapLiveSource(devices, devicesLoaded, cameras);
        Alarms = new MapAlarmBoard(time);
        Maps = new MapCatalogService(stores.Catalog, new MapObjectDirectory(devices, devicesLoaded, cameras, sites), new MapRuleUsage(rules), audited, errors.Report);
        _loader = new CatalogLoader($"Đọc danh mục bản đồ từ {stores.Catalog.Name}", Maps.ReloadAsync, errors, time);

        // Nơi lưu trong bộ nhớ: nạp xong ngay, trang mở ra là có dữ liệu
        if (IsSample)
        {
            Maps.ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    public MapCatalogService Maps { get; }

    public IMapImageStore Images { get; }

    public MapLiveSource Live { get; }

    /// <summary>Báo động đang giữ trên bản đồ. Chưa có nguồn thật (G1-A4): trống cho tới khi lõi đưa tín hiệu vào.</summary>
    public MapAlarmBoard Alarms { get; }

    /// <summary>true = lưu trong bộ nhớ, mất khi tắt.</summary>
    public bool IsSample { get; }

    /// <summary>Nạp danh mục ở nền.</summary>
    public void Start() => _loader.Start();

    public ValueTask DisposeAsync() => _loader.DisposeAsync();

    /// <summary>
    /// Site còn bản đồ ⇒ không xoá được. Đọc ảnh chụp, không lấy khoá — gọi được trong khoá của danh mục thiết bị. Chưa nạp ⇒ false: khoá ngoại ở CSDL quyết định.
    /// </summary>
    public bool IsSiteInUse(Guid siteId) => Maps.State.IsSiteInUse(siteId);
}
