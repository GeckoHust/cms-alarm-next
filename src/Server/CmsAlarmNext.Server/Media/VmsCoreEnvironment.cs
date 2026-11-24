using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace CmsAlarmNext.Server.Media;

/// <summary>Tiến trình VMS Core đã khởi động.</summary>
internal interface IVmsCoreProcess : IDisposable
{
    int Id { get; }

    bool HasExited { get; }

    /// <summary>Xong khi tiến trình thoát — để giám sát biết ngay, không chờ nhịp kế.</summary>
    Task Exited { get; }

    /// <summary>Dừng và chờ thoát (có giới hạn). false = vẫn còn.</summary>
    bool Kill();
}

/// <summary>Những thứ của máy mà <see cref="VmsCoreHost"/> cần — tách ra để test.</summary>
internal interface IVmsCoreEnvironment
{
    bool IsInstalled(string exePath);

    /// <summary>Giữ chỗ: chỉ một CMS Alarm Next Server trên máy được chạy Core ở đường dẫn này. false = bản khác đang giữ. Gọi lại khi đã giữ ⇒ true.</summary>
    bool TryClaim(string exePath);

    void ReleaseClaim();

    /// <summary>Dừng VMS Core còn sót của chính CMS (đúng đường dẫn) — vd Server bị kill khi chưa gắn kịp job.</summary>
    void KillLeftovers(string exePath);

    /// <summary>Máy đang chạy VMS Pro hoặc VMS Core của chương trình khác (mọi phiên Windows).</summary>
    bool IsOtherCoreRunning(string exePath);

    /// <summary>Máy có cài VMS Pro ⇒ tránh cặp cổng mặc định của nó dù nó chưa chạy.</summary>
    bool IsVmsProInstalled();

    bool IsPortFree(int port);

    int FreeLoopbackPort();

    IVmsCoreProcess Start(string exePath, string workingDirectory, IReadOnlyList<string> arguments);
}

internal sealed class WindowsVmsCoreEnvironment(Action<string, Exception> report) : IVmsCoreEnvironment, IDisposable
{
    /// <summary>Tên tiến trình của VMS Core — VMS Pro dùng cùng tên và giết / gắn job theo tên.</summary>
    internal const string CoreProcessName = "VMSCoreServer";

    internal const string VmsServerProcessName = "VMS.Server";

    private readonly Lock _gate = new();
    private ChildProcessJob? _job;
    private Mutex? _claim;

    public bool IsInstalled(string exePath) => File.Exists(exePath);

