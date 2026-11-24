using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;

namespace CmsAlarmNext.Infrastructure.Media;

/// <summary>
/// Gọi API VMS Pro (CAM-03; làm lại từ <c>VmsProClient</c> của CMS cũ, đối chiếu mã VMSPro 2026-11-24). VMS Pro chỉ có HTTP.
/// <list type="bullet">
/// <item>Một phiên cho mỗi (máy chủ, cổng, tài khoản, mật khẩu), dùng lại token — VMS giới hạn số phiên; lâu không dùng thì tự đăng xuất.</item>
/// <item>401 = VMS không còn phiên (khởi động lại, hết hạn) ⇒ đăng nhập lại <b>một</b> lần; 401 lần nữa thì báo lỗi, không lặp.</item>
/// <item>403 khi đăng nhập ⇒ ngừng tự đăng nhập <see cref="RefusedLoginHold"/>; người dùng bấm thì vẫn thử.</item>
/// <item>Không proxy, không theo chuyển hướng, giới hạn kích thước trả lời, hết giờ từng lệnh. Không ghi token / mật khẩu vào thông báo lỗi.</item>
/// </list>
/// </summary>
public sealed class VmsProApiClient : IVmsProApi, IAsyncDisposable
{
    internal const int MaxResponseBytes = 16 * 1024 * 1024;
    internal static readonly TimeSpan RefusedLoginHold = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan IdleLogout = TimeSpan.FromMinutes(10);

    private const string ClientType = "CmsAlarmNext";
    private static readonly TimeSpan LoginTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StateTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LogoutTimeout = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<SessionKey, Session> _sessions = new();
    private readonly ITimer _idleTimer;
    private int _disposed;

    public VmsProApiClient()
        : this(
            new SocketsHttpHandler
            {
                UseProxy = false,
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(5),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                MaxConnectionsPerServer = 4,
            },
            TimeProvider.System)
    {
    }

