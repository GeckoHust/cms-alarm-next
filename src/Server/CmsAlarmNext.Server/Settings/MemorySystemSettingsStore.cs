using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Core.Settings.Ports;

namespace CmsAlarmNext.Server.Settings;

internal sealed class MemorySystemSettingsStore : ISystemSettingsStore
{
    private readonly Lock _gate = new();
    private SystemSettingsState _state = SystemSettingsState.Empty;
    public string Name => "Bộ nhớ";

    public Task<SystemSettingsState> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(_state);
    }

    public Task<SystemSettingsProblem?> SaveAsync(
        SystemSettingsChanges changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (changes.Organization is { } change)
            {
                if (_state.Organization.Revision != change.ExpectedRevision)
                    return Task.FromResult<SystemSettingsProblem?>(new(SystemSettingsIssue.Conflict));
                _state = _state with { Organization = new(change.Value, change.Revision) };
            }

            return Task.FromResult<SystemSettingsProblem?>(null);
        }
    }
}
