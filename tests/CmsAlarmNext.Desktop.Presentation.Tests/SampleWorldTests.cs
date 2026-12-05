using System.Text.Json;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class SampleWorldTests
{
    private static readonly DateTimeOffset Now = StaticMonitorFeed.Now;

    [Fact]
    public void Same_time_gives_same_snapshot()
    {
        Assert.Equal(JsonSerializer.Serialize(SampleWorld.Create(Now)), JsonSerializer.Serialize(SampleWorld.Create(Now)));
    }

    [Fact]
    public void Snapshot_round_trips_through_json()
    {
        // Hợp đồng phải "đi dây" được khi có API thật.
        var snapshot = SampleWorld.Create(Now);
        var json = JsonSerializer.Serialize(snapshot);

        var back = JsonSerializer.Deserialize<MonitorSnapshot>(json)!;

        Assert.Equal(json, JsonSerializer.Serialize(back));
    }

    [Fact]
    public void Covers_cases_needed_by_the_operator_screen()
    {
        var snapshot = SampleWorld.Create(Now);

        Assert.Equal(12, snapshot.Sites.Count);
        Assert.Contains(snapshot.Sites, s => s.Site.IsLocal);
        Assert.Contains(snapshot.Status, s => s.Link == LinkHealth.Offline);
        Assert.Contains(snapshot.Status, s => s.Arm == ArmState.Unknown);
        Assert.Contains(snapshot.Sites, s => s.Name.Length > 80);
        Assert.Contains(snapshot.Sites, s => snapshot.Devices.All(d => d.Site != s.Site));
        Assert.True(snapshot.OpenIncidents.Count(i => i.Site == SampleWorld.HungYen) >= 10);
        Assert.Contains(snapshot.OpenIncidents, i => i.State == IncidentState.Acknowledged && i.Owner is not null);
        Assert.Contains(snapshot.OpenIncidents, i => i.Kind == IncidentKind.Fault);
        Assert.Contains(snapshot.OpenIncidents, i => i.Occurrences > 1);
    }

    [Fact]
    public void References_are_consistent()
    {
        var snapshot = SampleWorld.Create(Now);
        var sites = snapshot.Sites.Select(s => s.Site).ToHashSet();
        var incidents = snapshot.OpenIncidents.Select(i => i.Id).ToHashSet();

        Assert.Equal(snapshot.Sites.Count, sites.Count);
        Assert.All(snapshot.Status, s => Assert.Contains(s.Site, sites));
        Assert.All(snapshot.Devices, d => Assert.Contains(d.Site, sites));
        Assert.All(snapshot.OpenIncidents, i => Assert.Contains(i.Site, sites));
        Assert.All(snapshot.RecentEvents, e => Assert.Contains(e.Site, sites));
        Assert.All(snapshot.RecentEvents.Where(e => e.IncidentId is not null), e => Assert.Contains(e.IncidentId!.Value, incidents));
        Assert.All(snapshot.OpenIncidents, i => Assert.Contains(snapshot.RecentEvents, e => e.IncidentId == i.Id));
        Assert.All(snapshot.OpenIncidents, i => Assert.InRange(i.Priority, 0, 4));
        Assert.All(snapshot.RecentEvents, e => Assert.True(e.At <= Now));
    }

    [Fact]
    public void Event_ids_increase_with_time()
    {
        var events = SampleWorld.Create(Now).RecentEvents;

        Assert.Equal(events.OrderBy(e => e.At).ThenBy(e => e.Id).Select(e => e.Id), events.Select(e => e.Id));
        Assert.Equal(events.Count, events.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public async Task Feed_answers_after_latency_with_current_time()
    {
        var time = new FakeTimeProvider(Now);
        var feed = new SampleMonitorFeed(time);

        var pending = feed.GetSnapshotAsync(CancellationToken.None);
        Assert.False(pending.IsCompleted);

        time.Advance(SampleMonitorFeed.Latency);
        var snapshot = await pending;

        Assert.Equal(Now + SampleMonitorFeed.Latency, snapshot.ServerTime);
    }
}
