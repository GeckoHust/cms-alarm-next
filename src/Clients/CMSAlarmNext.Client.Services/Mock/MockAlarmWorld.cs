using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Services.Mock;

// Trạng thái vụ dùng chung của bản mẫu (Dashboard, thống kê, Alarm Center, popup). Không HTTP / DB / thiết bị.
// Mọi thay đổi trong khoá; sự kiện phát ngoài khoá, trên luồng của người gọi.
public sealed class MockAlarmWorld
{
    private static readonly string[] OtherOperators = ["operator-2", "supervisor"];
    private static readonly string[] DeviceModels = ["ADAM-6050", "ADAM-6060", "ADAM-6052", "ADAM-6017"];
    private readonly object _gate = new();
    private readonly TimeProvider _clock;
    private readonly Dictionary<Guid, AlarmRecord> _items = [];
    private readonly IReadOnlyList<Site> _sites;
    private readonly Random _random;
    private int _next = 1_000_000;
    private bool _failNextUnknown;
    public long Revision { get; private set; } = 1;
    public event EventHandler<AlarmChangedEventArgs>? Changed;

    public MockAlarmWorld(TimeProvider clock, IReadOnlyList<Site> sites, IEnumerable<Incident> seed, int randomSeed = 7)
    {
        _clock = clock; _sites = sites; _random = new Random(randomSeed);
        var names = sites.ToDictionary(s => s.Id, s => s.Name);
        var codes = Enum.GetValues<CloseCode>();
        foreach (var i in seed)
        {
            var by = i.State == IncidentState.New ? null : OtherOperators[_random.Next(OtherOperators.Length)];
            var timeline = new List<TimelineEntry> { new(i.RaisedAt, TimelineKind.Raised, "system", "") };
            CloseCode? code = null;
            if (by is not null) timeline.Add(new(i.RaisedAt.AddMinutes(1 + _random.Next(4)), TimelineKind.Acknowledged, by, ""));
            if (i.State == IncidentState.Closed)
            {
                code = codes[Math.Min(codes.Length - 2, (int)(Math.Pow(_random.NextDouble(), 1.8) * (codes.Length - 1)))];
                timeline.Add(new(i.RaisedAt.AddMinutes(6 + _random.Next(20)), TimelineKind.Closed, by!, ""));
            }
            _items[i.Id] = new(i.Id, i.SiteId, names.GetValueOrDefault(i.SiteId, "?"), i.Priority, i.Kind, i.State, i.RaisedAt, i.Source, i.AlarmType,
                1, by, code, timeline);
        }
    }

    public IReadOnlyList<AlarmRecord> Snapshot() { lock (_gate) return _items.Values.ToArray(); }
    public AlarmRecord? Get(Guid id) { lock (_gate) return _items.GetValueOrDefault(id); }
    public AlarmPage Query(AlarmQuery query)
    {
        lock (_gate)
            return new(Revision, _clock.GetUtcNow(), _items.Values.Where(a => query.SiteIds.Contains(a.SiteId)
                && (a.State != IncidentState.Closed || a.RaisedAt >= query.Since)).ToArray());
    }

    public CommandResult Acknowledge(Guid id, long version, string actor, string correlation) => Apply(id, correlation, current =>
    {
        if (current.State == IncidentState.Closed) return Reject("AlreadyClosed");
        if (current.State == IncidentState.Acknowledged)
            return current.AcknowledgedBy == actor ? (null, null) : Reject("HeldByOther"); // nhận lại của chính mình: không đổi gì
        if (current.Version != version) return Reject("VersionConflict");
        return (current with { State = IncidentState.Acknowledged, AcknowledgedBy = actor, Timeline = [.. current.Timeline, new(Now, TimelineKind.Acknowledged, actor, "")] }, null);
    });

    public CommandResult AddNote(Guid id, string actor, string note, string correlation) => Apply(id, correlation, current =>
    {
        if (string.IsNullOrWhiteSpace(note)) return Reject("NoteRequired");
        if (current.State == IncidentState.Closed) return Reject("AlreadyClosed");
        // Ghi chú chỉ nối thêm nên không chặn theo version.
        return (current with { Timeline = [.. current.Timeline, new(Now, TimelineKind.Note, actor, note.Trim())] }, null);
    });

