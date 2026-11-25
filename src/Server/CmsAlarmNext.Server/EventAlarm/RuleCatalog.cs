using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>Nối <see cref="IRuleCatalog"/> của giao diện với lõi luật (LCB-05). Không chứa luật.</summary>
internal sealed class RuleCatalog(AlarmCatalogs alarms, IDeviceCatalog devices, Func<bool> devicesLoaded, ICameraCatalog cameras) : IRuleCatalog
{
    public RuleVersions Versions => new(
        alarms.Rules.Version, alarms.Rules.IsLoaded, devices.ConfigurationVersion, devicesLoaded(), cameras.ConfigurationVersion, cameras.IsLoaded,
        alarms.Contacts.Version, alarms.Contacts.IsLoaded);

    public RuleCatalogState State => alarms.Rules.State;

    public RuleReferences References => alarms.Rules.References;

    public RuleReview Review(AlarmRuleDraft rule) => alarms.Rules.Review(rule);

    public string? SuggestName(InputRef input) => alarms.Rules.SuggestName(input);

    public IReadOnlyList<string?> PreviewNames(IReadOnlyList<InputRef> inputs) => alarms.Rules.PreviewNames(inputs);

    public IReadOnlyList<ContactChoice> GetContacts() =>
    [
        .. alarms.Contacts.State.Contacts.Values.Where(c => !c.Deleted)
            .Select(c => References.Contact(c.Id) is { Value: { } info } ? new ContactChoice(c.Id, info) : null)
            .OfType<ContactChoice>()
            .OrderBy(c => c.Info.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Id),
    ];

    public Task<CatalogWriteResult<RuleProblem>> SaveAsync(
        Guid? id, long expectedRevision, AlarmRuleDraft draft, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Rules.SaveAsync(id, expectedRevision, draft, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<RuleProblem>> CreateForInputsAsync(
        AlarmRuleDraft template, IReadOnlyList<InputRef> inputs, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Rules.CreateForInputsAsync(template, inputs, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<RuleProblem>> CopyAsync(
        Guid sourceId, IReadOnlyList<InputRef> inputs, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Rules.CopyAsync(sourceId, inputs, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<RuleProblem>> UpdateManyAsync(
        IReadOnlyList<Guid> ids, AlarmRulePatch patch, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Rules.UpdateManyAsync(ids, patch, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<RuleProblem>> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Rules.DeleteAsync(ids, ToActor(actor), cancellationToken);

    private static CatalogActor ToActor(AdminUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new CatalogActor(user.Login, user.Permissions);
    }
}
