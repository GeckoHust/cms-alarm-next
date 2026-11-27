using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Log mẫu cho trang Nhật ký: sinh dòng log giả mỗi 1–2 giây trên luồng nền (ghi vào bộ đệm vòng, giao diện tự đọc).
/// Cũng nhận lỗi giao diện báo về (<see cref="IUiErrorReporter"/>) để không lỗi nào bị nuốt im lặng.
/// </summary>
internal sealed class DemoLogFeed : ILogFeed, IUiErrorReporter, IDisposable
{
    private static readonly (UiLogLevel Level, string Category, string Message)[] Samples =
    [
        (UiLogLevel.Information, "DeviceGateway", "KHO1-01 (192.168.0.168): đọc DI xong, không đổi"),
        (UiLogLevel.Information, "EventAlarm", "Khu vực Kho Hà Nội: ARM toàn phần bởi lịch 22:00"),
        (UiLogLevel.Warning, "DeviceGateway", "KHO1-02 (192.168.0.169): mất kết nối, thử lại sau 4 s"),
        (UiLogLevel.Information, "DeviceGateway", "KHO1-02 (192.168.0.169): đã kết nối lại"),
        (UiLogLevel.Information, "ClientGateway", "Máy trạm TRUC-BAN-01 kết nối (operator01)"),
        (UiLogLevel.Information, "Notification", "Gửi SMS báo động KHO1-01/DI2 tới 2 người nhận: thành công"),
        (UiLogLevel.Error, "Notification", "Gửi Zalo OA thất bại: token hết hạn, sẽ thử lại"),
        (UiLogLevel.Debug, "Directory", "Nạp lại cấu hình thiết bị: 128 thiết bị, 1 536 kênh"),
        (UiLogLevel.Information, "EventAlarm", "Báo động mới: Tường rào phía Bắc (KHO1-02/DI3), ưu tiên 1"),
        (UiLogLevel.Information, "EventAlarm", "Báo động #1024 đã được nhận bởi operator01"),
    ];

    private readonly SequencedBuffer<LogEntry> _buffer = new(2000);
    private readonly TimeProvider _time;
    private readonly ITimer? _timer;
    private readonly string? _excludedSampleCategory;
    private int _next;

    /// <param name="excludedSampleCategory">Nhóm không phát dòng mẫu — nhóm đó đã có log thật (vd <c>DeviceGateway</c> khi Device Gateway chạy, DG-02).</param>
    public DemoLogFeed(TimeProvider time, bool startBackground, string? excludedSampleCategory = null)
    {
        _time = time;
        _excludedSampleCategory = excludedSampleCategory;
        for (var i = 0; i < 40; i++)
        {
            WriteSample();
        }

        if (startBackground)
        {
            _timer = time.CreateTimer(_ => WriteSample(), null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(1300));
        }
    }

    public string? LogDirectory => null;

    public IReadOnlyList<LogEntry> GetSince(long afterSequence) => _buffer.GetSince(afterSequence);

    public void Write(UiLogLevel level, string category, string message) =>
        _buffer.Append(seq => new LogEntry(seq, _time.GetUtcNow(), level, category, message));

    public void Report(string context, Exception exception) =>
        Write(UiLogLevel.Warning, "ServerUi", $"{context}: {exception.GetType().Name}: {exception.Message}");

    public void Dispose() => _timer?.Dispose();

    private void WriteSample()
    {
        var index = Interlocked.Increment(ref _next) - 1;
        var (level, category, message) = Samples[index % Samples.Length];
        if (!string.Equals(category, _excludedSampleCategory, StringComparison.Ordinal))
        {
            Write(level, category, message);
        }
    }
}
