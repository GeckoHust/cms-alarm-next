using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>CAM-02: đổi qua lại dòng CSDL ↔ model, mã loại camera, lỗi CSDL → lỗi nghiệp vụ, migration khớp model (không cần PostgreSQL).</summary>
public sealed class CameraStoreTests
{
    public static TheoryData<CameraDraft> EveryConnection() => new(
        CameraSamples.Vms(Guid.NewGuid(), Guid.NewGuid()),
        CameraSamples.Vendor(CameraType.Hikvision, "10.0.0.1"),
        CameraSamples.Vendor(CameraType.Dahua, "10.0.0.2", channel: 16) with { SiteId = Guid.NewGuid(), Enabled = false, Note = "ghi chú" },
        CameraSamples.Vendor(CameraType.Uniview, "cam.local", port: 8554),
        CameraSamples.Vendor(CameraType.UniviewNvr, "10.0.0.4", channel: 4),
        CameraSamples.Custom("rtsp://10.0.0.5/live", "rtsp://10.0.0.5/sub"),
        CameraSamples.Custom("rtsp://10.0.0.6/live", null));

    [Theory]
    [MemberData(nameof(EveryConnection))]
    public void Row_survives_the_round_trip_through_the_table(CameraDraft draft)
    {
        var row = new CameraRow(Guid.NewGuid(), 7, draft, draft.Type == CameraType.VmsPro ? null : "ENC1:AAAA", true);

        var entity = EfCameraStore.ToEntity(row, DateTimeOffset.UtcNow);

        Assert.Equal(row, EfCameraStore.ToRow(entity));
        Assert.Equal(64, entity.StreamKey.Length);
    }

    [Fact]
    public void Every_type_has_a_distinct_stable_code()
    {
        var codes = Enum.GetValues<CameraType>().Select(CameraTypeCodes.Code).ToList();

        // Mã đã nằm trong CSDL — đổi là hỏng dữ liệu; CHECK ck_cameras_connection dùng 'vmspro' và 'custom_rtsp'
        Assert.Equal(["vmspro", "hikvision", "dahua", "uniview", "uniview_nvr", "custom_rtsp"], codes);
        Assert.All(Enum.GetValues<CameraType>(), t => Assert.Equal(t, CameraTypeCodes.Parse(CameraTypeCodes.Code(t))));
    }

    [Fact]
    public void Unknown_type_or_missing_connection_is_reported_not_guessed()
    {
        var entity = EfCameraStore.ToEntity(new CameraRow(Guid.NewGuid(), 1, CameraSamples.Vendor(CameraType.Dahua, "10.0.0.1"), null, false), DateTimeOffset.UtcNow);
        entity.Host = null;
        Assert.Contains(entity.Id.ToString(), Assert.Throws<InvalidOperationException>(() => EfCameraStore.ToRow(entity)).Message, StringComparison.Ordinal);
        entity.Type = "hang_moi";
        Assert.Contains("hang_moi", Assert.Throws<InvalidOperationException>(() => EfCameraStore.ToRow(entity)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, CameraEntity.StreamUniqueIndex, CameraIssue.DuplicateStream)]
    [InlineData(false, VmsServerEntity.EndpointUniqueIndex, CameraIssue.VmsServerDuplicate)]
    [InlineData(true, CameraEntity.SiteForeignKey, CameraIssue.SiteNotFound)]
    [InlineData(true, CameraEntity.VmsServerForeignKey, CameraIssue.VmsServerNotFound)]
    [InlineData(false, "pk_cameras", CameraIssue.ModifiedElsewhere)]
    [InlineData(true, null, CameraIssue.ModifiedElsewhere)]
    public void Constraint_violations_become_business_problems(bool foreignKey, string? constraint, CameraIssue expected)
    {
        Assert.Equal(expected, EfCameraStore.ToProblem(new PostgresViolation(foreignKey, constraint)).Issue);
    }

    [Fact]
    public void Migrations_match_the_model()
    {
        // Sửa entity mà quên sinh migration ⇒ đỏ ở đây, không phải lúc chạy thật
        var options = DatabaseOptions.Create("Host=localhost;Database=cmsnext_test_model;Username=postgres");
        using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));

        Assert.False(context.Database.HasPendingModelChanges());
        Assert.EndsWith("_CameraViews", context.Database.GetMigrations().Last(), StringComparison.Ordinal);
    }
}