    /// <param name="handler">Thay tầng HTTP (test).</param>
    /// <param name="time">Đồng hồ (test).</param>
    internal VmsProApiClient(HttpMessageHandler handler, TimeProvider time)
    {
        _time = time;
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxResponseBytes };
        _idleTimer = TimeProvider.System.CreateTimer(_ => _ = LogoutIdleAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public async Task<IReadOnlyList<VmsProChannel>> GetChannelsAsync(
        VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
    {
        using var document = await GetAsync(credential, "/vms/get_camera_list", ListTimeout, userInitiated, cancellationToken).ConfigureAwait(false);
        var channels = new List<VmsProChannel>();
        foreach (var item in Items(document, credential))
        {
            if (!Guid.TryParse(Text(item, "Id"), out var id))
            {
                continue;
            }

            channels.Add(new VmsProChannel(
                id,
                Text(item, "Name"),
                Text(item, "IpAddress"),
                Text(item, "Codec"),
                Text(item, "Codec2"),
                // VMS coi Enable = null là tắt; bản cũ không có trường này thì coi là bật
                EnabledOnVms: !TryGet(item, "Enable", out var enable) || enable.ValueKind == JsonValueKind.True,
                LicenseLimited: Flag(item, "LicenseLimited"),
                CanPtz: Flag(item, "CanPtz"),
                State(item, "Status")));
        }

        return channels;
    }

    public async Task<IReadOnlyDictionary<Guid, VmsChannelState>> GetStatesAsync(
        VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
    {
        using var document = await GetAsync(credential, "/vms/get_recording_status", StateTimeout, userInitiated, cancellationToken).ConfigureAwait(false);
        var states = new Dictionary<Guid, VmsChannelState>();
        foreach (var item in Items(document, credential))
        {
            if (Guid.TryParse(Text(item, "Id"), out var id))
            {
                states[id] = State(item, "CurrentState");
            }
        }

        return states;
    }

    /// <summary>Đăng xuất mọi phiên (có giới hạn thời gian) rồi đóng.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        await _idleTimer.DisposeAsync().ConfigureAwait(false);
        await Task.WhenAll(_sessions.Values.Select(LogoutAsync)).ConfigureAwait(false);
        _http.Dispose();
    }

    /// <summary>Đăng xuất phiên lâu không dùng (bộ hẹn giờ gọi mỗi phút; test gọi trực tiếp).</summary>
    internal Task LogoutIdleAsync()
    {
        var now = _time.GetUtcNow();
        return Task.WhenAll(_sessions.Values.Where(s => s.Token is not null && now - s.LastUsed >= IdleLogout).Select(LogoutAsync).ToList());
    }

    // ───────────── HTTP

    private async Task<JsonDocument> GetAsync(
        VmsProCredential credential, string path, TimeSpan timeout, bool userInitiated, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
        var session = _sessions.GetOrAdd(SessionKey.Of(credential), _ => new Session(new UriBuilder(Uri.UriSchemeHttp, credential.Host, credential.ApiPort).Uri));
        for (var attempt = 0; ; attempt++)
        {
            var token = await EnsureTokenAsync(session, credential, userInitiated, cancellationToken).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(session.Root, path));
            // VMS nhận token trần, không có "Bearer"
            request.Headers.TryAddWithoutValidation("Authorization", token);
            using var response = await SendAsync(request, credential, timeout, cancellationToken).ConfigureAwait(false);
            session.LastUsed = _time.GetUtcNow();
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                session.Forget(token);
                if (attempt == 0)
                {
                    continue;
                }

                throw Failure(VmsProError.SessionRejected, credential, "không nhận phiên vừa đăng nhập (401)");
            }

            ThrowForStatus(response, credential, path);
            return await ReadAsync(response, credential, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<string> EnsureTokenAsync(Session session, VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
    {
        if (session.Token is { } current)
        {
            return current;
        }

        await session.LoginGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (session.Token is { } justSignedIn)
            {
                return justSignedIn;
            }

            if (!userInitiated && session.RefusedUntil is { } until && _time.GetUtcNow() < until)
            {
                throw Failure(VmsProError.LoginRefused, credential, "đã từ chối đăng nhập, tạm ngừng tự thử lại");
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(session.Root, "/vms/get_token"))
            {
                Content = JsonContent.Create(new Dictionary<string, string> { ["username"] = credential.Username, ["password"] = credential.Password }),
            };
            using var response = await SendAsync(request, credential, LoginTimeout, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                session.RefusedUntil = _time.GetUtcNow() + RefusedLoginHold;
                throw Failure(VmsProError.LoginRefused, credential, "từ chối đăng nhập (sai tài khoản / mật khẩu hoặc IP bị chặn)");
            }

            ThrowForStatus(response, credential, "/vms/get_token");
            using var document = await ReadAsync(response, credential, cancellationToken).ConfigureAwait(false);
            var token = TryGet(document.RootElement, "data", out var data) && data.ValueKind == JsonValueKind.Object ? Text(data, "token") : string.Empty;
            if (token.Length == 0)
            {
                throw Failure(VmsProError.InvalidResponse, credential, "đăng nhập không trả phiên");
            }

            session.RefusedUntil = null;
            session.LastUsed = _time.GetUtcNow();
            session.Token = token;
            return token;
        }
        finally
        {
            session.LoginGate.Release();
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, VmsProCredential credential, TimeSpan timeout, CancellationToken cancellationToken)
    {
        request.Headers.TryAddWithoutValidation("X-Client-Type", ClientType);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw Failure(VmsProError.Timeout, credential, "không trả lời trong " + timeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + " giây", ex);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            throw Failure(VmsProError.InvalidResponse, credential, "trả lời quá lớn", ex);
        }
        catch (HttpRequestException ex)
        {
            throw Failure(VmsProError.Unreachable, credential, "không kết nối được: " + ex.Message, ex);
        }
    }

    private static void ThrowForStatus(HttpResponseMessage response, VmsProCredential credential, string path)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var code = (int)response.StatusCode;
        throw response.StatusCode switch
        {
            HttpStatusCode.ServiceUnavailable => Failure(VmsProError.Busy, credential, "bận, đang khởi động lại hoặc hết phiên (503)"),
            HttpStatusCode.Forbidden => Failure(VmsProError.Rejected, credential, $"không cho phép {path} (403)"),
            HttpStatusCode.NotFound => Failure(VmsProError.NotSupported, credential, $"chưa hỗ trợ {path} (404)"),
            _ => Failure(VmsProError.InvalidResponse, credential, string.Create(CultureInfo.InvariantCulture, $"trả HTTP {code} cho {path}")),
        };
    }

    /// <summary>Đọc vỏ <c>{code, msg, data}</c>; <c>code</c> khác 0 ⇒ VMS từ chối.</summary>
    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, VmsProCredential credential, CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw Failure(VmsProError.InvalidResponse, credential, "trả lời không phải JSON", ex);
        }

        var root = document.RootElement;
        if (!TryGet(root, "code", out var code) || code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var value))
        {
            document.Dispose();
            throw Failure(VmsProError.InvalidResponse, credential, "trả lời thiếu mã kết quả");
        }

