using System.Globalization;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>Chữ "vĩ độ, kinh độ" của thanh toạ độ bản đồ GIS (như Server UI: 6 chữ số, dấu chấm thập phân, không theo ngôn ngữ).</summary>
public static class GeoText
{
    private const int Decimals = 6;

    /// <summary>"21.028500, 105.854200".</summary>
    public static string Format(double latitude, double longitude) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(latitude, Decimals):0.000000}, {Math.Round(longitude, Decimals):0.000000}");
}
