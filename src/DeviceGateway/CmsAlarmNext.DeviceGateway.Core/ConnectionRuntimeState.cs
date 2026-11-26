using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>Số thứ tự <see cref="PointChange.Sequence"/> của một kết nối — sống suốt lần chạy Server, không về 0 khi đổi cấu hình.</summary>
internal sealed class SequenceCounter
{
    private long _value;

    public long Next() => Interlocked.Increment(ref _value);
}

/// <summary>
/// Trạng thái của một kết nối giữ qua các lần worker khởi động lại (kết nối lại, chỉ đổi chu kỳ đọc).
/// Chỉ worker đang chạy của kết nối truy cập — engine dừng worker cũ xong mới tạo worker mới.
/// </summary>
internal sealed class ConnectionRuntimeState(SequenceCounter sequence)
{
    public SequenceCounter Sequence { get; } = sequence;

    public ChangeDetector Detector { get; private set; } = new();

    /// <summary>Trạng thái kết nối đã phát gần nhất; <c>null</c> = chưa phát gì (sẽ phát <c>Connecting</c>).</summary>
    public ConnectionState? LastPublishedState { get; set; }

    /// <summary>Định nghĩa kết nối đổi (ngoài chu kỳ đọc) → coi như thiết bị mới: đọc nền lại, phát lại <c>Connecting</c>.</summary>
    public void ResetForNewDefinition()
    {
        Detector = new ChangeDetector();
        LastPublishedState = null;
    }
}
