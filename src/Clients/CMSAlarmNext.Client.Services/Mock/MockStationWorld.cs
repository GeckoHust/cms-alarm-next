using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Services.Mock;

// Kho trạng thái trạm dùng chung với Dashboard; mọi lệnh chỉ mô phỏng trong bộ nhớ.
public sealed class MockStationWorld
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, StationState> _stations;
    private readonly Dictionary<string, (Guid Site, ArmRequest Request, ArmResult Result)> _commands = [];
    private readonly HashSet<Guid> _unknownNext = [];
    private readonly TimeProvider _clock;
    // Tài khoản trực ban khác dùng khi mô phỏng "người khác đổi ARM".
    public const string OtherOperator = "trucban2";
    public event EventHandler<StationChangedEventArgs>? Changed;
    public MockStationWorld(TimeProvider clock, IReadOnlyList<Site> sites)
    {
        _clock = clock;
        _stations = sites.Select((s, i) => new StationState(s.Id, s.Name, i / 4 + 1, s.Arm, s.Link, 1, clock.GetUtcNow(), i != 11)).ToDictionary(s => s.Id);
    }
    public IReadOnlyList<StationState> Snapshot() { lock (_gate) return _stations.Values.ToArray(); }
    public StationState? Read(Guid id) { lock (_gate) return _stations.GetValueOrDefault(id); }
    public ArmResult Apply(DemoSession session, ArmRequest request)
    {
        ArmResult result;
        StationState before, changed;
        lock (_gate)
        {
            if (!session.Capabilities.Contains("Arm") || !session.Capabilities.Contains("Monitoring") || !session.AllowedSites.Contains(request.SiteId)) return new(CommandOutcome.Rejected, request.CorrelationId, "NoPermission");
            if (!_stations.TryGetValue(request.SiteId, out var current)) return new(CommandOutcome.Rejected, request.CorrelationId, "NotFound");
            if (string.IsNullOrWhiteSpace(request.CorrelationId) || request.Target is not (ArmState.Armed or ArmState.Disarmed)) return new(CommandOutcome.Rejected, request.CorrelationId, "MonInvalidCommand", current);
            var key = session.Account + "|" + request.CorrelationId;
            if (_commands.TryGetValue(key, out var previous))
                return previous.Request == request ? previous.Result : new(CommandOutcome.Rejected, request.CorrelationId, "MonInvalidCommand", current);
            if (!current.SupportsArm) return new(CommandOutcome.Rejected, request.CorrelationId, "Unsupported", current);
            if (current.Link is LinkState.Offline or LinkState.Unknown || current.Arm == ArmState.Unknown) return new(CommandOutcome.Rejected, request.CorrelationId, "MonArmUnavailable", current);
            if (request.Version != current.Version) return new(CommandOutcome.Rejected, request.CorrelationId, "VersionConflict", current);
            before = current;
            current = current with { Arm = request.Target, Version = current.Version + 1, UpdatedAt = _clock.GetUtcNow(), LastCommandId = request.CorrelationId };
            _stations[current.Id] = current;
            var unknown = _unknownNext.Remove(current.Id);
            result = new(unknown ? CommandOutcome.Unknown : CommandOutcome.Succeeded, request.CorrelationId, Current: unknown ? null : current);
            _commands[key] = (current.Id, request, result);
            changed = current;
        }
        Changed?.Invoke(this, new(before, changed, session.Account));
        return result;
    }
    public void ToggleOffline(Guid id) => Change(id, s => s with { Link = s.Link == LinkState.Offline ? LinkState.Online : LinkState.Offline }, null);
    public void ChangeArmByOther(Guid id) => Change(id, s => s with { Arm = s.Arm == ArmState.Armed ? ArmState.Disarmed : ArmState.Armed, LastCommandId = null }, OtherOperator);
    public void UnknownNext(Guid id) { lock (_gate) _unknownNext.Add(id); }
    private void Change(Guid id, Func<StationState, StationState> change, string? actor)
    {
        StationState state, next;
        lock (_gate)
        {
            if (!_stations.TryGetValue(id, out state!)) return;
            _stations[id] = next = change(state) with { Version = state.Version + 1, UpdatedAt = _clock.GetUtcNow() };
        }
        Changed?.Invoke(this, new(state, next, actor));
    }
}