        if (value != 0)
        {
            var message = Text(root, "msg");
            document.Dispose();
            throw Failure(VmsProError.Rejected, credential, "từ chối: " + (message.Length > 200 ? message[..200] : message));
        }

        return document;
    }

    private async Task LogoutAsync(Session session)
    {
        if (session.TakeToken() is not { } token)
        {
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(session.Root, "/vms/logout")) { Content = JsonContent.Create(new { }) };
            request.Headers.TryAddWithoutValidation("Authorization", token);
            request.Headers.TryAddWithoutValidation("X-Client-Type", ClientType);
            using var limit = new CancellationTokenSource(LogoutTimeout);
            using var response = await _http.SendAsync(request, limit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or ObjectDisposedException)
        {
            // Đăng xuất là phép lịch sự: không được thì phiên tự hết hạn bên VMS
        }
    }

    private static VmsProException Failure(VmsProError error, VmsProCredential credential, string detail, Exception? inner = null) =>
        new(error, string.Create(CultureInfo.InvariantCulture, $"VMS Pro {credential.Host}:{credential.ApiPort} ({credential.Username}) {detail}"), inner);

    // ───────────── JSON: VMS trả PascalCase, vỏ chữ thường, tài liệu ghi camelCase — không phân biệt hoa / thường

    private static IEnumerable<JsonElement> Items(JsonDocument document, VmsProCredential credential)
    {
        // Thiếu "data" không phải "không có camera nào"
        if (!TryGet(document.RootElement, "data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            throw Failure(VmsProError.InvalidResponse, credential, "trả lời thiếu danh sách");
        }

        return data.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object);
    }

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string Text(JsonElement element, string name) =>
        TryGet(element, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : string.Empty;

    private static bool Flag(JsonElement element, string name) => TryGet(element, name, out var value) && value.ValueKind == JsonValueKind.True;

    private static VmsChannelState State(JsonElement element, string name) =>
        TryGet(element, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var state)
            ? state switch
            {
                -1 => VmsChannelState.Offline,
                0 => VmsChannelState.Starting,
                1 => VmsChannelState.Connected,
                2 => VmsChannelState.Recording,
                _ => VmsChannelState.Unknown,
            }
            : VmsChannelState.Unknown;

    /// <summary>Khoá phiên. Mật khẩu chỉ giữ dạng băm — thử mật khẩu khác không làm mất phiên đang dùng.</summary>
    private readonly record struct SessionKey(string Host, int Port, string Username, string PasswordHash)
    {
        public static SessionKey Of(VmsProCredential credential) => new(
            credential.Host.ToLowerInvariant(),
            credential.ApiPort,
            credential.Username,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential.Password))));
    }

    private sealed class Session(Uri root)
    {
        private string? _token;
        private long _lastUsedTicks;

        public Uri Root { get; } = root;

        public SemaphoreSlim LoginGate { get; } = new(1, 1);

        /// <summary>Đọc từ bộ hẹn giờ, ghi từ luồng gọi lệnh.</summary>
        public DateTimeOffset LastUsed
        {
            get => new(Volatile.Read(ref _lastUsedTicks), TimeSpan.Zero);
            set => Volatile.Write(ref _lastUsedTicks, value.UtcTicks);
        }

        /// <summary>Chỉ dùng khi đang giữ <see cref="LoginGate"/>.</summary>
        public DateTimeOffset? RefusedUntil { get; set; }

        public string? Token
        {
            get => Volatile.Read(ref _token);
            set => Volatile.Write(ref _token, value);
        }

        /// <summary>Bỏ token hỏng — chỉ khi vẫn là token đó (luồng khác có thể vừa đăng nhập lại).</summary>
        public void Forget(string token) => Interlocked.CompareExchange(ref _token, null, token);

        public string? TakeToken() => Interlocked.Exchange(ref _token, null);
    }
}
