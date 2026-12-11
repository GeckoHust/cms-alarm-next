using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;

namespace CMSAlarmNext.Client.Presentation.Tests;

// Dịch vụ vụ báo động giả cho test: kết quả lệnh điều khiển được, đếm số lần gọi.
internal sealed class FakeAlarms : IAlarmService
{
    public static readonly Guid SiteA = new(1, 0, 0, new byte[8]);
    public static readonly Guid SiteB = new(2, 0, 0, new byte[8]);
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
    public Dictionary<Guid, AlarmRecord> Items { get; } = [];
    public Exception? QueryError { get; set; }
    public int Queries, AckCalls, CloseCalls, NoteCalls, GetCalls;
    // Kết quả tuỳ biến cho lệnh Nhận; null ⇒ áp dụng như Server bình thường.
    public Func<AlarmRecord, long, CommandResult>? AckResult { get; set; }
    public event EventHandler<AlarmChangedEventArgs>? Changed;
    private int _next = 100;

    public AlarmRecord Add(int priority, IncidentState state = IncidentState.New, Guid? site = null, double minutesAgo = 5, string? ackBy = null)
    {
        var id = new Guid(_next++, 0, 0, new byte[8]);
        var siteId = site ?? SiteA;
        var r = new AlarmRecord(id, siteId, siteId == SiteA ? "ST-01" : "ST-02", priority, IncidentKind.Alarm, state, Now.AddMinutes(-minutesAgo),
            "ADAM-6050 · DI-01", "Intrusion", 1, ackBy ?? (state == IncidentState.New ? null : "operator-2"), state == IncidentState.Closed ? CloseCode.Test : null,
            [new(Now.AddMinutes(-minutesAgo), TimelineKind.Raised, "system", "")]);
        Items[id] = r;
        return r;
    }
    public void Raise(AlarmRecord r, bool isNew) { Items[r.Id] = r; Changed?.Invoke(this, new(r, isNew)); }
    public AlarmRecord Create(int priority, Guid? site = null) { var r = Add(priority, site: site, minutesAgo: 0); Items.Remove(r.Id); return r; }

    public Task<AlarmPage> QueryAlarmsAsync(AlarmQuery query, CancellationToken cancellationToken)
    {
        Queries++;
        if (QueryError is { } e) return Task.FromException<AlarmPage>(e);
        return Task.FromResult(new AlarmPage(1, Now, Items.Values.Where(a => query.SiteIds.Contains(a.SiteId) && (a.State != IncidentState.Closed || a.RaisedAt >= query.Since)).ToArray()));
    }
    public Task<AlarmRecord?> GetAlarmAsync(Guid id, IReadOnlySet<Guid> siteIds, CancellationToken cancellationToken)
    {
        GetCalls++;
        return Task.FromResult(Items.TryGetValue(id, out var r) && siteIds.Contains(r.SiteId) ? r : null);
    }
    public Task<CommandResult> AcknowledgeAsync(Guid id, long version, string actor, string correlationId, CancellationToken cancellationToken)
    {
        AckCalls++;
        var current = Items[id];
        if (AckResult is { } custom) return Task.FromResult(custom(current, version));
        var next = Items[id] = current with { State = IncidentState.Acknowledged, AcknowledgedBy = actor, Version = current.Version + 1 };
        return Task.FromResult(new CommandResult(CommandOutcome.Succeeded, correlationId, null, next));
    }
    public Task<CommandResult> AddNoteAsync(Guid id, long version, string actor, string note, string correlationId, CancellationToken cancellationToken)
    {
        NoteCalls++;
        var current = Items[id];
        var next = Items[id] = current with { Version = current.Version + 1, Timeline = [.. current.Timeline, new(Now, TimelineKind.Note, actor, note)] };
        return Task.FromResult(new CommandResult(CommandOutcome.Succeeded, correlationId, null, next));
    }
    public Task<CommandResult> CloseAsync(Guid id, long version, string actor, CloseCode code, string? note, string correlationId, CancellationToken cancellationToken)
    {
        CloseCalls++;
        var current = Items[id];
        var next = Items[id] = current with { State = IncidentState.Closed, CloseCode = code, Version = current.Version + 1 };
        return Task.FromResult(new CommandResult(CommandOutcome.Succeeded, correlationId, null, next));
    }
}

internal sealed class KeyText : IText
{
    public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
    public string this[string key] => key.StartsWith("Reason", StringComparison.Ordinal) || key is "PendingAlarms" or "PopupQueue" or "AlarmPeriodNote" ? key + "{0}" : key;
    public string Language => "vi";
    public void SetLanguage(string language) { }
}

internal sealed class FixedTime : TimeProvider { public override DateTimeOffset GetUtcNow() => FakeAlarms.Now; }
