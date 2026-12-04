using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Media;

/// <summary>Trạng thái sống của camera. Trả ngay từ bộ nhớ.</summary>
internal interface ICameraStatusSource
{
    long Version { get; }

    IReadOnlyDictionary<Guid, CameraStatus> Statuses { get; }

    /// <summary>Bật theo dõi ở nền.</summary>
    void Start();
}

/// <summary>Ghi nhật ký thao tác không đi qua danh mục (đổi cổng, khởi động lại VMS Core).</summary>
internal delegate Task CameraAuditWriter(string actorLogin, CameraAuditEntry entry, CancellationToken cancellationToken);

/// <summary>
/// Nối <see cref="ICameraCatalog"/> của giao diện với lõi camera (CAM-05). Không chứa luật: luật ở <see cref="CameraCatalogService"/>, VMS Pro ở
/// <see cref="IVmsProApi"/>, camera trực tiếp ở <see cref="IDirectCameraRuntime"/> (null = dữ liệu mẫu, không chạy VMS Core).
/// </summary>
internal sealed class CameraCatalog : ICameraCatalog, IAsyncDisposable
{
    internal static readonly TimeSpan ChannelCacheTime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan FirstLoadRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxLoadRetry = TimeSpan.FromSeconds(60);

    private readonly CameraCatalogService _service;
    private readonly IVmsProApi _vms;
    private readonly IDirectCameraRuntime? _runtime;
    private readonly ICameraStatusSource? _statuses;
    private readonly CameraAuditWriter _writeAudit;
    private readonly IUiErrorReporter _errors;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stopping = new();
    private readonly ConcurrentDictionary<Guid, CachedChannels> _channels = new();
    private Task? _loading;

    /// <param name="sourceName">Tên CSDL; null = dữ liệu mẫu.</param>
    public CameraCatalog(
        CameraCatalogService service,
        IVmsProApi vms,
        IDirectCameraRuntime? runtime,
        ICameraStatusSource? statuses,
        string? sourceName,
        CameraAuditWriter writeAudit,
        IUiErrorReporter errors,
        TimeProvider? time = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _vms = vms ?? throw new ArgumentNullException(nameof(vms));
        _runtime = runtime;
        _statuses = statuses;
        SourceName = sourceName;
        _writeAudit = writeAudit ?? throw new ArgumentNullException(nameof(writeAudit));
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
        _time = time ?? TimeProvider.System;
    }

    public string? SourceName { get; }

    public bool IsLoaded => _service.IsLoaded;

    public long ConfigurationVersion => _service.Version;

    public long LiveVersion => _statuses?.Version ?? 0;

    /// <summary>Site còn camera (kể cả đã xoá mềm) ⇒ không xoá được. Đọc ảnh chụp, không lấy khoá — gọi được trong khoá của danh mục thiết bị.</summary>
    internal bool IsSiteInUse(Guid siteId) => _service.State.IsSiteInUse(siteId);

    /// <summary>Toàn bộ danh mục (kể cả bản mã mật khẩu) — công cụ dev LocalSeed chép dữ liệu mẫu sang CSDL.</summary>
    internal CameraCatalogState State => _service.State;

    /// <summary>Nạp danh mục ở nền (lỗi ⇒ ghi log, thử lại giãn dần 5 s → 60 s), bật phần chạy camera trực tiếp và theo dõi trạng thái.</summary>
    public void Start()
    {
        if (_loading is not null)
        {
            return;
        }

        _loading = Task.Run(() => LoadLoopAsync(_stopping.Token));
        _runtime?.Start();
        _statuses?.Start();
    }

