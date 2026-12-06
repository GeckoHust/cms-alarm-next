using System.Globalization;
using GeoMercator = CmsAlarmNext.Core.Maps.Model.WebMercator;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>
/// Vĩ / kinh độ dạng chữ (GIS-03b): một ô "vĩ độ, kinh độ" — dán thẳng từ bản đồ trên mạng ("21.0285, 105.8542"). Luôn ghi bằng dấu chấm thập phân để chép qua lại được.
/// </summary>
internal static class GeoText
{
    private const int Decimals = 6;

    /// <summary>"21.028500, 105.854200".</summary>
    public static string Format(double latitude, double longitude) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(latitude, Decimals):0.000000}, {Math.Round(longitude, Decimals):0.000000}");

    /// <summary>
    /// Đọc "vĩ độ, kinh độ". Nhận dấu chấm thập phân với phân cách phẩy / chấm phẩy / khoảng trắng ("21.0285,105.8542"); hoặc dấu phẩy thập phân với phân cách chấm phẩy /
    /// khoảng trắng ("21,0285; 105,8542"). Vĩ độ trong ±85,05° (giới hạn Web Mercator), kinh độ ±180°. false = không đọc được hoặc ngoài giới hạn.
    /// </summary>
    public static bool TryParse(string? text, out double latitude, out double longitude)
    {
        (latitude, longitude) = (0, 0);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        string[] parts;
        if (value.Contains('.', StringComparison.Ordinal))
        {
            parts = value.Split([',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        }
        else
        {
            parts = value.Split([';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
            {
                // "21, 105": số nguyên phân cách bằng phẩy
                parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
            else
            {
                parts = [.. parts.Select(p => p.Replace(',', '.'))];
            }
        }

        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
            || !double.IsFinite(lat) || !double.IsFinite(lon)
            || Math.Abs(lat) > GeoMercator.MaxLatitude || Math.Abs(lon) > 180)
        {
            return false;
        }

        (latitude, longitude) = (lat, lon);
        return true;
    }
}
