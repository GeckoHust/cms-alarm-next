using System.Globalization;
using System.IO;
using System.Net;
using CmsAlarmNext.MapView;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.Projections;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>Kiểu nền của Map Server (đường dẫn <c>/raster/&lt;kiểu&gt;/…</c>).</summary>
internal enum GeoTileStyle
{
    Dark,
    Bright,
}

/// <summary>Nguồn ô đang dùng: địa chỉ Map Server, kiểu nền, nơi đếm ô lỗi.</summary>
internal sealed record GeoTileSource(string BaseUrl, GeoTileStyle Style, TileHealth Health);

/// <summary>
/// Provider ô của Map Server CMS / VMSPro cho <c>GMapControl</c> (GIS-05) — cùng <c>Id</c> và đường dẫn với Server UI (GIS-03) để dùng chung cách lưu bộ đệm.
/// <c>Id</c> phải là thuộc tính hằng: constructor của <c>GMapProvider</c> đọc <c>Id</c> và tự đăng ký (trùng ⇒ lỗi), lúc đó trường của lớp con chưa gán.
/// GMap gọi <see cref="GetTileImage"/> trên luồng nền của nó: không ném lỗi; nguồn lấy từ <see cref="Source"/> (một bản đồ GIS mở tại một thời điểm trong client).
/// </summary>
internal abstract class VmsTileProvider : GMapProvider
{
    private static GeoTileSource? _source;
    private GMapProvider[]? _overlays;

    protected VmsTileProvider()
    {
        // Ghi công do GeoMapView tự vẽ (góc dưới phải) — để trống để GMapControl không vẽ thêm một bản
        Copyright = string.Empty;
        MaxZoom = GeoMapView.MaxZoomLimit;
    }

    /// <summary>Nguồn đang dùng; null = không tải (GMap nhận ô rỗng).</summary>
    public static GeoTileSource? Source
    {
        get => Volatile.Read(ref _source);
        set => Volatile.Write(ref _source, value);
    }

    public override PureProjection Projection => MercatorProjection.Instance;

    public override GMapProvider[] Overlays => _overlays ??= [this];

    public static VmsTileProvider Of(GeoTileStyle style) => style == GeoTileStyle.Bright ? BrightTileProvider.Instance : DarkTileProvider.Instance;

    /// <summary>Đường dẫn một ô.</summary>
    public static string TileUrl(string baseUrl, GeoTileStyle style, int zoom, long x, long y) =>
        string.Create(CultureInfo.InvariantCulture, $"{baseUrl}/raster/{(style == GeoTileStyle.Bright ? "vms-bright" : "vms-dark")}/{zoom}/{x}/{y}.png");

    public override PureImage? GetTileImage(GPoint pos, int zoom)
    {
        if (Source is not { BaseUrl.Length: > 0 } source)
        {
            return null;
        }

        try
        {
            var image = GetTileImageUsingHttp(TileUrl(source.BaseUrl, source.Style, zoom, pos.X, pos.Y));
            if (image is null)
            {
                source.Health.ReportFailure();
            }
            else
            {
                source.Health.ReportSuccess();
            }

            return image;
        }
        catch (WebException ex) when (ex.Response is HttpWebResponse { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.NoContent })
        {
            // Máy chủ vẫn trả lời, chỉ là ô ngoài vùng phủ
            source.Health.ReportSuccess();
            return null;
        }
        catch (Exception)
        {
            // Không tới được máy chủ, hết giờ, lỗi 5xx…: đếm để báo "Không tải được nền bản đồ" (5 ô liên tiếp)
            source.Health.ReportFailure();
            return null;
        }
    }

    /// <summary>Thư mục bộ đệm ô của client — riêng với Server UI (<c>MapCache</c>) và với thư mục <c>GMap.NET</c> của VMSPro.</summary>
    public static string DefaultCacheFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMSAlarmNext", "MapCache", "Desktop");

    private sealed class DarkTileProvider : VmsTileProvider
    {
        public static readonly DarkTileProvider Instance = new();

        public override Guid Id => new("C4E8F2A1-9B37-4D6E-8F1C-2A5B7D93E064");

        public override string Name => "vms-dark";
    }

    private sealed class BrightTileProvider : VmsTileProvider
    {
        public static readonly BrightTileProvider Instance = new();

        public override Guid Id => new("A7F841B2-5421-4E65-B4E9-91C7924AE71A");

        public override string Name => "vms-bright";
    }
}
