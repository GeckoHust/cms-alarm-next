using System.Text;
using System.Text.Json;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;

namespace CmsAlarmNext.Infrastructure.Media;

/// <summary>
/// API HTTP của VMS Core (ZLMediaKit) trên 127.0.0.1. Secret và link camera nằm trong thân JSON, không nằm trong địa chỉ (không lọt vào log truy cập);
/// không ghi log nội dung trả lời (có thể chứa link, secret).
/// <para>Đo trên Core thật (2026-11-24): thân kiểu chunked (<c>PostAsJsonAsync</c>) thì Core không đọc được ⇒ phải có <c>Content-Length</c>. Core <b>không</b> kiểm secret
/// với lời gọi từ 127.0.0.1 ⇒ chương trình khác trên cùng máy vẫn gọi được API.</para>
/// </summary>
public sealed class VmsCoreClient : IVmsCoreApi, IDisposable
{
    private const string VirtualHost = "__defaultVhost__";

    // Core cắt kết nối HTTP ở khoảng 15 s: chờ lâu hơn không được thêm thông tin (G0)
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(5);

    private readonly HttpClient _http;
    private readonly string _secret;

    public VmsCoreClient(int httpPort, string secret)
        : this(httpPort, secret, new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(3),
            MaxConnectionsPerServer = 20,
        })
    {
    }

    internal VmsCoreClient(int httpPort, string secret, HttpMessageHandler handler)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        _secret = secret;
        _http = new HttpClient(handler)
        {
            BaseAddress = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", httpPort, "/index/api/").Uri,
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 16 * 1024 * 1024,
        };
    }

    public void Dispose() => _http.Dispose();

    public async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        using var document = await CallAsync("getServerConfig", [], QueryTimeout, cancellationToken).ConfigureAwait(false);
        return Code(document) == 0;
    }

    public async Task<AddProxyReply> AddProxyAsync(string stream, string fullUrl, CancellationToken cancellationToken)
    {
        var (ok, content) = await SendAsync("addStreamProxy", new Dictionary<string, object>
        {
            ["vhost"] = VirtualHost,
            ["app"] = CoreStreamName.App,
            ["stream"] = stream,
            ["url"] = fullUrl,
            ["rtp_type"] = 0,   // TCP
            ["timeout_sec"] = "30",
            ["enable_rtsp"] = "1",
            ["enable_rtmp"] = "0",
            ["enable_hls"] = "0",
            ["enable_hls_fmp4"] = "0",
            ["enable_ts"] = "0",
            ["enable_fmp4"] = "0",
            ["enable_mp4"] = "0",
            ["enable_audio"] = "0",
            ["add_mute_audio"] = "0",
        }, CommandTimeout, cancellationToken).ConfigureAwait(false);
        return ProxyRules.Classify(ok, content);
    }

    public async Task<bool> RemoveProxyAsync(string stream, CancellationToken cancellationToken)
    {
        using var document = await CallAsync("delStreamProxy", new Dictionary<string, object>
        {
            ["key"] = $"{VirtualHost}/{CoreStreamName.App}/{stream}",
        }, CommandTimeout, cancellationToken).ConfigureAwait(false);
        return Code(document) == 0;
    }

    public async Task<IReadOnlyDictionary<string, VmsCoreStream>?> GetStreamsAsync(CancellationToken cancellationToken)
    {
        using var document = await CallAsync("getMediaList", new Dictionary<string, object>
        {
            ["schema"] = "rtsp",
            ["vhost"] = VirtualHost,
            ["app"] = CoreStreamName.App,
        }, QueryTimeout, cancellationToken).ConfigureAwait(false);
        if (Code(document) != 0)
        {
            return null;
        }

        var streams = new Dictionary<string, VmsCoreStream>(StringComparer.Ordinal);
        // Core bỏ hẳn "data" khi không có luồng nào — code 0 là câu trả lời hợp lệ
        if (document!.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in data.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
            {
                if (item.TryGetProperty("stream", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 } stream)
                {
                    streams[stream] = ReadStream(stream, item);
                }
            }
        }

        return streams;
    }

    private static VmsCoreStream ReadStream(string stream, JsonElement item)
    {
        if (item.TryGetProperty("tracks", out var tracks) && tracks.ValueKind == JsonValueKind.Array)
        {
            foreach (var track in tracks.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.Object))
            {
                if (Number(track, "codec_type") == 0 && track.TryGetProperty("codec_type", out _))
                {
                    var codec = track.TryGetProperty("codec_id_name", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString()! : string.Empty;
                    return new VmsCoreStream(stream, codec, Number(track, "width"), Number(track, "height"), true);
                }
            }
        }

        return new VmsCoreStream(stream, string.Empty, 0, 0, false);
    }

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;

    private static int Code(JsonDocument? document) =>
        document is not null && document.RootElement.ValueKind == JsonValueKind.Object
        && document.RootElement.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out var value)
            ? value
            : int.MinValue;

    private async Task<JsonDocument?> CallAsync(
        string method, Dictionary<string, object> body, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var (ok, content) = await SendAsync(method, body, timeout, cancellationToken).ConfigureAwait(false);
        if (!ok || string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(content);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<(bool Ok, string? Content)> SendAsync(
        string method, Dictionary<string, object> body, TimeSpan timeout, CancellationToken cancellationToken)
    {
        body["secret"] = _secret;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            // StringContent có Content-Length; JsonContent gửi chunked — Core không hiểu
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(new Uri(method, UriKind.Relative), content, limit.Token).ConfigureAwait(false);
            return (response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            return (false, null);   // hết giờ / Core vừa chết: không rõ
        }
    }
}
