using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;

namespace CmsAlarmNext.Server.Media;

/// <summary>API của phiên Core đang chạy.</summary>
internal sealed record VmsCoreConnection(IVmsCoreApi Api, long Session);

internal interface IVmsCoreHost
{
    VmsCoreStatus Status { get; }

    /// <summary>null khi Core không chạy.</summary>
    VmsCoreConnection? Connection { get; }

    /// <summary>Có cần Core chạy không (có camera trực tiếp đang bật, hoặc đang kiểm tra kết nối).</summary>
    void SetWanted(bool wanted);
}

/// <param name="ExePath"><c>VMSCoreServer.exe</c> (không đổi tên — cập nhật Core chỉ cần chép đè thư mục).</param>
/// <param name="DataDirectory">Nơi ghi <c>config.ini</c>, log — không ghi vào thư mục chương trình.</param>
/// <param name="LoopbackOnly">RTSP cũng chỉ nghe 127.0.0.1 (chạy thử).</param>
internal sealed record VmsCoreOptions(string ExePath, string DataDirectory, Func<MediaConfig> LoadConfig, bool LoopbackOnly = false);

/// <summary>
/// Chạy và giám sát VMS Core (CAM-04; làm lại từ <c>CoreMediaServer</c> của CMS cũ). Chỉ chạy khi cần; thoát / treo ⇒ khởi động lại, giãn dần tới 60 s;
/// lỗi không tự sửa được (chưa cài, cổng bận, máy có VMS Pro…) ⇒ báo rõ và thử lại thưa. Không bao giờ giết tiến trình theo tên.
/// </summary>
internal sealed class VmsCoreHost : IVmsCoreHost, IAsyncDisposable
{
    internal const int DefaultRtspPort = 8554;

    /// <summary>Máy có VMS Pro: bắt đầu từ cặp cổng khác để VMS Pro khởi động sau vẫn lấy được cổng của nó.</summary>
    internal const int VmsProRtspPort = 8564;

