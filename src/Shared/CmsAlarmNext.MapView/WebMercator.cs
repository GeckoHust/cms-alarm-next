namespace CmsAlarmNext.MapView;

/// <summary>
/// Web Mercator chuẩn hoá 0..1 — bản sao của <c>CmsAlarmNext.Core.Maps.Model.WebMercator</c> (client WPF không tham chiếu Core);
/// test đối chiếu hai bản ở <c>Server.Ui.Tests</c>. Cùng phép chiếu với <c>MercatorProjection</c> của GMap.NET.
/// </summary>
public static class WebMercator
{
    /// <summary>Vĩ độ ứng với y = 0 (atan(sinh π)).</summary>
    public const double MaxLatitude = 85.05112877980659;

    /// <summary>Chu vi xích đạo (m) theo bán kính WGS84.</summary>
    public const double EarthCircumference = 2 * Math.PI * 6378137;

    /// <summary>Vĩ / kinh độ ⇒ vị trí chuẩn hoá. Vĩ độ ngoài ±<see cref="MaxLatitude"/> bị kẹp; kinh độ không gói lại.</summary>
    public static MapVec ToVec(double latitude, double longitude)
    {
        var lat = Math.Clamp(latitude, -MaxLatitude, MaxLatitude) * Math.PI / 180;
        var x = (longitude + 180) / 360;
        var y = (1 - (Math.Log(Math.Tan(lat) + (1 / Math.Cos(lat))) / Math.PI)) / 2;
        return new MapVec(x, Math.Clamp(y, 0, 1));
    }

    /// <summary>Vị trí chuẩn hoá ⇒ (vĩ độ, kinh độ).</summary>
    public static (double Latitude, double Longitude) ToLatLon(MapVec point)
    {
        var longitude = (point.X * 360) - 180;
        var latitude = Math.Atan(Math.Sinh(Math.PI * (1 - (2 * point.Y)))) * 180 / Math.PI;
        return (latitude, longitude);
    }

    /// <summary>Số mét mặt đất trên một đơn vị chuẩn hoá tại vị trí <paramref name="y"/> (theo cả hai trục).</summary>
    public static double MetersPerUnit(double y) => EarthCircumference * Math.Cos(ToLatLon(new MapVec(0, y)).Latitude * Math.PI / 180);

    /// <summary>Khoảng cách gần đúng (m) giữa hai điểm gần nhau — dùng tỉ lệ tại vĩ độ giữa hai điểm.</summary>
    public static double Distance(MapVec a, MapVec b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt((dx * dx) + (dy * dy)) * MetersPerUnit((a.Y + b.Y) / 2);
    }
}
