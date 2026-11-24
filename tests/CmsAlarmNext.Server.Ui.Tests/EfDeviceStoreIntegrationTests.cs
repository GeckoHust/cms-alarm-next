using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.EventAlarm;
using CmsAlarmNext.Infrastructure.Notification;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// DB-02 với PostgreSQL thật — chỉ chạy trên máy dev khi đặt <c>CMSNEXT_TEST_DEVICES_DB</c>
/// (vd "Host=localhost;Database=cmsnext_test_a;Username=postgres", mật khẩu qua pgpass / PGPASSWORD) hoặc <c>CMSNEXT_TEST_DEVICES_DBCONFIG</c>
/// (đường dẫn <c>dbconfig.json</c>, đổi tên CSDL sang <c>CMSNEXT_TEST_DATABASE</c> hoặc <c>cmsnext_test_a</c>).
/// CẢNH BÁO: test XOÁ SẠCH schema public của CSDL đó — chỉ chấp nhận tên CSDL bắt đầu bằng "cmsnext_test_". Biến riêng (không dùng
/// <c>CMSNEXT_TEST_DB</c> của Infrastructure.Tests) để hai dự án test không cùng xoá một CSDL khi <c>dotnet test</c> chạy song song.
/// Chạy: <c>dotnet test tests/CmsAlarmNext.Server.Ui.Tests --filter EfDeviceStoreIntegrationTests</c>.
/// </summary>
public sealed class EfDeviceStoreIntegrationTests
{
    private static readonly AdminUser Manager = DeviceStoreCatalogTests.Manager;

    [Fact]
    public async Task Catalog_round_trips_sites_devices_channels_and_writes_audit()
    {
        if (await ResetAsync() is not { } options)
        {
            return;
        }

        using var catalog = await LoadedAsync(options);
        var site = (await catalog.CreateSiteAsync("Kho A", "tầng 1", Manager, default)).Ids[0];
        var device = (await catalog.SaveAsync(null, 0, DeviceStoreCatalogTests.Draft("10.1.0.1", site), Manager, default)).Ids[0];
        Assert.True((await catalog.AddChannelsAsync(
            [new ChannelDraft(device, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyClosed),
                new ChannelDraft(device, ChannelKind.DigitalOutput, 1, "Còi", ContactType.NormallyOpen)], Manager, default)).Succeeded);
        Assert.True((await catalog.UpdateChannelsAsync([new ChannelUpdate(device, ChannelKind.DigitalOutput, 1, "Còi hú", null)], Manager, default)).Succeeded);
        Assert.True((await catalog.DeleteChannelsAsync([new ChannelKey(device, ChannelKind.DigitalInput, 0)], Manager, default)).Succeeded);
        var renamed = catalog.GetSites().Single();
        Assert.True((await catalog.UpdateSiteAsync(site, renamed.Revision, "Kho A1", "", Manager, default)).Succeeded);

        // Một tiến trình khác (máy chủ thứ hai) đọc lại từ CSDL thấy đúng như vậy
        using var fresh = await LoadedAsync(options);
        var savedSite = Assert.Single(fresh.GetSites());
        Assert.Equal(("Kho A1", string.Empty, 2L), (savedSite.Name, savedSite.Description, savedSite.Revision));
        var savedDevice = Assert.Single(fresh.GetDevices());
        Assert.Equal(catalog.GetDevices().Single().Settings, savedDevice.Settings);
        Assert.Equal(DeviceConnectionState.Unknown, savedDevice.State);
        var channel = Assert.Single(fresh.GetChannels());
        Assert.Equal((ChannelKind.DigitalOutput, 1, "Còi hú", ContactType.NormallyOpen), (channel.Kind, channel.Index, channel.Name, channel.Contact));

        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var actions = await db.AuditLog.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
        Assert.Equal(["site_created", "device_created", "channels_created", "channels_updated", "channels_deleted", "site_updated"], actions);
        Assert.All(await db.AuditLog.ToListAsync(), a => Assert.Equal(("admin", "server_console"), (a.ActorLogin, a.Source)));
    }

    [Fact]
    public async Task Import_with_new_sites_soft_delete_and_restore_survive_reload()
    {
        if (await ResetAsync() is not { } options)
        {
            return;
        }

        using var catalog = await LoadedAsync(options);
        var set = new DeviceImportSet(
        [
            new DeviceImportRow(2, "A", "ADAM-6060", "10.2.0.1", null, null, "Kho Hải Phòng", null, null, null, []),
            new DeviceImportRow(3, "B", "ADAM-6060", "10.2.0.2", null, null, "kho hải phòng", null, null, null, []),
        ],
        [new ChannelImportRow(2, "10.2.0.1", null, null, ChannelKind.DigitalInput, 2, "Hồng ngoại", null, [])]);
        Assert.True((await catalog.ApplyImportAsync(set, Manager, default)).Succeeded);
        var first = catalog.GetDevices().Single(d => d.Settings.Host == "10.2.0.1").Id;
        Assert.True((await catalog.DeleteAsync([first], Manager, default)).Succeeded);
        Assert.True((await catalog.RestoreAsync([first], Manager, default)).Succeeded);
        Assert.True((await catalog.DeleteAsync([first], Manager, default)).Succeeded);

        using var fresh = await LoadedAsync(options);
        var site = Assert.Single(fresh.GetSites());
        Assert.Equal("Kho Hải Phòng", site.Name);
        Assert.All(fresh.GetDevices(), d => Assert.Equal(site.Id, d.Settings.SiteId));
        var deleted = fresh.GetDevices().Single(d => d.Id == first);
        Assert.True(deleted.Deleted);
        Assert.Equal(4L, deleted.Revision);
        Assert.Single(fresh.GetChannels());
    }