    public async ValueTask DisposeAsync()
    {
        if (_stopping.IsCancellationRequested)
        {
            return;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        if (_loading is not null)
        {
            await _loading.ConfigureAwait(false);
        }

        // Ngừng theo dõi trước: nó còn gọi VMS Pro và đọc VMS Core
        if (_statuses is IAsyncDisposable statuses)
        {
            await statuses.DisposeAsync().ConfigureAwait(false);
        }

        if (_runtime is not null)
        {
            await _runtime.DisposeAsync().ConfigureAwait(false);
        }

        if (_vms is IAsyncDisposable vms)
        {
            await vms.DisposeAsync().ConfigureAwait(false);
        }
    }

    // ───────────── Đọc

    public IReadOnlyList<Camera> GetCameras() => [.. _service.State.Cameras.Values.Select(c => c.ToCamera())];

    public IReadOnlyList<VmsServer> GetVmsServers() =>
        [.. _service.State.Servers.Values.Where(s => !s.Deleted).Select(s => s.ToServer())
            .OrderBy(s => s.Settings.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Id)];

    public IReadOnlyDictionary<Guid, CameraStatus> GetStatuses() =>
        _statuses?.Statuses ?? (IReadOnlyDictionary<Guid, CameraStatus>)new Dictionary<Guid, CameraStatus>();

    public VmsCoreView GetCore()
    {
        var enabled = _service.State.Cameras.Values.Count(c => !c.Deleted && c.Settings.Enabled && CameraRules.IsDirect(c.Settings.Type));
        if (_runtime is null)
        {
            return new VmsCoreView(false, VmsCoreStatus.Stopped, 0, null, enabled, 0, 0);
        }

        var config = _runtime.Config;
        var streams = _runtime.Streams;
        var failed = streams.Cameras.Values.Count(c => c.Phase is DirectStreamPhase.Failed or DirectStreamPhase.PasswordUnreadable);
        var status = _runtime.Core;
        return new VmsCoreView(true, status, config.RtspPort, config.Error, enabled, failed,
            status.State == VmsCoreState.Running ? streams.Streams.Values.Count(s => s.HasVideo) : 0);
    }

    /// <summary>
    /// Vai trò Media ở Tổng quan (CAM-07). Chưa có camera đang bật ⇒ Tắt; chưa đọc được danh mục ⇒ Chưa rõ; VMS Core cần mà không chạy được ⇒ Lỗi; có camera mất kết nối hoặc chưa rõ
    /// vì sự cố ⇒ Cảnh báo. Chưa rõ tạm thời (vừa khởi động, đang đăng ký) không tính là sự cố.
    /// </summary>
    internal HealthState GetHealth()
    {
        if (!_service.IsLoaded)
        {
            return HealthState.Unknown;
        }

        var enabled = _service.State.Cameras.Values.Where(c => !c.Deleted && c.Settings.Enabled).ToList();
        if (enabled.Count == 0)
        {
            return HealthState.Off;
        }

        if (_runtime?.Core.State == VmsCoreState.Failed && enabled.Any(c => CameraRules.IsDirect(c.Settings.Type)))
        {
            return HealthState.Error;
        }

        var statuses = GetStatuses();
        var current = enabled.Select(c => statuses.TryGetValue(c.Id, out var status) ? status : CameraStatus.NotChecked).ToList();
        if (current.Any(s => s.State == CameraConnectionState.Disconnected || (s.State == CameraConnectionState.Unknown && !IsTransient(s.Reason))))
        {
            return HealthState.Warning;
        }

        return current.Any(s => s.State == CameraConnectionState.Connected) ? HealthState.Ok
            : current.Any(s => s.State == CameraConnectionState.Unknown) ? HealthState.Unknown
            : HealthState.Off;   // mọi camera đều bị tắt bên VMS
    }

    private static bool IsTransient(CameraStatusReason reason) => reason is CameraStatusReason.NotChecked or CameraStatusReason.SampleData
        or CameraStatusReason.Registering or CameraStatusReason.VmsStarting;

    public string? GetViewUrl(Guid cameraId)
    {
        if (_runtime?.Core is not { State: VmsCoreState.Running } core
            || !_service.State.Cameras.TryGetValue(cameraId, out var camera)
            || camera.Deleted || !camera.Settings.Enabled || !CameraRules.IsDirect(camera.Settings.Type))
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"rtsp://{LocalAddress()}:{core.RtspPort}/{CoreStreamName.App}/{CoreStreamName.Of(cameraId)}");
    }

