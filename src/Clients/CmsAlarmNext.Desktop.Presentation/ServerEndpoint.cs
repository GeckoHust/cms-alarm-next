namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>
/// Địa chỉ Server đang dùng. Máy trạm chỉ cần địa chỉ này (không chuỗi kết nối CSDL). Thứ tự ưu tiên:
/// địa chỉ người dùng nhập ở màn Đăng nhập (lưu tuỳ chọn) &gt; cấu hình <c>Server:BaseUrl</c>.
/// </summary>
public sealed class ServerEndpoint
{
    public ServerEndpoint(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Address = address;
    }

    public Uri Address { get; private set; }

    public void Set(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Address = address;
    }

    /// <summary>Chỉ nhận địa chỉ tuyệt đối http / https có máy chủ; thêm "/" cuối để ghép đường dẫn API đúng.</summary>
    public static bool TryParse(string? text, out Uri address)
    {
        address = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "http://" + trimmed;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(parsed.Host)
            || !string.IsNullOrEmpty(parsed.Query)
            || !string.IsNullOrEmpty(parsed.Fragment))
        {
            return false;
        }

        address = parsed.AbsolutePath.EndsWith('/') ? parsed : new Uri(parsed.AbsoluteUri + "/");
        return true;
    }
}