/// <summary>
/// CAM-02 với PostgreSQL thật — chỉ chạy khi đặt <c>CMSNEXT_TEST_DB</c> hoặc <c>CMSNEXT_TEST_DBCONFIG</c> (CSDL <c>cmsnext_test_*</c>, bị xoá sạch), xem
/// <see cref="DatabaseIntegrationTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CameraStoreIntegrationTests
{
    private static readonly CameraActor Manager =
        new("admin", PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.CamerasManage])]));

    [Fact]
    public async Task Catalog_round_trips_every_type_and_writes_audit_without_passwords()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var service = await LoadedAsync(options);
        var site = await AddSiteAsync(options);
        var server = Id(await service.SaveVmsServerAsync(null, 0, new VmsServerDraft("VMS", "10.1.1.1", 10243, "cms"), SecretChange.Set("mk-vms"), Manager, default));
        var direct = Id(await service.SaveCameraAsync(
            null, 0, CameraSamples.Vendor(CameraType.Hikvision, "10.0.0.1") with { SiteId = site }, SecretChange.Set("mk-cam"), Manager, default));
        Assert.True((await service.AddCamerasAsync(
            [CameraSamples.Vms(server, Guid.NewGuid()), CameraSamples.Vms(server, Guid.NewGuid()), CameraSamples.Custom("rtsp://10.0.0.5/live", null)],
            Manager, default)).Succeeded);
        Assert.True((await service.UpdateCamerasAsync(
            [direct], new CameraPatch(Enabled: false, Account: new CameraAccountChange("cms", SecretChange.Set("mk-moi"))), Manager, default)).Succeeded);
        Assert.True((await service.DeleteCamerasAsync([direct], Manager, default)).Succeeded);
        Assert.True((await service.RestoreCamerasAsync([direct], Manager, default)).Succeeded);

        // Một tiến trình khác đọc lại thấy đúng như vậy
        var fresh = await LoadedAsync(options);
        Assert.Equal(service.State.Cameras.OrderBy(c => c.Key), fresh.State.Cameras.OrderBy(c => c.Key));
        Assert.Equal(service.State.Servers.OrderBy(s => s.Key), fresh.State.Servers.OrderBy(s => s.Key));
        Assert.Equal(new SecretValue(SecretState.Available, "mk-moi"), fresh.ReadSecret(fresh.State.Cameras[direct].ProtectedPassword));

        await using var db = NewContext(options);
        var audit = await db.AuditLog.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(
            ["vms_server_created", "camera_created", "cameras_created", "cameras_updated", "cameras_deleted", "cameras_restored"], audit.Select(a => a.Action));
        Assert.All(audit, a => Assert.Equal(("admin", "server_console"), (a.ActorLogin, a.Source)));
        Assert.DoesNotContain(audit, a => $"{a.Target} {a.Detail}".Contains("mk-", StringComparison.Ordinal));
        var stored = await db.Cameras.Where(c => c.PasswordProtected != null).Select(c => c.PasswordProtected!)
            .Concat(db.VmsServers.Select(s => s.PasswordProtected!)).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.All(stored, p => Assert.StartsWith(DevicePasswordCipher.Prefix, p, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Database_catches_what_a_stale_instance_cannot_see()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var a = await LoadedAsync(options);
        var b = await LoadedAsync(options);
        var id = Id(await a.SaveCameraAsync(null, 0, CameraSamples.Vendor(CameraType.Dahua, "10.0.0.1"), SecretChange.Keep, Manager, default));

        // B chưa thấy camera A vừa thêm: luật trong bộ nhớ cho qua, CSDL chặn rồi B đọc lại
        Assert.Equal(CameraIssue.DuplicateStream, Only(await b.SaveCameraAsync(
            null, 0, CameraSamples.Vendor(CameraType.Dahua, "10.0.0.1"), SecretChange.Keep, Manager, default)));
        Assert.True(b.State.Cameras.ContainsKey(id));

        Assert.True((await b.SaveCameraAsync(
            id, 1, CameraSamples.Vendor(CameraType.Dahua, "10.0.0.1") with { Name = "B sửa" }, SecretChange.Keep, Manager, default)).Succeeded);
        Assert.Equal(CameraIssue.ModifiedElsewhere, Only(await a.DeleteCamerasAsync([id], Manager, default)));
        Assert.Equal("B sửa", a.State.Cameras[id].Settings.Name);

        Assert.True((await a.SaveVmsServerAsync(null, 0, new VmsServerDraft("A", "vms.local", 10243, "cms"), SecretChange.Set("x"), Manager, default)).Succeeded);
        Assert.Equal(CameraIssue.VmsServerDuplicate, Only(await b.SaveVmsServerAsync(
            null, 0, new VmsServerDraft("B", "VMS.local", 10243, "cms"), SecretChange.Set("x"), Manager, default)));
        Assert.Equal(CameraIssue.SiteNotFound, Only(await b.SaveCameraAsync(
            null, 0, CameraSamples.Vendor(CameraType.Dahua, "10.0.0.9") with { SiteId = Guid.NewGuid() }, SecretChange.Keep, Manager, default)));
    }

    [Fact]
    public async Task Deleted_camera_keeps_its_site_busy_and_frees_its_stream()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var service = await LoadedAsync(options);
        var site = await AddSiteAsync(options);
        var draft = CameraSamples.Vendor(CameraType.Uniview, "10.0.0.1") with { SiteId = site };
        var first = Id(await service.SaveCameraAsync(null, 0, draft, SecretChange.Keep, Manager, default));
        Assert.True((await service.DeleteCamerasAsync([first], Manager, default)).Succeeded);
        Assert.True((await service.SaveCameraAsync(null, 0, draft with { SiteId = null }, SecretChange.Keep, Manager, default)).Succeeded);

        await using var db = NewContext(options);
        var error = await Assert.ThrowsAnyAsync<Exception>(() => db.Sites.Where(s => s.Id == site).ExecuteDeleteAsync());

        // PostgreSQL 18: 23001 (restrict_violation); bản trước: 23503 — cùng nhận ra
        Assert.Equal(new PostgresViolation(true, CameraEntity.SiteForeignKey), PostgresViolation.Find(error));
    }

    [Fact]
    public async Task Save_is_all_or_nothing()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var store = new EfCameraStore(options);
        var row = new CameraRow(Guid.NewGuid(), 1, CameraSamples.Vendor(CameraType.Hikvision, "10.0.0.1"), null, false);
        var changes = CameraChangeSet.Diff(CameraCatalogState.Empty, CameraCatalogState.Create([row], []));

        // Nhật ký không ghi được (mã quá dài) ⇒ camera cũng không được lưu
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(changes, "admin", [new CameraAuditEntry(new string('x', 60), "t", "d")], default));
        Assert.Empty((await store.LoadAsync(default)).Cameras);
        Assert.Null(await store.SaveAsync(changes, "admin", [new CameraAuditEntry("camera_created", "t", "d")], default));
        Assert.Equal(row, Assert.Single((await store.LoadAsync(default)).Cameras.Values));
    }

    [Theory]
    [InlineData("'vmspro', NULL, NULL, '10.0.0.1', 554, 1, NULL, NULL")]          // kênh VMS Pro mà có địa chỉ, thiếu máy chủ
    [InlineData("'custom_rtsp', NULL, NULL, NULL, NULL, NULL, NULL, NULL")]       // thiếu link
    [InlineData("'hikvision', NULL, NULL, '10.0.0.1', 0, 1, NULL, NULL")]         // cổng sai
    [InlineData("'hikvision', NULL, NULL, '10.0.0.1', 554, 1, NULL, 'để trần'")]  // mật khẩu chưa mã hoá
    public async Task Database_refuses_inconsistent_rows(string values)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        await using var connection = new NpgsqlConnection(options.ConnectionString);
        await connection.OpenAsync();
        // Giá trị là hằng của test, không phải dữ liệu ngoài
        await using var command = new NpgsqlCommand(
            "INSERT INTO cameras (id, name, enabled, note, username, stream_key, revision, deleted, created_at, updated_at, "
            + "type, vms_server_id, vms_channel_id, host, rtsp_port, channel, main_url, password_protected) "
            + "VALUES (gen_random_uuid(), 'x', true, '', '', 'k', 1, false, now(), now(), " + values + ")", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }

    private static async Task<CameraCatalogService> LoadedAsync(DatabaseOptions options)
    {
        var service = new CameraCatalogService(new EfCameraStore(options), new DevicePasswordCipher(), new UnknownSites());
        await service.ReloadAsync(default);
        return service;
    }

    private static async Task<Guid> AddSiteAsync(DatabaseOptions options)
    {
        await using var db = NewContext(options);
        var now = DateTimeOffset.UtcNow;
        var site = new SiteEntity { Id = Guid.NewGuid(), Name = "Kho", NameNormalized = "kho", Revision = 1, CreatedAt = now, UpdatedAt = now };
        db.Sites.Add(site);
        await db.SaveChangesAsync();
        return site.Id;
    }

    private static CmsDbContext NewContext(DatabaseOptions options) =>
        new(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));

    private static Guid Id(CameraWriteResult result)
    {
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private static CameraIssue Only(CameraWriteResult result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem.Issue;
    }

    // Danh mục site "chưa nạp" ⇒ để khoá ngoại ở CSDL quyết định
    private sealed class UnknownSites : ISiteDirectory
    {
        public bool? Exists(Guid siteId) => null;
    }
}

internal static class CameraSamples
{
    public static CameraDraft Vendor(CameraType type, string host, int port = 554, int channel = 1) =>
        new("Cam", type, new VendorConnection(host, port, channel), "admin", null, true, string.Empty);

    public static CameraDraft Custom(string main, string? sub) =>
        new("Link", CameraType.CustomRtsp, new CustomRtspConnection(main, sub), "admin", null, true, string.Empty);

    public static CameraDraft Vms(Guid server, Guid channel) =>
        new("Kênh", CameraType.VmsPro, new VmsProConnection(server, channel), string.Empty, null, true, string.Empty);
}
