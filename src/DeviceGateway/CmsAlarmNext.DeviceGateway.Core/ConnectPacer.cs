namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>
/// Giãn nhịp bắt đầu kết nối của mọi worker (DG-02): mỗi lần kết nối giữ một "lượt" cách lượt trước ít nhất <c>spacing</c>.
/// Giới hạn tốc độ chứ không giới hạn số kết nối đang thử — kết nối tới IP không trả lời giữ socket tới hết thời gian chờ, nếu giới hạn
/// số đang thử thì thiết bị tốt phải xếp hàng sau thiết bị chết. Lượt cấp theo thứ tự xin (công bằng).
/// </summary>
public sealed class ConnectPacer(TimeSpan spacing, TimeProvider time)
{
    private readonly Lock _gate = new();
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    /// <summary>Giữ một lượt; trả thời gian phải chờ tới lượt đó (0 = được kết nối ngay).</summary>
    public TimeSpan Reserve()
    {
        if (spacing <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        lock (_gate)
        {
            var now = time.GetUtcNow();
            var slot = _next > now ? _next : now;
            _next = slot + spacing;
            return slot - now;
        }
    }
}
