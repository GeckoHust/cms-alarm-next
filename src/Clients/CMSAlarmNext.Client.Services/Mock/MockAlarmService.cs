using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Services.Mock;

// Dịch vụ vụ báo động mô phỏng trên MockAlarmWorld: có độ trễ, huỷ được, kịch bản Empty / Error như Dashboard.
public sealed class MockAlarmService(MockAlarmWorld world, TimeSpan? latency = null) : IAlarmService, IAlarmSimulator
{
    private readonly TimeSpan _latency = latency ?? TimeSpan.FromMilliseconds(80);
    public event EventHandler<AlarmChangedEventArgs>? Changed
    {
        add => world.Changed += value;
        remove => world.Changed -= value;
    }
    public async Task<AlarmPage> QueryAlarmsAsync(AlarmQuery query, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken).ConfigureAwait(false);
        if (query.Scenario == DemoScenario.Error) throw new InvalidOperationException("Lỗi truy vấn vụ báo động mô phỏng.");
        var page = world.Query(query);
        return query.Scenario == DemoScenario.Empty ? page with { Items = [] } : page;
    }
    public async Task<AlarmRecord?> GetAlarmAsync(Guid id, IReadOnlySet<Guid> siteIds, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken).ConfigureAwait(false);
        return world.Get(id) is { } record && siteIds.Contains(record.SiteId) ? record : null;
    }
    public async Task<CommandResult> AcknowledgeAsync(Guid id, long version, string actor, string correlationId, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken).ConfigureAwait(false);
        return world.Acknowledge(id, version, actor, correlationId);
    }
    public async Task<CommandResult> AddNoteAsync(Guid id, long version, string actor, string note, string correlationId, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken).ConfigureAwait(false);
        return world.AddNote(id, actor, note, correlationId);
    }
    public async Task<CommandResult> CloseAsync(Guid id, long version, string actor, CloseCode code, string? note, string correlationId, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken).ConfigureAwait(false);
        return world.Close(id, version, actor, code, note, correlationId);
    }
    public void RaiseDemo(int count) => world.Raise(Math.Clamp(count, 1, 500));
    public bool TakeByOther(Guid id) => world.TakeByOther(id);
    public void FailNextWithUnknown() => world.FailNextWithUnknown();
}
