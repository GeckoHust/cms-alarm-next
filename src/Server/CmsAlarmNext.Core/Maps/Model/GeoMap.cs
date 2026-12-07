namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Loại bản đồ (cột <c>maps.kind</c>). Không đổi được sau khi tạo.</summary>
public enum MapKind
{
    /// <summary>Mặt bằng: ảnh nền, vị trí chuẩn hoá theo ảnh.</summary>
    Floor,

    /// <summary>GIS: nền ô từ Map Server, vị trí chuẩn hoá theo Web Mercator (<see cref="WebMercator"/>).</summary>
    Geo,
}

/// <summary>
/// Nền của bản đồ GIS (VMC-2, theo VMSPro.Client). Chỉ các nguồn vẽ đúng chủ quyền Hoàng Sa, Trường Sa (Google <c>gl=VN</c>, OpenStreetMap, Map Server nội bộ) —
/// không có Bing / ArcGIS. Mặc định <see cref="GoogleMap"/>; <see cref="MapServer"/> chưa có địa chỉ thì giao diện dùng Google.
/// </summary>
public enum GeoBasemap
{
    GoogleMap,
    GoogleSatellite,
    GoogleHybrid,
    GoogleTerrain,
    OpenStreetMap,

    /// <summary>Map Server nội bộ ("Bản đồ Offline" của VMSPro) — địa chỉ ở <see cref="MapGeoSettings"/> / máy trạm.</summary>
    MapServer,
}

/// <summary>Khung mặc định của bản đồ GIS: tâm, mức phóng khi mở, mức phóng tối đa.</summary>
/// <param name="Zoom">Mức phóng khi mở; lẻ được ("lấy khung đang xem làm mặc định").</param>
/// <param name="MaxZoom">Mức phóng tối đa của bản đồ này.</param>
public sealed record GeoView(double Latitude, double Longitude, double Zoom, int MaxZoom)
{
    public const int MinZoom = 2;
    public const int MaxZoomLimit = 20;
    public const int DefaultMaxZoom = 18;

    /// <summary>Việt Nam, zoom 6 — mặc định của bản đồ GIS mới.</summary>
    public static GeoView Vietnam { get; } = new(16.0, 106.5, 6, DefaultMaxZoom);

    public bool IsValid =>
        Math.Abs(Latitude) <= WebMercator.MaxLatitude
        && Math.Abs(Longitude) <= 180
        && MaxZoom is >= MinZoom and <= MaxZoomLimit
        && Zoom >= MinZoom && Zoom <= MaxZoom;
}

/// <summary>
/// Cấu hình nền GIS dùng chung (bảng <c>map_settings</c>, GIS-02): địa chỉ Map Server mặc định. Máy trạm ghi đè được (GIS-05).
/// </summary>
/// <param name="TileBaseUrl">Trống = chưa cấu hình (giao diện báo, không tự dùng nguồn khác).</param>
/// <param name="Revision">0 = chưa lưu lần nào.</param>
public sealed record MapGeoSettings(string TileBaseUrl, long Revision)
{
    public const int MaxUrlLength = 500;

    /// <summary>Gợi ý ở giao diện khi chưa cấu hình — Map Server cài cùng máy Server.</summary>
    public const string SuggestedUrl = "http://localhost:15020";

    public static MapGeoSettings Default { get; } = new(string.Empty, 0);

    public bool IsConfigured => TileBaseUrl.Length > 0;

    /// <summary>Cắt khoảng trắng và dấu <c>/</c> cuối.</summary>
    public static string NormalizeUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.Trim().TrimEnd('/');
    }

    /// <summary>Trống, hoặc URL tuyệt đối http / https không có tài khoản, query, fragment; kiểm sau <see cref="NormalizeUrl"/>.</summary>
    public static bool IsValidUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Length == 0)
        {
            return true;
        }

        return url.Length <= MaxUrlLength
            && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.UserInfo.Length == 0
            && uri.Query.Length == 0
            && uri.Fragment.Length == 0
            && !url.Any(char.IsWhiteSpace);
    }
}

/// <summary>
/// Web Mercator (EPSG:3857) chuẩn hoá về 0..1 — cùng phép chiếu với <c>MercatorProjection</c> của GMap.NET.
/// <c>x</c> = 0 ở kinh tuyến −180°, <c>y</c> = 0 ở vĩ độ +85,0511° (trên cùng). Bản sao ở <c>CmsAlarmNext.MapView.WebMercator</c> (test đối chiếu).
/// </summary>
public static class WebMercator
{
    /// <summary>Vĩ độ ứng với y = 0 (atan(sinh π)).</summary>
    public const double MaxLatitude = 85.05112877980659;

    /// <summary>Chu vi xích đạo (m) theo bán kính WGS84.</summary>
    public const double EarthCircumference = 2 * Math.PI * 6378137;

    /// <summary>Vĩ / kinh độ ⇒ vị trí chuẩn hoá. Vĩ độ ngoài ±<see cref="MaxLatitude"/> bị kẹp; kinh độ không gói lại.</summary>
    public static MapPoint ToPoint(double latitude, double longitude)
    {
        var lat = Math.Clamp(latitude, -MaxLatitude, MaxLatitude) * Math.PI / 180;
        var x = (longitude + 180) / 360;
        var y = (1 - (Math.Log(Math.Tan(lat) + (1 / Math.Cos(lat))) / Math.PI)) / 2;
        return new MapPoint(x, Math.Clamp(y, 0, 1));
    }

    /// <summary>Vị trí chuẩn hoá ⇒ (vĩ độ, kinh độ).</summary>
    public static (double Latitude, double Longitude) ToLatLon(MapPoint point)
    {
        var longitude = (point.X * 360) - 180;
        var latitude = Math.Atan(Math.Sinh(Math.PI * (1 - (2 * point.Y)))) * 180 / Math.PI;
        return (latitude, longitude);
    }

    /// <summary>Số mét mặt đất trên một đơn vị chuẩn hoá tại vị trí <paramref name="y"/> (theo cả hai trục).</summary>
    public static double MetersPerUnit(double y) => EarthCircumference * Math.Cos(ToLatLon(new MapPoint(0, y)).Latitude * Math.PI / 180);

    /// <summary>Khoảng cách gần đúng (m) giữa hai điểm gần nhau — dùng tỉ lệ tại vĩ độ giữa hai điểm.</summary>
    public static double Distance(MapPoint a, MapPoint b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy)) * MetersPerUnit((a.Y + b.Y) / 2);
    }
}
