namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>Tham số thời gian của Device Gateway. Giá trị mặc định theo ADR 0007 (G1-01).</summary>
public sealed class DeviceGatewayOptions
{
    /// <summary>Chờ trước lần thử kết nối lại đầu tiên.</summary>
    public TimeSpan InitialBackoff { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Chờ tối đa giữa hai lần thử kết nối lại.</summary>
    public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Độ lệch ngẫu nhiên của thời gian chờ (0.2 = ±20 %) — tránh nhiều kết nối thử lại cùng lúc.</summary>
    public double BackoffJitterRatio { get; init; } = 0.2;

    /// <summary>Trễ ngẫu nhiên tối đa trước lần kết nối đầu — rải các kết nối khi Server khởi động.</summary>
    public TimeSpan StartupJitter { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Khoảng cách tối thiểu giữa hai lần bắt đầu kết nối (mọi kết nối, kể cả thử lại) — mặc định 50 ms = tối đa 20 lần / giây.
    /// Tránh dồn hàng trăm kết nối cùng lúc khi Server khởi động hoặc khi mạng có lại sau sự cố diện rộng (DG-02, quy tắc jitter + throttle).
    /// <see cref="TimeSpan.Zero"/> = không giãn.
    /// </summary>
    public TimeSpan ConnectSpacing { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Thời gian chờ một lần kết nối.</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Cộng thêm vào <c>3 × PollInterval</c> để ra thời gian tối đa không nhận được tín hiệu trước khi coi là mất kết nối.</summary>
    public TimeSpan SignalTimeoutMargin { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Kết nối hỏng mà không kết nối lại được trong thời gian này → phát <c>Disconnected</c>.</summary>
    public TimeSpan DisconnectGracePeriod { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Thời gian chờ một lệnh; quá thời gian → <c>Unknown</c>.</summary>
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Thời gian tối đa để đối soát lệnh <c>Unknown</c>; quá thời gian → <c>CommandCompleted</c> vẫn <c>Unknown</c>.</summary>
    public TimeSpan ReconcileTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Thời gian chờ worker dừng khi áp cấu hình mới hoặc khi Server dừng.</summary>
    public TimeSpan StopTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
