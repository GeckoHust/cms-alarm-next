using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>LCB-01: Danh bạ — kiểm giá trị, quyền, revision, xoá mềm, không xoá người đang dùng, không lộ dữ liệu cá nhân.</summary>
public sealed class ContactCatalogServiceTests
{
    private static readonly CatalogActor Manager = CatalogActors.With("admin", Permissions.NotificationsManage);
    private static readonly CatalogActor RuleManager = CatalogActors.With("kt", Permissions.RulesManage);

    private readonly FakeContactStore _store = new();
    private readonly FakeContactUsage _usage = new();
    private readonly List<(string Login, CatalogAuditEntry Entry)> _audited = [];

    [Theory]
    [InlineData("090 123-45.67", "0901234567")]
    [InlineData(" +84 (90) 1234567 ", "+84901234567")]
    public void Phone_separators_are_removed(string typed, string expected) =>
        Assert.Equal(expected, ContactRules.Normalize(Person(phone: typed)).Phone);

    [Theory]
    [InlineData("0901234567", true)]
    [InlineData("+84901234567", true)]
    [InlineData("1234567", false)]                // quá ngắn
    [InlineData("+123456789012345", true)]        // 15 chữ số + dấu + (E.164)
    [InlineData("+1234567890123456", false)]      // quá dài
    [InlineData("09012345ab", false)]
    [InlineData("09+01234567", false)]
    [InlineData("0901234567;0907654321", false)]  // CMS cũ gõ nhiều số cách nhau bằng ; — danh bạ mỗi người một số
    [InlineData("٠٩٠١٢٣٤٥٦٧", false)]            // chữ số hệ khác
    public void Phone_format(string phone, bool valid) => AssertField(Person(phone: phone), ContactIssue.PhoneInvalid, valid);

    [Theory]
    [InlineData("a@b.vn", true)]
    [InlineData("truc.ban@kho.local", true)]
    [InlineData("a", false)]
    [InlineData("a@", false)]
    [InlineData("A <a@b.vn>", false)]
    [InlineData("A<a@b.vn>", false)]
    [InlineData("\"a b\"@c.vn", false)]
    [InlineData("\"a\r\nb\"@c.vn", false)]
    [InlineData("a@b.vn, c@d.vn", false)]
    [InlineData("a@b.vn;c@d.vn", false)]
    [InlineData("a@b.vn\r\nBcc: x@y.vn", false)]
    [InlineData("a b@c.vn", false)]
    public void Email_format(string email, bool valid) => AssertField(Person(email: email), ContactIssue.EmailInvalid, valid);

    [Theory]
    [InlineData("1234567890123456789", true)]
    [InlineData("user_1-a", true)]
    [InlineData("1;2", false)]
    [InlineData("1 2", false)]
    public void Zalo_id_format(string zaloId, bool valid) => AssertField(Person(zaloId: zaloId), ContactIssue.ZaloIdInvalid, valid);

    [Fact]
    public void Name_and_at_least_one_address_are_required()
    {
        Assert.Contains(new ContactProblem(ContactIssue.NameRequired, ContactField.Name), ContactRules.Validate(Person(name: "")));
        Assert.Equal([new ContactProblem(ContactIssue.AddressRequired, ContactField.Phone)], ContactRules.Validate(Person(phone: "")));
        Assert.Empty(ContactRules.Validate(Person(phone: "", zaloId: "123")));
        Assert.Equal([new ContactProblem(ContactIssue.TextTooLong, ContactField.Name)], ContactRules.Validate(Person(name: new string('x', 101))));
        Assert.Equal([new ContactProblem(ContactIssue.TextTooLong, ContactField.Note)], ContactRules.Validate(Person() with { Note = new string('x', 1001) }));
    }

