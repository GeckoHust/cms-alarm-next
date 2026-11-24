using System.Globalization;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;

namespace CmsAlarmNext.Core.Notification.UseCases;

/// <summary>Danh bạ người nhận (kế hoạch luật cảnh báo mục 3), dùng chung cho CSDL và chế độ mẫu. Nhật ký thao tác chỉ ghi tên, không ghi số / email / Zalo ID.</summary>
public sealed class ContactCatalogService : CatalogService<ContactCatalogState, ContactChangeSet, ContactProblem>
{
    private readonly IContactUsage _usage;

    public ContactCatalogService(
        IContactStore store,
        IContactUsage usage,
        Action<string, CatalogAuditEntry>? audited = null,
        Action<string, Exception>? warning = null)
        : base(store, ContactCatalogState.Empty, Permissions.NotificationsManage, "danh bạ", audited, warning)
    {
        _usage = usage ?? throw new ArgumentNullException(nameof(usage));
    }

    protected override ContactProblem PermissionDenied { get; } = new(ContactIssue.PermissionDenied);

    protected override ContactProblem SourceUnavailable { get; } = new(ContactIssue.SourceUnavailable);

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa, kèm <paramref name="expectedRevision"/>.</summary>
    public Task<CatalogWriteResult<ContactProblem>> SaveAsync(
        Guid? id, long expectedRevision, ContactDraft draft, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var normalized = ContactRules.Normalize(draft);
        return RunAsync(actor, state => id is { } existing ? Update(state, existing, expectedRevision, normalized) : Create(state, normalized), cancellationToken);
    }

    /// <summary>Bật / tắt nhận thông báo cho nhiều người.</summary>
    public Task<CatalogWriteResult<ContactProblem>> SetEnabledAsync(
        IReadOnlyList<Guid> ids, bool enabled, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => Change(state, ids, deleted: false, row => row with { Settings = row.Settings with { Enabled = enabled } },
            "contacts_updated", enabled ? "Bật người nhận" : "Tắt người nhận"), cancellationToken);
    }

    /// <summary>Xoá mềm. Người đang dùng trong luật — hoặc không biết có đang dùng hay không — thì không xoá.</summary>
    public Task<CatalogWriteResult<ContactProblem>> DeleteAsync(IReadOnlyList<Guid> ids, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => Change(state, ids, deleted: false, row => row with { Deleted = true }, "contacts_deleted", "Xoá người nhận", UsageProblem),
            cancellationToken);
    }

    public Task<CatalogWriteResult<ContactProblem>> RestoreAsync(IReadOnlyList<Guid> ids, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => Change(state, ids, deleted: true, row => row with { Deleted = false }, "contacts_restored", "Khôi phục người nhận"),
            cancellationToken);
    }

    protected override ContactChangeSet? Diff(ContactCatalogState before, ContactCatalogState after) =>
        ContactChangeSet.Diff(before, after) is { IsEmpty: false } changes ? changes : null;

    private static Applied Create(ContactCatalogState state, ContactDraft draft)
    {
        if (ContactRules.Validate(draft) is { Count: > 0 } problems)
        {
            return Failed([.. problems.Select(p => (0, p))]);
        }

        var row = new ContactRow(Guid.NewGuid(), 1, draft, false);
        return new Applied(state with { Contacts = state.Contacts.Add(row.Id, row) }, [row.Id],
            [new CatalogAuditEntry("contact_created", "Thêm người nhận", draft.Name)], []);
    }

    private static Applied Update(ContactCatalogState state, Guid id, long expectedRevision, ContactDraft draft)
    {
        if (!state.Contacts.TryGetValue(id, out var row) || row.Deleted)
        {
            return Failed(new ContactProblem(ContactIssue.NotFound));
        }

        if (row.Revision != expectedRevision)
        {
            return Failed(new ContactProblem(ContactIssue.ModifiedElsewhere));
        }

        if (ContactRules.Validate(draft) is { Count: > 0 } problems)
        {
            return Failed([.. problems.Select(p => (0, p))]);
        }

        var updated = row with { Settings = draft };
        if (updated != row)
        {
            updated = updated with { Revision = row.Revision + 1 };
        }

        var detail = row.Settings.Name == draft.Name ? draft.Name : $"{row.Settings.Name} → {draft.Name}";
        return new Applied(state with { Contacts = state.Contacts.SetItem(id, updated) }, [id],
            [new CatalogAuditEntry("contact_updated", "Sửa người nhận", detail + ChangeDetail(row.Settings, draft))], []);
    }

    /// <param name="deleted">Chỉ nhận người đang ở trạng thái xoá này.</param>
    private static Applied Change(
        ContactCatalogState state, IReadOnlyList<Guid> ids, bool deleted, Func<ContactRow, ContactRow> change, string code, string text,
        Func<Guid, ContactProblem?>? blocked = null)
    {
        var problems = new List<(int, ContactProblem)>();
        var contacts = state.Contacts.ToBuilder();
        var names = new List<string>();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!state.Contacts.TryGetValue(ids[i], out var row) || row.Deleted != deleted)
            {
                problems.Add((i, new ContactProblem(ContactIssue.NotFound)));
            }
            else if (blocked?.Invoke(row.Id) is { } problem)
            {
                problems.Add((i, problem));
            }
            else if (change(row) is var updated && updated != row)
            {
                contacts[row.Id] = updated with { Revision = row.Revision + 1 };
                names.Add(row.Settings.Name);
            }
        }

        return problems.Count > 0
            ? Failed(problems)
            : new Applied(state with { Contacts = contacts.ToImmutable() }, [.. ids], [new CatalogAuditEntry(code, text, Summary(names))], []);
    }

    private ContactProblem? UsageProblem(Guid id) => _usage.CountRules(id) switch
    {
        null => new ContactProblem(ContactIssue.UsageUnknown),
        > 0 => new ContactProblem(ContactIssue.InUse),
        _ => null,
    };

    // Chỉ nêu trường nào đổi, không ghi giá trị (dữ liệu cá nhân)
    private static string ChangeDetail(ContactDraft before, ContactDraft after)
    {
        var parts = new List<string>();
        if (before.Phone != after.Phone)
        {
            parts.Add("đổi số điện thoại");
        }

        if (before.Email != after.Email)
        {
            parts.Add("đổi email");
        }

        if (before.ZaloId != after.ZaloId)
        {
            parts.Add("đổi Zalo ID");
        }

        if (before.Enabled != after.Enabled)
        {
            parts.Add(after.Enabled ? "bật" : "tắt");
        }

        return parts.Count == 0 ? string.Empty : " · " + string.Join(", ", parts);
    }

    private static string Summary(List<string> names) =>
        string.Join(", ", names.Take(5)) + (names.Count > 5 ? string.Create(CultureInfo.InvariantCulture, $" và {names.Count - 5} người khác") : string.Empty);
}
