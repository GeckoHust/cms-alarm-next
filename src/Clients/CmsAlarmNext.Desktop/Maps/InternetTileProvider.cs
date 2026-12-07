using System.Net;
using CmsAlarmNext.Client.Sdk.Contracts;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.Projections;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>
/// Nền Google / OpenStreetMap của client (VMC-2, như <c>GisMapProviderHelper</c> của VMSPro): bọc provider có sẵn của GMap để đếm ô lỗi cho dải báo nền
/// (<see cref="VmsTileProvider.Source"/>). <c>Id</c> hằng riêng mỗi lớp con — constructor của <c>GMapProvider</c> tính khoá bộ đệm từ <c>Id</c> lúc tạo.
/// Google: ngôn ngữ tiếng Việt (nhãn, biên giới theo Việt Nam — như VMSPro). GMap gọi <see cref="GetTileImage"/> trên luồng nền: không ném lỗi.
/// </summary>
internal abstract class InternetTileProvider : GMapProvider
{
    /// <summary>Ghi công nền Google.</summary>
    public const string GoogleAttribution = "© Google";

    private GMapProvider[]? _overlays;

    static InternetTileProvider()
    {
        GMapProvider.Language = LanguageType.Vietnamese;
    }

    protected InternetTileProvider()
    {
        // Ghi công do GeoMapView tự vẽ (góc dưới phải)
        Copyright = string.Empty;
        MaxZoom = GeoMapView.MaxZoomLimit;
    }

    public override PureProjection Projection => MercatorProjection.Instance;

    public override GMapProvider[] Overlays => _overlays ??= [this];

    /// <summary>Provider gốc của GMap (trường tĩnh — dùng được cả lúc constructor lớp cha chạy).</summary>
    protected abstract GMapProvider Inner { get; }

    /// <summary>Provider theo khoá nền (<see cref="MapBasemaps"/>); khoá Map Server / lạ ⇒ Google Map.</summary>
    public static InternetTileProvider Of(string basemap) => basemap switch
    {
        MapBasemaps.GoogleSatellite => GoogleSatelliteTiles.Instance,
        MapBasemaps.GoogleHybrid => GoogleHybridTiles.Instance,
        MapBasemaps.GoogleTerrain => GoogleTerrainTiles.Instance,
        MapBasemaps.OpenStreetMap => OsmTiles.Instance,
        _ => GoogleMapTiles.Instance,
    };

    /// <summary>Ghi công theo nền (OSM / Map Server: © OpenStreetMap contributors theo ODbL).</summary>
    public static string AttributionOf(string basemap) => MapBasemaps.IsGoogle(basemap) ? GoogleAttribution : "© OpenStreetMap contributors";

    public override PureImage? GetTileImage(GPoint pos, int zoom)
    {
        var health = VmsTileProvider.Source?.Health;
        try
        {
            var image = Inner.GetTileImage(pos, zoom);
            if (image is null)
            {
                health?.ReportFailure();
            }
            else
            {
                health?.ReportSuccess();
            }

            return image;
        }
        catch (WebException ex) when (ex.Response is HttpWebResponse { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.NoContent })
        {
            // Máy chủ vẫn trả lời, chỉ là ô ngoài vùng phủ
            health?.ReportSuccess();
            return null;
        }
        catch (Exception)
        {
            // Không có Internet, bị chặn, hết giờ…: đếm để báo "Không tải được nền bản đồ" (5 ô liên tiếp)
            health?.ReportFailure();
            return null;
        }
    }

    private sealed class GoogleMapTiles : InternetTileProvider
    {
        public static readonly GoogleMapTiles Instance = new();

        public override Guid Id => new("8B2E61D4-0F57-4C39-A1B8-5D7E2C9F4A21");

        public override string Name => "cms-desktop-google-map";

        protected override GMapProvider Inner => GMapProviders.GoogleMap;
    }

    private sealed class GoogleSatelliteTiles : InternetTileProvider
    {
        public static readonly GoogleSatelliteTiles Instance = new();

        public override Guid Id => new("8B2E61D4-0F57-4C39-A1B8-5D7E2C9F4A22");

        public override string Name => "cms-desktop-google-satellite";

        protected override GMapProvider Inner => GMapProviders.GoogleSatelliteMap;
    }

    private sealed class GoogleHybridTiles : InternetTileProvider
    {
        public static readonly GoogleHybridTiles Instance = new();

        public override Guid Id => new("8B2E61D4-0F57-4C39-A1B8-5D7E2C9F4A23");

        public override string Name => "cms-desktop-google-hybrid";

        protected override GMapProvider Inner => GMapProviders.GoogleHybridMap;
    }

    private sealed class GoogleTerrainTiles : InternetTileProvider
    {
        public static readonly GoogleTerrainTiles Instance = new();

        public override Guid Id => new("8B2E61D4-0F57-4C39-A1B8-5D7E2C9F4A24");

        public override string Name => "cms-desktop-google-terrain";

        protected override GMapProvider Inner => GMapProviders.GoogleTerrainMap;
    }

    private sealed class OsmTiles : InternetTileProvider
    {
        public static readonly OsmTiles Instance = new();

        public override Guid Id => new("8B2E61D4-0F57-4C39-A1B8-5D7E2C9F4A25");

        public override string Name => "cms-desktop-osm";

        protected override GMapProvider Inner => GMapProviders.OpenStreetMap;
    }
}