    // ───────────── Ghi

    public Task<CameraWriteResult> SaveCameraAsync(
        Guid? id, long expectedRevision, CameraDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken) =>
        _service.SaveCameraAsync(id, expectedRevision, draft, password, ToActor(actor), cancellationToken);

    public Task<CameraWriteResult> AddCamerasAsync(IReadOnlyList<CameraDraft> drafts, AdminUser actor, CancellationToken cancellationToken) =>
        _service.AddCamerasAsync(drafts, ToActor(actor), cancellationToken);

    public Task<CameraWriteResult> UpdateCamerasAsync(
        IReadOnlyList<Guid> ids, CameraPatch patch, AdminUser actor, CancellationToken cancellationToken) =>
        _service.UpdateCamerasAsync(ids, patch, ToActor(actor), cancellationToken);

    public Task<CameraWriteResult> DeleteCamerasAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        _service.DeleteCamerasAsync(ids, ToActor(actor), cancellationToken);

    public Task<CameraWriteResult> RestoreCamerasAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        _service.RestoreCamerasAsync(ids, ToActor(actor), cancellationToken);

    public CameraImportPlan PreviewImport(IReadOnlyList<CameraImportRow> rows) => _service.PlanImport(rows);

    public Task<CameraWriteResult> ApplyImportAsync(IReadOnlyList<CameraImportRow> rows, AdminUser actor, CancellationToken cancellationToken) =>
        _service.ImportCamerasAsync(rows, ToActor(actor), cancellationToken);

    public Task<CameraWriteResult> SaveVmsServerAsync(
        Guid? id, long expectedRevision, VmsServerDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken) =>
        _service.SaveVmsServerAsync(id, expectedRevision, draft, password, ToActor(actor), cancellationToken);

