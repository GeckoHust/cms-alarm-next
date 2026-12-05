using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Core.Settings.Ports;

namespace CmsAlarmNext.Core.Settings.UseCases;

public sealed class SystemSettingsService(
    ISystemSettingsStore store,
    Action<string, CatalogAuditEntry>? audited = null,
    Action<string, Exception>? warning = null)
    : CatalogService<SystemSettingsState, SystemSettingsChanges, SystemSettingsProblem>(
        store, SystemSettingsState.Empty, Permissions.SystemManage, "cấu hình hệ thống", audited, warning)
{
    protected override SystemSettingsProblem PermissionDenied { get; } = new(SystemSettingsIssue.PermissionDenied);
    protected override SystemSettingsProblem SourceUnavailable { get; } = new(SystemSettingsIssue.SourceUnavailable);

    public Task<CatalogWriteResult<SystemSettingsProblem>> SaveOrganizationAsync(
        long expectedRevision, OrganizationProfile draft, CatalogActor actor, CancellationToken cancellationToken)
    {
        var profile = OrganizationRules.Normalize(draft);
        return RunAsync(actor, state =>
        {
            var problems = OrganizationRules.Validate(profile);
            if (problems.Count > 0) return Failed([.. problems.Select(p => (0, p))]);
            var current = state.Organization;
            if (current.Revision != expectedRevision) return Failed(new SystemSettingsProblem(SystemSettingsIssue.Conflict));
            if (current.Value == profile) return new Applied(state, [], [], []);
            return new Applied(state with { Organization = new(profile, checked(current.Revision + 1)) }, [],
                [new(SettingsAuditActions.OrganizationUpdated, "Sửa thông tin đơn vị sử dụng", profile.Name)], []);
        }, cancellationToken);
    }

    protected override SystemSettingsChanges? Diff(SystemSettingsState before, SystemSettingsState after) =>
        before.Organization == after.Organization ? null :
            new(new(after.Organization.Value, before.Organization.Revision, after.Organization.Revision));
}