    public CommandResult Close(Guid id, long version, string actor, CloseCode code, string? note, string correlation) => Apply(id, correlation, current =>
    {
        if (current.State == IncidentState.Closed) return Reject("AlreadyClosed");
        if (current.State == IncidentState.New) return Reject("MustAcknowledge");
        if (current.AcknowledgedBy != actor) return Reject("HeldByOther");
        if (current.Version != version) return Reject("VersionConflict");
        if (code == CloseCode.Other && string.IsNullOrWhiteSpace(note)) return Reject("NoteRequired");
        return (current with { State = IncidentState.Closed, CloseCode = code, Timeline = [.. current.Timeline, new(Now, TimelineKind.Closed, actor, note?.Trim() ?? "")] }, null);
    });

    // Sinh vụ mới (Mock): phân bố ưu tiên lệch về thấp như hiện trường; burst nhiều vụ cùng lúc.
    public IReadOnlyList<AlarmRecord> Raise(int count)
    {
        var created = new List<AlarmRecord>(count);
        lock (_gate)
        {
            for (var k = 0; k < count; k++)
            {
                var u = _random.NextDouble();
                var priority = u < 0.2 ? 4 : u < 0.4 ? 3 : u < 0.65 ? 2 : u < 0.85 ? 1 : 0;
                var site = _sites[(int)(Math.Pow(_random.NextDouble(), 1.5) * _sites.Count)];
                var type = MockBackend.AlarmTypes[_random.Next(MockBackend.AlarmTypes.Count - 1)];
                var kind = type is "DeviceOffline" or "PowerLoss" or "LowBattery" or "InputFault" ? IncidentKind.Fault : IncidentKind.Alarm;
                var source = $"{DeviceModels[_random.Next(DeviceModels.Length)]} · DI-{_random.Next(1, 9):00}";
                var id = new Guid(_next++, 0, 0, new byte[8]);
                var record = new AlarmRecord(id, site.Id, site.Name, priority, kind, IncidentState.New, Now, source, type, 1, null, null,
                    [new(Now, TimelineKind.Raised, "system", "")]);
                _items[id] = record; created.Add(record); Revision++;
            }
        }
        foreach (var r in created) Changed?.Invoke(this, new(r, true));
        return created;
    }

    // Người trực khác nhận vụ — dùng để thử xung đột version / "đang có người giữ".
    public bool TakeByOther(Guid id)
    {
        AlarmRecord? changed;
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var current) || current.State != IncidentState.New) return false;
            changed = _items[id] = current with { State = IncidentState.Acknowledged, AcknowledgedBy = OtherOperators[0], Version = current.Version + 1,
                Timeline = [.. current.Timeline, new(Now, TimelineKind.Acknowledged, OtherOperators[0], "")] };
            Revision++;
        }
        Changed?.Invoke(this, new(changed, false));
        return true;
    }

    public void FailNextWithUnknown() { lock (_gate) _failNextUnknown = true; }

    private DateTimeOffset Now => _clock.GetUtcNow();
    private static (AlarmRecord?, string?) Reject(string reason) => (null, reason);
    private CommandResult Apply(Guid id, string correlation, Func<AlarmRecord, (AlarmRecord? Next, string? Reason)> change)
    {
        AlarmRecord? changed = null; CommandResult result;
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var current)) return new(CommandOutcome.Rejected, correlation, "NotFound");
            var (next, reason) = change(current);
            if (reason is not null) return new(CommandOutcome.Rejected, correlation, reason, current);
            if (next is not null) { changed = _items[id] = next with { Version = current.Version + 1 }; Revision++; }
            var unknown = _failNextUnknown; _failNextUnknown = false;
            // Unknown: lệnh ĐÃ áp dụng nhưng phản hồi "mất" — client phải đọc lại để biết.
            result = unknown ? new(CommandOutcome.Unknown, correlation) : new(CommandOutcome.Succeeded, correlation, null, changed ?? current);
        }
        if (changed is not null) Changed?.Invoke(this, new(changed, false));
        return result;
    }
}
