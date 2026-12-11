using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Services.Mock;
namespace CMSAlarmNext.Client.Services.Tests;

// MockAlarmWorld V2-02: luật lệnh Nhận / Ghi chú / Đóng, version, Unknown, vụ mới, dùng chung với Dashboard.
public class MockAlarmWorldTests
{
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero); }
    private static readonly Guid A = new(1, 0, 0, new byte[8]);
    private static readonly Guid B = new(2, 0, 0, new byte[8]);
    private static readonly DateTimeOffset Now = new FixedClock().GetUtcNow();
    private static MockAlarmWorld World(params Incident[] incidents) =>
        new(new FixedClock(), [new(A, "ST-01", ArmState.Armed, LinkState.Online), new(B, "ST-02", ArmState.Armed, LinkState.Online)], incidents);
    private static Incident New(int n, int priority = 4, Guid? site = null) =>
        new(new Guid(n, 9, 9, new byte[8]), site ?? A, priority, IncidentKind.Alarm, IncidentState.New, Now.AddMinutes(-n), "DI-01", "Intrusion");

    [Fact] public void Acknowledge_and_close_follow_version_and_holder_rules()
    {
        var i = New(1); var w = World(i);
        Assert.Equal("MustAcknowledge", w.Close(i.Id, 1, "me", CloseCode.Test, null, "c0").ReasonKey);
        var ack = w.Acknowledge(i.Id, 1, "me", "c1");
        Assert.Equal(CommandOutcome.Succeeded, ack.Outcome); Assert.Equal(2, ack.Current!.Version); Assert.Equal("me", ack.Current.AcknowledgedBy);
        Assert.Equal(CommandOutcome.Succeeded, w.Acknowledge(i.Id, 1, "me", "c2").Outcome);       // nhận lại của chính mình: không đổi
        var held = w.Acknowledge(i.Id, 2, "other", "c3");
        Assert.Equal(("HeldByOther", "me"), (held.ReasonKey, held.Current!.AcknowledgedBy));
        Assert.Equal("HeldByOther", w.Close(i.Id, 2, "other", CloseCode.Test, null, "c4").ReasonKey);
        Assert.Equal("VersionConflict", w.Close(i.Id, 1, "me", CloseCode.Test, null, "c5").ReasonKey);
        Assert.Equal("NoteRequired", w.Close(i.Id, 2, "me", CloseCode.Other, " ", "c6").ReasonKey);
        var closed = w.Close(i.Id, 2, "me", CloseCode.Other, "khách thử", "c7");
        Assert.Equal(IncidentState.Closed, closed.Current!.State);
        Assert.Equal([TimelineKind.Raised, TimelineKind.Acknowledged, TimelineKind.Closed], closed.Current.Timeline.Select(t => t.Kind));
        Assert.Equal("AlreadyClosed", w.Acknowledge(i.Id, 3, "me", "c8").ReasonKey);
        Assert.Equal("AlreadyClosed", w.AddNote(i.Id, "me", "x", "c9").ReasonKey);
        Assert.Equal("NotFound", w.Acknowledge(Guid.NewGuid(), 1, "me", "c10").ReasonKey);
    }

    [Fact] public void Stale_version_on_new_incident_is_a_conflict_after_other_takes_it()
    {
        var i = New(1); var w = World(i);
        Assert.True(w.TakeByOther(i.Id));
        Assert.False(w.TakeByOther(i.Id));
        var r = w.Acknowledge(i.Id, 1, "me", "c");
        Assert.Equal(CommandOutcome.Rejected, r.Outcome); Assert.Equal("operator-2", r.Current!.AcknowledgedBy);
    }

    [Fact] public void Unknown_result_still_applies_the_command()
    {
        var i = New(1); var w = World(i);
        w.FailNextWithUnknown();
        var r = w.Acknowledge(i.Id, 1, "me", "c");
        Assert.Equal(CommandOutcome.Unknown, r.Outcome); Assert.Null(r.Current);
        Assert.Equal(IncidentState.Acknowledged, w.Get(i.Id)!.State);
        Assert.Equal(CommandOutcome.Succeeded, w.AddNote(i.Id, "me", "ghi chú", "c2").Outcome); // chỉ một lệnh bị "mất" phản hồi
    }

    [Fact] public void Raise_emits_unique_new_incidents_and_bumps_revision()
    {
        var w = World();
        var events = new List<AlarmChangedEventArgs>();
        w.Changed += (_, e) => events.Add(e);
        var before = w.Revision;
        var created = w.Raise(100);
        Assert.Equal(100, created.Select(c => c.Id).Distinct().Count());
        Assert.Equal(100, events.Count(e => e.IsNew));
        Assert.Equal(before + 100, w.Revision);
        Assert.All(created, c => Assert.Equal(IncidentState.New, c.State));
    }

    [Fact] public void Query_is_fail_closed_and_hides_only_old_closed()
    {
        var open = New(60 * 24 * 5); var closed = New(2) with { State = IncidentState.Closed }; var other = New(3, site: B);
        var w = World(open, closed, other);
        Assert.Empty(w.Query(new(new HashSet<Guid>(), Now.AddDays(-1), DemoScenario.Normal)).Items);
        var page = w.Query(new(new HashSet<Guid> { A }, Now.AddMinutes(-1), DemoScenario.Normal));
        Assert.Equal([open.Id], page.Items.Select(x => x.Id));
    }

    [Fact] public async Task Dashboard_snapshot_reflects_alarm_commands()
    {
        var backend = new MockBackend(new FixedClock(), 42, TimeZoneInfo.Utc);
        var service = new MockAlarmService(backend.World, TimeSpan.Zero);
        var before = await backend.QueryAsync(DemoScenario.Normal, CancellationToken.None);
        var target = backend.World.Snapshot().First(a => a.State == IncidentState.New);
        var result = await service.AcknowledgeAsync(target.Id, target.Version, "me", "c", CancellationToken.None);
        Assert.Equal(CommandOutcome.Succeeded, result.Outcome);
        var after = await backend.QueryAsync(DemoScenario.Normal, CancellationToken.None);
        Assert.True(after.Revision > before.Revision);
        Assert.Equal(before.Incidents.Count(i => i.State == IncidentState.New) - 1, after.Incidents.Count(i => i.State == IncidentState.New));
        Assert.Null(await service.GetAlarmAsync(target.Id, new HashSet<Guid>(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.QueryAlarmsAsync(new(new HashSet<Guid> { target.SiteId }, Now, DemoScenario.Error), CancellationToken.None));
        Assert.Empty((await service.QueryAlarmsAsync(new(new HashSet<Guid> { target.SiteId }, Now, DemoScenario.Empty), CancellationToken.None)).Items);
    }
}
