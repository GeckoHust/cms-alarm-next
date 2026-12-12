using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Contracts;

public interface IMonitoringService
{
    Task<MonitoringSnapshot> QueryAsync(DemoSession session, DemoScenario scenario, CancellationToken cancellationToken);
    event EventHandler? Changed;
}
public interface IArmService
{
    Task<ArmResult> SetArmAsync(DemoSession session, ArmRequest request, CancellationToken cancellationToken);
    Task<StationState?> ReadStationAsync(DemoSession session, Guid stationId, CancellationToken cancellationToken);
}
public interface IMonitoringSimulator
{
    void ToggleOffline(Guid stationId);
    void ChangeArmByOther(Guid stationId);
    void UnknownNext(Guid stationId);
}
public interface IArmConfirmation
{
    Task<bool> ConfirmAsync(ArmConfirmation confirmation, CancellationToken cancellationToken);
}
