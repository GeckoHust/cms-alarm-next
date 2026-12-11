using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Modules.Dashboard;

// Tổng hợp thống kê báo động theo kỳ — logic thuần, dùng cho Mock (và kiểm thử); Server thật sẽ tự tổng hợp.
public static class StatisticsProjection
{
    public const int Groups = 3;
    public const string OtherType = "Other";
    // Gom thang P0–P4 của Server thành 3 nhóm hiển thị (chủ dự án duyệt V2-03 Q1): Cao = P4–P3, Trung bình = P2, Thấp = P1–P0.
    public static int Group(int priority) => priority >= 3 ? 0 : priority == 2 ? 1 : 2;

    public readonly record struct Window(DateTimeOffset Start, TimeSpan Step, int Count);
    public static Window For(StatsPeriod period, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var midnight = new DateTimeOffset(local.Date, zone.GetUtcOffset(local.Date));
        var hour = new DateTimeOffset(local.Year, local.Month, local.Day, local.Hour, 0, 0, local.Offset);
        return period switch
        {
            StatsPeriod.Realtime => new(midnight, TimeSpan.FromHours(1), 24),
            StatsPeriod.Day => new(hour.AddHours(-23), TimeSpan.FromHours(1), 24),
            StatsPeriod.Week => new(midnight.AddDays(-6), TimeSpan.FromDays(1), 7),
            _ => new(midnight.AddDays(-29), TimeSpan.FromDays(1), 30)
        };
    }

    public static AlarmStatistics Build(IEnumerable<Incident> incidents, IReadOnlyDictionary<Guid, string> siteNames, IReadOnlySet<Guid> siteIds,
        StatsPeriod period, DateTimeOffset now, TimeZoneInfo zone, long revision, bool supportsTypes = true)
    {
        var window = For(period, now, zone);
        var list = incidents.Where(i => siteIds.Contains(i.SiteId) && i.RaisedAt >= window.Start && i.RaisedAt <= now).DistinctBy(i => i.Id).ToArray();
        var byStateGroup = new int[3][];
        for (var s = 0; s < 3; s++) byStateGroup[s] = new int[Groups];
        var trend = new int[window.Count][];
        for (var b = 0; b < window.Count; b++) trend[b] = new int[Groups];
        var sources = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var types = new Dictionary<string, int[]>(StringComparer.Ordinal);
        foreach (var i in list)
        {
            var g = Group(i.Priority);
            byStateGroup[(int)i.State][g]++;
            var index = (int)((i.RaisedAt - window.Start).Ticks / window.Step.Ticks);
            trend[Math.Clamp(index, 0, window.Count - 1)][g]++;
            var source = (siteNames.TryGetValue(i.SiteId, out var name) ? name : i.SiteId.ToString("N")[..8]) + " · " + i.Source;
            Add(sources, source, g);
            Add(types, string.IsNullOrWhiteSpace(i.AlarmType) ? OtherType : i.AlarmType, g);
        }
        var buckets = Enumerable.Range(0, window.Count).Select(b =>
        {
            var start = window.Start + window.Step * b;
            return new StatBucket(start, start > now, trend[b]);
        }).ToArray();
        return new(revision, now, period, true, supportsTypes, byStateGroup.Select(x => x.Sum()).ToArray(), byStateGroup,
            buckets, Top(sources, 10), supportsTypes ? Top(types, 10) : []);
    }

    public static AlarmStatistics Unsupported(StatsPeriod period, DateTimeOffset now, long revision) =>
        new(revision, now, period, false, false, [0, 0, 0], [new int[Groups], new int[Groups], new int[Groups]], [], [], []);

    // Sắp số giảm dần, bằng số thì theo khoá (thứ tự ổn định giữa các lần làm mới).
    public static IReadOnlyList<StatRow> Top(IReadOnlyDictionary<string, int[]> rows, int take) =>
        rows.Select(r => new StatRow(r.Key, r.Value)).OrderByDescending(r => r.Total).ThenBy(r => r.Key, StringComparer.Ordinal).Take(take).ToArray();

    // Phần trăm làm tròn theo phần dư lớn nhất: tổng luôn đúng 100 (hoặc 0 khi không có số liệu).
    public static int[] Percentages(IReadOnlyList<int> counts)
    {
        var total = counts.Sum();
        var result = new int[counts.Count];
        if (total <= 0) return result;
        var exact = counts.Select(c => c * 100d / total).ToArray();
        for (var i = 0; i < counts.Count; i++) result[i] = (int)Math.Floor(exact[i]);
        var remain = 100 - result.Sum();
        foreach (var i in Enumerable.Range(0, counts.Count).OrderByDescending(i => exact[i] - result[i]).ThenBy(i => i).Take(remain)) result[i]++;
        return result;
    }

    private static void Add(Dictionary<string, int[]> map, string key, int group)
    {
        if (!map.TryGetValue(key, out var values)) map[key] = values = new int[Groups];
        values[group]++;
    }
}

// Toán học vẽ biểu đồ (không phụ thuộc WPF) — kiểm thử được, View chỉ việc vẽ.
public static class ChartLayout
{
    public static double NiceMax(double value)
    {
        if (double.IsNaN(value) || value <= 0) return 1;
        var power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        foreach (var step in new[] { 1, 2, 2.5, 5, 10 }) if (step * power >= value) return step * power;
        return 10 * power;
    }
    public static double X(int index, int count, double left, double width) =>
        count <= 1 ? left + Math.Max(0, width) / 2 : left + Math.Max(0, width) * index / (count - 1);
    public static double Y(double value, double max, double top, double height) =>
        max <= 0 ? top + Math.Max(0, height) : top + Math.Max(0, height) * (1 - Math.Clamp(value / max, 0, 1));
    // Cung donut theo độ, bắt đầu ở đỉnh (-90°), chiều kim đồng hồ.
    public static IReadOnlyList<(double Start, double Sweep)> Arcs(IReadOnlyList<int> values)
    {
        var total = values.Where(v => v > 0).Sum();
        var result = new List<(double, double)>(values.Count);
        var start = -90d;
        foreach (var v in values)
        {
            var sweep = total <= 0 || v <= 0 ? 0 : 360d * v / total;
            result.Add((start, sweep)); start += sweep;
        }
        return result;
    }
    // Chọn bước nhãn trục X để nhãn không chồng nhau.
    public static int LabelStep(int count, double width, double minSpacing) =>
        count <= 1 || width <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(minSpacing / (width / Math.Max(1, count - 1))));
}
