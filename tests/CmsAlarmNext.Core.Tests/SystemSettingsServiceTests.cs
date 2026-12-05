using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Core.Settings.Ports;
using CmsAlarmNext.Core.Settings.UseCases;

namespace CmsAlarmNext.Core.Tests;

public sealed class SystemSettingsServiceTests
{
    private static readonly CatalogActor Manager = CatalogActors.With("admin", Permissions.SystemManage);
    private static readonly OrganizationProfile Profile = new("Đơn vị A", "Hà Nội", "+84 (24) 123-45.67", "a@b.vn");

    [Fact]
    public void Normalize_trims_all_fields() =>
        Assert.Equal(Profile, OrganizationRules.Normalize(new(" Đơn vị A ", " Hà Nội ", " +84 (24) 123-45.67 ", " a@b.vn ")));

    [Theory]
    [InlineData(0, SystemSettingsIssue.OrganizationNameRequired)]
    [InlineData(1, null)]
    [InlineData(200, null)]
    [InlineData(201, SystemSettingsIssue.OrganizationNameTooLong)]
    public void Name_boundaries(int length, SystemSettingsIssue? issue) =>
        Assert.Equal(issue is null ? [] : new[] { new SystemSettingsProblem(issue.Value) },
            OrganizationRules.Validate(Profile with { Name = new string('A', length) }));

