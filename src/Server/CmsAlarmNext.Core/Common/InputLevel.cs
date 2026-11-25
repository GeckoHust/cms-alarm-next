namespace CmsAlarmNext.Core.Common;

/// <summary>
/// Quy đổi mức tín hiệu thô của một đầu vào theo kiểu tiếp điểm — <b>một chỗ duy nhất</b>, bản đồ và bộ xử lý tín hiệu (G1-I1) dùng chung để không hiểu khác nhau.
/// Theo mã CMS cũ: mức 1 = đóng, 0 = mở; bất thường khi khác mức bình thường (NO = 0, NC = 1). Chưa kiểm chiều NO / NC trên thiết bị thật.
/// </summary>
public static class InputLevel
{
    public static bool IsAbnormal(bool normallyClosed, bool level) => level != normallyClosed;
}
