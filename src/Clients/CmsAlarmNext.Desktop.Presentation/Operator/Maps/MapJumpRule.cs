using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>
/// Quyết định tự chuyển bản đồ khi danh sách báo động đổi — chép <c>Core/Maps/Model/MapAlarms.cs</c> <c>MapJump.Choose</c> (client không tham chiếu Core;
/// đổi một bên thì đổi cả hai, test chép theo).
/// </summary>
public static class MapJumpRule
{
    /// <summary>
    /// Báo động để nhảy tới; null = không nhảy. Chỉ xét báo động <b>mới</b> hoặc vừa tăng ưu tiên: đầu vào nảy liên tục không kéo màn hình qua lại.
    /// </summary>
    /// <param name="showing">Đầu vào màn hình đã nhảy tới và người dùng chưa chuyển đi; null = không có. Còn đang giữ thì chỉ nhường cho ưu tiên cao hơn hoặc bằng.</param>
    /// <param name="allowed">false khi đã tắt "Tự chuyển".</param>
    public static MapAlarmDto? Choose(IReadOnlyList<MapAlarmDto> before, IReadOnlyList<MapAlarmDto> now, MapObjectRef? showing, bool allowed)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        if (!allowed)
        {
            return null;
        }

        var known = new Dictionary<MapObjectRef, int>();
        foreach (var alarm in before)
        {
            // Server gửi mỗi đầu vào một dòng; trùng thì lấy ưu tiên cao nhất
            known[alarm.Input] = Math.Max(alarm.Priority, known.GetValueOrDefault(alarm.Input, int.MinValue));
        }

        var candidate = now
            .Where(a => a.Input != showing && (!known.TryGetValue(a.Input, out var priority) || a.Priority > priority))
            .OrderByDescending(a => a.Priority)
            .ThenByDescending(a => a.At)
            .FirstOrDefault();
        var current = showing is { } input ? now.FirstOrDefault(a => a.Input == input) : null;
        return candidate is null || (current is not null && candidate.Priority < current.Priority) ? null : candidate;
    }
}
