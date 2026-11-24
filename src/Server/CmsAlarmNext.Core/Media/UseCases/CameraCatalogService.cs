using System.Globalization;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;

namespace CmsAlarmNext.Core.Media.UseCases;

/// <summary>Người thao tác. Quyền kiểm lại ở đây, không chỉ dựa vào giao diện / API.</summary>
public sealed record CameraActor(string Login, PermissionSet Permissions);

/// <summary>
/// Danh mục camera và máy chủ VMS Pro (kế hoạch camera mục 4), dùng chung cho CSDL và chế độ mẫu — khác nhau chỉ ở <see cref="ICameraStore"/>.
/// Ghi: một thao tác một lúc → áp luật trên trạng thái bất biến → lưu phần khác biệt kèm nhật ký → lưu xong mới công bố. Lỗi nghiệp vụ khi lưu (nơi khác đã
/// sửa, trùng…) ⇒ đọc lại rồi trả lỗi. Lỗi hạ tầng ⇒ ném ra, bộ nhớ giữ nguyên, lần ghi sau đọc lại trước (không biết lần trước đã lưu hay chưa).
/// Đọc trả ngay từ bộ nhớ.
/// </summary>
public sealed partial class CameraCatalogService
{
    private readonly ICameraStore _store;
    private readonly ISecretProtector _secrets;
    private readonly ISiteDirectory _sites;
    private readonly Action<string, CameraAuditEntry>? _audited;
    private readonly Action<string, Exception>? _warning;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private CameraCatalogState _state = CameraCatalogState.Empty;
    private int _loaded;
    private bool _needsReload;
    private long _version = 1;

    /// <param name="audited">Gọi sau khi đã lưu (tên đăng nhập, dòng nhật ký) — để hiện lên trang Nhật ký thao tác.</param>
    /// <param name="warning">Lỗi không chặn (đọc lại sau xung đột không được) — nơi cài đặt ghi log.</param>
    public CameraCatalogService(
        ICameraStore store,
        ISecretProtector secrets,
        ISiteDirectory sites,
        Action<string, CameraAuditEntry>? audited = null,
        Action<string, Exception>? warning = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _audited = audited;
        _warning = warning;
    }

    public string StoreName => _store.Name;

    /// <summary>Trạng thái đã công bố (bất biến).</summary>
    public CameraCatalogState State => Volatile.Read(ref _state);

    /// <summary>Tăng mỗi lần <see cref="State"/> đổi.</summary>
    public long Version => Interlocked.Read(ref _version);

    public bool IsLoaded => Volatile.Read(ref _loaded) == 1;

    /// <summary>Đọc lại toàn bộ từ nơi lưu (chờ thao tác ghi đang chạy). Lỗi ném ra cho nơi gọi.</summary>
    public async Task ReloadAsync(CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Đọc mật khẩu từ bản mã (chỉ lúc gọi VMS Pro / đăng ký VMS Core / trả hook — không giữ lại).</summary>
    public SecretValue ReadSecret(string? protectedPassword)
    {
        if (string.IsNullOrEmpty(protectedPassword))
        {
            return new SecretValue(SecretState.None, string.Empty);
        }

        return _secrets.TryUnprotect(protectedPassword, out var plain)
            ? new SecretValue(SecretState.Available, plain)
            : new SecretValue(SecretState.Undecryptable, string.Empty);
    }

    /// <summary>Thông tin đăng nhập của máy chủ VMS đã lưu; không dùng được ⇒ lỗi (không bao giờ trả mật khẩu trống).</summary>
    public (VmsProCredential? Credential, CameraProblem? Problem) GetVmsCredential(Guid serverId) =>
        State.Servers.TryGetValue(serverId, out var row) && !row.Deleted
            ? Credential(row.Settings, row.ProtectedPassword)
            : (null, new CameraProblem(CameraIssue.VmsServerNotFound, CameraField.VmsServer));

    /// <summary>
    /// Thông tin đăng nhập cho cấu hình máy chủ <b>chưa lưu</b> (nút Kiểm tra): mật khẩu đã lưu chỉ dùng khi địa chỉ, cổng, tài khoản không đổi.
    /// </summary>
    public (VmsProCredential? Credential, CameraProblem? Problem) ResolveVmsCredential(Guid? serverId, VmsServerDraft draft, SecretChange password)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(password);
        var normalized = CameraRules.Normalize(draft);
        if (CameraRules.Validate(normalized) is [var problem, ..])
        {
            return (null, problem);
        }

        if (password is SetSecret set)
        {
            return (new VmsProCredential(normalized.Host, normalized.ApiPort, normalized.Username, set.Password), null);
        }

        if (password is ClearSecret || serverId is not { } id || !State.Servers.TryGetValue(id, out var row) || row.ProtectedPassword is null)
        {
            return (null, new CameraProblem(CameraIssue.PasswordRequired, CameraField.Password));
        }

        return CameraRules.CanKeepPassword(row.Settings, normalized)
            ? Credential(normalized, row.ProtectedPassword)
            : (null, new CameraProblem(CameraIssue.PasswordReenterRequired, CameraField.Password));
    }