    [Theory]
    [InlineData(0, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Address_boundaries(int length, bool valid) =>
        Assert.Equal(valid, OrganizationRules.Validate(Profile with { Address = new string('A', length) }).Count == 0);

    [Theory]
    [InlineData("", true)]
    [InlineData("+84 (12)-34.56", true)]
    [InlineData("abc", false)]
    [InlineData("12/34", false)]
    [InlineData("12\t34", false)]
    public void Phone_characters(string phone, bool valid) =>
        Assert.Equal(valid, OrganizationRules.Validate(Profile with { Phone = phone }).Count == 0);

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void Phone_boundaries(int length, bool valid) =>
        Assert.Equal(valid, OrganizationRules.Validate(Profile with { Phone = new string('1', length) }).Count == 0);

    [Theory]
    [InlineData("", true)]
    [InlineData("a@b.c", true)]
    [InlineData("a@b", false)]
    [InlineData("a@@b.c", false)]
    [InlineData("@b.c", false)]
    [InlineData("a@.c", false)]
    [InlineData("a@b.", false)]
    [InlineData("a b@c.d", false)]
    public void Email_formats(string email, bool valid) =>
        Assert.Equal(valid, OrganizationRules.Validate(Profile with { Email = email }).Count == 0);

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Email_boundaries(int length, bool valid) =>
        Assert.Equal(valid, OrganizationRules.Validate(Profile with { Email = new string('a', length - 4) + "@b.c" }).Count == 0);

    [Fact]
    public async Task Permission_and_load_are_required_without_touching_store()
    {
        var store = new Store();
        var service = new SystemSettingsService(store);
        AssertIssue(await service.SaveOrganizationAsync(0, Profile, new("none", PermissionSet.None), default), SystemSettingsIssue.PermissionDenied);
        AssertIssue(await service.SaveOrganizationAsync(0, Profile, Manager, default), SystemSettingsIssue.SourceUnavailable);
        Assert.Equal((0, 0), (store.Loads, store.Saves));
    }

    [Fact]
    public async Task All_validation_problems_precede_conflict_and_do_not_write()
    {
        var store = new Store();
        var service = new SystemSettingsService(store);
        await service.ReloadAsync(default);
        var result = await service.SaveOrganizationAsync(9, new("", new string('a', 301), "abc", "bad"), Manager, default);
        Assert.Equal(new[] { SystemSettingsIssue.OrganizationNameRequired, SystemSettingsIssue.AddressTooLong,
            SystemSettingsIssue.PhoneInvalid, SystemSettingsIssue.EmailInvalid }, result.Problems.Select(p => p.Problem.Issue));
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task Save_increments_revision_and_version_audits_only_name_and_noop_does_not_write()
    {
        var store = new Store();
        var audit = new List<CatalogAuditEntry>();
        var service = new SystemSettingsService(store, (_, entry) => audit.Add(entry));
        await service.ReloadAsync(default);
        var version = service.Version;
        Assert.True((await service.SaveOrganizationAsync(0, Profile, Manager, default)).Succeeded);
        Assert.Equal(new Versioned<OrganizationProfile>(Profile, 1), service.State.Organization);
        Assert.Equal(version + 1, service.Version);
        var entry = Assert.Single(audit);
        Assert.Equal(SettingsAuditActions.OrganizationUpdated, entry.Code);
        Assert.Equal("Sửa thông tin đơn vị sử dụng", entry.Text);
        Assert.Equal(Profile.Name, entry.Detail);
        Assert.DoesNotContain(Profile.Phone, entry.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(Profile.Email, entry.Detail, StringComparison.Ordinal);
        AssertIssue(await service.SaveOrganizationAsync(0, Profile, Manager, default), SystemSettingsIssue.Conflict);
        Assert.True((await service.SaveOrganizationAsync(1, Profile, Manager, default)).Succeeded);
        Assert.Equal(1, store.Saves);
        Assert.Single(audit);
    }

    [Fact]
    public async Task Unknown_write_outcome_is_reloaded_before_next_write()
    {
        var store = new Store { ThrowAfterSave = true };
        var service = new SystemSettingsService(store);
        await service.ReloadAsync(default);
        await Assert.ThrowsAsync<IOException>(() => service.SaveOrganizationAsync(0, Profile, Manager, default));
        Assert.Equal(0, service.State.Organization.Revision);
        store.ThrowAfterSave = false;
        AssertIssue(await service.SaveOrganizationAsync(0, Profile with { Name = "B" }, Manager, default), SystemSettingsIssue.Conflict);
        Assert.Equal(2, store.Loads);
        Assert.Equal(Profile, service.State.Organization.Value);
        Assert.True((await service.SaveOrganizationAsync(1, Profile with { Name = "B" }, Manager, default)).Succeeded);
    }

    [Fact]
    public async Task Store_conflict_reloads_latest_state()
    {
        var store = new Store();
        var service = new SystemSettingsService(store);
        await service.ReloadAsync(default);
        store.State = new(new Versioned<OrganizationProfile>(Profile, 5));
        AssertIssue(await service.SaveOrganizationAsync(0, Profile, Manager, default), SystemSettingsIssue.Conflict);
        Assert.Equal(5, service.State.Organization.Revision);
    }

    private static void AssertIssue(CatalogWriteResult<SystemSettingsProblem> result, SystemSettingsIssue issue)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(issue, Assert.Single(result.Problems).Problem.Issue);
    }

    private sealed class Store : ISystemSettingsStore
    {
        public string Name => "Bộ nhớ thử";
        public int Loads { get; private set; }
        public int Saves { get; private set; }
        public bool ThrowAfterSave { get; set; }
        public SystemSettingsState State { get; set; } = SystemSettingsState.Empty;
        public Task<SystemSettingsState> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return Task.FromResult(State);
        }

        public Task<SystemSettingsProblem?> SaveAsync(SystemSettingsChanges changes, string actorLogin,
            IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
        {
            Saves++;
            var change = changes.Organization!;
            if (change.ExpectedRevision != State.Organization.Revision)
                return Task.FromResult<SystemSettingsProblem?>(new(SystemSettingsIssue.Conflict));
            State = new(new Versioned<OrganizationProfile>(change.Value, change.Revision));
            if (ThrowAfterSave) throw new IOException("Mất kết nối sau khi ghi");
            return Task.FromResult<SystemSettingsProblem?>(null);
        }
    }
}
