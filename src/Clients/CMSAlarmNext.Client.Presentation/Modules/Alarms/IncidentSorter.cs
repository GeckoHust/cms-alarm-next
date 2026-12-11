using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Presentation.Modules.Alarms;

// Bộ lọc Alarm Center. Priority: "*" hoặc chỉ số nhóm "0" Cao / "1" Trung bình / "2" Thấp.
// Kind: "*" / "Alarm" / "Fault". State: "Open" (Mới + Đã nhận) / "New" / "Acknowledged" / "Closed" / "*".
public record AlarmFilter(string Scope = "*", StatsPeriod Period = StatsPeriod.Day, string Priority = "*", string Kind = "*",
    string State = "Open", string Search = "", string? SourceKey = null, string? TypeKey = null);
public record AlarmCounts(IReadOnlyList<int> ByGroup, IReadOnlyList<int> ByState);

// Lọc, sắp, đếm vụ — logic thuần để kiểm thử riêng.
public static class IncidentSorter
{
    // Ưu tiên cao trước (P4), cùng mức thì chờ lâu trước, cuối cùng theo Id cho ổn định.
    public static IOrderedEnumerable<AlarmRecord> Sort(IEnumerable<AlarmRecord> items) =>
        items.OrderByDescending(a => a.Priority).ThenBy(a => a.RaisedAt).ThenBy(a => a.Id);

    public static string SourceKey(AlarmRecord a) => a.SiteName + " · " + a.Source;

    // Phạm vi = quyền ∩ lựa chọn; "none", trạm ngoài quyền hoặc quyền rỗng ⇒ rỗng (fail-closed).
    public static IReadOnlySet<Guid> Sites(string scope, IReadOnlySet<Guid> allowed) => scope == "*" ? new HashSet<Guid>(allowed)
        : Guid.TryParse(scope, out var id) && allowed.Contains(id) ? new HashSet<Guid> { id } : new HashSet<Guid>();

    // Trong phạm vi và kỳ: vụ còn mở luôn giữ (không giấu vụ cũ chưa xử lý), vụ đã đóng chỉ trong kỳ.
    public static IEnumerable<AlarmRecord> InWindow(IEnumerable<AlarmRecord> items, IReadOnlySet<Guid> sites, DateTimeOffset since) =>
        items.Where(a => sites.Contains(a.SiteId) && (a.State != IncidentState.Closed || a.RaisedAt >= since));

    public static IReadOnlyList<AlarmRecord> Apply(IEnumerable<AlarmRecord> items, AlarmFilter filter, IReadOnlySet<Guid> allowed, DateTimeOffset since)
    {
        var search = filter.Search.Trim();
        return Sort(InWindow(items, Sites(filter.Scope, allowed), since).Where(a =>
            (filter.Priority == "*" || StatisticsProjection.Group(a.Priority).ToString() == filter.Priority) &&
            (filter.Kind == "*" || a.Kind.ToString() == filter.Kind) &&
            filter.State switch
            {
                "*" => true,
                "Open" => a.State != IncidentState.Closed,
                _ => a.State.ToString() == filter.State
            } &&
            (filter.SourceKey is null || SourceKey(a) == filter.SourceKey) &&
            (filter.TypeKey is null || (string.IsNullOrWhiteSpace(a.AlarmType) ? StatisticsProjection.OtherType : a.AlarmType) == filter.TypeKey) &&
            (search.Length == 0 || SourceKey(a).Contains(search, StringComparison.OrdinalIgnoreCase)
                || (a.AcknowledgedBy?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)))).ToArray();
    }

    // Số theo nhóm ưu tiên và theo trạng thái trong phạm vi + kỳ (trước các bộ lọc khác).
    public static AlarmCounts Count(IEnumerable<AlarmRecord> items, string scope, IReadOnlySet<Guid> allowed, DateTimeOffset since)
    {
        var groups = new int[StatisticsProjection.Groups]; var states = new int[3];
        foreach (var a in InWindow(items, Sites(scope, allowed), since)) { groups[StatisticsProjection.Group(a.Priority)]++; states[(int)a.State]++; }
        return new(groups, states);
    }

    // Ngữ cảnh mở từ màn khác: "scope=…;period=…;filter=state:New;group:0", "filter=source:…", "incident=<id>;site=<id>".
    public static (AlarmFilter Filter, Guid? Incident) Parse(string context, AlarmFilter current)
    {
        var filter = current with { Priority = "*", Kind = "*", State = "Open", Search = "", SourceKey = null, TypeKey = null };
        Guid? incident = null;
        if (string.IsNullOrWhiteSpace(context)) return (current, null);
        foreach (var raw in context.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = raw.IndexOf('=');
            var (key, value) = eq > 0 ? (raw[..eq], raw[(eq + 1)..]) : ("filter", raw);
            switch (key)
            {
                case "scope": filter = filter with { Scope = value }; break;
                case "period" when Enum.TryParse<StatsPeriod>(value, out var p): filter = filter with { Period = p }; break;
                case "incident" when Guid.TryParse(value, out var id): incident = id; filter = filter with { State = "*", Scope = "*" }; break;
                case "filter":
                    var colon = value.IndexOf(':');
                    if (colon <= 0) break;
                    var (name, arg) = (value[..colon], value[(colon + 1)..]);
                    filter = name switch
                    {
                        "state" when arg is "New" or "Acknowledged" or "Closed" => filter with { State = arg },
                        "group" when arg is "0" or "1" or "2" => filter with { Priority = arg },
                        "source" => filter with { SourceKey = arg, State = "*" },
                        "type" => filter with { TypeKey = arg, State = "*" },
                        _ => filter
                    };
                    break;
            }
        }
        return (filter, incident);
    }

    // Q6: P4 bật popup ngay, P2–P3 bật theo hàng đợi, P0–P1 chỉ vào danh sách. Chỉ vụ Mới trong quyền.
    public static bool PopupEligible(AlarmRecord a, IReadOnlySet<Guid> allowed) =>
        a.State == IncidentState.New && a.Priority >= 2 && allowed.Contains(a.SiteId);
}
