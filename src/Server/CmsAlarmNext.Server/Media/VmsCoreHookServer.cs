using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Server.Media;

/// <summary>
/// Máy chủ hook tối giản cho VMS Core: <c>TcpListener</c> trên 127.0.0.1, cổng tự chọn (không cần URL ACL / quyền Admin). Đường dẫn có mã bí mật sinh mỗi lần chạy —
/// chương trình khác trên máy không hỏi được HA1. Trả lời theo <see cref="CoreHookRules"/>; mọi lỗi ⇒ từ chối.
/// </summary>
internal sealed class VmsCoreHookServer : IDisposable
{
    private const int MaxHeaderBytes = 16 * 1024;
    private const int MaxBodyBytes = 64 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    private static readonly byte[] HeaderEnd = "\r\n\r\n"u8.ToArray();

    private readonly Func<Guid, HookCamera?> _find;
    private readonly Action<string, Exception> _report;
    private readonly string _token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private TcpListener? _listener;
    private Uri? _baseAddress;

    public VmsCoreHookServer(Func<Guid, HookCamera?> find, Action<string, Exception> report)
    {
        _find = find ?? throw new ArgumentNullException(nameof(find));
        _report = report ?? throw new ArgumentNullException(nameof(report));
    }

    /// <summary>Bật (lần đầu) và trả địa chỉ gốc, kết thúc bằng <c>/</c>.</summary>
    public Uri Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_stop.IsCancellationRequested, this);
            if (_baseAddress is null)
            {
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                _baseAddress = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port, $"/{_token}/").Uri;
                _ = Task.Run(() => AcceptAsync(_listener, _stop.Token));
            }

            return _baseAddress;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stop.Cancel();
            _listener?.Stop();
        }
    }

    private async Task AcceptAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                _ = Task.Run(() => HandleAsync(client, cancellationToken), CancellationToken.None);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException || cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException ex)
            {
                _report("Nhận hook VMS Core", ex);
                await Task.Delay(TimeSpan.FromMilliseconds(200), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(RequestTimeout);
                var stream = client.GetStream();
                await using (stream.ConfigureAwait(false))
                {
                    var (status, body) = await ReadRequestAsync(stream, limit.Token).ConfigureAwait(false) is { } request
                        ? Respond(request.Path, request.Body)
                        : (400, "{\"code\":-1}");
                    var payload = Encoding.UTF8.GetBytes(body);
                    var head = string.Create(CultureInfo.InvariantCulture,
                        $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Error")}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(head), limit.Token).ConfigureAwait(false);
                    await stream.WriteAsync(payload, limit.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException)
            {
                // Core không nhận được trả lời ⇒ coi là từ chối — đúng hướng an toàn
            }
            catch (Exception ex)
            {
                _report("Trả lời hook VMS Core", ex);
            }
        }
    }

    private static async Task<(string Path, byte[] Body)?> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxHeaderBytes];
        var length = 0;
        int end;
        while ((end = buffer.AsSpan(0, length).IndexOf(HeaderEnd)) < 0)
        {
            if (length == buffer.Length)
            {
                return null;
            }

            var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            length += read;
        }

        var lines = Encoding.ASCII.GetString(buffer, 0, end).Split("\r\n");
        if (lines[0].Split(' ') is not ["POST", var path, _])
        {
            return null;
        }

        var contentLength = 0;
        foreach (var line in lines.Skip(1))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                && !int.TryParse(line.AsSpan("Content-Length:".Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out contentLength))
            {
                return null;
            }
        }

        if (contentLength is < 0 or > MaxBodyBytes)
        {
            return null;
        }

        var body = new byte[contentLength];
        var start = end + HeaderEnd.Length;
        var ready = Math.Min(contentLength, length - start);
        buffer.AsSpan(start, ready).CopyTo(body);
        await stream.ReadExactlyAsync(body.AsMemory(ready), cancellationToken).ConfigureAwait(false);
        return (path, body);
    }

    /// <summary>(mã HTTP, thân JSON). Đường dẫn sai mã bí mật ⇒ 404.</summary>
    internal (int Status, string Body) Respond(string path, byte[] body)
    {
        var parts = path.Split('?')[0].Split('/');
        if (parts is not ["", var token, var hook]
            || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token), Encoding.ASCII.GetBytes(_token)))
        {
            return (404, "{\"code\":-1}");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            return (200, hook switch
            {
                "on_rtsp_realm" => JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["code"] = 0,
                    ["realm"] = CoreHookRules.RealmFor(Text(root, "app"), Text(root, "stream"), Text(root, "ip"), _find),
                }),
                "on_rtsp_auth" => Auth(CoreHookRules.Ha1For(
                    Text(root, "app"), Text(root, "stream"), Text(root, "user_name"), Text(root, "realm"), _find)),
                // CMS chỉ kéo luồng, không nhận ai đẩy vào
                "on_publish" => "{\"code\":-1,\"msg\":\"Không nhận luồng đẩy\"}",
                _ => "{\"code\":0,\"msg\":\"success\"}",
            });
        }
        catch (JsonException)
        {
            return (400, "{\"code\":-1}");
        }
    }

    private static string Auth(string? ha1) => JsonSerializer.Serialize(ha1 is null
        ? new Dictionary<string, object> { ["code"] = 401, ["msg"] = "Unauthorized", ["encrypted"] = false, ["passwd"] = string.Empty }
        : new Dictionary<string, object> { ["code"] = 0, ["msg"] = string.Empty, ["encrypted"] = true, ["passwd"] = ha1 });

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
