using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Số liệu máy thật (Windows) cho Tổng quan khi chạy với CSDL: CPU toàn máy (GetSystemTimes, theo khoảng giữa hai lần đọc), RAM (GlobalMemoryStatusEx), IPv4 đang dùng.
/// Không truy cập mạng. Đọc lỗi ⇒ null (giao diện hiện "—"), không bịa số.
/// </summary>
internal sealed class SystemMetrics
{
    private ulong _lastIdle;
    private ulong _lastTotal;

    /// <summary>% CPU toàn máy từ lần đọc trước; lần đầu / lỗi ⇒ null.</summary>
    public double? CpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return null;
        }

        var idleTicks = idle.Value;
        var total = kernel.Value + user.Value;   // kernel đã gồm idle
        var (deltaIdle, deltaTotal) = (idleTicks - _lastIdle, total - _lastTotal);
        var first = _lastTotal == 0;
        (_lastIdle, _lastTotal) = (idleTicks, total);
        return first || deltaTotal == 0 ? null : Math.Clamp(100.0 * (deltaTotal - deltaIdle) / deltaTotal, 0, 100);
    }

    /// <summary>(% RAM đang dùng, tổng RAM byte); lỗi ⇒ null.</summary>
    public static (double Percent, long TotalBytes)? Memory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? (status.MemoryLoad, (long)status.TotalPhys) : null;
    }

    /// <summary>IPv4 của card mạng đang chạy (bỏ loopback); không có ⇒ null.</summary>
    public static string? IpAddress()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Where(n => n.GetIPProperties().GatewayAddresses.Count > 0)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)?.ToString();
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;

        public readonly ulong Value => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
