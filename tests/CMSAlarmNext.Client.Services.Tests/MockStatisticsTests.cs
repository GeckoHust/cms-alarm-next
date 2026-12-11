using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
using CMSAlarmNext.Client.Services.Mock;
namespace CMSAlarmNext.Client.Services.Tests;

// Thống kê Mock V2-03: cùng tập vụ với snapshot, đủ kịch bản, loại báo động có nhãn resx.
public class MockStatisticsTests
{
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero); }
    private static MockBackend Backend() => new(new FixedClock(), 42, TimeZoneInfo.Utc);

    [Theory]
    [InlineData(StatsPeriod.Realtime)] [InlineData(StatsPeriod.Day)] [InlineData(StatsPeriod.Week)] [InlineData(StatsPeriod.Month)]
    public async Task Open_counts_match_monitor_snapshot(StatsPeriod period)
    {
        var backend = Backend();
        var snapshot = await backend.QueryAsync(DemoScenario.Normal, CancellationToken.None);
        var sites = snapshot.Sites.Select(s => s.Id).ToHashSet();
        var stats = await backend.QueryStatisticsAsync(new(period, sites, DemoScenario.Normal), CancellationToken.None);
        var start = StatisticsProjection.For(period, snapshot.UpdatedAt, TimeZoneInfo.Utc).Start;
        Assert.Equal(snapshot.Incidents.Count(i => i.State == IncidentState.New && i.RaisedAt >= start), stats.ByState[0]);
        Assert.Equal(snapshot.Incidents.Count(i => i.State == IncidentState.Acknowledged && i.RaisedAt >= start), stats.ByState[1]);
        Assert.True(stats.Total > 0);
        Assert.Equal(stats.Total, stats.Trend.Sum(b => b.Total));
        Assert.Equal(10, stats.Sources.Count); Assert.Equal(10, stats.Types.Count);
    }

    [Fact] public async Task Statistics_respect_site_scope_and_month_holds_more_than_day()
    {
        var backend = Backend();
        var all = await backend.QueryStatisticsAsync(new(StatsPeriod.Month, Ids(0, 12), DemoScenario.Normal), CancellationToken.None);
        var one = await backend.QueryStatisticsAsync(new(StatsPeriod.Month, Ids(0, 1), DemoScenario.Normal), CancellationToken.None);
        var day = await backend.QueryStatisticsAsync(new(StatsPeriod.Day, Ids(0, 12), DemoScenario.Normal), CancellationToken.None);
        var none = await backend.QueryStatisticsAsync(new(StatsPeriod.Month, new HashSet<Guid>(), DemoScenario.Normal), CancellationToken.None);
        Assert.InRange(one.Total, 1, all.Total - 1);
        Assert.All(one.Sources, r => Assert.StartsWith("ST-01 · ", r.Key));
        Assert.True(day.Total < all.Total);
        Assert.Equal(0, none.Total);
    }

    [Fact] public async Task Scenarios_are_explicit()
    {
        var backend = Backend(); var sites = Ids(0, 12);
        Assert.Equal(0, (await backend.QueryStatisticsAsync(new(StatsPeriod.Day, sites, DemoScenario.Empty), CancellationToken.None)).Total);
        Assert.False((await backend.QueryStatisticsAsync(new(StatsPeriod.Day, sites, DemoScenario.Unsupported), CancellationToken.None)).Supported);
        await Assert.ThrowsAsync<InvalidOperationException>(() => backend.QueryStatisticsAsync(new(StatsPeriod.Day, sites, DemoScenario.Error), CancellationToken.None));
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => backend.QueryStatisticsAsync(new(StatsPeriod.Day, sites, DemoScenario.Normal), cts.Token));
    }

    [Fact] public void Every_alarm_type_has_vietnamese_and_english_label()
    {
        var repo = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repo, "CmsAlarmNext.sln"))) repo = Path.GetDirectoryName(repo) ?? throw new InvalidOperationException("Không tìm thấy repo");
        foreach (var file in new[] { "Strings.resx", "Strings.en-US.resx" })
        {
            var text = File.ReadAllText(Path.Combine(repo, "src", "Clients", "CMSAlarmNext.Client", "Resources", file));
            Assert.All(MockBackend.AlarmTypes, t => Assert.Contains($"name=\"AlarmType{t}\"", text));
        }
    }

    private static HashSet<Guid> Ids(int from, int count) => Enumerable.Range(from, count).Select(n => new Guid(n, 0, 0, new byte[8])).ToHashSet();
}