    private const int PortStep = 10;
    private const int PortCandidates = 8;
    private const int PingFailuresBeforeRestart = 3;
    private static readonly TimeSpan SupervisionInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);

    // API Core lên sau khoảng 0,7 s (G0) — cho tối đa 10 s
    private const int StartPolls = 50;
    private readonly TimeSpan _startPollDelay;

    private readonly VmsCoreOptions _options;
    private readonly IVmsCoreEnvironment _environment;
    private readonly Func<int, string, IVmsCoreApi> _createApi;
    private readonly Func<Uri> _hookBase;
    private readonly Action<string, Exception> _report;
    private readonly Action<string> _log;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SemaphoreSlim _tickGate = new(1, 1);
    private IVmsCoreProcess? _process;
    private VmsCoreStatus _status = VmsCoreStatus.Stopped;
    private VmsCoreConnection? _connection;
    private Task? _loop;
    private int _wanted;
    private int _restartRequested;
    private int _pingFailures;
    private long _session;
    private TimeSpan _backoff = FirstBackoff;
    private DateTimeOffset? _nextStart;
    private VmsCoreFault? _lastLoggedFault;

    /// <param name="createApi">(cổng API, secret) → API.</param>
    /// <param name="hookBase">Địa chỉ gốc hook (bật máy chủ hook ở lần gọi đầu).</param>
    /// <param name="log">Dòng log thường; <paramref name="report"/>: lỗi.</param>
    public VmsCoreHost(
        VmsCoreOptions options,
        IVmsCoreEnvironment environment,
        Func<int, string, IVmsCoreApi> createApi,
        Func<Uri> hookBase,
        Action<string> log,
        Action<string, Exception> report,
        TimeProvider? time = null,
        TimeSpan? startPollDelay = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _createApi = createApi ?? throw new ArgumentNullException(nameof(createApi));
        _hookBase = hookBase ?? throw new ArgumentNullException(nameof(hookBase));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _time = time ?? TimeProvider.System;
        _startPollDelay = startPollDelay ?? TimeSpan.FromMilliseconds(200);
    }

    public VmsCoreStatus Status => Volatile.Read(ref _status);

    public VmsCoreConnection? Connection => Volatile.Read(ref _connection);

    public void SetWanted(bool wanted)
    {
        if (Interlocked.Exchange(ref _wanted, wanted ? 1 : 0) != (wanted ? 1 : 0))
        {
            Wake();
        }
    }

    /// <summary>Người dùng bấm Khởi động lại hoặc vừa đổi cổng: dừng và chạy lại ngay, bỏ thời gian giãn.</summary>
    public void RequestRestart()
    {
        Interlocked.Exchange(ref _restartRequested, 1);
        Wake();
    }

    public void Start() => _loop ??= Task.Run(() => RunAsync(_stop.Token));

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }

        StopProcess();
        _environment.ReleaseClaim();
        SetStatus(VmsCoreState.Stopped, null, 0, null);
    }

    /// <summary>Một bước giám sát (vòng nền gọi; test gọi trực tiếp).</summary>
    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        await _tickGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _wanted) == 0)
            {
                if (_process is not null)
                {
                    StopProcess();
                    _log("VMS Core: dừng (không còn camera trực tiếp nào đang bật)");
                }

                _environment.ReleaseClaim();
                ResetBackoff();
                SetStatus(VmsCoreState.Stopped, null, 0, null);
                return;
            }

            if (Interlocked.Exchange(ref _restartRequested, 0) == 1)
            {
                StopProcess();
                ResetBackoff();
            }

            if (_process is not null && await IsHealthyAsync(cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            if (_process is null && (_nextStart is not { } due || _time.GetUtcNow() >= due))
            {
                await StartCoreAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _tickGate.Release();
        }
    }

    /// <summary>Core còn dùng được (hoặc chưa đủ bằng chứng là hỏng). false = đã dừng, cần chạy lại.</summary>
    private async Task<bool> IsHealthyAsync(CancellationToken cancellationToken)
    {
        // Không có kết nối = lần khởi động trước bị huỷ giữa chừng
        if (_process!.HasExited || Connection is not { } connection)
        {
            Fail(VmsCoreFault.ExitedEarly, "VMS Core đã thoát");
            return false;
        }

        if (await connection.Api.PingAsync(cancellationToken).ConfigureAwait(false))
        {
            _pingFailures = 0;
            ResetBackoff();
            return true;
        }

        // API chậm một hai lần chưa coi là treo
        if (++_pingFailures < PingFailuresBeforeRestart)
        {
            return true;
        }

        Fail(VmsCoreFault.NoAnswer, $"VMS Core không trả lời API {PingFailuresBeforeRestart} lần liền");
        return false;
    }

    private async Task StartCoreAsync(CancellationToken cancellationToken)
    {
        SetStatus(VmsCoreState.Starting, null, 0, null);
        var config = _options.LoadConfig();
        if (config.Error is { } configError)
        {
            Fail(VmsCoreFault.ConfigInvalid, configError);
            return;
        }

        if (!_environment.IsInstalled(_options.ExePath))
        {
            Fail(VmsCoreFault.NotInstalled, $"Không có {_options.ExePath}");
            return;
        }

        // Trước khi dọn Core còn sót: Core đó có thể của một CMS Alarm Next Server khác đang chạy
        if (!_environment.TryClaim(_options.ExePath))
        {
            Fail(VmsCoreFault.OtherServer, "Một CMS Alarm Next Server khác trên máy này đang giữ VMS Core");
            return;
        }

        _environment.KillLeftovers(_options.ExePath);
        if (_environment.IsOtherCoreRunning(_options.ExePath))
        {
            Fail(VmsCoreFault.AnotherInstance, "Máy đang chạy VMS Pro hoặc VMS Core của chương trình khác");
            return;
        }

        if (PickRtspPort(config.RtspPort) is not { } rtspPort)
        {
            Fail(VmsCoreFault.PortBusy, config.RtspPort > 0
                ? string.Create(CultureInfo.InvariantCulture, $"Cổng RTSP {config.RtspPort} đang bị chương trình khác dùng")
                : "Không còn cổng RTSP trống trong dải tự chọn");
            return;
        }

        var httpPort = _environment.FreeLoopbackPort();
        var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        IVmsCoreProcess process;
        try
        {
            var configPath = WriteConfig(secret, httpPort, rtspPort);
            process = _environment.Start(_options.ExePath, _options.DataDirectory, ["-c", configPath, "--log-dir", LogDirectory]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _report("Khởi động VMS Core", ex);
            Fail(VmsCoreFault.StartFailed, ex.Message);
            return;
        }

        _process = process;
        _pingFailures = 0;
        var api = _createApi(httpPort, secret);
        for (var i = 0; i < StartPolls && !process.HasExited; i++)
        {
            if (await api.PingAsync(cancellationToken).ConfigureAwait(false))
            {
                var session = ++_session;
                Volatile.Write(ref _connection, new VmsCoreConnection(api, session));
                SetStatus(VmsCoreState.Running, null, rtspPort, null);
                _log(string.Create(CultureInfo.InvariantCulture, $"VMS Core phiên {session} đã chạy (PID {process.Id}, RTSP {rtspPort}, API 127.0.0.1:{httpPort})"));
                _ = WakeOnExitAsync(process);
                return;
            }

            await Task.Delay(_startPollDelay, cancellationToken).ConfigureAwait(false);
        }

        (api as IDisposable)?.Dispose();
        // Thoát ngay: thường do mutex một bản mỗi phiên — kiểm lại xem có Core khác vừa lên không
        Fail(
            !process.HasExited ? VmsCoreFault.NoAnswer
            : _environment.IsOtherCoreRunning(_options.ExePath) ? VmsCoreFault.AnotherInstance
            : VmsCoreFault.ExitedEarly,
            process.HasExited ? $"VMS Core thoát ngay khi khởi động — xem {LogDirectory}" : "VMS Core không trả lời API sau khi khởi động");
    }

    private string LogDirectory => Path.Combine(_options.DataDirectory, "logs");

    private string WriteConfig(string secret, int httpPort, int rtspPort)
    {
        Directory.CreateDirectory(_options.DataDirectory);
        Directory.CreateDirectory(LogDirectory);
        var path = Path.Combine(_options.DataDirectory, "config.ini");
        File.WriteAllText(path, VmsCoreConfig.Build(secret, httpPort, rtspPort, _hookBase(), _options.LoopbackOnly),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    /// <summary>Cổng đã cấu hình thì chỉ dùng đúng cổng đó (máy trạm đang trỏ vào); tự chọn thì bỏ qua cổng bận.</summary>
    private int? PickRtspPort(int configured)
    {
        if (configured > 0)
        {
            return _environment.IsPortFree(configured) ? configured : null;
        }

        var first = _environment.IsVmsProInstalled() ? VmsProRtspPort : DefaultRtspPort;
        for (var i = 0; i < PortCandidates; i++)
        {
            var port = first + (i * PortStep);
            if (_environment.IsPortFree(port))
            {
                return port;
            }
        }

        return null;
    }

    private void Fail(VmsCoreFault fault, string detail)
    {
        StopProcess();
        _nextStart = _time.GetUtcNow() + _backoff;
        _backoff = TimeSpan.FromTicks(Math.Min(_backoff.Ticks * 2, MaxBackoff.Ticks));
        // Chỉ ghi log khi lỗi đổi — thử lại thưa không làm đầy log
        if (_lastLoggedFault != fault)
        {
            _lastLoggedFault = fault;
            _log("VMS Core: " + detail);
        }

        SetStatus(VmsCoreState.Failed, fault, 0, detail);
    }

    private void ResetBackoff()
    {
        _backoff = FirstBackoff;
        _nextStart = null;
        _lastLoggedFault = null;
    }

    private void StopProcess()
    {
        var connection = Interlocked.Exchange(ref _connection, null);
        if (_process is { } process)
        {
            _process = null;
            if (!process.Kill())
            {
                _log(string.Create(CultureInfo.InvariantCulture, $"VMS Core: không dừng được tiến trình PID {process.Id}"));
            }

            process.Dispose();
        }

        (connection?.Api as IDisposable)?.Dispose();
    }

    private void SetStatus(VmsCoreState state, VmsCoreFault? fault, int rtspPort, string? detail) =>
        Volatile.Write(ref _status, new VmsCoreStatus(state, fault, rtspPort, _session, detail));

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Đã có lời gọi đánh thức đang chờ
        }
    }

    private async Task WakeOnExitAsync(IVmsCoreProcess process)
    {
        await process.Exited.ConfigureAwait(false);
        Wake();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(cancellationToken).ConfigureAwait(false);
                var now = _time.GetUtcNow();
                var wait = _process is null && Volatile.Read(ref _wanted) == 1 && _nextStart is { } due && due > now && due - now < SupervisionInterval
                    ? due - now
                    : SupervisionInterval;
                await _wake.WaitAsync(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Vòng giám sát không được chết vì một lỗi bất ngờ
                _report("Giám sát VMS Core", ex);
                await Task.Delay(FirstBackoff, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
