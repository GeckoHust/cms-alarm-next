using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>
/// Nơi lưu luật trong bộ nhớ cho chế độ dữ liệu mẫu (<c>--no-db</c>, <c>--legacy-db</c>). Luật nằm ở lõi nên giống chế độ CSDL; phần CSDL làm bằng ràng buộc (kiểm phiên bản,
/// xoá theo kênh) thì làm ở đây.
/// </summary>
internal sealed class MemoryRuleStore(RuleCatalogState seed) : IRuleStore
{
    private readonly Lock _gate = new();
    private RuleCatalogState _state = seed;

    public string Name => "dữ liệu mẫu";

    public Task<RuleCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_state);
        }
    }

    public Task<RuleProblem?> SaveAsync(RuleChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        lock (_gate)
        {
            // Luật vừa mất theo kênh thì không ghi lại được (CSDL: UPDATE / DELETE … WHERE revision ra 0 dòng)
            if (changes.Removed.Concat(changes.Changed.Select(c => c.Old)).Any(old => _state.Rules.GetValueOrDefault(old.Id)?.Revision != old.Revision))
            {
                return Task.FromResult<RuleProblem?>(new RuleProblem(RuleIssue.ModifiedElsewhere));
            }

            _state = new RuleCatalogState(_state.Rules
                .RemoveRange(changes.Removed.Select(r => r.Id))
                .SetItems(changes.Added.Concat(changes.Changed.Select(c => c.New)).Select(r => KeyValuePair.Create(r.Id, r))));
            return Task.FromResult<RuleProblem?>(null);
        }
    }

    /// <summary>Như khoá ngoại CASCADE ở CSDL: luật của kênh vào mất, output mất khỏi luật, <c>revision</c> không đổi.</summary>
    public void RemoveChannels(IReadOnlySet<InputRef> inputs, IReadOnlySet<OutputRef> outputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(outputs);
        lock (_gate)
        {
            _state = RuleCatalogState.Create(_state.Rules.Values
                .Where(r => !inputs.Contains(r.Settings.Input))
                .Select(r => r.Settings.Actions.Outputs.Any(outputs.Contains) ? WithoutOutputs(r, outputs) : r));
        }
    }

    private static AlarmRuleRow WithoutOutputs(AlarmRuleRow row, IReadOnlySet<OutputRef> outputs)
    {
        var actions = row.Settings.Actions;
        return row with { Settings = row.Settings with { Actions = actions with { Outputs = actions.Outputs.Where(o => !outputs.Contains(o)).ToValueList() } } };
    }
}
