namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>
/// Địa chỉ Map Server (gốc của <c>/raster/&lt;kiểu&gt;/{z}/{x}/{y}.png</c>) ghi đè trên máy này (GIS-05b): chỉ <c>http(s)://máy[:cổng][/đường]</c>,
/// không query / fragment / tài khoản trong địa chỉ; bỏ khoảng trắng và dấu <c>/</c> cuối.
/// </summary>
public static class MapServerAddress
{
    public const int MaxLength = 512;

    /// <summary>Đọc chữ người dùng gõ. Trống ⇒ true, <paramref name="url"/> null (theo Server). Sai ⇒ false.</summary>
    public static bool TryNormalize(string? text, out string? url)
    {
        url = null;
        var value = text?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return true;
        }

        if (value.Length > MaxLength
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.Host.Length == 0
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0)
        {
            return false;
        }

        url = value.TrimEnd('/');
        return true;
    }

    /// <summary>Địa chỉ chuẩn; null khi trống hoặc sai.</summary>
    public static string? Normalize(string? text) => TryNormalize(text, out var url) ? url : null;
}