    /// <summary>
    /// Giữ chỗ bằng một đối tượng có tên của Windows (theo đường dẫn exe): chỉ xét <b>còn tồn tại hay không</b>, không chiếm quyền sở hữu — tiến trình giữ chỗ chết thì
    /// Windows tự bỏ, không cần dọn. Không có bước này thì hai bản Server trên một máy dọn Core của nhau mãi (<see cref="KillLeftovers"/> chỉ xét đường dẫn).
    /// </summary>
    public bool TryClaim(string exePath)
    {
        lock (_gate)
        {
            if (_claim is not null)
            {
                return true;
            }

            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(exePath).ToUpperInvariant())))[..32];
            try
            {
                var claim = new Mutex(initiallyOwned: false, $@"Global\CMSAlarmNext.VmsCore.{key}", out var createdNew);
                if (!createdNew)
                {
                    claim.Dispose();
                    return false;
                }

                _claim = claim;
                return true;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
            {
                // Bản khác chạy bằng tài khoản khác (vd Windows Service) đang giữ: không mở được cũng là "đang có người giữ"
                report("Giữ chỗ VMS Core", ex);
                return false;
            }
        }
    }

    public void ReleaseClaim()
    {
        lock (_gate)
        {
            _claim?.Dispose();
            _claim = null;
        }
    }

    public void KillLeftovers(string exePath)
    {
        foreach (var process in Process.GetProcessesByName(CoreProcessName))
        {
            using (process)
            {
                if (!IsAt(process, exePath))
                {
                    continue;   // Core của chương trình khác (hoặc không đọc được đường dẫn): không bao giờ giết theo tên
                }

                try
                {
                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    report($"Dừng VMS Core còn sót (PID {process.Id})", ex);
                }
            }
        }
    }

    /// <summary>
    /// Chặt hơn CMS cũ (chạy thử rồi mới biết bị thoát vì mutex): VMS Pro giết và gắn vào job của nó MỌI tiến trình tên VMSCoreServer, kể cả ở phiên Windows khác
    /// — chạy Core của mình cạnh nó thì hai bên giết lẫn nhau.
    /// </summary>
    public bool IsOtherCoreRunning(string exePath)
    {
        var vmsServers = Process.GetProcessesByName(VmsServerProcessName);
        var cores = Process.GetProcessesByName(CoreProcessName);
        try
        {
            return vmsServers.Length > 0 || cores.Any(p => !IsAt(p, exePath));
        }
        finally
        {
            foreach (var process in vmsServers.Concat(cores))
            {
                process.Dispose();
            }
        }
    }

    public bool IsVmsProInstalled()
    {
        try
        {
            return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
                .Select(f => Path.Combine(Environment.GetFolderPath(f), "Silver Sea Software"))
                .Where(Directory.Exists)
                .SelectMany(root => Directory.EnumerateDirectories(root, "*VMS Server*"))
                .Any(folder => File.Exists(Path.Combine(folder, CoreProcessName + ".exe")));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report("Tìm VMS Pro đã cài", ex);
            return true;   // không chắc thì tránh cổng mặc định của VMS Pro
        }
    }

    /// <summary>Kiểm cả IPv4 và IPv6 (Core nghe <c>::</c>); máy tắt IPv6 thì chỉ xét IPv4.</summary>
    public bool IsPortFree(int port) => CanListen(IPAddress.Any, port) && (!Socket.OSSupportsIPv6 || CanListen(IPAddress.IPv6Any, port));

    public int FreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public IVmsCoreProcess Start(string exePath, string workingDirectory, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo(exePath, arguments)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        var process = Process.Start(info) ?? throw new InvalidOperationException("Không tạo được tiến trình VMS Core");
        try
        {
            lock (_gate)
            {
                _job ??= new ChildProcessJob();
                _job.Attach(process);
            }
        }
        catch (Win32Exception ex)
        {
            // Core vẫn dùng được, chỉ không tự dừng theo Server khi Server bị kill — lần chạy sau dọn bằng KillLeftovers
            report($"Gắn VMS Core (PID {process.Id}) vào Job Object", ex);
        }

        return new CoreProcess(process, report);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _job?.Dispose();
            _job = null;
            _claim?.Dispose();
            _claim = null;
        }
    }

    private static bool CanListen(IPAddress address, int port)
    {
        try
        {
            using var listener = new TcpListener(address, port) { ExclusiveAddressUse = true };
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static bool IsAt(Process process, string exePath)
    {
        try
        {
            return process.MainModule?.FileName is { } path
                && string.Equals(Path.GetFullPath(path), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;   // phiên khác / quyền cao hơn / vừa thoát: không phải của mình
        }
    }

    private sealed class CoreProcess : IVmsCoreProcess
    {
        private readonly Process _process;
        private readonly Action<string, Exception> _report;
        private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CoreProcess(Process process, Action<string, Exception> report)
        {
            _process = process;
            _report = report;
            Id = process.Id;
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => _exited.TrySetResult();
            if (process.HasExited)
            {
                _exited.TrySetResult();
            }
        }

        public int Id { get; }

        public bool HasExited => _process.HasExited;

        public Task Exited => _exited.Task;

        public bool Kill()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill();
                }

                return _process.WaitForExit(5000);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                _report($"Dừng VMS Core (PID {Id})", ex);
                return _process.HasExited;
            }
        }

        public void Dispose() => _process.Dispose();
    }
}
