using CmsAlarmNext.Desktop.Presentation.Settings;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>Nút "Xoá bộ đệm nền" của hộp Cài đặt (GIS-05b): xoá bộ đệm ô GMap của client, ghi log kết quả.</summary>
internal sealed class GeoTileCache(ILogger<GeoTileCache> logger) : IMapTileCache
{
    public int Clear()
    {
        try
        {
            var removed = GeoMapView.ClearTileCache();
            logger.LogInformation("Đã xoá bộ đệm nền bản đồ {Folder}: {Count} ô", GeoMapView.CacheFolder, removed);
            return removed;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không xoá được bộ đệm nền bản đồ {Folder}", GeoMapView.CacheFolder);
            throw;
        }
    }
}
