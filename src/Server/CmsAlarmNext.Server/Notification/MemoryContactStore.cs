using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;

namespace CmsAlarmNext.Server.Notification;

/// <summary>Danh bạ trong bộ nhớ cho chế độ dữ liệu mẫu (<c>--no-db</c>, <c>--legacy-db</c>) — cùng luật với CSDL vì luật nằm ở lõi.</summary>
internal sealed class MemoryContactStore(ContactCatalogState seed) : IContactStore
{
    private readonly Lock _gate = new();
    private ContactCatalogState _state = seed;

    public string Name => "dữ liệu mẫu";

    public Task<ContactCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_state);
        }
    }

    public Task<ContactProblem?> SaveAsync(
        ContactChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        lock (_gate)
        {
            _state = new ContactCatalogState(_state.Contacts.SetItems(
                changes.Added.Concat(changes.Changed.Select(c => c.New)).Select(c => KeyValuePair.Create(c.Id, c))));
            return Task.FromResult<ContactProblem?>(null);
        }
    }
}
