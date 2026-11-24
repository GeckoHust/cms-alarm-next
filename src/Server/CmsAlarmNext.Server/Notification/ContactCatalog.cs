using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Notification;

/// <summary>Nối <see cref="IContactCatalog"/> của giao diện với lõi danh bạ (LCB-04). Không chứa luật.</summary>
internal sealed class ContactCatalog(AlarmCatalogs alarms) : IContactCatalog
{
    public bool IsLoaded => alarms.Contacts.IsLoaded;

    public long ConfigurationVersion => alarms.Contacts.Version;

    // Chưa nạp là một giá trị riêng: nạp xong thì số đổi, giao diện không kẹt ở "?"
    public long UsageVersion => alarms.Rules.IsLoaded ? alarms.Rules.Version : 0;

    public IReadOnlyList<ContactRow> GetContacts() => [.. alarms.Contacts.State.Contacts.Values];

    public IReadOnlyDictionary<Guid, int>? GetRuleCounts() => !alarms.Rules.IsLoaded ? null
        : alarms.Rules.State.Rules.Values
            .SelectMany(r => r.Settings.Actions.Recipients)
            .GroupBy(r => r.ContactId)
            .ToDictionary(g => g.Key, g => g.Count());

    public Task<CatalogWriteResult<ContactProblem>> SaveAsync(
        Guid? id, long expectedRevision, ContactDraft draft, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Contacts.SaveAsync(id, expectedRevision, draft, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<ContactProblem>> SetEnabledAsync(
        IReadOnlyList<Guid> ids, bool enabled, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Contacts.SetEnabledAsync(ids, enabled, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<ContactProblem>> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Contacts.DeleteAsync(ids, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<ContactProblem>> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        alarms.Contacts.RestoreAsync(ids, ToActor(actor), cancellationToken);

    private static CatalogActor ToActor(AdminUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new CatalogActor(user.Login, user.Permissions);
    }
}
