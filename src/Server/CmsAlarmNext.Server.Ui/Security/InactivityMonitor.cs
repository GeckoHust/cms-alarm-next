using System.Runtime.InteropServices;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Security;

/// <summary>
/// Tự đăng xuất quản trị khi máy không có thao tác chuột / phím (như <c>InactivityMonitor</c> của VMS.Server):
/// đo bằng <c>GetLastInputInfo</c> (thời gian rỗi của cả phiên Windows) nên vẫn đúng khi cửa sổ đang ẩn ở khay.
/// Chỉ chạy khi đang đăng nhập; kiểm mỗi 30 giây trên luồng giao diện.
/// </summary>
internal sealed class InactivityMonitor : IDisposable
{
    private readonly AdminSession _session;
    private readonly Func<TimeSpan> _idleTime;
    private readonly System.Windows.Forms.Timer _timer;

    public InactivityMonitor(AdminSession session, Func<TimeSpan>? idleTime = null)
    {
        _session = session;
        _idleTime = idleTime ?? GetSystemIdleTime;
        _timer = new System.Windows.Forms.Timer { Interval = 30_000 };
        _timer.Tick += Timer_Tick;
        _session.Changed += Session_Changed;
    }

    /// <summary>Phát sau khi đã tự đăng xuất do không thao tác.</summary>
    public event EventHandler? LoggedOutForIdle;

    public void Dispose()
    {
        _session.Changed -= Session_Changed;
        _timer.Tick -= Timer_Tick;
        _timer.Dispose();
    }

    private void Session_Changed(object? sender, EventArgs e) =>
        _timer.Enabled = _session.IsLoggedIn && _session.IdleTimeout > TimeSpan.Zero;

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (!_session.ShouldLogoutForIdle(_idleTime()))
        {
            return;
        }

        _session.Logout(SignOutReason.Idle);
        LoggedOutForIdle?.Invoke(this, EventArgs.Empty);
    }

    private static TimeSpan GetSystemIdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!NativeMethods.GetLastInputInfo(ref info))
        {
            // Không đọc được thời gian rỗi: không tự đăng xuất ở lượt này (lượt sau đọc lại)
            return TimeSpan.Zero;
        }

        // Phép trừ không dấu xử lý đúng khi TickCount quay vòng (~49,7 ngày)
        var idleMs = unchecked((uint)Environment.TickCount - info.Time);
        return TimeSpan.FromMilliseconds(idleMs);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetLastInputInfo(ref LastInputInfo info);
    }
}
