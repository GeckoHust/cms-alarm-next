using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Server.Media;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>CAM-04: chạy / giám sát VMS Core với máy giả (không chạy VMSCoreServer thật), cấu hình, hook, Job Object.</summary>
public sealed class VmsCoreHostTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeMachine _machine = new();
    private readonly FakeClock _clock = new();
    private readonly List<string> _log = [];
    private readonly List<string> _errors = [];
    private MediaConfig _config = new(0);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Core_runs_only_when_wanted()
    {
        await using var host = NewHost();
        await host.TickAsync(default);
        Assert.Empty(_machine.Started);

        host.SetWanted(true);
        await host.TickAsync(default);
        Assert.Equal((VmsCoreState.Running, 8554, 1L), (host.Status.State, host.Status.RtspPort, host.Status.Session));
        Assert.NotNull(host.Connection);

        host.SetWanted(false);
        await host.TickAsync(default);
        Assert.Equal(VmsCoreState.Stopped, host.Status.State);
        Assert.Null(host.Connection);
        Assert.True(_machine.Started.Single().Killed);
    }

    [Fact]
    public async Task Another_server_holding_the_core_is_reported_and_its_core_is_not_swept()
    {
        // Hai bản Server trên một máy dev dùng chung .run\vmscore: không được dọn Core của nhau
        _machine.ClaimedElsewhere = true;
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);

        Assert.Equal((VmsCoreState.Failed, VmsCoreFault.OtherServer), (host.Status.State, host.Status.Fault));
        Assert.Equal(0, _machine.LeftoverSweeps);
        Assert.Empty(_machine.Started);

        _machine.ClaimedElsewhere = false;
        _clock.Advance(TimeSpan.FromSeconds(5));
        await host.TickAsync(default);
        Assert.Equal(VmsCoreState.Running, host.Status.State);
        Assert.True(_machine.Claimed);

        host.SetWanted(false);
        await host.TickAsync(default);
        Assert.False(_machine.Claimed);
    }

    [Fact]
    public void Claim_is_exclusive_on_the_machine_and_released_on_dispose()
    {
        var exe = Path.Combine(_temp.Path, "VMSCoreServer.exe");
        using var first = new WindowsVmsCoreEnvironment((_, _) => { });
        using var second = new WindowsVmsCoreEnvironment((_, _) => { });

        Assert.True(first.TryClaim(exe));
        Assert.True(first.TryClaim(exe.ToUpperInvariant()));
        Assert.False(second.TryClaim(exe));
        Assert.True(second.TryClaim(Path.Combine(_temp.Path, "khac", "VMSCoreServer.exe")));
        second.ReleaseClaim();
        first.Dispose();
        Assert.True(second.TryClaim(exe));
    }

    [Fact]
    public async Task Config_and_logs_go_to_the_data_folder_with_a_fresh_secret_each_start()
    {
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);
        var first = await File.ReadAllTextAsync(Path.Combine(_temp.Path, "data", "config.ini"));
        _machine.Started[^1].HasExited = true;
        await host.TickAsync(default);
        _clock.Advance(TimeSpan.FromSeconds(5));
        await host.TickAsync(default);
        var second = await File.ReadAllTextAsync(Path.Combine(_temp.Path, "data", "config.ini"));

        Assert.Equal(["-c", Path.Combine(_temp.Path, "data", "config.ini"), "--log-dir", Path.Combine(_temp.Path, "data", "logs")], _machine.Started[0].Arguments);
        Assert.NotEqual(Secret(first), Secret(second));
        Assert.Equal(64, Secret(first).Length);
        Assert.DoesNotContain(_log, l => l.Contains(Secret(first), StringComparison.Ordinal) || l.Contains(Secret(second), StringComparison.Ordinal));
        Assert.Equal(_machine.Secrets, [Secret(first), Secret(second)]);
    }

    [Fact]
    public async Task Never_starts_next_to_vms_pro_or_another_core()
    {
        _machine.OtherCore = true;
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);

        Assert.Equal((VmsCoreState.Failed, VmsCoreFault.AnotherInstance), (host.Status.State, host.Status.Fault));
        Assert.Empty(_machine.Started);

        _machine.OtherCore = false;   // VMS Pro đã tắt
        _clock.Advance(TimeSpan.FromSeconds(5));
        await host.TickAsync(default);
        Assert.Equal(VmsCoreState.Running, host.Status.State);
    }

    [Theory]
    [InlineData(VmsCoreFault.NotInstalled)]
    [InlineData(VmsCoreFault.ConfigInvalid)]
    [InlineData(VmsCoreFault.PortBusy)]
    [InlineData(VmsCoreFault.StartFailed)]
    [InlineData(VmsCoreFault.ExitedEarly)]
    [InlineData(VmsCoreFault.NoAnswer)]
    public async Task Every_fault_is_reported_and_logged_once(VmsCoreFault fault)
    {
        _machine.Installed = fault != VmsCoreFault.NotInstalled;
        _config = fault switch
        {
            VmsCoreFault.ConfigInvalid => new MediaConfig(0, "tệp hỏng"),
            VmsCoreFault.PortBusy => new MediaConfig(9000),
            _ => _config,
        };
        _machine.BusyPorts.Add(9000);
        _machine.StartError = fault == VmsCoreFault.StartFailed ? new System.ComponentModel.Win32Exception(5) : null;
        _machine.ExitImmediately = fault == VmsCoreFault.ExitedEarly;
        _machine.Answers = fault != VmsCoreFault.NoAnswer;
        await using var host = NewHost();
        host.SetWanted(true);

        for (var i = 0; i < 3; i++)
        {
            await host.TickAsync(default);
            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        Assert.Equal((VmsCoreState.Failed, fault), (host.Status.State, host.Status.Fault));
        Assert.Null(host.Connection);
        Assert.Single(_log);
        Assert.All(_machine.Started, p => Assert.True(p.HasExited));   // không để lại tiến trình
    }

    [Fact]
    public async Task Early_exit_because_another_core_appeared_is_told_apart()
    {
        _machine.ExitImmediately = true;
        _machine.OtherCoreAfterStart = true;
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);

        Assert.Equal(VmsCoreFault.AnotherInstance, host.Status.Fault);
    }

    [Fact]
    public async Task Configured_port_is_used_or_reported_never_replaced()
    {
        _config = new MediaConfig(9100);
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);

        Assert.Equal(9100, host.Status.RtspPort);
    }

    [Theory]
    [InlineData(false, new int[0], 8554)]
    [InlineData(false, new[] { 8554, 8564 }, 8574)]
    [InlineData(true, new int[0], 8564)]           // máy có VMS Pro: chừa cổng của nó dù nó chưa chạy
    public async Task Automatic_port_skips_busy_ones(bool vmsPro, int[] busy, int expected)
    {
        _machine.VmsPro = vmsPro;
        _machine.BusyPorts.UnionWith(busy);
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);

        Assert.Equal(expected, host.Status.RtspPort);
    }

    [Fact]
    public async Task Crash_restarts_with_a_new_session_and_backs_off()
    {
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);
        _machine.Started[^1].HasExited = true;

        await host.TickAsync(default);
        Assert.Equal(VmsCoreState.Failed, host.Status.State);
        Assert.Null(host.Connection);
        await host.TickAsync(default);
        Assert.Single(_machine.Started);              // chưa tới hẹn

        _clock.Advance(TimeSpan.FromSeconds(5));
        await host.TickAsync(default);
        Assert.Equal((VmsCoreState.Running, 2L), (host.Status.State, host.Status.Session));
    }

    [Fact]
    public async Task Repeated_failures_are_retried_at_most_once_a_minute()
    {
        _machine.ExitImmediately = true;
        await using var host = NewHost();
        host.SetWanted(true);
        for (var second = 0; second < 600; second++)
        {
            await host.TickAsync(default);
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.InRange(_machine.Started.Count, 8, 15);   // 5+10+20+40+60+60…
    }

    [Fact]
    public async Task Slow_api_is_tolerated_twice_then_restarted()
    {
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);
        _machine.Answers = false;

        await host.TickAsync(default);
        await host.TickAsync(default);
        Assert.Equal(VmsCoreState.Running, host.Status.State);
        await host.TickAsync(default);
        Assert.Equal((VmsCoreState.Failed, VmsCoreFault.NoAnswer), (host.Status.State, host.Status.Fault));
        Assert.True(_machine.Started[0].Killed);
    }

    [Fact]
    public async Task User_restart_skips_the_backoff()
    {
        _machine.OtherCore = true;
        await using var host = NewHost();
        host.SetWanted(true);
        await host.TickAsync(default);
        _machine.OtherCore = false;
        host.RequestRestart();

        await host.TickAsync(default);

        Assert.Equal(VmsCoreState.Running, host.Status.State);
    }

    [Fact]
    public async Task Closing_kills_the_core()
    {
        var host = NewHost();
        host.Start();
        host.SetWanted(true);
        for (var i = 0; i < 100 && host.Status.State != VmsCoreState.Running; i++)
        {
            await Task.Delay(20);
        }

        await host.DisposeAsync();
        await host.DisposeAsync();

        Assert.True(_machine.Started.Single().Killed);
        Assert.Equal(VmsCoreState.Stopped, host.Status.State);
        Assert.Empty(_errors);
    }

    [Fact]
    public void Config_turns_everything_off_except_rtsp_and_locks_the_api()
    {
        var text = VmsCoreConfig.Build("s3cret", 1111, 8554, new Uri("http://127.0.0.1:2222/tok/"), loopbackOnly: false);
        var ini = Ini(text);

        Assert.Equal("s3cret", ini["api.secret"]);
        Assert.Equal("0", ini["api.apidebug"]);
        Assert.Equal(("1111", "::1,127.0.0.1"), (ini["http.port"], ini["http.allow_ip_range"]));
        Assert.Equal(("8554", "0"), (ini["rtsp.port"], ini["rtsp.authbasic"]));
        Assert.All(new[] { "rtmp.port", "srt.port", "shell.port", "rtp_proxy.port", "onvif.port", "rtc.port", "rtsp.sslport", "http.sslport" }, k => Assert.Equal("0", ini[k]));
        Assert.Equal("http://127.0.0.1:2222/tok/on_rtsp_auth", ini["hook.on_rtsp_auth"]);
        Assert.Equal("http://127.0.0.1:2222/tok/on_rtsp_realm", ini["hook.on_rtsp_realm"]);
        Assert.Equal("http://127.0.0.1:2222/tok/on_publish", ini["hook.on_publish"]);   // để trống = cho đẩy luồng vào
        Assert.Equal("1", ini["hook.enable"]);
        Assert.Equal("::", ini["general.listen_ip"]);
        Assert.Equal("127.0.0.1", Ini(VmsCoreConfig.Build("s", 1, 2, new Uri("http://127.0.0.1:3/t/"), loopbackOnly: true))["general.listen_ip"]);
        Assert.DoesNotContain("{", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void Media_config_file_round_trips_and_a_broken_file_is_an_error()
    {
        var path = Path.Combine(_temp.Path, "sub", MediaConfigFile.FileName);
        Assert.Equal(new MediaConfig(0), MediaConfigFile.Load(path));
        MediaConfigFile.Save(path, 9000);
        Assert.Equal(new MediaConfig(9000), MediaConfigFile.Load(path));
        File.WriteAllText(path, "{ hỏng");
        Assert.NotNull(MediaConfigFile.Load(path).Error);
        File.WriteAllText(path, "{\"RtspPort\":70000}");
        Assert.NotNull(MediaConfigFile.Load(path).Error);
        Assert.Throws<ArgumentOutOfRangeException>(() => MediaConfigFile.Save(path, 70000));
    }

    [Fact]
    public void Port_check_sees_both_ipv4_and_ipv6_listeners()
    {
        using var environment = new WindowsVmsCoreEnvironment((context, _) => _errors.Add(context));
        var port = environment.FreeLoopbackPort();
        Assert.True(environment.IsPortFree(port));
        using (var v4 = new TcpListener(IPAddress.Any, port) { ExclusiveAddressUse = true })
        {
            v4.Start();
            Assert.False(environment.IsPortFree(port));
        }

        Assert.True(environment.IsPortFree(port));
        if (Socket.OSSupportsIPv6)
        {
            using var v6 = new TcpListener(IPAddress.IPv6Any, port) { ExclusiveAddressUse = true };
            v6.Start();
            Assert.False(environment.IsPortFree(port));
        }
    }

    [Fact]
    public async Task Closing_the_job_stops_the_child_process()
    {
        // Chỉ dừng tiến trình ping do chính test khởi động
        using var process = Process.Start(new ProcessStartInfo("ping.exe", ["-n", "60", "127.0.0.1"]) { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            var job = new ChildProcessJob();
            job.Attach(process);
            Assert.False(process.HasExited);
            job.Dispose();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await process.WaitForExitAsync(limit.Token);
            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    private VmsCoreHost NewHost() => new(
        new VmsCoreOptions(Path.Combine(_temp.Path, "VMSCoreServer.exe"), Path.Combine(_temp.Path, "data"), () => _config),
        _machine,
        _machine.CreateApi,
        () => new Uri("http://127.0.0.1:1/hook/"),
        _log.Add,
        (context, ex) => _errors.Add(context + ": " + ex.Message),
        _clock,
        TimeSpan.Zero);

    private static string Secret(string config) => Ini(config)["api.secret"];

    private static Dictionary<string, string> Ini(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var section = string.Empty;
        foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != ';'))
        {
            if (line[0] == '[')
            {
                section = line[1..^1];
                continue;
            }

            var equal = line.IndexOf('=', StringComparison.Ordinal);
            map[$"{section}.{line[..equal]}"] = line[(equal + 1)..];
        }

        return map;
    }

    internal sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FakeProcess(string[] arguments) : IVmsCoreProcess
    {
        private readonly TaskCompletionSource _exited = new();
        private bool _hasExited;

        public string[] Arguments { get; } = arguments;

        public bool Killed { get; private set; }

        public int Id => 4242;

        public bool HasExited
        {
            get => _hasExited;
            set
            {
                _hasExited = value;
                _exited.TrySetResult();
            }
        }

        public Task Exited => _exited.Task;

        public bool Kill()
        {
            Killed = true;
            HasExited = true;
            return true;
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeMachine : IVmsCoreEnvironment
    {
        public bool Installed { get; set; } = true;

        public bool OtherCore { get; set; }

        public bool OtherCoreAfterStart { get; set; }

        public bool VmsPro { get; set; }

        public bool ExitImmediately { get; set; }

        public bool Answers { get; set; } = true;

        public Exception? StartError { get; set; }

        public HashSet<int> BusyPorts { get; } = [];

        public List<FakeProcess> Started { get; } = [];

        public List<string> Secrets { get; } = [];

        /// <summary>Bản Server khác đang giữ chỗ.</summary>
        public bool ClaimedElsewhere { get; set; }

        public bool Claimed { get; private set; }

        public int LeftoverSweeps { get; private set; }

        public bool IsInstalled(string exePath) => Installed;

        public bool TryClaim(string exePath) => Claimed = !ClaimedElsewhere;

        public void ReleaseClaim() => Claimed = false;

        public void KillLeftovers(string exePath) => LeftoverSweeps++;

        public bool IsOtherCoreRunning(string exePath) => OtherCore || (OtherCoreAfterStart && Started.Count > 0);

        public bool IsVmsProInstalled() => VmsPro;

        public bool IsPortFree(int port) => !BusyPorts.Contains(port);

        public int FreeLoopbackPort() => 30000 + Started.Count;

        public IVmsCoreProcess Start(string exePath, string workingDirectory, IReadOnlyList<string> arguments)
        {
            if (StartError is not null)
            {
                throw StartError;
            }

            var process = new FakeProcess([.. arguments]) { HasExited = ExitImmediately };
            Started.Add(process);
            return process;
        }

        public IVmsCoreApi CreateApi(int port, string secret)
        {
            Secrets.Add(secret);
            return new FakeApi(this);
        }

        private sealed class FakeApi(FakeMachine machine) : IVmsCoreApi
        {
            public Task<bool> PingAsync(CancellationToken cancellationToken) => Task.FromResult(machine.Answers);

            public Task<AddProxyReply> AddProxyAsync(string stream, string fullUrl, CancellationToken cancellationToken) => throw new NotSupportedException();

            public Task<bool> RemoveProxyAsync(string stream, CancellationToken cancellationToken) => throw new NotSupportedException();

            public Task<IReadOnlyDictionary<string, VmsCoreStream>?> GetStreamsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        }
    }
}

/// <summary>CAM-04: máy chủ hook loopback — mã bí mật trong đường dẫn, trả lời theo luật, yêu cầu hỏng bị từ chối.</summary>
public sealed class VmsCoreHookServerTests : IDisposable
{
    private static readonly Guid CameraId = Guid.NewGuid();
    private readonly List<string> _errors = [];
    private readonly VmsCoreHookServer _server;
    private readonly Uri _base;
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false });

    public VmsCoreHookServerTests()
    {
        _server = new VmsCoreHookServer(
            id => id == CameraId ? new HookCamera(true, "admin", new SecretValue(SecretState.Available, "mật khẩu camera")) : null,
            (context, ex) => _errors.Add(context + ex.Message));
        _base = _server.Start();
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
    }

    [Fact]
    public async Task Answers_follow_the_rules_and_never_contain_the_password()
    {
        var stream = CoreStreamName.Of(CameraId);

        Assert.Equal("{\"code\":0,\"realm\":\"cms\"}", await PostAsync("on_rtsp_realm", $$"""{"app":"cms","stream":"{{stream}}","ip":"192.168.1.9"}"""));
        Assert.Equal("{\"code\":0,\"realm\":\"\"}", await PostAsync("on_rtsp_realm", $$"""{"app":"cms","stream":"{{stream}}","ip":"127.0.0.1"}"""));
        var auth = await PostAsync("on_rtsp_auth", $$"""{"app":"cms","stream":"{{stream}}","user_name":"admin","realm":"cms","ip":"192.168.1.9"}""");
        Assert.Contains("\"code\":0", auth, StringComparison.Ordinal);
        Assert.Contains("\"encrypted\":true", auth, StringComparison.Ordinal);
        Assert.Contains(CoreHookRules.Ha1("admin", "mật khẩu camera"), auth, StringComparison.Ordinal);
        Assert.DoesNotContain("mật khẩu", auth, StringComparison.Ordinal);
        var denied = await PostAsync("on_rtsp_auth", $$"""{"app":"cms","stream":"{{stream}}","user_name":"khac","realm":"cms"}""");
        Assert.Contains("\"code\":401", denied, StringComparison.Ordinal);
        Assert.Contains("\"code\":-1", await PostAsync("on_publish", "{}"), StringComparison.Ordinal);
        Assert.Empty(_errors);
    }

    [Theory]
    [InlineData("/sai-ma/on_rtsp_auth")]
    [InlineData("/on_rtsp_auth")]
    [InlineData("/")]
    public async Task Wrong_path_token_is_refused(string path)
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(new Uri(_base, path), content);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("không phải json")]
    [InlineData("")]
    public async Task Broken_body_is_refused(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(new Uri(_base, "on_rtsp_auth"), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_post_is_accepted_and_garbage_does_not_break_the_server()
    {
        using (var get = await _http.GetAsync(new Uri(_base, "on_rtsp_auth")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, get.StatusCode);
        }

        using (var raw = new TcpClient())
        {
            await raw.ConnectAsync(IPAddress.Loopback, _base.Port);
            await raw.GetStream().WriteAsync(new byte[20 * 1024]);   // đầu yêu cầu quá dài
        }

        Assert.Contains("realm", await PostAsync("on_rtsp_realm", "{}"), StringComparison.Ordinal);
    }

    [Fact]
    public void Listens_on_loopback_with_an_unguessable_path()
    {
        Assert.Equal("127.0.0.1", _base.Host);
        Assert.Matches("^/[0-9a-f]{48}/$", _base.AbsolutePath);
        Assert.Equal(_base, _server.Start());   // gọi lại không mở cổng mới
    }

    private async Task<string> PostAsync(string hook, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(new Uri(_base, hook), content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}
