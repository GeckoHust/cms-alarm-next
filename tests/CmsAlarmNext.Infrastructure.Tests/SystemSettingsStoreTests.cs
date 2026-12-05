using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>Chỉ chạy khi chủ dự án đặt CMSNEXT_TEST_DB cho CSDL thử; bộ thử xoá schema, không chạy với dữ liệu thật.</summary>
[Collection(PostgresCollection.Name)]
public sealed class SystemSettingsStoreTests
{
    [Fact]
    public async Task Empty_round_trip_audit_and_stale_revision()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CMSNEXT_TEST_DB"))) return;
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options) return;
        var store = new EfSystemSettingsStore(options);
        Assert.Equal(SystemSettingsState.Empty, await store.LoadAsync(default));
        var profile = new OrganizationProfile("Đơn vị Việt Nam", "Hà Nội", "+84 123", "a@b.vn");
        var changes = new SystemSettingsChanges(new SettingsChange<OrganizationProfile>(profile, 0, 1));
        CatalogAuditEntry[] audit = [new(SettingsAuditActions.OrganizationUpdated, "Sửa thông tin đơn vị sử dụng", profile.Name)];
        Assert.Null(await store.SaveAsync(changes, "admin", audit, default));
        Assert.Equal(new Versioned<OrganizationProfile>(profile, 1), (await store.LoadAsync(default)).Organization);
        Assert.Equal(new SystemSettingsProblem(SystemSettingsIssue.Conflict),
            await new EfSystemSettingsStore(options).SaveAsync(changes, "other", audit, default));

        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));
        var entry = Assert.Single(await db.AuditLog.Where(x => x.Action == SettingsAuditActions.OrganizationUpdated).ToListAsync());
        Assert.Equal(profile.Name, entry.Detail);
        Assert.Equal("admin", entry.ActorLogin);

        var changed = new SystemSettingsChanges(new SettingsChange<OrganizationProfile>(profile with { Name = "Đơn vị mới" }, 1, 2));
        Assert.Null(await store.SaveAsync(changed, "admin", audit, default));
        Assert.Equal(2, (await store.LoadAsync(default)).Organization.Revision);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"revision\":1,\"name\":\"\",\"address\":\"\",\"phone\":\"\",\"email\":\"\"}")]
    public async Task Corrupt_json_warns_defaults_and_can_be_repaired(string corrupt)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CMSNEXT_TEST_DB"))) return;
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options) return;
        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));
        db.SystemInfo.Add(new SystemInfo { Key = EfSystemSettingsStore.OrganizationKey, Value = corrupt, UpdatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var warnings = new List<Exception>();
        var store = new EfSystemSettingsStore(options, (_, error) => warnings.Add(error));
        Assert.Equal(SystemSettingsState.Empty, await store.LoadAsync(default));
        Assert.Single(warnings);
        var profile = new OrganizationProfile("Đơn vị sửa", "", "", "");
        Assert.Null(await store.SaveAsync(new(new SettingsChange<OrganizationProfile>(profile, 0, 1)), "admin", [], default));
        Assert.Equal(profile, (await store.LoadAsync(default)).Organization.Value);
    }
}
