using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-01: danh mục camera — quyền, nguyên khối, revision, mật khẩu, khôi phục, máy chủ VMS, lỗi lưu.</summary>
public sealed class CameraCatalogServiceTests
{
    private static readonly CameraActor Manager = Actor("admin", Permissions.CamerasManage);
    private static readonly CameraActor DeviceManager = Actor("kt", Permissions.DevicesManage);

    private readonly FakeCameraStore _store = new();
    private readonly FakeSecrets _secrets = new();
    private readonly FakeSites _sites = new();
    private readonly List<(string Login, CameraAuditEntry Entry)> _audited = [];

    [Fact]
    public async Task Writes_need_permission_and_a_loaded_catalog()
    {
        var service = NewService();

        Assert.Equal(CameraIssue.PermissionDenied, Only(await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, DeviceManager, default)));
        Assert.Equal(CameraIssue.SourceUnavailable, Only(await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)));
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Adding_a_camera_stores_the_encrypted_password_and_audits_without_it()
    {
        var service = await LoadedAsync();
        var version = service.Version;

        var result = await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Set("bí mật"), Manager, default);

        var row = service.State.Cameras[Assert.Single(result.Ids)];
        Assert.Equal(("enc:bí mật", 1L, false), (row.ProtectedPassword, row.Revision, row.Deleted));
        Assert.Equal(new SecretValue(SecretState.Available, "bí mật"), service.ReadSecret(row.ProtectedPassword));
        Assert.True(service.Version > version);
        var (login, entry) = Assert.Single(_audited);
        Assert.Equal(("admin", "camera_created"), (login, entry.Code));
        Assert.DoesNotContain("bí mật", entry.Detail, StringComparison.Ordinal);
        Assert.Equal([entry], Assert.Single(_store.Saved).Audit);
    }

    [Fact]
    public async Task Test_password_is_the_saved_one_only_for_the_same_endpoint_and_account()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Cam("10.0.0.1"), "mk");

        Assert.Equal(("mk", null), service.ResolveCameraPassword(id, Cam("10.0.0.1") with { Name = "" }, SecretChange.Keep));
        Assert.Equal(("mới", null), service.ResolveCameraPassword(id, Cam("10.0.0.2"), SecretChange.Set("mới")));
        Assert.Equal(((string?)null, (CameraProblem?)null), service.ResolveCameraPassword(id, Cam("10.0.0.1"), SecretChange.Clear));
        Assert.Equal(((string?)null, (CameraProblem?)null), service.ResolveCameraPassword(null, Cam("10.0.0.9"), SecretChange.Keep));

        // Sửa địa chỉ / tài khoản rồi bấm Kiểm tra: không gửi mật khẩu cũ tới nơi khác
        foreach (var changed in new[] { Cam("10.0.0.2"), Cam("10.0.0.1") with { Username = "khác" } })
        {
            var (password, problem) = service.ResolveCameraPassword(id, changed, SecretChange.Keep);
            Assert.Null(password);
            Assert.Equal(CameraIssue.PasswordReenterRequired, problem?.Issue);
        }

        Assert.Equal(CameraIssue.HostInvalid, service.ResolveCameraPassword(id, Cam("không phải máy"), SecretChange.Set("x")).Problem?.Issue);
        Assert.Equal(CameraIssue.UsernameRequired, service.ResolveCameraPassword(id, Cam("10.0.0.1") with { Username = "" }, SecretChange.Set("x")).Problem?.Issue);
    }

    [Fact]
    public async Task Undecryptable_saved_password_must_be_retyped_before_testing()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Cam("10.0.0.1"), "mk");
        _secrets.Broken = true;

        var (password, problem) = service.ResolveCameraPassword(id, Cam("10.0.0.1"), SecretChange.Keep);

        Assert.Null(password);
        Assert.Equal(CameraIssue.PasswordReenterRequired, problem?.Issue);
    }

    [Fact]
    public async Task Undecryptable_password_is_not_treated_as_empty()
    {
        var service = await LoadedAsync();

        Assert.Equal(SecretState.None, service.ReadSecret(null).State);
        Assert.Equal(SecretState.Undecryptable, service.ReadSecret("hỏng").State);
    }

    [Fact]
    public async Task Same_stream_is_rejected_even_when_typed_as_a_link()
    {
        var service = await LoadedAsync();
        await AddAsync(service, RtspUrlsTests.Vendor(CameraType.Dahua, "10.0.0.1", 554, 1));

        var same = await service.SaveCameraAsync(
            null, 0, RtspUrlsTests.Custom("rtsp://10.0.0.1:554/cam/realmonitor?channel=1&subtype=0"), SecretChange.Keep, Manager, default);
        var otherChannel = await service.SaveCameraAsync(
            null, 0, RtspUrlsTests.Vendor(CameraType.Dahua, "10.0.0.1", 554, 2), SecretChange.Keep, Manager, default);

        Assert.Equal((CameraIssue.DuplicateStream, CameraField.MainUrl), (same.Problems[0].Problem.Issue, same.Problems[0].Problem.Field));
        Assert.True(otherChannel.Succeeded);
    }

    [Fact]
    public async Task Editing_keeps_the_password_only_for_the_same_endpoint_and_account()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Cam("10.0.0.1"), "mk");

        Assert.True((await service.SaveCameraAsync(id, 1, Cam("10.0.0.1") with { Name = "Tên mới" }, SecretChange.Keep, Manager, default)).Succeeded);
        Assert.Equal("enc:mk", service.State.Cameras[id].ProtectedPassword);
        Assert.Equal(2, service.State.Cameras[id].Revision);

        var moved = await service.SaveCameraAsync(id, 2, Cam("10.0.0.2"), SecretChange.Keep, Manager, default);
        Assert.Equal((CameraIssue.PasswordReenterRequired, CameraField.Password), (moved.Problems[0].Problem.Issue, moved.Problems[0].Problem.Field));
        Assert.True((await service.SaveCameraAsync(id, 2, Cam("10.0.0.2"), SecretChange.Set("mới"), Manager, default)).Succeeded);
        Assert.Equal("enc:mới", service.State.Cameras[id].ProtectedPassword);
        Assert.Contains("đổi mật khẩu", _audited[^1].Entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Password_without_username_is_rejected_and_clearing_works()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Cam("10.0.0.1"), "mk");

        var noUser = await service.SaveCameraAsync(id, 1, Cam("10.0.0.1") with { Username = "" }, SecretChange.Keep, Manager, default);
        Assert.Contains(noUser.Problems, p => p.Problem == new CameraProblem(CameraIssue.UsernameRequired, CameraField.Username));
        Assert.True((await service.SaveCameraAsync(id, 1, Cam("10.0.0.1") with { Username = "" }, SecretChange.Clear, Manager, default)).Succeeded);
        Assert.Null(service.State.Cameras[id].ProtectedPassword);
    }

    [Fact]
    public async Task Too_long_password_is_a_field_error_not_a_database_error()
    {
        var service = await LoadedAsync();
        var tooLong = SecretChange.Set(new string('x', CameraDraft.MaxPasswordLength + 1));
        var expected = new CameraProblem(CameraIssue.TextTooLong, CameraField.Password);

        Assert.Equal(expected, Assert.Single((await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), tooLong, Manager, default)).Problems).Problem);
        Assert.Equal(
            expected, Assert.Single((await service.SaveVmsServerAsync(null, 0, CameraRulesTests.Server("10.1.1.1"), tooLong, Manager, default)).Problems).Problem);
        var id = await AddAsync(service, Cam("10.0.0.1"));
        Assert.Equal(expected, Assert.Single(
            (await service.UpdateCamerasAsync([id], new CameraPatch(Account: new CameraAccountChange("cms", tooLong)), Manager, default)).Problems).Problem);
    }

    [Fact]
    public async Task Stale_revision_and_missing_camera_are_reported()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Cam("10.0.0.1"));

        Assert.Equal(CameraIssue.ModifiedElsewhere, Only(await service.SaveCameraAsync(id, 9, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)));
        Assert.Equal(CameraIssue.NotFound, Only(await service.SaveCameraAsync(Guid.NewGuid(), 1, Cam("10.0.0.3"), SecretChange.Keep, Manager, default)));
    }

    [Fact]
    public async Task Saving_without_changes_writes_nothing()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Cam("10.0.0.1"), "mk");
        var writes = _store.Saved.Count;

        Assert.True((await service.SaveCameraAsync(id, 1, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)).Succeeded);

        Assert.Equal((writes, 1L), (_store.Saved.Count, service.State.Cameras[id].Revision));
    }

    [Fact]
    public async Task Adding_many_is_all_or_nothing_and_reports_positions()
    {
        var service = await LoadedAsync();
        var server = await AddServerAsync(service);
        var channel = Guid.NewGuid();

        var result = await service.AddCamerasAsync(
            [RtspUrlsTests.Vms(server, channel, "A"), RtspUrlsTests.Vms(server, channel, "A lặp"), RtspUrlsTests.Vms(Guid.NewGuid(), Guid.NewGuid(), "máy chủ lạ")],
            Manager, default);

        Assert.Equal([(1, CameraIssue.DuplicateInBatch), (2, CameraIssue.VmsServerNotFound)], result.Problems.Select(p => (p.Position, p.Problem.Issue)));
        Assert.Empty(service.State.Cameras);
        var ok = await service.AddCamerasAsync([RtspUrlsTests.Vms(server, channel), RtspUrlsTests.Vms(server, Guid.NewGuid())], Manager, default);
        Assert.Equal(2, ok.Ids.Count);
        Assert.Equal("cameras_created", _audited[^1].Entry.Code);
    }

    [Fact]
    public async Task Vms_channel_never_stores_a_password()
    {
        var service = await LoadedAsync();
        var server = await AddServerAsync(service);

        var id = await AddAsync(service, RtspUrlsTests.Vms(server, Guid.NewGuid()), "không dùng");

        Assert.Null(service.State.Cameras[id].ProtectedPassword);
    }

    [Fact]
    public async Task Adding_a_deleted_vms_channel_again_restores_the_same_camera()
    {
        var service = await LoadedAsync();
        var server = await AddServerAsync(service);
        var channel = Guid.NewGuid();
        var id = await AddAsync(service, RtspUrlsTests.Vms(server, channel, "Cũ"));
        await service.DeleteCamerasAsync([id], Manager, default);

        var again = await service.AddCamerasAsync([RtspUrlsTests.Vms(server, channel, "Mới")], Manager, default);

        Assert.Equal([id], again.Ids);
        var row = Assert.Single(service.State.Cameras.Values);
        Assert.Equal(("Mới", false, 3L), (row.Settings.Name, row.Deleted, row.Revision));
    }

    [Fact]
    public async Task Delete_is_soft_and_restore_is_blocked_when_the_stream_is_taken()
    {
        var service = await LoadedAsync();
        var first = await AddAsync(service, Cam("10.0.0.1"), "mk");
        Assert.True((await service.DeleteCamerasAsync([first], Manager, default)).Succeeded);
        Assert.Equal(("enc:mk", true), (service.State.Cameras[first].ProtectedPassword, service.State.Cameras[first].Deleted));
        Assert.Equal(CameraIssue.NotFound, Only(await service.DeleteCamerasAsync([first], Manager, default)));

        var second = await AddAsync(service, Cam("10.0.0.1"));
        Assert.Equal(CameraIssue.DuplicateStream, Only(await service.RestoreCamerasAsync([first], Manager, default)));

        await service.DeleteCamerasAsync([second], Manager, default);
        // Hai bản đã xoá cùng luồng: không khôi phục cả hai một lần
        Assert.Equal(1, (await service.RestoreCamerasAsync([first, second], Manager, default)).Problems.Single().Position);
        Assert.True((await service.RestoreCamerasAsync([first], Manager, default)).Succeeded);
        Assert.False(service.State.Cameras[first].Deleted);
    }

    [Fact]
    public async Task Bulk_edit_changes_site_state_and_account_together()
    {
        var service = await LoadedAsync();
        var site = _sites.Add();
        var a = await AddAsync(service, Cam("10.0.0.1"), "a");
        var b = await AddAsync(service, Cam("10.0.0.2"), "b");

        var result = await service.UpdateCamerasAsync(
            [a, b], new CameraPatch(new CameraSiteChange(site), false, new CameraAccountChange("cms", SecretChange.Set("chung"))), Manager, default);

        Assert.True(result.Succeeded);
        Assert.All([a, b], id => Assert.Equal(
            (site, false, "cms", "enc:chung", 2L),
            (service.State.Cameras[id].Settings.SiteId, service.State.Cameras[id].Settings.Enabled, service.State.Cameras[id].Settings.Username,
                service.State.Cameras[id].ProtectedPassword, service.State.Cameras[id].Revision)));
        Assert.DoesNotContain("chung", _audited[^1].Entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bulk_account_change_needs_a_password_and_skips_vms_channels()
    {
        var service = await LoadedAsync();
        var vms = await AddAsync(service, RtspUrlsTests.Vms(await AddServerAsync(service), Guid.NewGuid()));
        var direct = await AddAsync(service, Cam("10.0.0.1"), "mk");

        var result = await service.UpdateCamerasAsync(
            [vms, direct], new CameraPatch(Account: new CameraAccountChange("cms", SecretChange.Keep)), Manager, default);

        Assert.Equal([(0, CameraIssue.AccountNotApplicable), (1, CameraIssue.PasswordRequired)], result.Problems.Select(p => (p.Position, p.Problem.Issue)));
        Assert.Equal("enc:mk", service.State.Cameras[direct].ProtectedPassword);
    }

    [Fact]
    public async Task Unknown_site_is_rejected_but_an_unloaded_site_list_is_left_to_the_database()
    {
        var service = await LoadedAsync();
        var draft = Cam("10.0.0.1") with { SiteId = Guid.NewGuid() };

        Assert.Equal(CameraIssue.SiteNotFound, Only(await service.SaveCameraAsync(null, 0, draft, SecretChange.Keep, Manager, default)));
        _sites.Loaded = false;
        Assert.True((await service.SaveCameraAsync(null, 0, draft, SecretChange.Keep, Manager, default)).Succeeded);
        Assert.True(service.State.IsSiteInUse(draft.SiteId!.Value));
    }

    [Fact]
    public async Task Vms_server_needs_a_password_and_keeps_it_only_for_the_same_endpoint()
    {
        var service = await LoadedAsync();
        Assert.Equal(
            CameraIssue.PasswordRequired, Only(await service.SaveVmsServerAsync(null, 0, CameraRulesTests.Server("10.1.1.1"), SecretChange.Keep, Manager, default)));
        var id = await AddServerAsync(service);

        Assert.True((await service.SaveVmsServerAsync(id, 1, CameraRulesTests.Server("10.1.1.1", "Đổi tên"), SecretChange.Keep, Manager, default)).Succeeded);
        Assert.Equal(
            CameraIssue.PasswordReenterRequired, Only(await service.SaveVmsServerAsync(id, 2, CameraRulesTests.Server("10.1.1.2"), SecretChange.Keep, Manager, default)));
        Assert.Equal(
            CameraIssue.PasswordRequired, Only(await service.SaveVmsServerAsync(id, 2, CameraRulesTests.Server("10.1.1.1"), SecretChange.Clear, Manager, default)));
        Assert.Equal(
            CameraIssue.VmsServerDuplicate,
            Only(await service.SaveVmsServerAsync(null, 0, CameraRulesTests.Server("10.1.1.1"), SecretChange.Set("x"), Manager, default)));
    }

    [Fact]
    public async Task Vms_server_in_use_cannot_be_deleted_and_a_deleted_one_blocks_restore_until_added_again()
    {
        var service = await LoadedAsync();
        var server = await AddServerAsync(service);
        var camera = await AddAsync(service, RtspUrlsTests.Vms(server, Guid.NewGuid()));

        Assert.Equal(CameraIssue.VmsServerNotEmpty, Only(await service.DeleteVmsServerAsync(server, Manager, default)));
        await service.DeleteCamerasAsync([camera], Manager, default);
        Assert.True((await service.DeleteVmsServerAsync(server, Manager, default)).Succeeded);
        Assert.Null(service.State.Servers[server].ProtectedPassword);
        Assert.Equal(CameraIssue.VmsServerNotFound, Only(await service.RestoreCamerasAsync([camera], Manager, default)));

        var revived = await service.SaveVmsServerAsync(null, 0, CameraRulesTests.Server("10.1.1.1"), SecretChange.Set("mới"), Manager, default);
        Assert.Equal([server], revived.Ids);
        Assert.True((await service.RestoreCamerasAsync([camera], Manager, default)).Succeeded);
    }

    [Fact]
    public async Task Vms_credential_is_never_given_an_empty_or_misdirected_password()
    {
        var service = await LoadedAsync();
        var id = await AddServerAsync(service);
        var saved = CameraRulesTests.Server("10.1.1.1");
        CameraIssue? Issue((VmsProCredential? Credential, CameraProblem? Problem) result)
        {
            Assert.Null(result.Credential);
            return result.Problem?.Issue;
        }

        Assert.Equal(new VmsProCredential("10.1.1.1", 10243, "cms", "vms"), service.GetVmsCredential(id).Credential);
        Assert.Equal(CameraIssue.VmsServerNotFound, Issue(service.GetVmsCredential(Guid.NewGuid())));
        Assert.Equal("vms", service.ResolveVmsCredential(id, saved with { Name = "đổi tên" }, SecretChange.Keep).Credential?.Password);
        Assert.Equal("mới", service.ResolveVmsCredential(null, CameraRulesTests.Server("10.9.9.9"), SecretChange.Set("mới")).Credential?.Password);
        // Sửa địa chỉ rồi bấm Kiểm tra: mật khẩu cũ không được gửi tới máy khác
        Assert.Equal(CameraIssue.PasswordReenterRequired, Issue(service.ResolveVmsCredential(id, CameraRulesTests.Server("10.9.9.9"), SecretChange.Keep)));
        Assert.Equal(CameraIssue.PasswordRequired, Issue(service.ResolveVmsCredential(null, saved, SecretChange.Keep)));
        Assert.Equal(CameraIssue.HostLoopback, Issue(service.ResolveVmsCredential(null, CameraRulesTests.Server("localhost"), SecretChange.Set("x"))));

        _store.Current = CameraCatalogState.Create([], [service.State.Servers[id] with { ProtectedPassword = "hỏng" }]);
        await service.ReloadAsync(default);
        Assert.Equal(CameraIssue.PasswordReenterRequired, Issue(service.GetVmsCredential(id)));
        Assert.DoesNotContain("vms", new VmsProCredential("h", 1, "u", "vms").ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Store_conflict_reloads_and_returns_the_problem()
    {
        var service = await LoadedAsync();
        _store.NextProblem = new CameraProblem(CameraIssue.DuplicateStream, CameraField.Host);
        var loads = _store.Loads;

        Assert.Equal(CameraIssue.DuplicateStream, Only(await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)));

        Assert.Equal(loads + 1, _store.Loads);
        Assert.Empty(service.State.Cameras);
        Assert.Empty(_audited);
    }

    [Fact]
    public async Task Store_failure_leaves_memory_unchanged_and_the_next_write_reloads_first()
    {
        var service = await LoadedAsync();
        _store.NextFailure = new TimeoutException("mất kết nối lúc commit");
        await Assert.ThrowsAsync<TimeoutException>(() => service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default));
        Assert.Empty(service.State.Cameras);
        var loads = _store.Loads;

        // Lần trước thật ra đã lưu (chỉ mất phản hồi): lần ghi sau đọc lại nên thấy trùng, không thêm bản thứ hai
        _store.Current = CameraCatalogState.Create([new CameraRow(Guid.NewGuid(), 1, CameraRules.Normalize(Cam("10.0.0.1")), null, false)], []);
        Assert.Equal(CameraIssue.DuplicateStream, Only(await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)));
        Assert.Equal(loads + 1, _store.Loads);
    }

    [Fact]
    public async Task Failed_reload_after_a_conflict_is_reported_and_retried_before_the_next_write()
    {
        var warnings = new List<string>();
        var service = new CameraCatalogService(_store, _secrets, _sites, warning: (context, _) => warnings.Add(context));
        await service.ReloadAsync(default);
        _store.NextProblem = new CameraProblem(CameraIssue.ModifiedElsewhere);
        _store.LoadFailure = new TimeoutException();

        Assert.Equal(CameraIssue.ModifiedElsewhere, Only(await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)));
        Assert.Single(warnings);
        await Assert.ThrowsAsync<TimeoutException>(() => service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default));
        _store.LoadFailure = null;
        Assert.True((await service.SaveCameraAsync(null, 0, Cam("10.0.0.1"), SecretChange.Keep, Manager, default)).Succeeded);
    }

    [Fact]
    public void Change_set_refuses_hard_removal()
    {
        var row = new CameraRow(Guid.NewGuid(), 1, Cam("10.0.0.1"), null, false);

        Assert.Throws<InvalidOperationException>(() => CameraChangeSet.Diff(CameraCatalogState.Create([row], []), CameraCatalogState.Empty));
    }

    private static CameraActor Actor(string login, string permission) =>
        new(login, PermissionSet.FromRoles([new RoleGrant("Vai trò", false, [permission])]));

    private static CameraDraft Cam(string host) => RtspUrlsTests.Vendor(CameraType.Hikvision, host, 554, 1);

    private static CameraIssue Only(CameraWriteResult result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem.Issue;
    }

    private CameraCatalogService NewService() =>
        new(_store, _secrets, _sites, audited: (login, entry) => _audited.Add((login, entry)));

    private async Task<CameraCatalogService> LoadedAsync()
    {
        var service = NewService();
        await service.ReloadAsync(default);
        return service;
    }

    private static async Task<Guid> AddAsync(CameraCatalogService service, CameraDraft draft, string? password = null)
    {
        var result = await service.SaveCameraAsync(
            null, 0, draft, password is null ? SecretChange.Keep : SecretChange.Set(password), Manager, default);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private static async Task<Guid> AddServerAsync(CameraCatalogService service)
    {
        var result = await service.SaveVmsServerAsync(null, 0, CameraRulesTests.Server("10.1.1.1"), SecretChange.Set("vms"), Manager, default);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private sealed class FakeCameraStore : ICameraStore
    {
        public CameraCatalogState Current { get; set; } = CameraCatalogState.Empty;

        public List<(CameraChangeSet Changes, IReadOnlyList<CameraAuditEntry> Audit)> Saved { get; } = [];

        public int Loads { get; private set; }

        public CameraProblem? NextProblem { get; set; }

        public Exception? NextFailure { get; set; }

        public Exception? LoadFailure { get; set; }

        public string Name => "fake";

        public Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken)
        {
            Loads++;
            return LoadFailure is null ? Task.FromResult(Current) : Task.FromException<CameraCatalogState>(LoadFailure);
        }

        public Task<CameraProblem?> SaveAsync(
            CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken)
        {
            if (NextFailure is { } failure)
            {
                NextFailure = null;
                return Task.FromException<CameraProblem?>(failure);
            }

            if (NextProblem is { } problem)
            {
                NextProblem = null;
                return Task.FromResult<CameraProblem?>(problem);
            }

            Saved.Add((changes, audit));
            var cameras = Current.Cameras.SetItems(changes.CamerasAdded.Concat(changes.CamerasChanged.Select(c => c.New)).Select(c => KeyValuePair.Create(c.Id, c)));
            var servers = Current.Servers.SetItems(changes.ServersAdded.Concat(changes.ServersChanged.Select(s => s.New)).Select(s => KeyValuePair.Create(s.Id, s)));
            Current = new CameraCatalogState(cameras, servers);
            return Task.FromResult<CameraProblem?>(null);
        }
    }

    private sealed class FakeSecrets : ISecretProtector
    {
        public bool Broken { get; set; }

        public string Protect(string plainText) => "enc:" + plainText;

        public bool TryUnprotect(string protectedText, out string plainText)
        {
            plainText = !Broken && protectedText.StartsWith("enc:", StringComparison.Ordinal) ? protectedText[4..] : string.Empty;
            return plainText.Length > 0;
        }
    }

    private sealed class FakeSites : ISiteDirectory
    {
        private readonly HashSet<Guid> _known = [];

        public bool Loaded { get; set; } = true;

        public Guid Add()
        {
            var id = Guid.NewGuid();
            _known.Add(id);
            return id;
        }

        public bool? Exists(Guid siteId) => Loaded ? _known.Contains(siteId) : null;
    }
}
