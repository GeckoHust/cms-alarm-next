using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-07: nhập camera từ tệp — khớp theo luồng, nguyên khối, không có mật khẩu.</summary>
public sealed class CameraImportTests
{
    private static readonly CameraActor Manager =
        new("admin", PermissionSet.FromRoles([new RoleGrant("Vai trò", false, [Permissions.CamerasManage])]));

    private static readonly CameraActor Other =
        new("kt", PermissionSet.FromRoles([new RoleGrant("Vai trò", false, [Permissions.DevicesManage])]));

    private readonly Store _store = new();
    private readonly Sites _sites = new();
    private readonly List<CameraAuditEntry> _audit = [];
    private readonly CameraCatalogService _service;

    public CameraImportTests()
    {
        _service = new CameraCatalogService(_store, new Secrets(), _sites, (_, entry) => _audit.Add(entry));
        _service.ReloadAsync(default).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task New_rows_create_cameras_of_every_type_without_passwords()
    {
        var server = await AddServerAsync("10.1.1.1", "VMS A");
        var channel = Guid.NewGuid();
        var rows = new[]
        {
            Row(2, "Kênh", CameraType.VmsPro) with { VmsServer = "10.1.1.1:10243", VmsChannel = channel },
            Row(3, "Cổng", CameraType.Hikvision) with { Host = "10.0.0.1", Username = "admin" },
            Row(4, "Đầu ghi", CameraType.UniviewNvr) with { Host = "10.0.0.2", Port = 8554, Channel = 4 },
            Row(5, "Link", CameraType.CustomRtsp) with { MainUrl = "rtsp://10.0.0.3/a", SubUrl = "rtsp://10.0.0.3/b", Enabled = false, Note = "ghi chú" },
        };

        Assert.Equal([2, 3, 4, 5], _service.PlanImport(rows).Rows.Where(r => r.Action == CameraImportAction.Create).Select(r => r.Row));
        var result = await _service.ImportCamerasAsync(rows, Manager, default);

        Assert.True(result.Succeeded);
        var cameras = result.Ids.Select(id => _service.State.Cameras[id]).ToList();
        Assert.Equal(new VmsProConnection(server, channel), cameras[0].Settings.Connection);
        Assert.Equal(new VendorConnection("10.0.0.1", 554, 1), cameras[1].Settings.Connection);
        Assert.Equal(("admin", true), (cameras[1].Settings.Username, cameras[1].Settings.Enabled));
        Assert.Equal(new VendorConnection("10.0.0.2", 8554, 4), cameras[2].Settings.Connection);
        Assert.Equal(("ghi chú", false), (cameras[3].Settings.Note, cameras[3].Settings.Enabled));
        Assert.All(cameras, c => Assert.Null(c.ProtectedPassword));
        var entry = Assert.Single(_audit, e => e.Code == "cameras_imported");
        Assert.StartsWith("thêm 4, sửa 0", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Existing_camera_is_matched_by_stream_and_keeps_its_password()
    {
        var id = await AddAsync(Vendor("10.0.0.1", "Cũ"), "mk");
        var site = _sites.Add();

        // Tên, địa chỉ viết khác hoa / thường, có khoảng trắng: vẫn là luồng đó
        var rows = new[] { Row(2, "Mới", CameraType.Hikvision) with { Host = " 10.0.0.1 ", Username = "admin", Site = new CameraSiteChange(site), Note = "x" } };
        var plan = Assert.Single(_service.PlanImport(rows).Rows);
        Assert.Equal(CameraImportAction.Update, plan.Action);
        Assert.Equal([CameraField.Name, CameraField.Site, CameraField.Note], plan.ChangedFields);
        Assert.True((await _service.ImportCamerasAsync(rows, Manager, default)).Succeeded);

        var camera = _service.State.Cameras[id];
        Assert.Equal(("Mới", (Guid?)site, "x", "enc:mk", 2L), (camera.Settings.Name, camera.Settings.SiteId, camera.Settings.Note, camera.ProtectedPassword, camera.Revision));
    }

    [Fact]
    public async Task Columns_missing_from_the_file_keep_their_values_and_blank_cells_clear_them()
    {
        var site = _sites.Add();
        var id = await AddAsync(Vendor("10.0.0.1", "Cũ") with { SiteId = site, Note = "ghi chú", Enabled = false });

        var untouched = new CameraImportRow(2, null, CameraType.Hikvision, null, null, "10.0.0.1", null, null, null, null, null, null, null, null, []);
        Assert.Equal(CameraImportAction.Unchanged, Assert.Single(_service.PlanImport([untouched]).Rows).Action);
        var before = _service.Version;
        Assert.True((await _service.ImportCamerasAsync([untouched], Manager, default)).Succeeded);
        Assert.Equal(before, _service.Version);   // không đổi ⇒ không ghi, không nhật ký
        Assert.DoesNotContain(_audit, e => e.Code == "cameras_imported");

        var cleared = untouched with { Site = new CameraSiteChange(null), Note = string.Empty };
        Assert.True((await _service.ImportCamerasAsync([cleared], Manager, default)).Succeeded);
        Assert.Equal(((Guid?)null, "", false), (_service.State.Cameras[id].Settings.SiteId, _service.State.Cameras[id].Settings.Note, _service.State.Cameras[id].Settings.Enabled));
    }

    [Fact]
    public async Task One_bad_row_saves_nothing()
    {
        var id = await AddAsync(Vendor("10.0.0.1", "Cũ"));
        var saves = _store.Saves;
        var rows = new[]
        {
            Row(2, "Đổi tên", CameraType.Hikvision) with { Host = "10.0.0.1" },
            Row(3, "Mới", CameraType.Dahua) with { Host = "10.0.0.2" },
            Row(4, "", CameraType.Dahua) with { Host = "10.0.0.3" },
        };

        var result = await _service.ImportCamerasAsync(rows, Manager, default);

        Assert.Equal([(2, new CameraProblem(CameraIssue.NameRequired, CameraField.Name))], result.Problems);
        Assert.Equal(saves, _store.Saves);
        Assert.Equal("Cũ", _service.State.Cameras[id].Settings.Name);
        Assert.False(_service.PlanImport(rows).CanApply);
    }

    [Fact]
    public async Task Permission_is_checked_again_when_applying()
    {
        var rows = new[] { Row(2, "Mới", CameraType.Dahua) with { Host = "10.0.0.2" } };

        var result = await _service.ImportCamerasAsync(rows, Other, default);

        Assert.Equal(CameraIssue.PermissionDenied, Assert.Single(result.Problems).Problem.Issue);
        Assert.Empty(_service.State.Cameras);
    }

    [Fact]
    public async Task Changing_the_account_of_a_camera_with_a_password_is_refused()
    {
        await AddAsync(Vendor("10.0.0.1", "Cũ"), "mk");

        foreach (var username in new[] { "khác", "" })
        {
            var plan = Assert.Single(_service.PlanImport([Row(2, "Cũ", CameraType.Hikvision) with { Host = "10.0.0.1", Username = username }]).Rows);
            Assert.Equal(CameraImportAction.Error, plan.Action);
            Assert.Contains(plan.Problems, p => p.Issue is CameraIssue.PasswordReenterRequired or CameraIssue.UsernameRequired);
        }

        // Camera chưa có mật khẩu thì đổi tài khoản được
        await AddAsync(Vendor("10.0.0.2", "Chưa có mật khẩu"));
        var free = Assert.Single(_service.PlanImport([Row(2, "Chưa có mật khẩu", CameraType.Hikvision) with { Host = "10.0.0.2", Username = "khác" }]).Rows);
        Assert.Equal((CameraImportAction.Update, CameraField.Username), (free.Action, Assert.Single(free.ChangedFields)));
    }

    [Fact]
    public async Task Sub_link_to_another_machine_cannot_reuse_the_password()
    {
        await AddAsync(new CameraDraft("Link", CameraType.CustomRtsp, new CustomRtspConnection("rtsp://10.0.0.1/a", null), "admin", null, true, ""), "mk");

        var same = Plan(Row(2, "Link", CameraType.CustomRtsp) with { MainUrl = "rtsp://10.0.0.1/a", SubUrl = "rtsp://10.0.0.1/b", Username = "admin" });
        var other = Plan(Row(2, "Link", CameraType.CustomRtsp) with { MainUrl = "rtsp://10.0.0.1/a", SubUrl = "rtsp://10.9.9.9/b", Username = "admin" });

        Assert.Equal((CameraImportAction.Update, CameraField.SubUrl), (same.Action, Assert.Single(same.ChangedFields)));
        Assert.Equal(CameraIssue.PasswordReenterRequired, Assert.Single(other.Problems).Issue);
    }

    [Fact]
    public void Duplicate_rows_in_the_file_are_refused()
    {
        var rows = new[]
        {
            Row(2, "A", CameraType.Dahua) with { Host = "10.0.0.1" },
            Row(3, "B", CameraType.Dahua) with { Host = "10.0.0.1", Channel = 2 },
            Row(4, "C", CameraType.CustomRtsp) with { MainUrl = "rtsp://10.0.0.1:554/cam/realmonitor?channel=1&subtype=0" },
        };

        var plan = _service.PlanImport(rows).Rows;

        Assert.Equal([CameraImportAction.Create, CameraImportAction.Create, CameraImportAction.Error], plan.Select(r => r.Action));
        Assert.Equal(CameraIssue.DuplicateInBatch, Assert.Single(plan[2].Problems).Issue);
    }

    [Fact]
    public async Task Same_stream_as_another_type_is_refused()
    {
        await AddAsync(new CameraDraft("Dahua", CameraType.Dahua, new VendorConnection("10.0.0.1", 554, 1), "", null, true, ""));

        var plan = Plan(Row(2, "Link", CameraType.CustomRtsp) with { MainUrl = "rtsp://10.0.0.1/cam/realmonitor?channel=1&subtype=0" });

        Assert.Equal((CameraImportAction.Error, CameraIssue.DuplicateStream), (plan.Action, Assert.Single(plan.Problems).Issue));
    }

    [Fact]
    public async Task Vms_server_is_found_by_address_then_by_unique_name()
    {
        var a = await AddServerAsync("10.1.1.1", "VMS");
        var b = await AddServerAsync("10.1.1.2", "VMS");
        var c = await AddServerAsync("10.1.1.3", "Kho");
        async Task<Guid?> FindAsync(string? server)
        {
            var rows = new[] { Row(2, "K", CameraType.VmsPro) with { VmsServer = server, VmsChannel = Guid.NewGuid() } };
            if (Assert.Single(_service.PlanImport(rows).Rows).Action != CameraImportAction.Create)
            {
                return null;
            }

            var result = await _service.ImportCamerasAsync(rows, Manager, default);
            return ((VmsProConnection)_service.State.Cameras[result.Ids[0]].Settings.Connection).ServerId;
        }

        Assert.Equal(a, await FindAsync("10.1.1.1:10243"));
        Assert.Equal(b, await FindAsync("10.1.1.2"));
        Assert.Equal(c, await FindAsync("kho"));
        Assert.Null(await FindAsync("VMS"));          // hai máy chủ cùng tên: không đoán
        Assert.Null(await FindAsync("10.1.1.9"));
        Assert.Null(await FindAsync(null));
        Assert.Equal(CameraIssue.VmsServerRequired, Plan(Row(2, "K", CameraType.VmsPro) with { VmsChannel = Guid.NewGuid() }).Problems[0].Issue);
        Assert.Equal(CameraIssue.VmsChannelRequired, Plan(Row(2, "K", CameraType.VmsPro) with { VmsServer = "Kho" }).Problems[0].Issue);
    }

    [Fact]
    public async Task Deleted_vms_channel_comes_back_with_its_id()
    {
        var server = await AddServerAsync("10.1.1.1", "VMS");
        var channel = Guid.NewGuid();
        var id = await AddAsync(new CameraDraft("K", CameraType.VmsPro, new VmsProConnection(server, channel), "", null, true, ""));
        await _service.DeleteCamerasAsync([id], Manager, default);

        var result = await _service.ImportCamerasAsync([Row(2, "K2", CameraType.VmsPro) with { VmsServer = "VMS", VmsChannel = channel }], Manager, default);

        Assert.Equal([id], result.Ids);
        Assert.Equal((false, "K2"), (_service.State.Cameras[id].Deleted, _service.State.Cameras[id].Settings.Name));
    }

    [Fact]
    public void Links_with_accounts_or_passwords_are_refused_and_never_shown()
    {
        foreach (var (url, issue) in new[]
        {
            ("rtsp://admin:bimat@10.0.0.1/a", CameraIssue.UrlHasCredentials),
            ("rtsp://10.0.0.1/user=admin&password=bimat&channel=1", CameraIssue.UrlHasPassword),
        })
        {
            var row = Row(2, "Link", CameraType.CustomRtsp) with { MainUrl = url };
            var plan = Plan(row);

            Assert.Equal((CameraImportAction.Error, issue), (plan.Action, plan.Problems[0].Issue));
            Assert.DoesNotContain("bimat", row.ToString(), StringComparison.Ordinal);
        }

        Assert.DoesNotContain("bimat", Plan(Row(2, "Link", CameraType.CustomRtsp) with { MainUrl = "rtsp://admin:bimat@10.0.0.1/a" }).Key, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_problems_and_unknown_type_stop_the_row()
    {
        var unreadable = Row(2, "A", CameraType.Dahua) with { Host = "10.0.0.1", Problems = [new CameraProblem(CameraIssue.ValueInvalid, CameraField.Port)] };

        Assert.Equal([new CameraProblem(CameraIssue.ValueInvalid, CameraField.Port)], Plan(unreadable).Problems);
        Assert.Equal([new CameraProblem(CameraIssue.ValueInvalid, CameraField.Type)], Plan(Row(2, "A", null)).Problems);
        Assert.False(_service.PlanImport([]).CanApply);
    }

    [Fact]
    public void Unknown_site_is_refused()
    {
        var plan = Plan(Row(2, "A", CameraType.Dahua) with { Host = "10.0.0.1", Site = new CameraSiteChange(Guid.NewGuid()) });

        Assert.Equal(CameraIssue.SiteNotFound, Assert.Single(plan.Problems).Issue);
    }

    private static CameraImportRow Row(int row, string name, CameraType? type) =>
        new(row, name, type, null, null, null, null, null, null, null, null, null, null, null, []);

    private static CameraDraft Vendor(string host, string name) => RtspUrlsTests.Vendor(CameraType.Hikvision, host, 554, 1) with { Name = name, Username = "admin" };

    private CameraImportPlanRow Plan(CameraImportRow row) => Assert.Single(_service.PlanImport([row]).Rows);

    private async Task<Guid> AddAsync(CameraDraft draft, string? password = null) =>
        (await _service.SaveCameraAsync(null, 0, draft, password is null ? SecretChange.Keep : SecretChange.Set(password), Manager, default)).Ids[0];

    private async Task<Guid> AddServerAsync(string host, string name) =>
        (await _service.SaveVmsServerAsync(null, 0, new VmsServerDraft(name, host, 10243, "cms"), SecretChange.Set("vms"), Manager, default)).Ids[0];

    private sealed class Store : ICameraStore
    {
        public int Saves { get; private set; }

        public string Name => "fake";

        public Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(CameraCatalogState.Empty);

        public Task<CameraProblem?> SaveAsync(
            CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken)
        {
            Saves++;
            return Task.FromResult<CameraProblem?>(null);
        }
    }

    private sealed class Secrets : ISecretProtector
    {
        public string Protect(string plainText) => "enc:" + plainText;

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            plainText = protectedText[4..];
            return true;
        }
    }

    private sealed class Sites : ISiteDirectory
    {
        private readonly HashSet<Guid> _known = [];

        public Guid Add()
        {
            var id = Guid.NewGuid();
            _known.Add(id);
            return id;
        }

        public bool? Exists(Guid siteId) => _known.Contains(siteId);
    }
}