    /// <summary>
    /// Mật khẩu để kiểm tra một camera trực tiếp <b>chưa lưu</b>: mật khẩu đã lưu chỉ dùng khi máy, cổng, tài khoản không đổi. Mật khẩu null và không có lỗi = camera
    /// không dùng mật khẩu.
    /// </summary>
    public (string? Password, CameraProblem? Problem) ResolveCameraPassword(Guid? cameraId, CameraDraft draft, SecretChange password)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(password);
        var normalized = CameraRules.Normalize(draft);
        if (!CameraRules.IsDirect(normalized.Type))
        {
            return (null, new CameraProblem(CameraIssue.AccountNotApplicable, CameraField.Username));
        }

        // Tên, ghi chú không cần cho việc kiểm tra kết nối
        if (CameraRules.Validate(normalized).FirstOrDefault(p => p.Field is not (CameraField.Name or CameraField.Note)) is { } problem)
        {
            return (null, problem);
        }

        var row = cameraId is { } id && State.Cameras.TryGetValue(id, out var existing) ? existing : null;
        if (password is ClearSecret || (password is KeepSecret && row?.ProtectedPassword is null))
        {
            return (null, null);
        }

        if (normalized.Username.Length == 0)
        {
            return (null, new CameraProblem(CameraIssue.UsernameRequired, CameraField.Username));
        }

        if (password is SetSecret set)
        {
            return (set.Password, null);
        }

