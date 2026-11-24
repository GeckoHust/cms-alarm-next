using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Infrastructure.Media;

namespace CmsAlarmNext.Server.Media;

/// <summary>Phần chạy camera trực tiếp (VMS Core). Mọi thuộc tính trả ngay từ bộ nhớ.</summary>
internal interface IDirectCameraRuntime : IAsyncDisposable
{
    VmsCoreStatus Core { get; }

    DirectStreamSnapshot Streams { get; }

    MediaConfig Config { get; }

    void Start();

    Task<DirectTestResult> TestAsync(CameraDraft draft, string? password, CancellationToken cancellationToken);

    /// <summary>Ghi cổng RTSP (0 = tự chọn) rồi khởi động lại Core.</summary>
    /// <exception cref="IOException">Không ghi được tệp.</exception>
    /// <exception cref="UnauthorizedAccessException">Không có quyền ghi.</exception>
    void SaveRtspPort(int port);

    void RestartCore();
}

/// <summary>
/// Đường dẫn của vai trò Media: exe VMS Core, thư mục dữ liệu của Core, tệp <c>mediaconfig.json</c>. Hai thứ sau nằm theo tệp cấu hình CSDL: dev trỏ
/// <c>--db-config</c> vào <c>&lt;repo&gt;\.run\config</c> thì dữ liệu Core ở <c>&lt;repo&gt;\.run\vmscore-data</c>, không đụng <c>%ProgramData%</c>.
/// </summary>
internal sealed record MediaPaths(string CoreExe, string CoreDataDirectory, string ConfigFile)
{
    public const string CoreArgument = "--vmscore=";

    public const string CoreExeName = "VMSCoreServer.exe";

    /// <param name="databaseConfigPath">Đường dẫn <c>dbconfig.json</c> đã xác định.</param>
    public static MediaPaths Resolve(IReadOnlyList<string> args, string baseDirectory, string databaseConfigPath)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentException.ThrowIfNullOrEmpty(databaseConfigPath);
        var configDirectory = Path.GetDirectoryName(Path.GetFullPath(databaseConfigPath))
            ?? throw new ArgumentException("Tệp cấu hình CSDL phải nằm trong một thư mục", nameof(databaseConfigPath));
        var parent = Path.GetDirectoryName(configDirectory) ?? configDirectory;
        return new MediaPaths(
            CoreExePath(Program.ArgValue(args, CoreArgument), baseDirectory),
            Path.Combine(parent, "vmscore-data"),
            Path.Combine(configDirectory, MediaConfigFile.FileName));
    }

    /// <summary>Rỗng ⇒ <c>{app}\vmscore</c>; nhận thư mục hoặc tệp exe; tương đối ⇒ tính từ thư mục chương trình.</summary>
    private static string CoreExePath(string? value, string baseDirectory)
    {
        var path = Path.GetFullPath(Path.Combine(baseDirectory, string.IsNullOrWhiteSpace(value) ? "vmscore" : value));
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : Path.Combine(path, CoreExeName);
    }
}

/// <summary>Ghép VMS Core thật: tiến trình + hook xác thực người xem + giữ luồng theo danh mục.</summary>
internal sealed class DirectCameraRuntime : IDirectCameraRuntime
{
    private readonly MediaPaths _paths;
    private readonly WindowsVmsCoreEnvironment _environment;
    private readonly VmsCoreHookServer _hooks;
    private readonly VmsCoreHost _host;
    private readonly DirectStreamManager _streams;
    private MediaConfig _config;

    public DirectCameraRuntime(CameraCatalogService service, MediaPaths paths, Action<string> log, Action<string, Exception> report)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _config = MediaConfigFile.Load(paths.ConfigFile);
        _environment = new WindowsVmsCoreEnvironment(report);
        _hooks = new VmsCoreHookServer(id => _streams!.FindHookCamera(id), report);
        _host = new VmsCoreHost(
            new VmsCoreOptions(paths.CoreExe, paths.CoreDataDirectory, LoadConfig),
            _environment,
            (port, secret) => new VmsCoreClient(port, secret),
            _hooks.Start,
            log,
            report);
        _streams = new DirectStreamManager(service, _host, report);
    }

    public VmsCoreStatus Core => _host.Status;

    public DirectStreamSnapshot Streams => _streams.Snapshot;

    public MediaConfig Config => Volatile.Read(ref _config);

    public void Start()
    {
        _host.Start();
        _streams.Start();
    }

    public Task<DirectTestResult> TestAsync(CameraDraft draft, string? password, CancellationToken cancellationToken) =>
        _streams.TestAsync(draft, password, cancellationToken);

    public void SaveRtspPort(int port)
    {
        MediaConfigFile.Save(_paths.ConfigFile, port);
        LoadConfig();
        _host.RequestRestart();
    }

    public void RestartCore() => _host.RequestRestart();

    /// <summary>Dừng theo thứ tự: ngừng giữ luồng → dừng Core → tắt hook → bỏ Job Object.</summary>
    public async ValueTask DisposeAsync()
    {
        await _streams.DisposeAsync().ConfigureAwait(false);
        await _host.DisposeAsync().ConfigureAwait(false);
        _hooks.Dispose();
        _environment.Dispose();
    }

    private MediaConfig LoadConfig()
    {
        var config = MediaConfigFile.Load(_paths.ConfigFile);
        Volatile.Write(ref _config, config);
        return config;
    }
}