    [Fact]
    public async Task Stale_instance_gets_modified_elsewhere_and_catches_up()
    {
        if (await ResetAsync() is not { } options)
        {
            return;
        }

        using var a = await LoadedAsync(options);
        var device = (await a.SaveAsync(null, 0, DeviceStoreCatalogTests.Draft("10.3.0.1", null), Manager, default)).Ids[0];
        using var b = await LoadedAsync(options);
        var current = b.GetDevices().Single();
        Assert.True((await b.SaveAsync(device, current.Revision, current.Settings with { Name = "Sửa ở máy B" }, Manager, default)).Succeeded);

        // Máy A chưa biết bản sửa của B: sửa trên bản cũ ⇒ CSDL từ chối, A đọc lại
        var stale = a.GetDevices().Single();
        var result = await a.SaveAsync(device, stale.Revision, stale.Settings with { Name = "Sửa ở máy A" }, Manager, default);

        Assert.Equal(DeviceIssue.ModifiedElsewhere, Assert.Single(result.Problems).Problem.Issue);
        Assert.Equal("Sửa ở máy B", a.GetDevices().Single().Settings.Name);
    }

    [Fact]
    public async Task Database_constraints_catch_what_a_stale_instance_cannot_see()
    {
        if (await ResetAsync() is not { } options)
        {
            return;
        }

        using var a = await LoadedAsync(options);
        var site = (await a.CreateSiteAsync("Kho", string.Empty, Manager, default)).Ids[0];
        using var b = await LoadedAsync(options);
        Assert.True((await b.SaveAsync(null, 0, DeviceStoreCatalogTests.Draft("10.4.0.1", site), Manager, default)).Succeeded);

        // A chưa thấy thiết bị B vừa thêm: luật trong bộ nhớ cho qua, CSDL chặn
        var sameAddress = await a.SaveAsync(null, 0, DeviceStoreCatalogTests.Draft("10.4.0.1", null), Manager, default);
        Assert.Equal(DeviceIssue.AddressDuplicate, Assert.Single(sameAddress.Problems).Problem.Issue);

        using var c = await LoadedAsync(options);
        await b.CreateSiteAsync("Kho 2", string.Empty, Manager, default);
        var sameName = await c.CreateSiteAsync("KHO 2", string.Empty, Manager, default);
        Assert.Equal(DeviceIssue.SiteNameDuplicate, Assert.Single(sameName.Problems).Problem.Issue);

        using var d = await LoadedAsync(options);
        var empty = d.GetSites().Single(s => s.Name == "Kho 2");
        await b.SaveAsync(null, 0, DeviceStoreCatalogTests.Draft("10.4.0.2", empty.Id), Manager, default);
        var notEmpty = await d.DeleteSiteAsync(empty.Id, Manager, default);   // d chưa thấy thiết bị mới ⇒ khoá ngoại chặn
        Assert.Equal(DeviceIssue.SiteNotEmpty, Assert.Single(notEmpty.Problems).Problem.Issue);
        Assert.Contains(d.GetSites(), s => s.Id == empty.Id);
    }

