using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Server.Media;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// CAM-04 với <b>VMSCoreServer thật</b> — chỉ chạy trên máy dev khi đặt <c>CMSNEXT_TEST_VMSCORE</c> = thư mục có <c>VMSCoreServer.exe</c> (vd <c>&lt;repo&gt;\.run\vmscore</c>).
/// Chỉ nghe 127.0.0.1, cổng trống tự chọn, nguồn RTSP giả do test dựng — không nối camera thật. Chỉ dừng đúng tiến trình do test khởi động.
/// <para>CẢNH BÁO: <b>đóng VMS Pro và mọi VMS Core khác trước</b> — bản Core chỉ cho một bản mỗi phiên Windows và VMS Pro giết / gắn mọi tiến trình tên VMSCoreServer.
/// Còn chương trình đó đang chạy thì test báo lỗi ngay, không khởi động gì.</para>
/// Chạy: <c>dotnet test tests/CmsAlarmNext.Server.Ui.Tests --filter RealVmsCoreTests</c>.
/// </summary>
public sealed partial class RealVmsCoreTests : IAsyncLifetime
{
    private readonly TempDirectory _temp = new();
    private readonly List<string> _log = [];
    private WindowsVmsCoreEnvironment? _environment;
    private VmsCoreHost? _host;
    private ForcedAuthHook? _hook;
    private string? _folder;
    private string[] _filesBefore = [];

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("CMSNEXT_TEST_VMSCORE") is not { Length: > 0 } folder)
        {
            return;
        }

        _folder = folder;
        var exe = Path.Combine(folder, "VMSCoreServer.exe");
        Assert.True(File.Exists(exe), "Không có " + exe);
        _filesBefore = Directory.GetFileSystemEntries(folder);
        _environment = new WindowsVmsCoreEnvironment((context, ex) => _log.Add(context + ": " + ex.Message));
        Assert.False(_environment.IsOtherCoreRunning(exe), "Máy đang chạy VMS Pro hoặc VMS Core khác — đóng trước khi chạy test này");
        _hook = new ForcedAuthHook();
        _host = new VmsCoreHost(
            new VmsCoreOptions(exe, Path.Combine(_temp.Path, "core"), () => new MediaConfig(0), LoopbackOnly: true),
            _environment,
            (port, secret) => new VmsCoreClient(port, secret),
            () => _hook.Base,
            _log.Add,
            (context, ex) => _log.Add(context + ": " + ex.Message));
        _host.SetWanted(true);
        await _host.TickAsync(default);
        Assert.True(_host.Status.State == VmsCoreState.Running, $"{_host.Status} {string.Join(" | ", _log)}");
    }

    public async Task DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        _environment?.Dispose();
        _hook?.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public void Command_line_keeps_the_program_folder_untouched()
    {
        if (_folder is null)
        {
            return;
        }

        Assert.True(File.Exists(Path.Combine(_temp.Path, "core", "config.ini")));
        Assert.Equal(_filesBefore.Order(), Directory.GetFileSystemEntries(_folder).Order());   // không ghi config.ini / logs / www vào thư mục chương trình
        Assert.NotEmpty(Directory.GetFileSystemEntries(Path.Combine(_temp.Path, "core", "logs")));
    }

    [Fact]
    public void Everything_listens_on_loopback_only()
    {
        if (_host is null)
        {
            return;
        }

        var listeners = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Where(e => e.Port == _host.Status.RtspPort).ToList();
        Assert.NotEmpty(listeners);
        Assert.All(listeners, e => Assert.True(IPAddress.IsLoopback(e.Address), e.ToString()));
    }

    [Theory]
    [InlineData("simple123")]
    [InlineData("p@ss:w/rd#1?%")]
    [InlineData("mật khẩu")]
    public async Task Escaped_password_reaches_the_camera_unchanged(string password)
    {
        if (_host is null)
        {
            return;
        }

        using var camera = new FakeCamera("ad@min", password);
        var url = RtspUrls.WithCredentials($"rtsp://127.0.0.1:{camera.Port}/live?channel=1&subtype=0", "ad@min", password);

        var reply = await _host.Connection!.Api.AddProxyAsync("escape", url, default);
        await _host.Connection.Api.RemoveProxyAsync("escape", default);

        Assert.True(camera.Authenticated, $"Camera giả không nhận được mật khẩu đúng; Core trả {reply}; {camera.LastAuthorization}");
        Assert.Contains("channel=1&subtype=0", camera.LastRequest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_password_is_reported_as_unauthorized()
    {
        if (_host is null)
        {
            return;
        }

        using var camera = new FakeCamera("admin", "đúng");
        var reply = await _host.Connection!.Api.AddProxyAsync(
            "sai", RtspUrls.WithCredentials($"rtsp://127.0.0.1:{camera.Port}/live", "admin", "sai"), default);

        Assert.Equal(new AddProxyReply(AddProxyOutcome.Failed, StreamFailure.Unauthorized), reply);
    }

    [Fact]
    public async Task Closed_port_is_reported_as_refused()
    {
        if (_host is null)
        {
            return;
        }

        var reply = await _host.Connection!.Api.AddProxyAsync("dong", $"rtsp://127.0.0.1:{_environment!.FreeLoopbackPort()}/live", default);

        Assert.Equal(AddProxyOutcome.Failed, reply.Outcome);
        Assert.Equal(StreamFailure.Refused, reply.Failure);
    }

    [Fact]
    public async Task Empty_list_is_a_valid_answer()
    {
        if (_host is null)
        {
            return;
        }

        Assert.Empty((await _host.Connection!.Api.GetStreamsAsync(default))!);
    }

    [Fact]
    public async Task Viewer_digest_works_with_ha1_from_the_hook()
    {
        if (_host is null)
        {
            return;
        }

        // Hook của test luôn bắt xác thực (kể cả loopback) và trả HA1 của admin / mk
        Assert.Contains(" 401 ", await DescribeAsync("admin", "SAI"), StringComparison.Ordinal);
        Assert.DoesNotContain(" 401 ", await DescribeAsync("admin", "mk"), StringComparison.Ordinal);   // qua xác thực; luồng không có ⇒ 404
    }

    [Fact]
    public async Task Publishing_into_core_is_refused()
    {
        if (_host is null)
        {
            return;
        }

        var sdp = "v=0\r\no=- 0 0 IN IP4 127.0.0.1\r\ns=x\r\nc=IN IP4 127.0.0.1\r\nt=0 0\r\nm=video 0 RTP/AVP 96\r\na=rtpmap:96 H264/90000\r\na=control:streamid=0\r\n";
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, _host.Status.RtspPort);
        var reply = await ExchangeAsync(client.GetStream(),
            $"ANNOUNCE rtsp://127.0.0.1:{_host.Status.RtspPort}/cms/cam{Guid.NewGuid()} RTSP/1.0\r\nCSeq: 1\r\nContent-Type: application/sdp\r\nContent-Length: {sdp.Length}\r\n\r\n{sdp}");

        Assert.DoesNotContain(" 200 ", reply.Split("\r\n")[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Killed_core_comes_back_with_a_new_session()
    {
        if (_host is null)
        {
            return;
        }

        var session = _host.Status.Session;
        _host.Start();
        var pid = int.Parse(PidInLog().Match(string.Join('\n', _log)).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        using (var process = Process.GetProcessById(pid))
        {
            Assert.Equal("VMSCoreServer", process.ProcessName);
            process.Kill();   // đúng tiến trình test vừa khởi động
        }

        for (var i = 0; i < 200 && _host.Status.Session == session; i++)
        {
            await Task.Delay(100);
        }

        Assert.Equal((VmsCoreState.Running, session + 1), (_host.Status.State, _host.Status.Session));
    }

    [GeneratedRegex(@"PID (\d+)")]
    private static partial Regex PidInLog();

    private async Task<string> DescribeAsync(string user, string password)
    {
        var url = $"rtsp://127.0.0.1:{_host!.Status.RtspPort}/cms/cam{Guid.NewGuid()}";
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, _host.Status.RtspPort);
        var stream = client.GetStream();
        var challenge = await ExchangeAsync(stream, $"DESCRIBE {url} RTSP/1.0\r\nCSeq: 1\r\n\r\n");
        var nonce = Regex.Match(challenge, "nonce=\"([^\"]+)\"").Groups[1].Value;
        Assert.Contains("realm=\"cms\"", challenge, StringComparison.Ordinal);
        var ha2 = Md5($"DESCRIBE:{url}");
        var response = Md5($"{CoreHookRules.Ha1(user, password)}:{nonce}:{ha2}");
        return await ExchangeAsync(stream,
            $"DESCRIBE {url} RTSP/1.0\r\nCSeq: 2\r\nAuthorization: Digest username=\"{user}\", realm=\"cms\", nonce=\"{nonce}\", uri=\"{url}\", response=\"{response}\"\r\n\r\n");
    }

    private static async Task<string> ExchangeAsync(NetworkStream stream, string request)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        var buffer = new byte[8192];
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));   // luồng không có: Core chờ maxStreamWaitMS = 15 s
        var read = await stream.ReadAsync(buffer, limit.Token);
        return Encoding.ASCII.GetString(buffer, 0, read);
    }

    private static string Md5(string text) => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>Hook bắt xác thực cả người xem loopback (luật thật bỏ qua loopback nên không thử được Digest trên một máy).</summary>
    private sealed class ForcedAuthHook : IDisposable
    {
        private readonly HttpListener _listener = new();

        public ForcedAuthHook()
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Base = new Uri($"http://localhost:{port}/hook/");
            _listener.Prefixes.Add(Base.AbsoluteUri);
            _listener.Start();
            _ = Task.Run(RunAsync);
        }

        public Uri Base { get; }

        public void Dispose() => _listener.Close();

        private async Task RunAsync()
        {
            try
            {
                while (true)
                {
                    var context = await _listener.GetContextAsync();
                    var body = Encoding.UTF8.GetBytes(context.Request.Url!.AbsolutePath.Split('/')[^1] switch
                    {
                        "on_rtsp_realm" => "{\"code\":0,\"realm\":\"cms\"}",
                        "on_rtsp_auth" => $"{{\"code\":0,\"msg\":\"\",\"encrypted\":true,\"passwd\":\"{CoreHookRules.Ha1("admin", "mk")}\"}}",
                        "on_publish" => "{\"code\":-1,\"msg\":\"no\"}",
                        _ => "{\"code\":0}",
                    });
                    context.Response.ContentType = "application/json";
                    await context.Response.OutputStream.WriteAsync(body);
                    context.Response.Close();
                }
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // Đóng
            }
        }
    }

    /// <summary>Camera RTSP giả: chỉ kiểm Digest rồi từ chối (đủ để biết Core gửi đúng tài khoản).</summary>
    private sealed class FakeCamera : IDisposable
    {
        private const string Nonce = "0123456789abcdef";
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly string _user;
        private readonly string _password;

        public FakeCamera(string user, string password)
        {
            _user = user;
            _password = password;
            _listener.Start();
            _ = Task.Run(RunAsync);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public bool Authenticated { get; private set; }

        public string LastAuthorization { get; private set; } = string.Empty;

        public string LastRequest { get; private set; } = string.Empty;

        public void Dispose() => _listener.Stop();

        private async Task RunAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    await ServeAsync(client.GetStream());
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or IOException)
            {
                // Đóng
            }
        }

        private async Task ServeAsync(NetworkStream stream)
        {
            var buffer = new byte[8192];
            while (true)
            {
                var read = await stream.ReadAsync(buffer);
                if (read == 0)
                {
                    return;
                }

                var lines = Encoding.UTF8.GetString(buffer, 0, read).Split("\r\n");
                var request = lines[0].Split(' ');
                LastRequest = lines[0];
                var sequence = lines.FirstOrDefault(l => l.StartsWith("CSeq:", StringComparison.OrdinalIgnoreCase))?[5..].Trim() ?? "1";
                var authorization = lines.FirstOrDefault(l => l.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase));
                string reply;
                if (authorization is null)
                {
                    reply = request[0] == "OPTIONS"
                        ? $"RTSP/1.0 200 OK\r\nCSeq: {sequence}\r\nPublic: OPTIONS, DESCRIBE, SETUP, PLAY, TEARDOWN\r\n\r\n"
                        : $"RTSP/1.0 401 Unauthorized\r\nCSeq: {sequence}\r\nWWW-Authenticate: Digest realm=\"cam\", nonce=\"{Nonce}\"\r\n\r\n";
                }
                else
                {
                    LastAuthorization = authorization;
                    var uri = Regex.Match(authorization, "uri=\"([^\"]*)\"").Groups[1].Value;
                    var expected = Md5($"{Md5($"{_user}:cam:{_password}")}:{Nonce}:{Md5($"{request[0]}:{uri}")}");
                    Authenticated = authorization.Contains(expected, StringComparison.Ordinal);
                    reply = Authenticated
                        ? $"RTSP/1.0 404 Not Found\r\nCSeq: {sequence}\r\n\r\n"
                        : $"RTSP/1.0 401 Unauthorized\r\nCSeq: {sequence}\r\nWWW-Authenticate: Digest realm=\"cam\", nonce=\"{Nonce}\"\r\n\r\n";
                }

                await stream.WriteAsync(Encoding.ASCII.GetBytes(reply));
            }
        }
    }
}
