using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Services.Mock;

public sealed class MockMonitoringService(MockBackend backend) : IMonitoringService, IArmService, IMonitoringSimulator
{
    public event EventHandler<StationChangedEventArgs>? Changed { add => backend.Stations.Changed += value; remove => backend.Stations.Changed -= value; }
    public async Task<MonitoringSnapshot> QueryAsync(DemoSession session, DemoScenario scenario, CancellationToken cancellationToken)
    {
        if (!session.Capabilities.Contains("Monitoring") || session.AllowedSites.Count == 0) return new(DateTimeOffset.MinValue, [], [], []);
        var snapshot = await backend.QueryAsync(scenario, cancellationToken).ConfigureAwait(false);
        var states = backend.Stations.Snapshot().Where(s => session.AllowedSites.Contains(s.Id) && snapshot.Sites.Any(x => x.Id == s.Id)).ToArray();
        var ids = states.Select(s => s.Id).ToHashSet();
        var alarms = backend.World.Snapshot().Where(a => ids.Contains(a.SiteId) && a.State != IncidentState.Closed).ToArray();
        var devices = snapshot.Devices.Select((d, i) => new MonitoringDevice(d.Id, d.SiteId, $"DEV-{i + 1:00}", "ADAM-6050 · DEMO", d.Link, snapshot.UpdatedAt.AddMinutes(d.Link == LinkState.Online ? 0 : -15))).Where(d => ids.Contains(d.SiteId)).ToArray();
        var rows = states.Select(s =>
        {
            var members = devices.Where(d => d.SiteId == s.Id).ToArray();
            var deviceIds = members.Select(d => d.Id).ToHashSet();
            var open = alarms.Where(a => a.SiteId == s.Id).ToArray();
            return new StationSummary(s, members.Count(d => d.Link == LinkState.Online), members.Length,
                snapshot.SupportsInputs ? snapshot.Inputs.Count(i => deviceIds.Contains(i.DeviceId)) : null,
                open.Length, open.Count(a => a.State == IncidentState.New), open.Count(a => a.State == IncidentState.Acknowledged), open.Length == 0 ? null : open.Max(a => a.Priority));
        }).ToArray();
        return new(snapshot.UpdatedAt, rows, devices, alarms);
    }
    public async Task<ArmResult> SetArmAsync(DemoSession session, ArmRequest request, CancellationToken cancellationToken)
    {
        await Task.Delay(350, cancellationToken).ConfigureAwait(false);
        return backend.Stations.Apply(session, request);
    }
    public async Task<StationState?> ReadStationAsync(DemoSession session, Guid stationId, CancellationToken cancellationToken)
    {
        if (!session.Capabilities.Contains("Monitoring") || !session.AllowedSites.Contains(stationId)) return null;
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        return backend.Stations.Read(stationId);
    }
    public void ToggleOffline(Guid stationId) => backend.Stations.ToggleOffline(stationId);
    public void ChangeArmByOther(Guid stationId) => backend.Stations.ChangeArmByOther(stationId);
    public void UnknownNext(Guid stationId) => backend.Stations.UnknownNext(stationId);
}
