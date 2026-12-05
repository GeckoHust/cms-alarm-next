namespace CmsAlarmNext.MapView;

/// <summary>
/// Theo dõi nguồn ô nền GIS (GIS-01, kế hoạch GIS 4.3): từ <see cref="FailureThreshold"/> ô lỗi liên tiếp ⇒ "Nền bản đồ lỗi"; tải được một ô ⇒ bình thường.
/// Lỗi nền không che điểm hay báo động — nơi dùng chỉ hiện banner, vẫn vẽ mục. Không tự chuyển nguồn khác.
/// <para>An toàn luồng: GMap gọi provider trên luồng nền. <see cref="Changed"/> chạy trên luồng báo cáo — nơi nghe tự chuyển về luồng giao diện.</para>
/// </summary>
public sealed class TileHealth
{
    public const int FailureThreshold = 5;

    private readonly Lock _gate = new();
    private int _failures;
    private bool _failing;

    /// <summary>
    /// Đổi trạng thái lỗi / bình thường. Nơi nghe đọc lại <see cref="IsFailing"/> (hai luồng báo cùng lúc thì thứ tự sự kiện không chắc, giá trị đọc lại luôn mới nhất).
    /// </summary>
    public event Action? Changed;

    public bool IsFailing
    {
        get
        {
            lock (_gate)
            {
                return _failing;
            }
        }
    }

    /// <summary>Số ô lỗi liên tiếp tới giờ.</summary>
    public int ConsecutiveFailures
    {
        get
        {
            lock (_gate)
            {
                return _failures;
            }
        }
    }

    public void ReportSuccess() => Report(failed: false);

    public void ReportFailure() => Report(failed: true);

    /// <summary>Về trạng thái ban đầu (đổi địa chỉ Map Server, đổi kiểu nền).</summary>
    public void Reset() => Report(failed: false);

    private void Report(bool failed)
    {
        bool changed;
        lock (_gate)
        {
            _failures = failed ? _failures + 1 : 0;
            var failing = _failures >= FailureThreshold;
            changed = failing != _failing;
            _failing = failing;
        }

        // Gọi ngoài khoá: nơi nghe có thể đọc lại trạng thái
        if (changed)
        {
            Changed?.Invoke();
        }
    }
}
