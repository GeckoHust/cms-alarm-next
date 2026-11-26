namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>Thời gian chờ trước lần thử kết nối lại: tăng gấp đôi tới mức trần, cộng độ lệch ngẫu nhiên.</summary>
public static class BackoffPolicy
{
    /// <param name="attempt">Số lần thử đã thất bại liên tiếp, bắt đầu từ 0.</param>
    /// <param name="random01">Số ngẫu nhiên trong [0, 1).</param>
    public static TimeSpan GetDelay(int attempt, double random01, DeviceGatewayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(attempt);

        var initial = options.InitialBackoff.TotalMilliseconds;
        var max = options.MaxBackoff.TotalMilliseconds;

        // Giới hạn số mũ để không tràn số khi kết nối hỏng rất lâu.
        var exponent = Math.Min(attempt, 30);
        var baseDelay = Math.Min(initial * Math.Pow(2, exponent), max);

        var jitter = (random01 * 2 - 1) * options.BackoffJitterRatio;
        // Không vượt trần kể cả sau khi cộng độ lệch: G1-B3 yêu cầu kết nối lại ≤ 30 s.
        var delay = Math.Clamp(baseDelay * (1 + jitter), 0, max);
        return TimeSpan.FromMilliseconds(delay);
    }
}
