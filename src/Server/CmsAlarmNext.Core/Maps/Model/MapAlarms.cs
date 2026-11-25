using System.Collections.Immutable;
using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>
/// Một luật có tích "Nhấp nháy và nhảy tới bản đồ" vừa <b>chạy</b>. Nơi phát (Event &amp; Alarm) lọc theo cờ này; luật không tích hoặc không chạy thì không có tín hiệu (B2).
/// </summary>
/// <param name="Always">Luật Luôn báo (nút khẩn): DISARM không xoá.</param>
/// <param name="SiteId">Site của đầu vào lúc báo động — nhóm ARM; null = nhóm "Chưa có site".</param>
/// <param name="ArmUnknown">Luật Khi ARM chạy lúc chưa rõ ARM — hiện kèm nhãn.</param>
public sealed record MapAlarmSignal(MapObject Input, Guid RuleId, int Priority, bool Always, Guid? SiteId, bool ArmUnknown, DateTimeOffset At);

/// <param name="Since">Mốc bắt đầu giữ theo đồng hồ <b>đơn điệu</b> — không dùng giờ máy: chỉnh giờ không được làm kẹt hay mất báo động.</param>
public sealed record HeldAlarm(MapAlarmSignal Signal, TimeSpan Since);

/// <summary>Báo động của một đầu vào, gộp mọi luật đang giữ.</summary>
/// <param name="Priority">Ưu tiên cao nhất trong các luật đang giữ.</param>
/// <param name="ArmUnknown">true khi <b>mọi</b> luật đang giữ đều chạy lúc chưa rõ ARM.</param>
/// <param name="At">Lần báo gần nhất.</param>
public sealed record MapAlarm(MapObject Input, int Priority, bool ArmUnknown, DateTimeOffset At);

/// <summary>
/// Các báo động đang giữ nhấp nháy (bất biến, thuần). Giữ theo (đầu vào, luật): DISARM bỏ luật Khi ARM nhưng không bỏ luật Luôn báo của cùng đầu vào.
/// </summary>
public sealed record MapAlarmState(ImmutableDictionary<(MapObject Input, Guid RuleId), HeldAlarm> Held)
{
    public static MapAlarmState Empty { get; } = new(ImmutableDictionary<(MapObject, Guid), HeldAlarm>.Empty);

    /// <summary>Giữ kể cả khi đầu vào về bình thường ngay (cảm biến xung ngắn — KB-50). Báo lại trong lúc giữ ⇒ tính lại từ đầu.</summary>
    public MapAlarmState Raise(MapAlarmSignal signal, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return new MapAlarmState(Held.SetItem((signal.Input, signal.RuleId), new HeldAlarm(signal, now)));
    }

    /// <summary>DISARM một site (null = nhóm "Chưa có site"): thôi giữ của luật Khi ARM (KB-51), luật Luôn báo giữ tới hết giờ (B2).</summary>
    public MapAlarmState Disarm(Guid? siteId) => Remove(h => !h.Signal.Always && h.Signal.SiteId == siteId);

    /// <summary>Bỏ báo động đã hết thời gian giữ.</summary>
    public MapAlarmState Prune(TimeSpan now, TimeSpan hold) => Remove(h => now - h.Since >= hold);

    /// <summary>Mỗi đầu vào một dòng: ưu tiên cao trước, rồi mới nhất.</summary>
    public ValueList<MapAlarm> Active(TimeSpan now, TimeSpan hold) => Held.Values
        .Where(h => now - h.Since < hold)
        .GroupBy(h => h.Signal.Input)
        .Select(g => new MapAlarm(g.Key, g.Max(h => h.Signal.Priority), g.All(h => h.Signal.ArmUnknown), g.Max(h => h.Signal.At)))
        .OrderByDescending(a => a.Priority)
        .ThenByDescending(a => a.At)
        .ThenBy(a => a.Input.Id)
        .ThenBy(a => a.Input.Index)
        .ToValueList();

    private MapAlarmState Remove(Func<HeldAlarm, bool> match)
    {
        var gone = Held.Where(h => match(h.Value)).Select(h => h.Key).ToList();
        return gone.Count == 0 ? this : new MapAlarmState(Held.RemoveRange(gone));
    }
}

/// <summary>Quyết định nhảy bản đồ khi danh sách báo động đổi (thuần).</summary>
public static class MapJump
{
    /// <summary>
    /// Báo động để nhảy tới; null = không nhảy. Chỉ xét báo động <b>mới</b> hoặc vừa tăng ưu tiên: đầu vào nảy liên tục không được kéo màn hình qua lại (dải báo động vẫn hiện đủ).
    /// </summary>
    /// <param name="showing">Đầu vào màn hình đã nhảy tới và người dùng chưa chuyển đi; null = không có. Còn đang giữ thì chỉ nhường cho ưu tiên cao hơn hoặc bằng.</param>
    /// <param name="allowed">false khi đang sửa bản đồ hoặc đã tắt "Tự chuyển khi báo động".</param>
    public static MapAlarm? Choose(IReadOnlyList<MapAlarm> before, IReadOnlyList<MapAlarm> now, MapObject? showing, bool allowed)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(now);
        if (!allowed)
        {
            return null;
        }

        var known = before.ToDictionary(a => a.Input, a => a.Priority);
        var candidate = now
            .Where(a => a.Input != showing && (!known.TryGetValue(a.Input, out var priority) || a.Priority > priority))
            .OrderByDescending(a => a.Priority)
            .ThenByDescending(a => a.At)
            .FirstOrDefault();
        var current = showing is { } input ? now.FirstOrDefault(a => a.Input == input) : null;
        return candidate is null || (current is not null && candidate.Priority < current.Priority) ? null : candidate;
    }
}
