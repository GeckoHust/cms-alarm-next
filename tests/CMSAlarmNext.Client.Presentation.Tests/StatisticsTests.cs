using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;

namespace CMSAlarmNext.Client.Presentation.Tests;

// Thống kê Dashboard V2-03: tổng hợp theo kỳ, phạm vi fail-closed, toán vẽ biểu đồ, ViewModel không trộn kỳ / phạm vi cũ.
public class StatisticsTests
{
    private static readonly Guid A = new(1, 0, 0, new byte[8]);
    private static readonly Guid B = new(2, 0, 0, new byte[8]);
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 8, 30, 0, TimeSpan.Zero);
    private static readonly Dictionary<Guid, string> Names = new() { [A] = "ST-01", [B] = "ST-02" };
    private static readonly DemoSession Session = new("tester", "Operator", new HashSet<Guid> { A, B }, new HashSet<string> { "Dashboard", "Alarms" });
    private static Incident Make(Guid site, int priority, IncidentState state, DateTimeOffset at, string source = "DI-01", string? type = "Intrusion") =>
        new(Guid.NewGuid(), site, priority, IncidentKind.Alarm, state, at, source, type);

    [Theory]
    [InlineData(4, 0)] [InlineData(3, 0)] [InlineData(2, 1)] [InlineData(1, 2)] [InlineData(0, 2)]
    public void Priority_groups_follow_approved_mapping(int priority, int group) => Assert.Equal(group, StatisticsProjection.Group(priority));

    [Fact] public void Percentages_always_sum_to_one_hundred()
    {
        Assert.Equal(100, StatisticsProjection.Percentages([1, 1, 1]).Sum());
        Assert.Equal(new[] { 33, 33, 34 }.Sum(), StatisticsProjection.Percentages([333, 333, 334]).Sum());
        Assert.Equal(new[] { 0, 0, 0 }, StatisticsProjection.Percentages([0, 0, 0]));
        Assert.Equal(new[] { 100, 0, 0 }, StatisticsProjection.Percentages([5, 0, 0]));
    }

    [Fact] public void Top_rows_sort_by_count_then_key_and_keep_ten()
    {
        var rows = Enumerable.Range(0, 12).ToDictionary(i => $"K{i:00}", i => new[] { i % 3, 0, 0 });
        var top = StatisticsProjection.Top(rows, 10);
        Assert.Equal(10, top.Count);
        Assert.Equal(new[] { "K02", "K05", "K08", "K11" }, top.Take(4).Select(r => r.Key));
        Assert.True(top.Zip(top.Skip(1)).All(p => p.First.Total >= p.Second.Total));
    }

    [Theory]
    [InlineData(StatsPeriod.Realtime, 24, 0)]
    [InlineData(StatsPeriod.Day, 24, -23)]
    [InlineData(StatsPeriod.Week, 7, -6 * 24)]
    [InlineData(StatsPeriod.Month, 30, -29 * 24)]
    public void Windows_match_approved_periods(StatsPeriod period, int buckets, int startHours)
    {
        var window = StatisticsProjection.For(period, Now, TimeZoneInfo.Utc);
        Assert.Equal(buckets, window.Count);
        var anchor = period == StatsPeriod.Day ? new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero) : new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(anchor.AddHours(startHours), window.Start);
    }

    [Fact] public void Build_filters_scope_and_window_and_totals_agree()
    {
        var duplicate = Make(A, 4, IncidentState.New, Now.AddMinutes(-10));
        var incidents = new[]
        {
            duplicate, duplicate,
            Make(A, 2, IncidentState.Acknowledged, Now.AddHours(-2), "DI-02", "Fire"),
            Make(A, 0, IncidentState.Closed, Now.AddHours(-3), "DI-02", null),
            Make(B, 3, IncidentState.New, Now.AddHours(-1)),                  // ngoài phạm vi
            Make(A, 1, IncidentState.Closed, Now.AddDays(-1)),               // trước 0 h hôm nay
            Make(A, 1, IncidentState.Closed, Now.AddMinutes(5)),             // sau thời điểm hiện tại
        };
        var stats = StatisticsProjection.Build(incidents, Names, new HashSet<Guid> { A }, StatsPeriod.Realtime, Now, TimeZoneInfo.Utc, 7);
        Assert.Equal(3, stats.Total);
        Assert.Equal(new[] { 1, 1, 1 }, stats.ByState);
        Assert.Equal(stats.Total, stats.Trend.Sum(b => b.Total));
        Assert.Equal(stats.Total, stats.Sources.Sum(r => r.Total));
        Assert.Equal(stats.Total, stats.Types.Sum(r => r.Total));
        Assert.Contains(stats.Types, r => r.Key == StatisticsProjection.OtherType);
        Assert.Equal("ST-01 · DI-02", stats.Sources[0].Key);
        Assert.True(stats.Trend[9].Future); Assert.False(stats.Trend[8].Future);
        Assert.Equal(1, stats.ByStateGroup[0][0]);
        Assert.Equal(7, stats.Revision);
    }

    [Fact] public void Build_with_empty_scope_counts_nothing()
    {
        var stats = StatisticsProjection.Build([Make(A, 4, IncidentState.New, Now.AddMinutes(-1))], Names, new HashSet<Guid>(), StatsPeriod.Day, Now, TimeZoneInfo.Utc, 1);
        Assert.Equal(0, stats.Total); Assert.Empty(stats.Sources);
    }

    [Fact] public void Chart_layout_is_safe_for_zero_sizes_and_values()
    {
        Assert.Equal(1, ChartLayout.NiceMax(0));
        Assert.Equal(50, ChartLayout.NiceMax(41));
        Assert.Equal(250, ChartLayout.NiceMax(201));
        Assert.Equal(10, ChartLayout.X(0, 1, 10, 0));
        Assert.Equal(5, ChartLayout.Y(3, 0, 5, -10));
        Assert.Equal(0, ChartLayout.Y(10, 10, 0, 100));
        Assert.All(ChartLayout.Arcs([0, 0]), a => Assert.Equal(0, a.Sweep));
        Assert.Equal(360, ChartLayout.Arcs([1, 2, 3]).Sum(a => a.Sweep), 6);
        Assert.Equal(1, ChartLayout.LabelStep(24, 0, 30));
        Assert.Equal(2, ChartLayout.LabelStep(24, 23 * 20, 30));
    }

    [Theory]
    [InlineData(24, StatsPeriod.Day)] [InlineData(168, StatsPeriod.Week)] [InlineData(720, StatsPeriod.Month)]
    [InlineData(0, StatsPeriod.Realtime)] [InlineData(5, StatsPeriod.Realtime)]
    public void Saved_hours_map_to_periods(int hours, StatsPeriod period)
    {
        using var vm = Create(new Backend(), new Stats());
        vm.Hours = hours;
        Assert.Equal(period, vm.Period);
    }

    [Fact] public async Task Statistics_of_old_period_are_not_shown_for_new_selection()
    {
        var backend = new Backend(); var stats = new Stats();
        using var vm = Create(backend, stats);
        var first = vm.RefreshAsync();
        backend.Complete(); stats.Queries[0].Tcs.SetResult(Sample(StatsPeriod.Realtime)); await first;
        Assert.True(vm.HasStatistics);
        vm.Period = StatsPeriod.Week;                       // bắt đầu truy vấn mới
        Assert.Equal(StatsPeriod.Week, stats.Queries[1].Query.Period);
        Assert.False(vm.HasStatistics);
        backend.Complete(); stats.Queries[1].Tcs.SetException(new InvalidOperationException()); await Until(() => vm.State != DataState.Loading);
        Assert.False(vm.HasStatistics); Assert.Equal(DataState.Stale, vm.State);
    }

    [Fact] public async Task Late_statistics_cannot_replace_newer_request()
    {
        var backend = new Backend(); var stats = new Stats();
        using var vm = Create(backend, stats);
        var first = vm.RefreshAsync(); var second = vm.RefreshAsync();
        backend.Complete(); backend.Complete();
        stats.Queries[1].Tcs.SetResult(Sample(StatsPeriod.Realtime, 3)); await second;
        stats.Queries[0].Tcs.SetResult(Sample(StatsPeriod.Realtime, 99)); await first;
        Assert.Equal("3", vm.TotalText);
    }

    [Fact] public async Task Scope_outside_permission_does_not_query_statistics()
    {
        var backend = new Backend(); var stats = new Stats();
        using var vm = Create(backend, stats);
        vm.Scope = Guid.NewGuid().ToString();
        backend.Complete(); await Until(() => vm.State != DataState.Loading);
        Assert.Empty(stats.Queries);
        Assert.False(vm.HasStatistics); Assert.Equal("NoSitesInScope", vm.StatisticsMessage);
        Assert.All(vm.PriorityCards, c => Assert.Equal("—", c.Value));
    }

    [Fact] public async Task Unsupported_statistics_show_dash_not_zero()
    {
        var backend = new Backend(); var stats = new Stats();
        using var vm = Create(backend, stats);
        var query = vm.RefreshAsync();
        backend.Complete(); stats.Queries[0].Tcs.SetResult(StatisticsProjection.Unsupported(StatsPeriod.Realtime, Now, 1)); await query;
        Assert.False(vm.HasStatistics); Assert.Equal("Unsupported", vm.StatisticsMessage); Assert.Equal("—", vm.TotalText);
    }

    [Fact] public async Task Drill_and_refresh_interval_follow_selection()
    {
        var clock = new ManualClock(); var backend = new Backend(); var stats = new Stats();
        string? target = null;
        using var vm = new DashboardViewModel(backend, Session, new TextStub(), clock, (m, c) => target = m + "|" + c, null, stats);
        vm.DrillCommand.Execute("state:New");
        Assert.Equal("Alarms|scope=*;period=Realtime;filter=state:New", target);
        var query = vm.RefreshAsync(); backend.Complete(); stats.Queries[0].Tcs.SetResult(Sample(StatsPeriod.Realtime)); await query;
        Assert.False(vm.IsRefreshDue());
        clock.Advance(TimeSpan.FromMinutes(1)); Assert.True(vm.IsRefreshDue());
        vm.RefreshMinutes = 5; Assert.False(vm.IsRefreshDue());
        vm.RefreshMinutes = 0; clock.Advance(TimeSpan.FromHours(1)); Assert.False(vm.IsRefreshDue());
        vm.RefreshMinutes = 7; Assert.Equal(0, vm.RefreshMinutes);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(5);
        Assert.True(condition());
    }
    private static DashboardViewModel Create(Backend backend, Stats stats) =>
        new(backend, Session, new TextStub(), new ManualClock(), (_, _) => { }, null, stats);
    private static AlarmStatistics Sample(StatsPeriod period, int count = 2)
    {
        var incidents = Enumerable.Range(0, count).Select(i => Make(A, i % 5, IncidentState.New, Now.AddMinutes(-1 - i))).ToArray();
        return StatisticsProjection.Build(incidents, Names, Session.AllowedSites, period, Now, TimeZoneInfo.Utc, 1);
    }
    private sealed class Backend : IMockBackend
    {
        private readonly Queue<TaskCompletionSource<MonitorSnapshot>> _pending = new();
        public Task<DemoSession> LoginAsync(string account, string password, string profile, CancellationToken cancellationToken) => Task.FromResult(Session);
        public Task<MonitorSnapshot> QueryAsync(DemoScenario scenario, CancellationToken cancellationToken)
        { var q = new TaskCompletionSource<MonitorSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously); _pending.Enqueue(q); return q.Task; }
        public void Complete() => _pending.Dequeue().SetResult(new(1, Now, [new(A, "ST-01", ArmState.Armed, LinkState.Online), new(B, "ST-02", ArmState.Armed, LinkState.Online)], [], [], []));
    }
    private sealed class Stats : IStatisticsService
    {
        public List<(StatisticsQuery Query, TaskCompletionSource<AlarmStatistics> Tcs)> Queries { get; } = [];
        public Task<AlarmStatistics> QueryStatisticsAsync(StatisticsQuery query, CancellationToken cancellationToken)
        { var t = new TaskCompletionSource<AlarmStatistics>(TaskCreationOptions.RunContinuationsAsynchronously); Queries.Add((query, t)); return t.Task; }
    }
    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = Now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }
    private sealed class TextStub : IText
    {
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public string this[string key] => key;
        public string Language => "vi";
        public void SetLanguage(string language) { }
    }
}