    public Task<CameraWriteResult> DeleteVmsServerAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) =>
        _service.DeleteVmsServerAsync(id, ToActor(actor), cancellationToken);

    // ───────────── VMS Pro

    public async Task<VmsChannelList> GetVmsChannelsAsync(Guid serverId, bool refresh, AdminUser actor, CancellationToken cancellationToken)
    {
        if (!CanManage(actor))
        {
            return new VmsChannelList([], Problem: new CameraProblem(CameraIssue.PermissionDenied));
        }

        if (!_service.State.Servers.TryGetValue(serverId, out var server) || server.Deleted)
        {
            return new VmsChannelList([], Problem: new CameraProblem(CameraIssue.VmsServerNotFound, CameraField.VmsServer));
        }

        // Máy chủ vừa sửa (địa chỉ, tài khoản) thì không dùng kết quả cũ
        if (refresh || !_channels.TryGetValue(serverId, out var cached) || cached.Revision != server.Revision
            || _time.GetUtcNow() - cached.At > ChannelCacheTime)
        {
            var (credential, problem) = _service.GetVmsCredential(serverId);
            if (credential is null)
            {
                return new VmsChannelList([], Problem: problem);
            }

            try
            {
                var channels = await _vms.GetChannelsAsync(credential, userInitiated: true, cancellationToken).ConfigureAwait(false);
                cached = new CachedChannels(server.Revision, _time.GetUtcNow(), channels);
                _channels[serverId] = cached;
            }
            catch (VmsProException ex)
            {
                _errors.Report($"Lấy danh sách camera từ VMS Pro {server.Settings.Name}", ex);
                return new VmsChannelList([], VmsProErrors.ToReason(ex.Error));
            }
        }

        return new VmsChannelList(VmsChannelPlanner.Plan(_service.State, serverId, cached.Channels));
    }

    public async Task<VmsServerTestResult> TestVmsServerAsync(
        Guid? id, VmsServerDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken)
    {
        if (!CanManage(actor))
        {
            return new VmsServerTestResult(0, Problem: new CameraProblem(CameraIssue.PermissionDenied));
        }

        var (credential, problem) = _service.ResolveVmsCredential(id, draft, password);
        if (credential is null)
        {
            return new VmsServerTestResult(0, Problem: problem);
        }

        try
        {
            var channels = await _vms.GetChannelsAsync(credential, userInitiated: true, cancellationToken).ConfigureAwait(false);
            return new VmsServerTestResult(channels.Select(c => c.Id).Distinct().Count());
        }
        catch (VmsProException ex)
        {
            _errors.Report($"Kiểm tra máy chủ VMS Pro {credential.Host}", ex);
            return new VmsServerTestResult(0, VmsProErrors.ToReason(ex.Error));
        }
    }

    // ───────────── Kiểm tra camera

    public Task<CameraTestResult> TestCameraAsync(
        Guid? id, CameraDraft draft, SecretChange password, AdminUser actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!CanManage(actor))
        {
            return Task.FromResult(new CameraTestResult(ConnectionTestOutcome.Unknown, Problem: new CameraProblem(CameraIssue.PermissionDenied)));
        }

        var normalized = CameraRules.Normalize(draft);
        return normalized.Connection is VmsProConnection vms
            ? TestVmsChannelAsync(vms, cancellationToken)
            : TestDirectAsync(id, normalized, password, cancellationToken);
    }

    private async Task<CameraTestResult> TestVmsChannelAsync(VmsProConnection vms, CancellationToken cancellationToken)
    {
        if (vms.ChannelId == Guid.Empty)
        {
            return new CameraTestResult(ConnectionTestOutcome.Unknown, Problem: new CameraProblem(CameraIssue.VmsChannelRequired, CameraField.VmsChannel));
        }

        var (credential, problem) = _service.GetVmsCredential(vms.ServerId);
        if (credential is null)
        {
            return new CameraTestResult(ConnectionTestOutcome.Unknown, Problem: problem);
        }

        VmsProChannel? channel;
        try
        {
            var channels = await _vms.GetChannelsAsync(credential, userInitiated: true, cancellationToken).ConfigureAwait(false);
            channel = channels.FirstOrDefault(c => c.Id == vms.ChannelId);
        }
        catch (VmsProException ex)
        {
            _errors.Report($"Kiểm tra camera qua VMS Pro {credential.Host}", ex);
            return new CameraTestResult(ConnectionTestOutcome.Unknown, VmsProErrors.ToReason(ex.Error));
        }

        // Tắt bên VMS, vượt license, đang khởi động: không kết luận được camera có kết nối hay không
        return channel switch
        {
            null => new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.NotListedOnVms),
            { EnabledOnVms: false } => new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.VmsDisabled),
            { LicenseLimited: true } => new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.VmsLicenseLimited),
            { State: VmsChannelState.Connected or VmsChannelState.Recording } =>
                new CameraTestResult(ConnectionTestOutcome.Succeeded, Codec: channel.Codec),
            { State: VmsChannelState.Offline } => new CameraTestResult(ConnectionTestOutcome.Failed, CameraStatusReason.VmsOffline),
            _ => new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.VmsStarting),
        };
    }

    private async Task<CameraTestResult> TestDirectAsync(Guid? id, CameraDraft draft, SecretChange password, CancellationToken cancellationToken)
    {
        var (plain, problem) = _service.ResolveCameraPassword(id, draft, password);
        if (problem is not null)
        {
            return new CameraTestResult(ConnectionTestOutcome.Unknown, Problem: problem);
        }

        if (_runtime is null)
        {
            return new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.SampleData);
        }

        var result = await _runtime.TestAsync(draft, plain, cancellationToken).ConfigureAwait(false);
        return result.Outcome switch
        {
            DirectTestOutcome.Succeeded => new CameraTestResult(
                ConnectionTestOutcome.Succeeded, Codec: result.Stream?.Codec ?? string.Empty, Width: result.Stream?.Width ?? 0, Height: result.Stream?.Height ?? 0),
            DirectTestOutcome.Failed => new CameraTestResult(ConnectionTestOutcome.Failed, CameraStatus.ReasonOf(result.Failure)),
            DirectTestOutcome.CoreUnavailable => new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.CoreNotRunning, CoreFault: result.Fault),
            _ => new CameraTestResult(ConnectionTestOutcome.Unknown, CameraStatusReason.StreamTimeout),
        };
    }

    // ───────────── VMS Core

    public async Task<CameraWriteResult> SetCoreRtspPortAsync(int port, AdminUser actor, CancellationToken cancellationToken)
    {
        if (!CanManage(actor))
        {
            return CameraWriteResult.Failure(CameraIssue.PermissionDenied);
        }

        if (port is < 0 or > 65_535)
        {
            return CameraWriteResult.Failure(CameraIssue.PortInvalid, CameraField.Port);
        }

        if (_runtime is null)
        {
            return CameraWriteResult.Failure(CameraIssue.SourceUnavailable);
        }

        await Task.Run(() => _runtime.SaveRtspPort(port), cancellationToken).ConfigureAwait(false);
        var detail = port == 0 ? "Tự chọn cổng RTSP" : string.Create(CultureInfo.InvariantCulture, $"Cổng RTSP {port}");
        await WriteAuditAsync(actor, new CameraAuditEntry("vms_core_port_changed", "Đổi cổng VMS Core", detail)).ConfigureAwait(false);
        return CameraWriteResult.Success([]);
    }

    public async Task<CameraWriteResult> RestartCoreAsync(AdminUser actor, CancellationToken cancellationToken)
    {
        if (!CanManage(actor))
        {
            return CameraWriteResult.Failure(CameraIssue.PermissionDenied);
        }

        if (_runtime is null)
        {
            return CameraWriteResult.Failure(CameraIssue.SourceUnavailable);
        }

        _runtime.RestartCore();
        await WriteAuditAsync(actor, new CameraAuditEntry("vms_core_restarted", "Khởi động lại VMS Core", string.Empty)).ConfigureAwait(false);
        return CameraWriteResult.Success([]);
    }

    /// <summary>Việc đã làm xong rồi mới ghi nhật ký: ghi hỏng thì báo lỗi ra log, không coi là thao tác hỏng.</summary>
    private async Task WriteAuditAsync(AdminUser actor, CameraAuditEntry entry)
    {
        try
        {
            await _writeAudit(actor.Login, entry, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _errors.Report($"Ghi nhật ký \"{entry.Text}\" ({actor.Login})", ex);
        }
    }

    private async Task LoadLoopAsync(CancellationToken cancellationToken)
    {
        var delay = FirstLoadRetry;
        string? lastError = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _service.ReloadAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Chỉ báo khi lỗi đổi — không ghi cùng một lỗi mỗi lần thử lại
                if (ex.Message != lastError)
                {
                    lastError = ex.Message;
                    _errors.Report($"Đọc danh mục camera từ {_service.StoreName} (sẽ thử lại)", ex);
                }
            }

            try
            {
                await Task.Delay(delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1000)), _time, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxLoadRetry.TotalSeconds));
        }
    }

    private static bool CanManage(AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.HasPermission(Permissions.CamerasManage);
    }

    private static CameraActor ToActor(AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return new CameraActor(actor.Login, actor.Permissions);
    }

    /// <summary>Địa chỉ LAN của máy này (card có cổng ra mạng); không tìm được thì dùng tên máy.</summary>
    private static string LocalAddress()
    {
        try
        {
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                var properties = card.GetIPProperties();
                if (properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
                    && properties.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork) is { } address)
                {
                    return address.Address.ToString();
                }
            }
        }
        catch (NetworkInformationException)
        {
            // Không đọc được card mạng: dùng tên máy
        }

        return Environment.MachineName;
    }

    private sealed record CachedChannels(long Revision, DateTimeOffset At, IReadOnlyList<VmsProChannel> Channels);
}