    [Fact]
    public async Task Unmigrated_database_is_reported_and_retried_without_falling_back()
    {
        if (TryGetOptions() is not { } options)
        {
            return;
        }

        await DropSchemaAsync(options);
        var errors = new RecordingErrorReporter();
        using var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), new EfDeviceStore(options), errors);

        await Assert.ThrowsAnyAsync<Exception>(() => catalog.ReloadAsync(default));
        var write = await catalog.CreateSiteAsync("Kho", string.Empty, Manager, default);

        Assert.False(catalog.IsLoaded);
        Assert.Empty(catalog.GetDevices());   // không rơi về dữ liệu mẫu
        Assert.Equal(DeviceIssue.SourceUnavailable, Assert.Single(write.Problems).Problem.Issue);
    }

    [Fact]
    public async Task Deleting_channels_takes_their_rules_with_audit_and_both_catalogs_agree_with_the_database()
    {
        // LCB-03, đủ đường: danh mục thiết bị → EfDeviceStore → khoá ngoại CASCADE → danh mục luật đọc lại
        if (await ResetAsync() is not { } options)
        {
            return;
        }

        using var devices = await LoadedAsync(options);
        var device = (await devices.SaveAsync(null, 0, DeviceStoreCatalogTests.Draft("10.5.0.1", null), Manager, default)).Ids[0];
        Assert.True((await devices.AddChannelsAsync(
            [.. new[] { 0, 1 }.SelectMany(i => new[] { ChannelKind.DigitalInput, ChannelKind.DigitalOutput }.Select(k => new ChannelDraft(device, k, i, "", ContactType.NormallyOpen)))],
            Manager, default)).Succeeded);
        using var demo = new TempDirectory();
        using var camera = DemoEnvironment.Create(preferencesPath: demo.File("prefs.json"), startBackgroundLog: false);
        await using var alarms = new AlarmCatalogs(
            new EfRuleStore(options), new EfContactStore(options), new DevicePointDirectory(devices, () => devices.IsLoaded), new RuleCameraDirectory(camera.CameraCatalog),
            (_, _) => { }, new RecordingErrorReporter(), TimeProvider.System);
        devices.RuleUsage = alarms;
        Assert.Equal(DeviceIssue.SourceUnavailable, Assert.Single((await devices.DeleteChannelsAsync(
            [new ChannelKey(device, ChannelKind.DigitalInput, 0)], Manager, default)).Problems).Problem.Issue);   // danh mục luật chưa nạp
        await alarms.Rules.ReloadAsync(default);
        var actor = new CatalogActor("admin", PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.RulesManage])]));
        async Task<Guid> Add(string name, int input, params int[] outputs)
        {
            var result = await alarms.Rules.SaveAsync(null, 0, new AlarmRuleDraft(name, new InputRef(device, input), 2, true, ArmCondition.WhenArmed, 5, ActiveTime.AllDay,
                RuleActions.None with { Outputs = [.. outputs.Select(o => new OutputRef(device, o))] }, string.Empty), actor, default);
            Assert.True(result.Succeeded, string.Join(", ", result.Problems));
            return result.Ids[0];
        }

        await Add("AL_Mất", 0, 0, 1);
        var kept = await Add("AL_Còn", 1, 0, 1);

        Assert.True((await devices.DeleteChannelsAsync(
            [new ChannelKey(device, ChannelKind.DigitalInput, 0), new ChannelKey(device, ChannelKind.DigitalOutput, 1)], Manager, default)).Succeeded);

        Assert.Equal([new OutputRef(device, 0)], Assert.Single(alarms.Rules.State.Rules.Values).Settings.Actions.Outputs);
        Assert.Equal(alarms.Rules.State.Rules[kept], Assert.Single((await new EfRuleStore(options).LoadAsync(default)).Rules.Values));
        await using var db = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var audit = await db.AuditLog.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync();
        Assert.Equal(["channels_deleted", "rule_output_removed", "rule_deleted_with_channel"], audit.TakeLast(3));
        Assert.True((await alarms.Rules.SaveAsync(kept, 1, alarms.Rules.State.Rules[kept].Settings with { Note = "sửa tiếp được" }, actor, default)).Succeeded);
    }

    private static async Task<DemoDeviceCatalog> LoadedAsync(DatabaseOptions options)
    {
        var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), new EfDeviceStore(options),
            new RecordingErrorReporter());
        await catalog.ReloadAsync(default);
        return catalog;
    }

    private static DatabaseOptions? TryGetOptions()
    {
        DatabaseOptions? options = null;
        if (Environment.GetEnvironmentVariable("CMSNEXT_TEST_DEVICES_DB") is { Length: > 0 } connectionString)
        {
            options = DatabaseOptions.Create(connectionString);
        }
        else if (Environment.GetEnvironmentVariable("CMSNEXT_TEST_DEVICES_DBCONFIG") is { Length: > 0 } configPath && OperatingSystem.IsWindows())
        {
            var load = DatabaseConfigFile.Load(configPath);
            Assert.True(load.State == DatabaseConfigLoadState.Loaded, load.Error ?? $"Không có tệp {configPath}");
            var database = Environment.GetEnvironmentVariable("CMSNEXT_TEST_DATABASE") is { Length: > 0 } name ? name : "cmsnext_test_a";
            options = DatabaseOptions.FromSettings(load.Settings! with { Database = database });
        }

        if (options is not null)
        {
            Assert.StartsWith("cmsnext_test_", options.Database, StringComparison.Ordinal);
        }

        return options;
    }

    private static async Task<DatabaseOptions?> ResetAsync()
    {
        if (TryGetOptions() is not { } options)
        {
            return null;
        }

        await DropSchemaAsync(options);
        await new DatabaseMigrator(options).MigrateAsync();
        return options;
    }

    private static async Task DropSchemaAsync(DatabaseOptions options)
    {
        await using var connection = new NpgsqlConnection(options.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DROP SCHEMA public CASCADE; CREATE SCHEMA public;", connection);
        await command.ExecuteNonQueryAsync();
    }
}