    [Fact]
    public async Task Writes_need_the_notification_permission_and_a_loaded_catalog()
    {
        var service = NewService();

        Assert.Equal(ContactIssue.PermissionDenied, Only(await service.SaveAsync(null, 0, Person(), RuleManager, default)));
        Assert.Equal(ContactIssue.SourceUnavailable, Only(await service.SaveAsync(null, 0, Person(), Manager, default)));
        Assert.Equal(ContactIssue.PermissionDenied, Only(await service.DeleteAsync([Guid.NewGuid()], RuleManager, default)));
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Personal_data_never_reaches_the_audit_log_or_text_output()
    {
        var service = await LoadedAsync();
        var draft = new ContactDraft("Nguyễn Văn A", "0901234567", "a@b.vn", "55501", true, "ca đêm");
        var id = await AddAsync(service, draft);
        await service.SaveAsync(id, 1, draft with { Phone = "0907654321", Email = "c@d.vn", ZaloId = "55502" }, Manager, default);
        await service.SetEnabledAsync([id], false, Manager, default);
        await service.DeleteAsync([id], Manager, default);

        Assert.Equal(["contact_created", "contact_updated", "contacts_updated", "contacts_deleted"], _audited.Select(a => a.Entry.Code));
        Assert.Contains("đổi số điện thoại, đổi email, đổi Zalo ID", _audited[1].Entry.Detail, StringComparison.Ordinal);
        Assert.All(_audited, a => Assert.Contains("Nguyễn Văn A", a.Entry.Detail, StringComparison.Ordinal));
        var text = string.Join('\n', _audited.Select(a => a.Entry.ToString())) + draft + service.State.Contacts[id];
        foreach (var secret in new[] { "0901234567", "0907654321", "a@b.vn", "c@d.vn", "55501", "55502" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Stale_revision_missing_or_deleted_contact_is_reported()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Person());

        Assert.Equal(ContactIssue.ModifiedElsewhere, Only(await service.SaveAsync(id, 9, Person("B"), Manager, default)));
        Assert.Equal(ContactIssue.NotFound, Only(await service.SaveAsync(Guid.NewGuid(), 1, Person(), Manager, default)));
        Assert.True((await service.SaveAsync(id, 1, Person("B"), Manager, default)).Succeeded);
        Assert.Equal(("B", 2L), (service.State.Contacts[id].Settings.Name, service.State.Contacts[id].Revision));
        await service.DeleteAsync([id], Manager, default);
        Assert.Equal(ContactIssue.NotFound, Only(await service.SaveAsync(id, 3, Person("C"), Manager, default)));
        Assert.Equal(ContactIssue.NotFound, Only(await service.DeleteAsync([id], Manager, default)));
    }

    [Fact]
    public async Task Saving_without_changes_writes_nothing()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Person());
        var writes = _store.Saved.Count;

        Assert.True((await service.SaveAsync(id, 1, Person(phone: "090.123.4567"), Manager, default)).Succeeded);
        Assert.True((await service.SetEnabledAsync([id], true, Manager, default)).Succeeded);

        Assert.Equal((writes, 1L), (_store.Saved.Count, service.State.Contacts[id].Revision));
    }

    [Fact]
    public async Task Contact_in_use_or_with_unknown_usage_cannot_be_deleted()
    {
        var service = await LoadedAsync();
        var used = await AddAsync(service, Person("A"));
        var free = await AddAsync(service, Person("B"));
        _usage.Rules[used] = 2;

        var result = await service.DeleteAsync([free, used], Manager, default);
        Assert.Equal((1, ContactIssue.InUse), (Assert.Single(result.Problems).Position, result.Problems[0].Problem.Issue));
        Assert.False(service.State.Contacts[free].Deleted);   // nguyên khối

        _usage.Loaded = false;
        Assert.Equal(ContactIssue.UsageUnknown, Only(await service.DeleteAsync([free], Manager, default)));
        _usage.Loaded = true;
        Assert.True((await service.DeleteAsync([free], Manager, default)).Succeeded);
        Assert.True(service.State.Contacts[free].Deleted);
    }

    [Fact]
    public async Task Disabling_is_allowed_while_in_use_and_deleted_contacts_can_be_restored()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Person());
        _usage.Rules[id] = 1;

        Assert.True((await service.SetEnabledAsync([id], false, Manager, default)).Succeeded);
        Assert.False(service.State.Contacts[id].Settings.Enabled);
        _usage.Rules.Clear();
        await service.DeleteAsync([id], Manager, default);
        Assert.Equal(ContactIssue.NotFound, Only(await service.SetEnabledAsync([id], true, Manager, default)));
        Assert.True((await service.RestoreAsync([id], Manager, default)).Succeeded);
        Assert.Equal((false, 4L), (service.State.Contacts[id].Deleted, service.State.Contacts[id].Revision));
        Assert.Equal(ContactIssue.NotFound, Only(await service.RestoreAsync([id], Manager, default)));
    }

    [Fact]
    public void Change_set_refuses_hard_removal()
    {
        var row = new ContactRow(Guid.NewGuid(), 1, Person(), false);

        Assert.Throws<InvalidOperationException>(() => ContactChangeSet.Diff(ContactCatalogState.Create([row]), ContactCatalogState.Empty));
    }

    private static ContactDraft Person(string name = "A", string phone = "0901234567", string email = "", string zaloId = "") =>
        new(name, phone, email, zaloId, true, string.Empty);

    private static void AssertField(ContactDraft draft, ContactIssue issue, bool valid) =>
        Assert.Equal(!valid, ContactRules.Validate(draft).Any(p => p.Issue == issue));

    private static ContactIssue Only(CatalogWriteResult<ContactProblem> result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem.Issue;
    }

    private static async Task<Guid> AddAsync(ContactCatalogService service, ContactDraft draft)
    {
        var result = await service.SaveAsync(null, 0, draft, Manager, default);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private ContactCatalogService NewService() => new(_store, _usage, (login, entry) => _audited.Add((login, entry)));

    private async Task<ContactCatalogService> LoadedAsync()
    {
        var service = NewService();
        await service.ReloadAsync(default);
        return service;
    }
}
