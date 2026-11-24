using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// DB-02: danh mục thiết bị ở chế độ CSDL với nơi lưu giả (không cần PostgreSQL) — chỉ công bố sau khi lưu xong, lỗi thì bộ nhớ giữ nguyên,
/// chưa nạp / thiếu quyền thì từ chối, nhật ký đi cùng lần lưu.
/// </summary>
public sealed class DeviceStoreCatalogTests
{
    internal static readonly AdminUser Manager = new("admin", "Quản trị")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.DevicesManage])]),
    };

    private static readonly AdminUser Viewer = new("xem", "Chỉ xem")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Xem", false, [Permissions.DevicesExport])]),
    };

    [Theory]
    [InlineData(Npgsql.PostgresErrorCodes.ForeignKeyViolation, Infrastructure.Devices.DeviceEntity.SiteForeignKey)]   // PostgreSQL ≤ 17
    [InlineData(Npgsql.PostgresErrorCodes.RestrictViolation, Infrastructure.Devices.DeviceEntity.SiteForeignKey)]     // PostgreSQL 18
    [InlineData(Npgsql.PostgresErrorCodes.RestrictViolation, Infrastructure.Media.CameraEntity.SiteForeignKey)]       // site còn camera (CAM-02)
    public void Deleting_a_referenced_site_is_not_empty_on_every_postgres_version(string sqlState, string constraint)
    {
        var error = new Npgsql.PostgresException("violates foreign key constraint", "ERROR", "ERROR", sqlState, constraintName: constraint);

        var violation = Infrastructure.Database.PostgresViolation.Find(new InvalidOperationException("lưu thất bại", error));

        Assert.Equal(new Infrastructure.Database.PostgresViolation(true, constraint), violation);
        Assert.Equal(DeviceIssue.SiteNotEmpty, EfDeviceStore.ToProblem(violation!, removingSites: true).Issue);
    }

    [Fact]
    public void Other_database_errors_are_not_treated_as_business_problems()
    {
        var timeout = new Npgsql.PostgresException("canceling statement", "ERROR", "ERROR", Npgsql.PostgresErrorCodes.QueryCanceled);

        Assert.Null(Infrastructure.Database.PostgresViolation.Find(timeout));
        Assert.Null(Infrastructure.Database.PostgresViolation.Find(new TimeoutException()));
        Assert.Equal(
            new DeviceProblem(DeviceIssue.SiteNotFound, DeviceField.Site),
            EfDeviceStore.ToProblem(new Infrastructure.Database.PostgresViolation(true, Infrastructure.Devices.DeviceEntity.SiteForeignKey), removingSites: false));
    }

    [Fact]
    public async Task Writes_are_refused_until_the_catalog_has_been_loaded()
    {
        var store = new FakeStore();
        using var catalog = NewCatalog(store);

        var result = await catalog.CreateSiteAsync("Kho", string.Empty, Manager, default);

        Assert.False(catalog.IsLoaded);
        Assert.Equal(DeviceIssue.SourceUnavailable, Assert.Single(result.Problems).Problem.Issue);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task Writes_need_the_devices_manage_permission()
    {
        var store = new FakeStore();
        using var catalog = await LoadedAsync(store);

        var result = await catalog.CreateSiteAsync("Kho", string.Empty, Viewer, default);

        Assert.Equal(DeviceIssue.PermissionDenied, Assert.Single(result.Problems).Problem.Issue);
        Assert.Empty(store.Saved);
        Assert.Empty(catalog.GetSites());
    }

    [Fact]
    public async Task Successful_write_saves_the_difference_with_audit_and_then_publishes()
    {
        var store = new FakeStore();
        using var catalog = await LoadedAsync(store);
        var site = (await catalog.CreateSiteAsync("Kho A", "tầng 1", Manager, default)).Ids[0];

        var saved = await catalog.SaveAsync(null, 0, Draft("10.1.0.1", site), Manager, default);
        await catalog.AddChannelsAsync([new ChannelDraft(saved.Ids[0], ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyClosed)], Manager, default);

        Assert.True(saved.Succeeded);
        Assert.Equal(3, store.Saved.Count);
        var (siteChanges, _, siteAudit) = store.Saved[0];
        Assert.Equal("Kho A", Assert.Single(siteChanges.SitesAdded).Name);
        Assert.Equal("site_created", Assert.Single(siteAudit).Code);
        var (deviceChanges, actor, deviceAudit) = store.Saved[1];
        Assert.Equal("admin", actor);
        Assert.Equal(saved.Ids[0], Assert.Single(deviceChanges.DevicesAdded).Id);
        Assert.Empty(deviceChanges.SitesAdded);
        Assert.Equal("device_created", Assert.Single(deviceAudit).Code);
        Assert.Equal("Cửa", Assert.Single(store.Saved[2].Changes.ChannelsAdded).Name);
        Assert.Single(catalog.GetDevices());
        Assert.Equal(DeviceConnectionState.Unknown, catalog.GetDevices()[0].State);   // không kết nối thiết bị ⇒ chưa rõ
    }

    [Fact]
    public async Task Readers_do_not_see_a_change_before_it_is_saved()
    {
        var store = new FakeStore { Hold = new TaskCompletionSource() };
        using var catalog = await LoadedAsync(store);
        var version = catalog.ConfigurationVersion;

        var pending = catalog.CreateSiteAsync("Kho A", string.Empty, Manager, default);
        await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(pending.IsCompleted);
        Assert.Empty(catalog.GetSites());          // đang lưu: người đọc vẫn thấy trạng thái cũ
        store.Hold.SetResult();
        Assert.True((await pending).Succeeded);
        Assert.Single(catalog.GetSites());
        Assert.True(catalog.ConfigurationVersion > version);
    }

    [Fact]
    public async Task Conflict_from_the_database_keeps_nothing_and_reloads_from_the_database()
    {
        var store = new FakeStore();
        using var catalog = await LoadedAsync(store);
        var otherSite = new DeviceSite(Guid.NewGuid(), "Kho của máy khác", string.Empty, 1);
        store.State = new DeviceCatalogState([otherSite], [], []);   // nơi khác vừa thêm
        store.Problem = new DeviceProblem(DeviceIssue.SiteNameDuplicate);

        var result = await catalog.CreateSiteAsync("Kho A", string.Empty, Manager, default);

        Assert.Equal(DeviceIssue.SiteNameDuplicate, Assert.Single(result.Problems).Problem.Issue);
        Assert.Equal([otherSite], catalog.GetSites());      // đã đọc lại từ CSDL, không giữ "Kho A"
        Assert.Equal(2, store.Loads);
    }

    [Fact]
    public async Task Database_failure_leaves_memory_unchanged()
    {
        var store = new FakeStore { Failure = new TimeoutException("CSDL không trả lời") };
        using var catalog = await LoadedAsync(store);

        await Assert.ThrowsAsync<TimeoutException>(() => catalog.CreateSiteAsync("Kho A", string.Empty, Manager, default));

        Assert.Empty(catalog.GetSites());
        store.Failure = null;
        Assert.True((await catalog.CreateSiteAsync("Kho A", string.Empty, Manager, default)).Succeeded);   // lần sau ghi lại được
    }

    [Fact]
    public async Task Rule_failure_does_not_touch_the_database()
    {
        var store = new FakeStore();
        using var catalog = await LoadedAsync(store);

        var result = await catalog.SaveAsync(null, 0, Draft("không-phải-ip", null), Manager, default);

        Assert.False(result.Succeeded);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task Import_with_a_new_site_is_saved_in_one_change_set()
    {
        var store = new FakeStore();
        using var catalog = await LoadedAsync(store);
        var set = new DeviceImportSet(
            [new DeviceImportRow(2, "A", "ADAM-6060", "10.2.0.1", null, null, "Kho mới", null, null, null, [])],
            [new ChannelImportRow(2, "10.2.0.1", null, null, ChannelKind.DigitalOutput, 1, "Còi", null, [])]);

        var result = await catalog.ApplyImportAsync(set, Manager, default);

        Assert.True(result.Succeeded);
        var changes = Assert.Single(store.Saved).Changes;
        Assert.Equal("Kho mới", Assert.Single(changes.SitesAdded).Name);
        Assert.Equal(changes.SitesAdded[0].Id, Assert.Single(changes.DevicesAdded).Settings.SiteId);
        Assert.Equal(("Còi", 1), (Assert.Single(changes.ChannelsAdded).Name, changes.ChannelsAdded[0].Index));
    }

    [Fact]
    public async Task Test_connection_does_not_pretend_in_database_mode()
    {
        using var catalog = await LoadedAsync(new FakeStore());

        var result = await catalog.TestConnectionAsync(Draft("10.3.0.1", null), default);

        Assert.Equal(ConnectionTestOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public void Diff_reports_renames_soft_deletes_and_channel_changes()
    {
        var site = new DeviceSite(Guid.NewGuid(), "Kho", string.Empty, 1);
        var gone = new DeviceSite(Guid.NewGuid(), "Kho cũ", string.Empty, 1);
        var device = new DeviceRecord(Guid.NewGuid(), 1, Draft("10.4.0.1", site.Id), false, DeviceConnectionState.Unknown, null);
        var di0 = new ChannelRecord(device.Id, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyOpen, null, null);
        var di1 = new ChannelRecord(device.Id, ChannelKind.DigitalInput, 1, "Hồng ngoại", ContactType.NormallyOpen, null, null);
        var before = new DeviceCatalogState([site, gone], [device], [di0, di1]);
        var after = new DeviceCatalogState(
            [site with { Name = "Kho 1", Revision = 2 }],
            [device with { Deleted = true, Revision = 2, State = DeviceConnectionState.Disabled }],
            [di0 with { Contact = ContactType.NormallyClosed, Value = true }]);

        var diff = DeviceChangeSet.Diff(before, after);

        Assert.Equal("Kho 1", Assert.Single(diff.SitesChanged).New.Name);
        Assert.Equal(gone, Assert.Single(diff.SitesRemoved));
        Assert.True(Assert.Single(diff.DevicesChanged).New.Deleted);
        Assert.Equal(ContactType.NormallyClosed, Assert.Single(diff.ChannelsChanged).Contact);
        Assert.Equal(ChannelKey.Of(di1), Assert.Single(diff.ChannelsRemoved));
        Assert.Empty(diff.ChannelsAdded);

        // Chỉ trạng thái sống đổi (kết nối, giá trị kênh) ⇒ không có gì để lưu
        var liveOnly = new DeviceCatalogState([site, gone], [device with { State = DeviceConnectionState.Connected }], [di0 with { Value = true }, di1]);
        Assert.True(DeviceChangeSet.Diff(before, liveOnly).IsEmpty);
    }

    internal static DeviceDraft Draft(string host, Guid? siteId) =>
        new("Thiết bị " + host, "ADAM-6060", host, 502, 1, siteId, true, 500, string.Empty);

    private static DemoDeviceCatalog NewCatalog(IDeviceStore store) =>
        new(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), store, new RecordingErrorReporter());

    private static async Task<DemoDeviceCatalog> LoadedAsync(FakeStore store)
    {
        var catalog = NewCatalog(store);
        await catalog.ReloadAsync(default);
        Assert.True(catalog.IsLoaded);
        return catalog;
    }

    private sealed class FakeStore : IDeviceStore
    {
        public string Name => "fake";

        public DeviceCatalogState State { get; set; } = DeviceCatalogState.Empty;

        public DeviceProblem? Problem { get; set; }

        public Exception? Failure { get; set; }

        public TaskCompletionSource? Hold { get; init; }

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<(DeviceChangeSet Changes, string Actor, IReadOnlyList<DeviceAuditEntry> Audit)> Saved { get; } = [];

        public int Loads { get; private set; }

        public Task<DeviceCatalogState> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return Task.FromResult(State);
        }

        public async Task<DeviceProblem?> SaveAsync(DeviceChangeSet changes, string actorLogin, IReadOnlyList<DeviceAuditEntry> audit,
            CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            if (Hold is not null)
            {
                await Hold.Task;
            }

            if (Failure is not null)
            {
                throw Failure;
            }

            if (Problem is not null)
            {
                return Problem;
            }

            Saved.Add((changes, actorLogin, audit));
            return null;
        }
    }
}
