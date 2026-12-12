namespace CMSAlarmNext.Client.Presentation.Models;

public record StationState(Guid Id, string Name, int Region, ArmState Arm, LinkState Link, long Version,
    DateTimeOffset UpdatedAt, bool SupportsArm, string? LastCommandId = null);
public record MonitoringDevice(Guid Id, Guid SiteId, string Name, string Model, LinkState Link, DateTimeOffset LastSeen);
public record StationSummary(StationState Station, int OnlineDevices, int TotalDevices, int? Inputs,
    int OpenAlarms, int NewAlarms, int AcknowledgedAlarms, int? HighestPriority);
public record MonitoringSnapshot(DateTimeOffset UpdatedAt, IReadOnlyList<StationSummary> Stations,
    IReadOnlyList<MonitoringDevice> Devices, IReadOnlyList<AlarmRecord> Alarms);
public record ArmRequest(Guid SiteId, ArmState Target, long Version, string CorrelationId);
public record ArmResult(CommandOutcome Outcome, string CorrelationId, string? ReasonKey = null, StationState? Current = null);
public record ArmConfirmation(string StationName, ArmState Current, ArmState Target);
public enum StationQuickFilter { All, Alarm, Offline, Warning, Armed, Disarmed, Unknown }
