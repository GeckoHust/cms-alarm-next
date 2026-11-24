using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Link luồng chính / phụ, không có tài khoản. <paramref name="Sub"/> null = không có luồng phụ.</summary>
public sealed record RtspStreams(string Main, string? Sub);

/// <summary>Link RTSP đã tách: <paramref name="Url"/> dạng chuẩn không tài khoản; tài khoản (nếu có trong link dán) để riêng.</summary>
public sealed record ParsedRtspUrl(string Url, string Host, int Port, string? Username, string? Password)
{
    public override string ToString() => $"{nameof(ParsedRtspUrl)} {{ {Url} }}";
}

/// <summary>
/// Luật link RTSP: mẫu theo hãng (đối chiếu <c>Configuration.CreateVideoURL.cs</c> của VMSPro và <c>GetLinkRecording</c> của CMS cũ), tách / chèn tài khoản,
/// che link khi ghi log, khoá luồng chống trùng.
/// </summary>
public static partial class RtspUrls
{
    public const int DefaultPort = 554;

    private const string Scheme = "rtsp://";

    /// <summary>Link chính / phụ của camera trực tiếp (không tài khoản). Camera VMS Pro ⇒ null: link lấy từ VMS Pro.</summary>
    public static RtspStreams? Streams(CameraDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.Connection switch
        {
            VendorConnection vendor => VendorStreams(draft.Type, vendor),
            CustomRtspConnection custom => new RtspStreams(custom.MainUrl, string.IsNullOrEmpty(custom.SubUrl) ? null : custom.SubUrl),
            _ => null,
        };
    }

    /// <summary>
    /// Đọc link người dùng dán. Nhận <c>rtsp://[user[:pass]@]host[:port][/đường-dẫn][?query]</c>; tài khoản tách theo <c>@</c> cuối cùng trước dấu <c>/</c>
    /// đầu tiên (mật khẩu chưa escape có <c>@</c> vẫn đúng). Mật khẩu có <c>/</c> phải nhập ở ô riêng.
    /// </summary>
    public static bool TryParse(string? text, out ParsedRtspUrl? parsed, out CameraIssue issue)
    {
        parsed = null;
        issue = CameraIssue.UrlInvalid;
        var value = text?.Trim() ?? string.Empty;
        if (value.Length > CameraDraft.MaxUrlLength)
        {
            issue = CameraIssue.TextTooLong;
            return false;
        }

        if (!value.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '#'))
        {
            return false;
        }

        var rest = value[Scheme.Length..];
        var end = rest.IndexOfAny(['/', '?']);
        var authority = end < 0 ? rest : rest[..end];
        var tail = end < 0 ? string.Empty : rest[end..];
        var at = authority.LastIndexOf('@');
        if (!TryParseHostPort(authority[(at + 1)..], out var host, out var port))
        {
            return false;
        }

        if (PasswordInTail().IsMatch(tail))
        {
            issue = CameraIssue.UrlHasPassword;
            return false;
        }

        string? username = null;
        string? password = null;
        if (at >= 0)
        {
            var userInfo = authority[..at];
            var colon = userInfo.IndexOf(':', StringComparison.Ordinal);
            username = Uri.UnescapeDataString(colon < 0 ? userInfo : userInfo[..colon]);
            password = colon < 0 ? null : Uri.UnescapeDataString(userInfo[(colon + 1)..]);
        }