        var secret = CameraRules.CanKeepPassword(row!.Settings, normalized) ? ReadSecret(row.ProtectedPassword) : default;
        return secret.State == SecretState.Available
            ? (secret.Value, null)
            : (null, new CameraProblem(CameraIssue.PasswordReenterRequired, CameraField.Password));
    }

    private (VmsProCredential? Credential, CameraProblem? Problem) Credential(VmsServerDraft server, string? protectedPassword)
    {
        var secret = ReadSecret(protectedPassword);
        return secret.State == SecretState.Available
            ? (new VmsProCredential(server.Host, server.ApiPort, server.Username, secret.Value), null)
            : (null, new CameraProblem(
                secret.State == SecretState.None ? CameraIssue.PasswordRequired : CameraIssue.PasswordReenterRequired, CameraField.Password));
    }

    // ───────────── Camera

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa. Thêm lại kênh VMS Pro đã xoá mềm ⇒ khôi phục camera cũ (giữ id).</summary>
    public Task<CameraWriteResult> SaveCameraAsync(
        Guid? id, long expectedRevision, CameraDraft draft, SecretChange password, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(password);
        var normalized = CameraRules.Normalize(draft);
        return RunAsync(actor, state => id is { } existing
            ? UpdateCamera(state, existing, expectedRevision, normalized, password)
            : CreateCameras(state, [(normalized, password)], "camera_created", "Thêm camera"), cancellationToken);
    }

    /// <summary>Thêm nhiều camera không kèm mật khẩu (kênh VMS Pro, nhập Excel). Một dòng lỗi ⇒ không thêm gì.</summary>
    public Task<CameraWriteResult> AddCamerasAsync(IReadOnlyList<CameraDraft> drafts, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        var items = drafts.Select(d => (CameraRules.Normalize(d), SecretChange.Keep)).ToList();
        return RunAsync(actor, state => CreateCameras(state, items, "cameras_created", "Thêm nhiều camera"), cancellationToken);
    }

    public Task<CameraWriteResult> UpdateCamerasAsync(
        IReadOnlyList<Guid> ids, CameraPatch patch, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(patch);
        return RunAsync(actor, state => PatchCameras(state, ids, patch), cancellationToken);
    }

    /// <summary>Xoá mềm: ẩn, giữ lịch sử, khôi phục được.</summary>
    public Task<CameraWriteResult> DeleteCamerasAsync(IReadOnlyList<Guid> ids, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => DeleteCameras(state, ids), cancellationToken);
    }

    /// <summary>Khôi phục; lỗi nếu luồng nay đã có camera khác dùng, hoặc máy chủ VMS của camera đã xoá.</summary>
    public Task<CameraWriteResult> RestoreCamerasAsync(IReadOnlyList<Guid> ids, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => RestoreCameras(state, ids), cancellationToken);
    }

    // ───────────── Máy chủ VMS Pro

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa. Thêm lại máy chủ đã xoá cùng địa chỉ ⇒ dùng lại bản ghi cũ (kênh đã xoá khôi phục được).</summary>
    public Task<CameraWriteResult> SaveVmsServerAsync(
        Guid? id, long expectedRevision, VmsServerDraft draft, SecretChange password, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(password);
        var normalized = CameraRules.Normalize(draft);
        return RunAsync(actor, state => SaveServer(state, id, expectedRevision, normalized, password), cancellationToken);
    }

    /// <summary>Xoá máy chủ (xoá mềm, bỏ mật khẩu). Còn camera chưa xoá ⇒ <see cref="CameraIssue.VmsServerNotEmpty"/>.</summary>
    public Task<CameraWriteResult> DeleteVmsServerAsync(Guid id, CameraActor actor, CancellationToken cancellationToken) =>
        RunAsync(actor, state => DeleteServer(state, id), cancellationToken);

    // ───────────── Luật (hàm thuần trên trạng thái)

    private Applied CreateCameras(
        CameraCatalogState state, IReadOnlyList<(CameraDraft Draft, SecretChange Password)> items, string code, string text)
    {
        var problems = new List<(int, CameraProblem)>();
        var active = ActiveIdentities(state);
        var deletedVms = DeletedVmsCameras(state);
        var inBatch = new HashSet<string>(StringComparer.Ordinal);
        var cameras = state.Cameras.ToBuilder();
        var ids = new List<Guid>();
        for (var i = 0; i < items.Count; i++)
        {
            var (draft, password) = items[i];
            var found = Check(state, draft, password, hasPassword: false);
            if (found.Count > 0)
            {
                problems.AddRange(found.Select(p => (i, p)));
                continue;
            }

            var identity = RtspUrls.StreamIdentity(draft);
            if (active.ContainsKey(identity))
            {
                problems.Add((i, new CameraProblem(CameraIssue.DuplicateStream, StreamField(draft))));
            }
            else if (!inBatch.Add(identity))
            {
                problems.Add((i, new CameraProblem(CameraIssue.DuplicateInBatch, StreamField(draft))));
            }
            else
            {
                var row = NewOrRevived(deletedVms, draft, Protect(draft, password, null));
                cameras[row.Id] = row;
                ids.Add(row.Id);
            }
        }

        return problems.Count > 0
            ? Applied.Failed(problems)
            : new Applied(state with { Cameras = cameras.ToImmutable() }, ids,
                [new CameraAuditEntry(code, text, Summary(state, items.Select(x => x.Draft)))], []);
    }

    /// <summary>Kênh VMS Pro đã xoá mềm, theo luồng — thêm lại thì khôi phục camera cũ (giữ id, lịch sử).</summary>
    private static Dictionary<string, CameraRow> DeletedVmsCameras(CameraCatalogState state) =>
        state.Cameras.Values.Where(c => c.Deleted && c.Settings.Type == CameraType.VmsPro)
            .GroupBy(c => RtspUrls.StreamIdentity(c.Settings)).ToDictionary(g => g.Key, g => g.First());

    private static CameraRow NewOrRevived(Dictionary<string, CameraRow> deletedVms, CameraDraft draft, string? protectedPassword) =>
        deletedVms.TryGetValue(RtspUrls.StreamIdentity(draft), out var old)
            ? old with { Revision = old.Revision + 1, Settings = draft, Deleted = false }
            : new CameraRow(Guid.NewGuid(), 1, draft, protectedPassword, false);

    private Applied UpdateCamera(CameraCatalogState state, Guid id, long expectedRevision, CameraDraft draft, SecretChange password)
    {
        if (!state.Cameras.TryGetValue(id, out var row) || row.Deleted)
        {
            return Applied.Failed(CameraIssue.NotFound);
        }

        if (row.Revision != expectedRevision)
        {
            return Applied.Failed(CameraIssue.ModifiedElsewhere);
        }

        var keeps = password is KeepSecret && row.ProtectedPassword is not null && CameraRules.IsDirect(draft.Type);
        var problems = Check(state, draft, password, hasPassword: keeps).ToList();
        if (keeps && problems.Count == 0 && !CameraRules.CanKeepPassword(row.Settings, draft))
        {
            problems.Add(new CameraProblem(CameraIssue.PasswordReenterRequired, CameraField.Password));
        }

        if (ActiveIdentities(state).TryGetValue(RtspIdentityOrEmpty(draft, problems), out var other) && other != id)
        {
            problems.Add(new CameraProblem(CameraIssue.DuplicateStream, StreamField(draft)));
        }

        if (problems.Count > 0)
        {
            return Applied.Failed([.. problems.Select(p => (0, p))]);
        }

        var updated = row with { Settings = draft, ProtectedPassword = Protect(draft, password, row.ProtectedPassword) };
        if (updated != row)
        {
            updated = updated with { Revision = row.Revision + 1 };
        }

        var detail = Summary(state, [draft]) + (password is KeepSecret || !CameraRules.IsDirect(draft.Type) ? string.Empty : " · đổi mật khẩu");
        return new Applied(state with { Cameras = state.Cameras.SetItem(id, updated) }, [id],
            [new CameraAuditEntry("camera_updated", "Sửa camera", detail)], []);
    }

    private Applied PatchCameras(CameraCatalogState state, IReadOnlyList<Guid> ids, CameraPatch patch)
    {
        var problems = new List<(int, CameraProblem)>();
        var cameras = state.Cameras.ToBuilder();
        var touched = new List<CameraDraft>();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!state.Cameras.TryGetValue(ids[i], out var row) || row.Deleted)
            {
                problems.Add((i, new CameraProblem(CameraIssue.NotFound)));
                continue;
            }

            var settings = row.Settings;
            var secret = row.ProtectedPassword;
            if (patch.Site is { } site)
            {
                settings = settings with { SiteId = site.SiteId };
            }

            if (patch.Enabled is { } enabled)
            {
                settings = settings with { Enabled = enabled };
            }

            if (patch.Account is { } account)
            {
                if (!CameraRules.IsDirect(settings.Type))
                {
                    problems.Add((i, new CameraProblem(CameraIssue.AccountNotApplicable, CameraField.Username)));
                    continue;
                }

                if (account.Password is KeepSecret)
                {
                    // Đổi tài khoản hàng loạt luôn kèm mật khẩu: giữ mật khẩu cũ cho tài khoản mới không bao giờ đúng
                    problems.Add((i, new CameraProblem(CameraIssue.PasswordRequired, CameraField.Password)));
                    continue;
                }

                settings = CameraRules.Normalize(settings with { Username = account.Username });
                var found = Check(state, settings, account.Password, hasPassword: false);
                if (found.Count > 0)
                {
                    problems.AddRange(found.Select(p => (i, p)));
                    continue;
                }

                secret = Protect(settings, account.Password, null);
            }

            if (SiteProblem(settings) is { } siteProblem)
            {
                problems.Add((i, siteProblem));
                continue;
            }

            var updated = row with { Settings = settings, ProtectedPassword = secret };
            if (updated != row)
            {
                cameras[row.Id] = updated with { Revision = row.Revision + 1 };
                touched.Add(settings);
            }
        }

        return problems.Count > 0
            ? Applied.Failed(problems)
            : new Applied(state with { Cameras = cameras.ToImmutable() }, [.. ids],
                [new CameraAuditEntry("cameras_updated", "Sửa hàng loạt camera", Summary(state, touched) + PatchDetail(patch))], []);
    }

    private static Applied DeleteCameras(CameraCatalogState state, IReadOnlyList<Guid> ids)
    {
        var problems = new List<(int, CameraProblem)>();
        var cameras = state.Cameras.ToBuilder();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!state.Cameras.TryGetValue(ids[i], out var row) || row.Deleted)
            {
                problems.Add((i, new CameraProblem(CameraIssue.NotFound)));
                continue;
            }

            cameras[row.Id] = row with { Deleted = true, Revision = row.Revision + 1 };
        }

        return problems.Count > 0
            ? Applied.Failed(problems)
            : new Applied(state with { Cameras = cameras.ToImmutable() }, [.. ids],
                [new CameraAuditEntry("cameras_deleted", "Xoá camera", Summary(state, ids.Select(id => state.Cameras[id].Settings)))], []);
    }

    private Applied RestoreCameras(CameraCatalogState state, IReadOnlyList<Guid> ids)
    {
        var problems = new List<(int, CameraProblem)>();
        var active = ActiveIdentities(state);
        var inBatch = new HashSet<string>(StringComparer.Ordinal);
        var cameras = state.Cameras.ToBuilder();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!state.Cameras.TryGetValue(ids[i], out var row) || !row.Deleted)
            {
                problems.Add((i, new CameraProblem(CameraIssue.NotFound)));
                continue;
            }

            var identity = RtspUrls.StreamIdentity(row.Settings);
            if (ServerProblem(state, row.Settings) is { } serverProblem)
            {
                problems.Add((i, serverProblem));
            }
            else if (SiteProblem(row.Settings) is { } siteProblem)
            {
                problems.Add((i, siteProblem));
            }
            else if (active.ContainsKey(identity) || !inBatch.Add(identity))
            {
                problems.Add((i, new CameraProblem(CameraIssue.DuplicateStream, StreamField(row.Settings))));
            }
            else
            {
                cameras[row.Id] = row with { Deleted = false, Revision = row.Revision + 1 };
            }
        }

        return problems.Count > 0
            ? Applied.Failed(problems)
            : new Applied(state with { Cameras = cameras.ToImmutable() }, [.. ids],
                [new CameraAuditEntry("cameras_restored", "Khôi phục camera", Summary(state, ids.Select(id => state.Cameras[id].Settings)))], []);
    }

    private Applied SaveServer(CameraCatalogState state, Guid? id, long expectedRevision, VmsServerDraft draft, SecretChange password)
    {
        VmsServerRow? row = null;
        if (id is { } existing)
        {
            if (!state.Servers.TryGetValue(existing, out row) || row.Deleted)
            {
                return Applied.Failed(CameraIssue.VmsServerNotFound);
            }

            if (row.Revision != expectedRevision)
            {
                return Applied.Failed(CameraIssue.ModifiedElsewhere);
            }
        }

        var problems = CameraRules.Validate(draft).ToList();
        if (state.Servers.Values.Any(s => !s.Deleted && s.Id != row?.Id && CameraRules.SameEndpoint(s.Settings, draft)))
        {
            problems.Add(new CameraProblem(CameraIssue.VmsServerDuplicate, CameraField.Host));
        }

        if (password is ClearSecret || (password is KeepSecret && row?.ProtectedPassword is null))
        {
            problems.Add(new CameraProblem(CameraIssue.PasswordRequired, CameraField.Password));
        }
        else if (password is KeepSecret && !CameraRules.CanKeepPassword(row!.Settings, draft))
        {
            problems.Add(new CameraProblem(CameraIssue.PasswordReenterRequired, CameraField.Password));
        }
        else if (IsTooLong(password))
        {
            problems.Add(new CameraProblem(CameraIssue.TextTooLong, CameraField.Password));
        }

        if (problems.Count > 0)
        {
            return Applied.Failed([.. problems.Select(p => (0, p))]);
        }

        var secret = password is SetSecret set ? _secrets.Protect(set.Password) : row?.ProtectedPassword;
        var detail = string.Create(CultureInfo.InvariantCulture, $"{draft.Name} ({draft.Host}:{draft.ApiPort}, {draft.Username})")
            + (password is SetSecret && id is not null ? " · đổi mật khẩu" : string.Empty);
        if (row is null)
        {
            var revived = state.Servers.Values.FirstOrDefault(s => s.Deleted && CameraRules.SameEndpoint(s.Settings, draft));
            var added = revived is null
                ? new VmsServerRow(Guid.NewGuid(), 1, draft, secret, false)
                : revived with { Revision = revived.Revision + 1, Settings = draft, ProtectedPassword = secret, Deleted = false };
            return new Applied(state with { Servers = state.Servers.SetItem(added.Id, added) }, [added.Id],
                [new CameraAuditEntry("vms_server_created", "Thêm máy chủ VMS Pro", detail)], []);
        }

        var updated = row with { Settings = draft, ProtectedPassword = secret };
        if (updated != row)
        {
            updated = updated with { Revision = row.Revision + 1 };
        }

        return new Applied(state with { Servers = state.Servers.SetItem(row.Id, updated) }, [row.Id],
            [new CameraAuditEntry("vms_server_updated", "Sửa máy chủ VMS Pro", detail)], []);
    }

    private static Applied DeleteServer(CameraCatalogState state, Guid id)
    {
        if (!state.Servers.TryGetValue(id, out var row) || row.Deleted)
        {
            return Applied.Failed(CameraIssue.VmsServerNotFound);
        }

        if (state.CountCamerasOf(id) > 0)
        {
            return Applied.Failed(CameraIssue.VmsServerNotEmpty);
        }

        var deleted = row with { Deleted = true, ProtectedPassword = null, Revision = row.Revision + 1 };
        return new Applied(state with { Servers = state.Servers.SetItem(id, deleted) }, [id],
            [new CameraAuditEntry("vms_server_deleted", "Xoá máy chủ VMS Pro", row.Settings.Name)], []);
    }

    /// <summary>Luật chung khi thêm / sửa. <paramref name="hasPassword"/>: sau khi lưu vẫn còn mật khẩu cũ.</summary>
    private List<CameraProblem> Check(CameraCatalogState state, CameraDraft draft, SecretChange password, bool hasPassword)
    {
        var problems = CameraRules.Validate(draft).ToList();
        if (ServerProblem(state, draft) is { } serverProblem && !problems.Any(p => p.Field == CameraField.VmsServer))
        {
            problems.Add(serverProblem);
        }

        if (SiteProblem(draft) is { } siteProblem)
        {
            problems.Add(siteProblem);
        }

        if (CameraRules.IsDirect(draft.Type))
        {
            if (draft.Username.Length == 0 && (hasPassword || password is SetSecret))
            {
                problems.Add(new CameraProblem(CameraIssue.UsernameRequired, CameraField.Username));
            }

            if (IsTooLong(password))
            {
                problems.Add(new CameraProblem(CameraIssue.TextTooLong, CameraField.Password));
            }
        }

        return problems;
    }

    private static bool IsTooLong(SecretChange password) => password is SetSecret { Password.Length: > CameraDraft.MaxPasswordLength };

    private static CameraProblem? ServerProblem(CameraCatalogState state, CameraDraft draft) =>
        draft.Connection is VmsProConnection vms && (!state.Servers.TryGetValue(vms.ServerId, out var server) || server.Deleted)
            ? new CameraProblem(CameraIssue.VmsServerNotFound, CameraField.VmsServer)
            : null;

    private CameraProblem? SiteProblem(CameraDraft draft) =>
        draft.SiteId is { } siteId && _sites.Exists(siteId) == false ? new CameraProblem(CameraIssue.SiteNotFound, CameraField.Site) : null;

    private string? Protect(CameraDraft draft, SecretChange password, string? current)
    {
        if (!CameraRules.IsDirect(draft.Type))
        {
            return null;
        }

        return password switch
        {
            SetSecret set => _secrets.Protect(set.Password),
            ClearSecret => null,
            _ => current,
        };
    }

    private static Dictionary<string, Guid> ActiveIdentities(CameraCatalogState state)
    {
        var identities = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var camera in state.Cameras.Values.Where(c => !c.Deleted))
        {
            identities.TryAdd(RtspUrls.StreamIdentity(camera.Settings), camera.Id);
        }

        return identities;
    }

    // Nháp sai loại / link chưa dựng được luồng — đã có lỗi riêng, không xét trùng
    private static string RtspIdentityOrEmpty(CameraDraft draft, List<CameraProblem> problems) =>
        problems.Count > 0 ? string.Empty : RtspUrls.StreamIdentity(draft);

    private static CameraField StreamField(CameraDraft draft) => draft.Connection switch
    {
        VmsProConnection => CameraField.VmsChannel,
        CustomRtspConnection => CameraField.MainUrl,
        _ => CameraField.Host,
    };

    /// <summary>Chữ cho nhật ký: tối đa 5 tên + số còn lại. Link tự nhập không ghi (có thể dài), hãng ghi địa chỉ + kênh.</summary>
    private static string Summary(CameraCatalogState state, IEnumerable<CameraDraft> drafts)
    {
        var list = drafts.ToList();
        var names = list.Take(5).Select(d => d.Connection switch
        {
            VendorConnection v => string.Create(CultureInfo.InvariantCulture, $"{d.Name} ({d.Type} {v.Host}:{v.RtspPort} kênh {v.Channel})"),
            VmsProConnection vms => $"{d.Name} (VMS Pro {(state.Servers.TryGetValue(vms.ServerId, out var s) ? s.Settings.Name : "?")})",
            _ => $"{d.Name} (RTSP)",
        });
        return string.Join(", ", names) + (list.Count > 5 ? string.Create(CultureInfo.InvariantCulture, $" và {list.Count - 5} camera khác") : string.Empty);
    }

    private static string PatchDetail(CameraPatch patch)
    {
        var parts = new List<string>();
        if (patch.Site is not null)
        {
            parts.Add("đổi site");
        }

        if (patch.Enabled is { } enabled)
        {
            parts.Add(enabled ? "bật" : "tắt");
        }

        if (patch.Account is not null)
        {
            parts.Add("đổi tài khoản / mật khẩu");
        }

        return parts.Count == 0 ? string.Empty : " · " + string.Join(", ", parts);
    }

    // ───────────── Ghi

    private async Task<CameraWriteResult> RunAsync(CameraActor actor, Func<CameraCatalogState, Applied> apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        // Fail-closed: kiểm lại quyền ở nơi ghi, không chỉ dựa vào giao diện
        if (!actor.Permissions.Has(Permissions.CamerasManage))
        {
            return CameraWriteResult.Failure(CameraIssue.PermissionDenied);
        }

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsLoaded)
            {
                // Không ghi dựa trên danh mục rỗng (bỏ sót luồng trùng)
                return CameraWriteResult.Failure(CameraIssue.SourceUnavailable);
            }

            if (_needsReload)
            {
                await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
            }

            var before = State;
            var applied = apply(before);
            if (applied.Problems.Count > 0)
            {
                return CameraWriteResult.Failure(applied.Problems);
            }

            var changes = CameraChangeSet.Diff(before, applied.Next);
            if (changes.IsEmpty)
            {
                return CameraWriteResult.Success(applied.Ids);
            }

            CameraProblem? problem;
            try
            {
                problem = await _store.SaveAsync(changes, actor.Login, applied.Audit, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Mất kết nối / hết giờ lúc commit: không biết đã lưu hay chưa ⇒ đọc lại trước lần ghi sau
                _needsReload = true;
                throw;
            }

            if (problem is not null)
            {
                await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);
                return CameraWriteResult.Failure([(0, problem)]);
            }

            Publish(applied.Next);
            foreach (var entry in applied.Audit)
            {
                _audited?.Invoke(actor.Login, entry);
            }

            return CameraWriteResult.Success(applied.Ids);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task ReloadUnlockedAsync(CancellationToken cancellationToken)
    {
        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        _needsReload = false;
        Publish(state);
        Volatile.Write(ref _loaded, 1);
    }

    private async Task ReloadAfterConflictAsync(CancellationToken cancellationToken)
    {
        _needsReload = true;
        try
        {
            await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Giữ bộ nhớ cũ; _needsReload còn bật nên lần ghi sau đọc lại trước
            _warning?.Invoke("Đọc lại danh mục camera sau xung đột", ex);
        }
    }

    private void Publish(CameraCatalogState state)
    {
        Volatile.Write(ref _state, state);
        Interlocked.Increment(ref _version);
    }

    private sealed record Applied(
        CameraCatalogState Next,
        IReadOnlyList<Guid> Ids,
        IReadOnlyList<CameraAuditEntry> Audit,
        IReadOnlyList<(int Position, CameraProblem Problem)> Problems)
    {
        public static Applied Failed(IReadOnlyList<(int Position, CameraProblem Problem)> problems) =>
            new(CameraCatalogState.Empty, [], [], problems);

        public static Applied Failed(CameraIssue issue) => Failed([(0, new CameraProblem(issue))]);
    }
}
