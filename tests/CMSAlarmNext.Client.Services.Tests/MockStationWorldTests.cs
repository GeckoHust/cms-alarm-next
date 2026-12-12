using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Services.Mock;
namespace CMSAlarmNext.Client.Services.Tests;
public class MockStationWorldTests
{
    private static readonly DemoSession Session = new("test", "Operator", new HashSet<Guid> { Guid.Empty }, new HashSet<string> { "Monitoring", "Arm" });
    private static MockStationWorld World(LinkState link = LinkState.Online) => new(TimeProvider.System, [new(Guid.Empty,"ST-01",ArmState.Disarmed,link)]);
    [Fact] public void Version_conflict_returns_current_state_and_same_command_is_idempotent()
    {
        var world = World(); var request = new ArmRequest(Guid.Empty,ArmState.Armed,1,"one");
        var result = world.Apply(Session,request); Assert.Equal(CommandOutcome.Succeeded,result.Outcome);
        Assert.Equal(result,world.Apply(Session,request)); Assert.Equal(2,world.Read(Guid.Empty)!.Version);
        var conflict = world.Apply(Session,request with { CorrelationId="two" }); Assert.Equal("VersionConflict",conflict.ReasonKey); Assert.Equal(ArmState.Armed,conflict.Current!.Arm);
        Assert.Equal("MonInvalidCommand",world.Apply(Session,request with { Target=ArmState.Disarmed }).ReasonKey);
    }
    [Fact] public void Unknown_is_applied_and_correlated_for_readback()
    {
        var world=World(); world.UnknownNext(Guid.Empty);
        var result=world.Apply(Session,new(Guid.Empty,ArmState.Armed,1,"unknown")); Assert.Equal(CommandOutcome.Unknown,result.Outcome); Assert.Null(result.Current);
        var actual=world.Read(Guid.Empty)!; Assert.Equal(ArmState.Armed,actual.Arm); Assert.Equal("unknown",actual.LastCommandId);
    }
    [Theory] [InlineData(LinkState.Offline)] [InlineData(LinkState.Unknown)]
    public void Unsafe_connection_rejects_without_mutation(LinkState state)
    {
        var world=World(state); Assert.Equal(CommandOutcome.Rejected,world.Apply(Session,new(Guid.Empty,ArmState.Armed,1,"one")).Outcome); Assert.Equal(1,world.Read(Guid.Empty)!.Version);
    }
    [Fact] public void Missing_permission_and_scope_never_mutate()
    {
        var world=World(); var request=new ArmRequest(Guid.Empty,ArmState.Armed,1,"one");
        Assert.Equal("NoPermission",world.Apply(Session with { AllowedSites=new HashSet<Guid>() },request).ReasonKey);
        Assert.Equal("NoPermission",world.Apply(Session with { Capabilities=new HashSet<string>{"Monitoring"} },request).ReasonKey);
        Assert.Equal(ArmState.Disarmed,world.Read(Guid.Empty)!.Arm);
    }
    [Fact] public async Task Shared_world_updates_dashboard_and_monitoring_and_keeps_device_names_stable()
    {
        var backend=new MockBackend(TimeProvider.System); var service=new MockMonitoringService(backend);
        var session=await backend.LoginAsync("test","demo","Operator",default);
        var before=await service.QueryAsync(session,DemoScenario.Normal,default);
        var station=before.Stations.First(s=>s.Station.Link==LinkState.Online && s.Station.Arm==ArmState.Disarmed).Station;
        await service.SetArmAsync(session,new(station.Id,ArmState.Armed,station.Version,"command"),default);
        var dashboard=await backend.QueryAsync(DemoScenario.Normal,default);
        Assert.Equal(ArmState.Armed,dashboard.Sites.Single(s=>s.Id==station.Id).Arm);
        var scoped=await service.QueryAsync(session with { AllowedSites=new HashSet<Guid>{station.Id} },DemoScenario.Normal,default);
        Assert.Single(scoped.Stations); Assert.All(scoped.Devices,d=>Assert.Equal(station.Id,d.SiteId));
        foreach(var device in scoped.Devices) Assert.Equal(before.Devices.Single(d=>d.Id==device.Id).Name,device.Name);
        service.ToggleOffline(station.Id); dashboard=await backend.QueryAsync(DemoScenario.Normal,default); Assert.Equal(LinkState.Offline,dashboard.Sites.Single(s=>s.Id==station.Id).Link);
        Assert.Empty((await service.QueryAsync(session with { AllowedSites=new HashSet<Guid>() },DemoScenario.Normal,default)).Stations);
    }
    [Theory] [InlineData(42, 0)] [InlineData(7, 37)]
    public async Task Default_world_has_four_explicit_cases_shared_with_dashboard_and_alarm_center(int seed, int minute)
    {
        var clock = new SampleClock(new DateTimeOffset(2026,12,12,8,minute,0,TimeSpan.Zero));
        var backend = new MockBackend(clock, seed, TimeZoneInfo.Utc);
        var session = await backend.LoginAsync("test", "demo", "Operator", default);
        var snapshot = await backend.QueryAsync(DemoScenario.Normal, default);
        var monitoring = await new MockMonitoringService(backend).QueryAsync(session, DemoScenario.Normal, default);
        var sites = snapshot.Sites.OrderBy(s => s.Name).Take(4).ToArray();
        Assert.Equal(new[] { ArmState.Armed, ArmState.Disarmed, ArmState.Armed, ArmState.Unknown }, sites.Select(s => s.Arm));
        Assert.Equal(new[] { LinkState.Online, LinkState.Online, LinkState.Online, LinkState.Offline }, sites.Select(s => s.Link));
        foreach (var site in sites.Where((_, i) => i != 2))
        {
            Assert.DoesNotContain(snapshot.Incidents, a => a.SiteId == site.Id && a.State != IncidentState.Closed);
            Assert.Equal(0, monitoring.Stations.Single(s => s.Station.Id == site.Id).OpenAlarms);
            Assert.DoesNotContain(backend.World.Snapshot(), a => a.SiteId == site.Id && a.State != IncidentState.Closed);
        }
        Assert.All(monitoring.Stations.Where(s => s.Station.Id != sites[2].Id), s => Assert.Equal(0, s.OpenAlarms));
        var alarmSite = monitoring.Stations.Single(s => s.Station.Id == sites[2].Id);
        Assert.True(alarmSite.NewAlarms > 0); Assert.True(alarmSite.AcknowledgedAlarms > 0);
        Assert.Equal(snapshot.Incidents.Count(a => a.SiteId == sites[2].Id && a.State != IncidentState.Closed), alarmSite.OpenAlarms);
        Assert.Equal(backend.World.Snapshot().Count(a => a.SiteId == sites[2].Id && a.State != IncidentState.Closed), alarmSite.OpenAlarms);
        Assert.All(snapshot.Devices.Where(d => d.SiteId == sites[3].Id), d => Assert.Equal(LinkState.Offline, d.Link));
    }
    private sealed class SampleClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