        parsed = new ParsedRtspUrl(Scheme + Authority(host, port) + tail, host, port, username, password);
        return true;
    }

    /// <summary>Chèn tài khoản đã escape vào link (mật khẩu có <c>@ : / #</c> vẫn đúng). Không có tài khoản ⇒ giữ nguyên.</summary>
    public static string WithCredentials(string url, string? username, string? password)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (string.IsNullOrEmpty(username))
        {
            return url;
        }

        if (!url.StartsWith(Scheme, StringComparison.Ordinal))
        {
            throw new ArgumentException("Link RTSP chưa chuẩn hoá", nameof(url));
        }

        return $"{Scheme}{Uri.EscapeDataString(username)}:{Uri.EscapeDataString(password ?? string.Empty)}@{url[Scheme.Length..]}";
    }

    /// <summary>Che tài khoản trong mọi link RTSP của một đoạn chữ (log, thông báo lỗi).</summary>
    public static string Mask(string? text) => string.IsNullOrEmpty(text) ? string.Empty : UserInfo().Replace(text, "***@");

    /// <summary>
    /// Định danh luồng để chống trùng: kênh VMS theo (máy chủ, kênh); camera trực tiếp theo link luồng chính dạng chuẩn (host chữ thường, bỏ cổng 554, giữ
    /// nguyên đường dẫn + query). Không theo IP — đầu ghi nhiều kênh chung một IP.
    /// </summary>
    public static string StreamIdentity(CameraDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.Connection is VmsProConnection vms
            ? string.Create(CultureInfo.InvariantCulture, $"vms:{vms.ServerId:N}:{vms.ChannelId:N}")
            : "rtsp:" + (Streams(draft)?.Main ?? string.Empty);
    }

    /// <summary>SHA-256 (64 ký tự hex) của <see cref="StreamIdentity"/> — cột <c>stream_key</c>: ràng buộc unique không làm lộ link trong lỗi CSDL.</summary>
    public static string StreamKey(CameraDraft draft) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(StreamIdentity(draft))));

    /// <summary>Các máy:cổng mà luồng của camera trực tiếp nối tới.</summary>
    internal static IReadOnlySet<(string Host, int Port)> Endpoints(CameraDraft draft)
    {
        var endpoints = new HashSet<(string, int)>();
        if (Streams(draft) is { } streams)
        {
            foreach (var url in new[] { streams.Main, streams.Sub })
            {
                if (TryParse(url, out var parsed, out _))
                {
                    endpoints.Add((parsed!.Host, parsed.Port));
                }
            }
        }

        return endpoints;
    }

    internal static bool IsValidHost(string host) =>
        host.Length is > 0 and <= CameraDraft.MaxHostLength && Uri.CheckHostName(host) != UriHostNameType.Unknown;

    private static RtspStreams VendorStreams(CameraType type, VendorConnection c)
    {
        var root = Scheme + Authority(c.Host.Trim().ToLowerInvariant(), c.RtspPort);
        var channel = c.Channel.ToString(CultureInfo.InvariantCulture);
        return type switch
        {
            CameraType.Hikvision => new RtspStreams($"{root}/PSIA/streaming/channels/{channel}01", $"{root}/PSIA/streaming/channels/{channel}02"),
            CameraType.Dahua => new RtspStreams(
                $"{root}/cam/realmonitor?channel={channel}&subtype=0", $"{root}/cam/realmonitor?channel={channel}&subtype=1"),
            CameraType.Uniview => new RtspStreams($"{root}/media/video1", $"{root}/media/video2"),
            CameraType.UniviewNvr => new RtspStreams($"{root}/unicast/c{channel}/s0/live", $"{root}/unicast/c{channel}/s1/live"),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Loại camera không có mẫu link RTSP"),
        };
    }

    private static string Authority(string host, int port)
    {
        var name = host.Contains(':', StringComparison.Ordinal) && !host.StartsWith('[') ? $"[{host}]" : host;
        return port == DefaultPort ? name : string.Create(CultureInfo.InvariantCulture, $"{name}:{port}");
    }

    private static bool TryParseHostPort(string text, out string host, out int port)
    {
        host = string.Empty;
        port = DefaultPort;
        string portText;
        if (text.StartsWith('['))
        {
            var close = text.IndexOf(']', StringComparison.Ordinal);
            if (close < 0)
            {
                return false;
            }

            host = text[1..close];
            portText = text[(close + 1)..];
        }
        else
        {
            var colon = text.LastIndexOf(':');
            host = colon < 0 ? text : text[..colon];
            portText = colon < 0 ? string.Empty : text[colon..];
        }

        host = host.ToLowerInvariant();
        if (!IsValidHost(host))
        {
            return false;
        }

        if (portText.Length == 0)
        {
            return true;
        }

        return portText[0] == ':'
            && int.TryParse(portText.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out port)
            && port is >= 1 and <= 65_535;
    }

    // Mật khẩu nằm trong đường dẫn hoặc query: /user=..&password=.., ?pwd=..
    [GeneratedRegex("(^|[/?&;])(password|passwd|pwd|pass)=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PasswordInTail();

    // Tham lam tới '@' cuối của từ: thà che dư còn hơn sót mật khẩu chưa escape có '@'
    [GeneratedRegex(@"(?<=\brtsps?://)\S*@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UserInfo();
}
