using CmsAlarmNext.Server.DeviceGateway;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Danh mục thiết bị (GD-02), luật chạy trong bộ nhớ, không mở socket tới thiết bị. Hai chế độ:
/// <list type="bullet">
/// <item><b>Mẫu</b> (không có nơi lưu): dữ liệu mẫu, tự đổi trạng thái giả (kênh DI đổi, thiết bị mất / có lại kết nối) để xem trang "sống".</item>
/// <item><b>CSDL</b> (DB-02, có <see cref="IDeviceStore"/>): nạp từ CSDL nền; mỗi thao tác ghi áp luật trên bản sao → lưu nguyên khối (kèm nhật ký) →
/// <b>chỉ công bố trạng thái mới sau khi CSDL đã commit</b>. Lỗi CSDL ⇒ bộ nhớ giữ nguyên. Đọc vẫn trả ngay từ bộ nhớ. Không mô phỏng;
/// trạng thái sống lấy từ Device Gateway (<see cref="LiveStore"/>, DG-02) — không có thì "chưa rõ".</item>
/// </list>
/// Luật ở đây (địa chỉ trùng, nhập nguyên khối khớp theo địa chỉ…) chưa phải đặc tả lõi — chủ dự án chốt DB-02 dùng chung luật này;
/// luật thật viết trong UseCase có test theo bảng kịch bản (kế hoạch mục 11, G1-A3).
/// </summary>
internal sealed class DemoDeviceCatalog : IDeviceCatalog, IDisposable
{
    // Mã hành động nhật ký lưu CSDL (ổn định) theo chữ hiện trên trang Nhật ký thao tác
    private static readonly Dictionary<string, string> AuditCodes = new(StringComparer.Ordinal)
    {
        ["Thêm site"] = "site_created",
        ["Sửa site"] = "site_updated",
        ["Xoá site"] = "site_deleted",
        ["Sửa site Local"] = "local_site_updated",
        ["Thêm thiết bị"] = "device_created",
        ["Sửa thiết bị"] = "device_updated",
        ["Thêm hàng loạt"] = "devices_created",
        ["Sửa hàng loạt"] = "devices_updated",
        ["Xoá thiết bị"] = "devices_deleted",
        ["Khôi phục thiết bị"] = "devices_restored",
        ["Sửa kênh"] = "channels_updated",
        ["Thêm kênh"] = "channels_created",
        ["Xoá kênh"] = "channels_deleted",
        [RuleDeletedText] = "rule_deleted_with_channel",
        [RuleOutputRemovedText] = "rule_output_removed",
        ["Nhập Excel thiết bị"] = "devices_imported",
    };

    private const string RuleDeletedText = "Xoá luật theo kênh";
    private const string RuleOutputRemovedText = "Gỡ output khỏi luật";
    internal const int DefaultDeviceCount = 120;
    internal const int MinPollMs = 100;
    internal const int MaxPollMs = 60_000;

    private static readonly DeviceProfile Adam6060 = new("ADAM-6060", "ADAM-6060", "ADAM60XX", 502, 6, 6);
    private static readonly string[] SiteNames = ["Kho Hà Nội", "CN Đà Nẵng", "CN Hồ Chí Minh", "Chi nhánh 2"];
    private static readonly string[] SitePrefixes = ["HN", "DN", "HCM", "CN2"];
    private static readonly string[] AreaNames = ["Kho chính", "Văn phòng", "Bãi xe", "Kho phụ"];
    private static readonly string[] InputNames = ["Cửa chính", "Cửa phụ", "Hồng ngoại 1", "Hồng ngoại 2", "Nút khẩn", "Chống phá"];
    private static readonly string[] OutputNames = ["Còi", "Đèn chớp", "Khoá cửa", "DO3", "DO4", "DO5"];

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly DemoAuditFeed _audit;
    private readonly Random _random = new(20261121);
    private readonly List<DeviceRecord> _devices = [];
    private readonly Dictionary<Guid, ChannelRecord[]> _channels = [];
    private readonly List<DeviceSite> _sites = [];
    private DeviceSite _local = DeviceSite.DefaultLocal;

    // Thiết bị mất kết nối giả lập → số nhịp còn lại tới khi có lại
    private readonly Dictionary<Guid, int> _reconnectIn = [];
    private readonly ITimer? _timer;
    private DeviceRecord[]? _deviceSnapshot;
    private ChannelRecord[]? _channelSnapshot;
    private DeviceSite[]? _siteSnapshot;
    private long _configurationVersion = 1;
    private long _liveVersion = 1;

    // Trạng thái sống từ Device Gateway (DG-02, chế độ CSDL): phủ lên bản ghi khi chụp danh sách
    private DeviceLiveStore? _live;
    private long _liveSeen = -1;
    private IReadOnlyDictionary<Guid, DeviceLiveSnapshot> _liveCapture = new Dictionary<Guid, DeviceLiveSnapshot>();

    // Chế độ CSDL (DB-02)
    private readonly IDeviceStore? _store;
    private readonly IUiErrorReporter? _errors;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly CancellationTokenSource _stopping = new();
    private List<DeviceAuditEntry>? _pendingAudit;
    private int _loaded;

    public DemoDeviceCatalog(TimeProvider time, DemoAuditFeed audit, int deviceCount = DefaultDeviceCount, bool simulate = true)
    {
        _time = time;
        _audit = audit;
        Seed(deviceCount);
        if (simulate)
        {
            _timer = time.CreateTimer(_ => SimulateTick(), null, TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(1.5));
        }
    }

    /// <summary>
    /// Chế độ CSDL (DB-02): danh mục rỗng cho tới khi nạp xong (<see cref="StartLoading"/> / <see cref="ReloadAsync"/>); trước đó mọi thao tác ghi
    /// bị từ chối (<see cref="DeviceIssue.SourceUnavailable"/>) — không ghi dựa trên danh mục rỗng (bỏ sót địa chỉ trùng).
    /// </summary>
    public DemoDeviceCatalog(TimeProvider time, DemoAuditFeed audit, IDeviceStore store, IUiErrorReporter errors)
    {
        _time = time;
        _audit = audit;
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
    }

    public IReadOnlyList<DeviceProfile> Profiles { get; } = [Adam6060];

    public long ConfigurationVersion => Interlocked.Read(ref _configurationVersion);

    public long LiveVersion => Interlocked.Read(ref _liveVersion) + (Volatile.Read(ref _live)?.Version ?? 0);

    /// <summary>
    /// Trạng thái sống do Device Gateway đẩy về (DG-02). Có ⇒ <see cref="GetDevices"/> / <see cref="GetChannels"/> / <see cref="GetSummary"/> phủ trạng thái
    /// kết nối và giá trị kênh thật lên thiết bị đang bật. null ⇒ giữ như cũ (mẫu: giả lập; CSDL: chưa rõ).
    /// </summary>
    internal DeviceLiveStore? LiveStore
    {
        get => Volatile.Read(ref _live);
        set
        {
            lock (_gate)
            {
                Volatile.Write(ref _live, value);
                _liveSeen = -1;
                _deviceSnapshot = null;
                _channelSnapshot = null;
            }
        }
    }

    /// <summary>Tên nơi lưu (tên CSDL); null = dữ liệu mẫu.</summary>
    public string? StoreName => _store?.Name;

    /// <summary>
    /// Site còn thứ khác tham chiếu (camera — CAM-02) ⇒ không xoá được. Gọi trong khoá của danh mục này nên nơi cài đặt phải trả ngay từ ảnh chụp,
    /// không lấy khoá / không gọi ngược lại danh mục thiết bị. null = không có.
    /// </summary>
    internal Func<Guid, bool>? SiteInUseElsewhere { get; set; }

    /// <summary>Luật cảnh báo dùng kênh (LCB-03): xoá kênh thì luật của kênh mất theo. null = không có danh mục luật.</summary>
    internal IDeviceRuleUsage? RuleUsage { get; set; }

    /// <summary>Bản đồ dùng kênh (MAP-06): số mục ở hộp xoá; xoá kênh thì mục bản đồ mất theo. null = không có danh mục bản đồ (số mục chưa rõ).</summary>
    internal IDeviceMapUsage? MapUsage { get; set; }

    /// <summary>
    /// Site vừa bị xoá hẳn (đã lưu xong, đã nhả khoá) — trạng thái ARM của site mất theo (GD-05b). Không được ném lỗi. null = không có trạng thái ARM.
    /// </summary>
    internal Func<Guid, Task>? SiteDeleted { get; set; }

    /// <summary>Đã nạp danh mục từ CSDL (chế độ mẫu: luôn true).</summary>
    public bool IsLoaded => _store is null || Volatile.Read(ref _loaded) == 1;

    public void Dispose()
    {
        _timer?.Dispose();
        // Dừng vòng nạp nền. Không Dispose _writeGate / _stopping: thao tác ghi hoặc vòng nạp có thể còn dở lúc thoát (SemaphoreSlim chưa
        // cấp WaitHandle thì không giữ tài nguyên hệ điều hành)
        _stopping.Cancel();
    }

    // ───────────── Ghi: mẫu = đổi bộ nhớ ngay; CSDL = lưu nguyên khối rồi mới công bố

    public Task<DeviceWriteResult> CreateSiteAsync(string name, string description, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => CreateSiteInMemory(name, description, actor), cancellationToken);

    public Task<DeviceWriteResult> UpdateSiteAsync(Guid id, long expectedRevision, string name, string description, AdminUser actor,
        CancellationToken cancellationToken) =>
        WriteAsync(actor, () => UpdateSiteInMemory(id, expectedRevision, name, description, actor), cancellationToken);

    public Task<DeviceWriteResult> UpdateLocalSiteAsync(long expectedRevision, string name, string description, AdminUser actor,
        CancellationToken cancellationToken) =>
        WriteAsync(actor, () => UpdateLocalInMemory(expectedRevision, name, description, actor), cancellationToken);

    public async Task<DeviceWriteResult> DeleteSiteAsync(Guid id, AdminUser actor, CancellationToken cancellationToken)
    {
        var result = await WriteAsync(actor, () => DeleteSiteInMemory(id, actor), cancellationToken).ConfigureAwait(false);
        if (result.Succeeded && SiteDeleted is { } deleted)
        {
            // Không theo cancellationToken: site đã xoá rồi
            await deleted(id).ConfigureAwait(false);
        }

        return result;
    }

    public Task<DeviceWriteResult> SaveAsync(Guid? id, long expectedRevision, DeviceDraft draft, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => SaveInMemory(id, expectedRevision, draft, actor), cancellationToken);

    public Task<DeviceWriteResult> CreateManyAsync(IReadOnlyList<DeviceDraft> drafts, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => CreateManyInMemory(drafts, actor), cancellationToken);

    public Task<DeviceWriteResult> UpdateManyAsync(IReadOnlyList<Guid> ids, DevicePatch patch, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => UpdateManyInMemory(ids, patch, actor), cancellationToken);

    public Task<DeviceWriteResult> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => DeleteInMemory(ids, actor), cancellationToken);

    public Task<DeviceWriteResult> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => RestoreInMemory(ids, actor), cancellationToken);

    public Task<DeviceWriteResult> UpdateChannelsAsync(IReadOnlyList<ChannelUpdate> updates, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => UpdateChannelsInMemory(updates, actor), cancellationToken);

    public Task<DeviceWriteResult> AddChannelsAsync(IReadOnlyList<ChannelDraft> channels, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => AddChannelsInMemory(channels, actor), cancellationToken);

    public Task<DeviceWriteResult> DeleteChannelsAsync(IReadOnlyList<ChannelKey> keys, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => DeleteChannelsInMemory(keys, actor), cancellationToken);

    public Task<DeviceWriteResult> ApplyImportAsync(DeviceImportSet set, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, () => ApplyImportInMemory(set, actor), cancellationToken);

    /// <summary>Bắt đầu nạp từ CSDL ở nền; lỗi (chưa cập nhật lược đồ, mất kết nối) ⇒ ghi log, thử lại có giãn cách (5 s → 60 s).</summary>
    public void StartLoading()
    {
        if (_store is null)
        {
            return;
        }

        _ = LoadLoopAsync(_stopping.Token);
    }

    /// <summary>Đọc lại toàn bộ từ CSDL (chờ thao tác ghi đang chạy xong). Lỗi ném ra cho nơi gọi.</summary>
    public async Task ReloadAsync(CancellationToken cancellationToken)
    {
        if (_store is null)
        {
            return;
        }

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

    private async Task ReloadUnlockedAsync(CancellationToken cancellationToken)
    {
        var state = await _store!.LoadAsync(cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            Replace(state);
            Volatile.Write(ref _loaded, 1);
            ConfigurationChanged();
        }
    }

    private async Task LoadLoopAsync(CancellationToken cancellationToken)
    {
        var delay = TimeSpan.FromSeconds(5);
        string? lastError = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await ReloadAsync(cancellationToken).ConfigureAwait(false);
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
                    _errors!.Report($"Đọc danh mục thiết bị từ CSDL {_store!.Name} (sẽ thử lại)", ex);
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

            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 60));
        }
    }

    private async Task<DeviceWriteResult> WriteAsync(AdminUser actor, Func<Task<DeviceWriteResult>> inMemory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var removed = new List<ChannelKey>();
        var result = _store is null
            ? ApplyInMemory(inMemory, removed)
            : await PersistAsync(actor, inMemory, removed, cancellationToken).ConfigureAwait(false);
        if (removed.Count > 0)
        {
            // Đã lưu xong và đã nhả khoá ghi. Không theo cancellationToken: kênh đã xoá rồi
            if (RuleUsage is { } rules)
            {
                await rules.OnChannelsDeletedAsync(removed).ConfigureAwait(false);
            }

            if (MapUsage is { } maps)
            {
                await maps.OnChannelsDeletedAsync(removed).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>Ghi chế độ mẫu: đổi bộ nhớ ngay. <paramref name="removed"/> nhận các kênh vừa mất.</summary>
    private DeviceWriteResult ApplyInMemory(Func<Task<DeviceWriteResult>> inMemory, List<ChannelKey> removed)
    {
        lock (_gate)
        {
            var before = RuleUsage is null && MapUsage is null ? [] : _channels.Values.SelectMany(c => c.Select(ChannelKey.Of)).ToList();

            // Bước trong bộ nhớ chạy đồng bộ (Task đã xong)
            var result = inMemory().GetAwaiter().GetResult();
            removed.AddRange(before.Where(k => FindChannel(k.DeviceId, k.Kind, k.Index) < 0));
            return result;
        }
    }

    /// <summary>
    /// Ghi chế độ CSDL: một thao tác ghi một lúc (<see cref="_writeGate"/>). Áp luật trên trạng thái hiện tại, chụp kết quả rồi trả bộ nhớ về như cũ
    /// (người đọc không thấy thay đổi chưa lưu) → lưu phần khác biệt + nhật ký trong một giao dịch → commit xong mới công bố. CSDL báo xung đột
    /// (nơi khác đã sửa, trùng…) ⇒ đọc lại toàn bộ từ CSDL để bộ nhớ khớp, trả lỗi. Lỗi hạ tầng ⇒ ném ra, bộ nhớ giữ nguyên.
    /// </summary>
    /// <param name="removed">Nhận các kênh đã xoá sau khi commit.</param>
    private async Task<DeviceWriteResult> PersistAsync(
        AdminUser actor, Func<Task<DeviceWriteResult>> inMemory, List<ChannelKey> removed, CancellationToken cancellationToken)
    {
        // Fail-closed: kiểm lại quyền ở nơi ghi, không chỉ dựa vào giao diện
        if (!actor.HasPermission(Core.Directory.Model.Permissions.DevicesManage))
        {
            return DeviceWriteResult.Failure([(0, new DeviceProblem(DeviceIssue.PermissionDenied))]);
        }

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsLoaded)
            {
                return DeviceWriteResult.Failure([(0, new DeviceProblem(DeviceIssue.SourceUnavailable))]);
            }

            DeviceCatalogState before;
            DeviceCatalogState after;
            DeviceWriteResult result;
            List<DeviceAuditEntry> audit = [];
            lock (_gate)
            {
                before = Capture();
                _pendingAudit = audit;
                try
                {
                    // Bước trong bộ nhớ chạy đồng bộ (Task đã xong)
                    result = inMemory().GetAwaiter().GetResult();
                }
                finally
                {
                    _pendingAudit = null;
                }

                if (!result.Succeeded)
                {
                    return result;
                }

                after = Capture();
                Replace(before);
            }

            var changes = DeviceChangeSet.Diff(before, after);
            if (!changes.IsEmpty)
            {
                var problem = await _store!.SaveAsync(changes, actor.Login, audit, cancellationToken).ConfigureAwait(false);
                if (problem is not null)
                {
                    await TryReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);
                    return DeviceWriteResult.Failure([(0, problem)]);
                }
            }

            lock (_gate)
            {
                Replace(after);
                ConfigurationChanged();
            }

            removed.AddRange(changes.ChannelsRemoved);
            foreach (var entry in audit)
            {
                _audit.Record(actor.Login, AuditSource.ServerConsole, entry.Text, entry.Detail);
            }

            return result;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task TryReloadAfterConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Đọc lại không được: giữ bộ nhớ cũ; lần ghi sau CSDL vẫn kiểm phiên bản nên không ghi đè sai
            _errors!.Report("Đọc lại danh mục thiết bị sau xung đột", ex);
        }
    }

    /// <summary>Ghi nhật ký thao tác: chế độ CSDL gom lại để lưu cùng giao dịch và chỉ hiện sau khi commit.</summary>
    private void Audit(AdminUser actor, string text, string detail)
    {
        if (_pendingAudit is { } pending)
        {
            pending.Add(new DeviceAuditEntry(AuditCodes.GetValueOrDefault(text, "devices_changed"), text, detail));
            return;
        }

        _audit.Record(actor.Login, AuditSource.ServerConsole, text, detail);
    }

    /// <summary>Chụp trạng thái (gọi trong khoá). Bản ghi bất biến nên chép danh sách là đủ.</summary>
    private DeviceCatalogState Capture() =>
        new([.. _sites], [.. _devices], [.. _devices.SelectMany(d => _channels[d.Id])], _local);

    /// <summary>Thay toàn bộ trạng thái (gọi trong khoá). Kênh của mỗi thiết bị xếp DI trước DO, theo số.</summary>
    private void Replace(DeviceCatalogState state)
    {
        var channelsByDevice = state.Channels.ToLookup(c => c.DeviceId);
        _sites.Clear();
        _sites.AddRange(state.Sites);
        _local = state.LocalSite;
        _devices.Clear();
        _devices.AddRange(state.Devices);
        _channels.Clear();
        foreach (var device in _devices)
        {
            _channels[device.Id] = Sorted(channelsByDevice[device.Id]);
        }

        _deviceSnapshot = null;
        _channelSnapshot = null;
        _siteSnapshot = null;
    }

    public IReadOnlyList<DeviceRecord> GetDevices()
    {
        lock (_gate)
        {
            RefreshLive();
            return _deviceSnapshot ??= [.. _devices.Select(WithLive)];
        }
    }

    public IReadOnlyList<ChannelRecord> GetChannels()
    {
        lock (_gate)
        {
            RefreshLive();
            return _channelSnapshot ??= [.. _devices.SelectMany(d => LiveOf(d) is { } live
                ? _channels[d.Id].Select(c => WithLive(c, live))
                : _channels[d.Id])];
        }
    }

    /// <summary>Trạng thái sống đổi kể từ lần chụp trước ⇒ chụp lại và bỏ bản chụp danh sách (gọi trong khoá).</summary>
    private void RefreshLive()
    {
        var live = Volatile.Read(ref _live);
        if (live is null)
        {
            return;
        }

        var version = live.Version;
        if (version == _liveSeen)
        {
            return;
        }

        // Kho trạng thái sống không bao giờ gọi ngược danh mục ⇒ lấy khoá của nó trong khoá này không gây kẹt
        _liveCapture = live.Capture();
        _liveSeen = version;
        _deviceSnapshot = null;
        _channelSnapshot = null;
    }

    /// <summary>Trạng thái sống của thiết bị đang bật, chưa xoá (gọi trong khoá). Thiết bị tắt / xoá giữ "Đã tắt"; chưa có sự kiện ⇒ chưa rõ.</summary>
    private DeviceLiveSnapshot? LiveOf(DeviceRecord device) =>
        _live is not null && !device.Deleted && device.Settings.Enabled && _liveCapture.TryGetValue(device.Id, out var live) ? live : null;

    private DeviceRecord WithLive(DeviceRecord device) =>
        LiveOf(device) is { } live ? device with { State = live.State, LastReadAt = live.LastReadAt } : device;

    private static ChannelRecord WithLive(ChannelRecord channel, DeviceLiveSnapshot live)
    {
        var (value, changedAt) = live.Channel(channel.Kind, channel.Index);
        return channel with { Value = value, ChangedAt = changedAt };
    }

    public IReadOnlyList<DeviceSite> GetSites()
    {
        lock (_gate)
        {
            return _siteSnapshot ??= [.. _sites.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
    }

    public DeviceSite LocalSite
    {
        get
        {
            lock (_gate)
            {
                return _local;
            }
        }
    }

    /// <summary>Đổi tên / mô tả site Local (GD-05g).</summary>
    private Task<DeviceWriteResult> UpdateLocalInMemory(long expectedRevision, string name, string description, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        name = name?.Trim() ?? string.Empty;
        description = description?.Trim() ?? string.Empty;
        lock (_gate)
        {
            if (_local.Revision != expectedRevision)
            {
                return Fail(0, DeviceIssue.ModifiedElsewhere);
            }

            if (ValidateSite(Guid.Empty, name, description) is { } problem)
            {
                return Task.FromResult(DeviceWriteResult.Failure([(0, problem)]));
            }

            var old = _local;
            _local = old with { Name = name, Description = description, Revision = old.Revision + 1 };
            Audit(actor, "Sửa site Local", old.Name == name ? name : $"{old.Name} → {name}");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success([Guid.Empty]));
        }
    }

    private Task<DeviceWriteResult> CreateSiteInMemory(string name, string description, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        name = name?.Trim() ?? string.Empty;
        description = description?.Trim() ?? string.Empty;
        lock (_gate)
        {
            if (ValidateSite(null, name, description) is { } problem)
            {
                return Task.FromResult(DeviceWriteResult.Failure([(0, problem)]));
            }

            var site = new DeviceSite(Guid.NewGuid(), name, description, 1);
            _sites.Add(site);
            Audit(actor, "Thêm site", name);
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success([site.Id]));
        }
    }

    private Task<DeviceWriteResult> UpdateSiteInMemory(Guid id, long expectedRevision, string name, string description, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        name = name?.Trim() ?? string.Empty;
        description = description?.Trim() ?? string.Empty;
        lock (_gate)
        {
            var index = _sites.FindIndex(s => s.Id == id);
            if (index < 0)
            {
                return Fail(0, DeviceIssue.SiteNotFound);
            }

            if (_sites[index].Revision != expectedRevision)
            {
                return Fail(0, DeviceIssue.ModifiedElsewhere);
            }

            if (ValidateSite(id, name, description) is { } problem)
            {
                return Task.FromResult(DeviceWriteResult.Failure([(0, problem)]));
            }

            var old = _sites[index];
            _sites[index] = old with { Name = name, Description = description, Revision = old.Revision + 1 };
            Audit(actor, "Sửa site", old.Name == name ? name : $"{old.Name} → {name}");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success([id]));
        }
    }

    private Task<DeviceWriteResult> DeleteSiteInMemory(Guid id, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        lock (_gate)
        {
            var index = _sites.FindIndex(s => s.Id == id);
            if (index < 0)
            {
                return Fail(0, DeviceIssue.SiteNotFound);
            }

            // Như khoá ngoại RESTRICT ở CSDL (DB-02, CAM-02): còn thiết bị / camera — kể cả đã xoá mềm (khôi phục được) — thì không xoá
            if (_devices.Any(d => d.Settings.SiteId == id) || SiteInUseElsewhere?.Invoke(id) == true)
            {
                return Fail(0, DeviceIssue.SiteNotEmpty);
            }

            var name = _sites[index].Name;
            _sites.RemoveAt(index);
            Audit(actor, "Xoá site", name);
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success([id]));
        }
    }

    /// <summary>
    /// Luật tên / mô tả site (gọi trong khoá). <paramref name="id"/> null = site mới; <see cref="Guid.Empty"/> = site Local (GD-05g).
    /// Site thường không được trùng tên hiện tại của Local và không được tên "Local"; Local không được trùng site nào (được mang tên "Local").
    /// </summary>
    private DeviceProblem? ValidateSite(Guid? id, string name, string description)
    {
        if (name.Length == 0)
        {
            return new DeviceProblem(DeviceIssue.SiteNameRequired);
        }

        if (name.Length > DeviceSite.MaxNameLength || description.Length > DeviceSite.MaxDescriptionLength)
        {
            return new DeviceProblem(DeviceIssue.SiteTextTooLong);
        }

        if (id != Guid.Empty)
        {
            if (DeviceSite.SameName(name, DeviceSite.ReservedLocalName))
            {
                return new DeviceProblem(DeviceIssue.SiteNameReserved);
            }

            if (DeviceSite.SameName(name, _local.Name))
            {
                return new DeviceProblem(DeviceIssue.SiteNameDuplicate);
            }
        }

        return _sites.Any(s => s.Id != id && DeviceSite.SameName(s.Name, name))
            ? new DeviceProblem(DeviceIssue.SiteNameDuplicate)
            : null;
    }

    /// <summary>Số liệu cho thẻ Thiết bị ở Tổng quan (không tính thiết bị đã xoá; "chưa rõ" không tính là mất kết nối).</summary>
    public DeviceSummary GetSummary()
    {
        lock (_gate)
        {
            // Theo bản đã phủ trạng thái sống (DG-02)
            var live = GetDevices().Where(d => !d.Deleted).ToList();
            return new DeviceSummary(
                live.Count,
                live.Count(d => d.State == DeviceConnectionState.Connected),
                live.Count(d => d.State == DeviceConnectionState.Disconnected),
                live.Count(d => d.State == DeviceConnectionState.Disabled));
        }
    }

    private Task<DeviceWriteResult> SaveInMemory(Guid? id, long expectedRevision, DeviceDraft draft, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(draft);
        draft = Normalize(draft);
        lock (_gate)
        {
            var index = id is null ? -1 : _devices.FindIndex(d => d.Id == id);
            if (id is not null && (index < 0 || _devices[index].Deleted))
            {
                return Fail(0, DeviceIssue.NotFound);
            }

            if (index >= 0 && _devices[index].Revision != expectedRevision)
            {
                return Fail(0, DeviceIssue.ModifiedElsewhere);
            }

            var others = _devices.Where(d => d.Id != id).ToList();
            var problems = Validate(draft, others);
            if (problems.Count > 0)
            {
                return Task.FromResult(DeviceWriteResult.Failure(problems.Select(p => (0, p)).ToList()));
            }

            Guid savedId;
            if (index < 0)
            {
                savedId = AddDevice(draft);
                Audit(actor, "Thêm thiết bị", Describe(draft));
            }
            else
            {
                var old = _devices[index];

                // Đổi hồ sơ: bỏ kênh nằm ngoài dải của hồ sơ mới, giữ kênh còn hợp lệ (không tự thêm kênh)
                var profile = Profile(draft.ProfileId);
                var dropped = old.Settings.ProfileId == draft.ProfileId
                    ? []
                    : _channels[old.Id].Where(c => !InRange(profile, c.Kind, c.Index)).Select(ChannelKey.Of).ToList();
                if (FindRules(dropped) is not { } rules)
                {
                    return Fail(0, DeviceIssue.RulesUnavailable);
                }

                _devices[index] = WithSettings(old, draft);
                if (dropped.Count > 0)
                {
                    _channels[old.Id] = [.. _channels[old.Id].Where(c => !dropped.Contains(ChannelKey.Of(c)))];
                }

                savedId = old.Id;
                Audit(actor, "Sửa thiết bị", Describe(draft));
                AuditLostRules(actor, rules);
            }

            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success([savedId]));
        }
    }

    private Task<DeviceWriteResult> CreateManyInMemory(IReadOnlyList<DeviceDraft> drafts, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(drafts);
        var normalized = drafts.Select(Normalize).ToList();
        lock (_gate)
        {
            var problems = ValidateBatch(normalized);
            if (problems.Count > 0 || normalized.Count == 0)
            {
                return Task.FromResult(DeviceWriteResult.Failure(problems));
            }

            var ids = normalized.Select(AddDevice).ToList();
            Audit(actor, "Thêm hàng loạt", $"{ids.Count} thiết bị: {Describe(normalized[0])} … {Describe(normalized[^1])}");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    public IReadOnlyList<(int Position, DeviceProblem Problem)> ValidateCreate(IReadOnlyList<DeviceDraft> drafts)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        var normalized = drafts.Select(Normalize).ToList();
        lock (_gate)
        {
            return ValidateBatch(normalized);
        }
    }

    /// <summary>Luật thêm một lô (dùng chung cho <see cref="CreateManyAsync"/> và <see cref="ValidateCreate"/>). Gọi trong khoá.</summary>
    private List<(int Position, DeviceProblem Problem)> ValidateBatch(List<DeviceDraft> normalized)
    {
        var problems = new List<(int, DeviceProblem)>();
        var pending = new List<DeviceRecord>(_devices);
        for (var i = 0; i < normalized.Count; i++)
        {
            var rowProblems = Validate(normalized[i], pending);
            problems.AddRange(rowProblems.Select(p => (i, p)));
            // Dòng sau phải kiểm trùng cả với các dòng trước trong cùng lô
            pending.Add(NewRecord(Guid.NewGuid(), normalized[i]));
        }

        return problems;
    }

    private Task<DeviceWriteResult> UpdateManyInMemory(IReadOnlyList<Guid> ids, DevicePatch patch, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(patch);
        if (patch.PollIntervalMs is { } poll && (poll < MinPollMs || poll > MaxPollMs))
        {
            return Fail(0, DeviceIssue.PollIntervalInvalid, DeviceField.PollInterval);
        }

        lock (_gate)
        {
            var indexes = IndexesOf(ids, out var missing);
            if (missing >= 0)
            {
                return Fail(missing, DeviceIssue.NotFound);
            }

            if (patch.Site?.SiteId is { } siteId && !SiteExists(siteId))
            {
                return Fail(0, DeviceIssue.SiteNotFound, DeviceField.Site);
            }

            foreach (var i in indexes)
            {
                var s = _devices[i].Settings;
                _devices[i] = WithSettings(_devices[i], s with
                {
                    SiteId = patch.Site is { } site ? site.SiteId : s.SiteId,
                    PollIntervalMs = patch.PollIntervalMs ?? s.PollIntervalMs,
                    Enabled = patch.Enabled ?? s.Enabled,
                });
            }

            Audit(actor, "Sửa hàng loạt", $"{indexes.Count} thiết bị");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    public DeleteImpact PreviewDelete(IReadOnlyList<Guid> ids)
    {
        lock (_gate)
        {
            var set = ids.ToHashSet();
            var targets = _devices.Where(d => set.Contains(d.Id) && !d.Deleted).ToList();
            // Thiết bị xoá mềm: luật và mục bản đồ giữ nguyên, chỉ báo số bị ảnh hưởng (chưa biết ⇒ null, không phải 0)
            List<Guid> targetIds = [.. targets.Select(d => d.Id)];
            var rules = RuleUsage is null ? 0 : RuleUsage.CountRules(targetIds);
            return new DeleteImpact(targets.Count, rules, MapUsage?.CountItemsOfDevices(targetIds));
        }
    }

    private Task<DeviceWriteResult> DeleteInMemory(IReadOnlyList<Guid> ids, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        lock (_gate)
        {
            var indexes = IndexesOf(ids, out var missing);
            if (missing >= 0)
            {
                return Fail(missing, DeviceIssue.NotFound);
            }

            foreach (var i in indexes)
            {
                _devices[i] = _devices[i] with { Deleted = true, Revision = _devices[i].Revision + 1, State = DeviceConnectionState.Disabled };
            }

            Audit(actor, "Xoá thiết bị", string.Join(", ", indexes.Select(i => Describe(_devices[i].Settings)).Take(20)));
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    private Task<DeviceWriteResult> RestoreInMemory(IReadOnlyList<Guid> ids, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        lock (_gate)
        {
            var set = ids.ToHashSet();
            var problems = new List<(int, DeviceProblem)>();
            var active = _devices.Where(d => !d.Deleted).ToList();
            for (var p = 0; p < ids.Count; p++)
            {
                var device = _devices.FirstOrDefault(d => d.Id == ids[p]);
                if (device is null || !device.Deleted)
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.NotFound)));
                    continue;
                }

                if (active.Any(d => SameAddress(d.Settings, device.Settings)))
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.AddressDuplicate, DeviceField.Host)));
                    continue;
                }

                active.Add(device);
            }

            if (problems.Count > 0)
            {
                return Task.FromResult(DeviceWriteResult.Failure(problems));
            }

            for (var i = 0; i < _devices.Count; i++)
            {
                if (set.Contains(_devices[i].Id))
                {
                    var d = _devices[i];
                    _devices[i] = d with
                    {
                        Deleted = false,
                        Revision = d.Revision + 1,
                        State = d.Settings.Enabled ? DeviceConnectionState.Unknown : DeviceConnectionState.Disabled,
                    };
                }
            }

            Audit(actor, "Khôi phục thiết bị", $"{ids.Count} thiết bị");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    private Task<DeviceWriteResult> UpdateChannelsInMemory(IReadOnlyList<ChannelUpdate> updates, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        lock (_gate)
        {
            var problems = new List<(int, DeviceProblem)>();
            for (var p = 0; p < updates.Count; p++)
            {
                var u = updates[p];
                var device = _devices.FirstOrDefault(d => d.Id == u.DeviceId);
                if (device is null || device.Deleted || FindChannel(u.DeviceId, u.Kind, u.Index) < 0)
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.ChannelNotFound)));
                }
                else if (u.Name is not null && u.Name.Trim().Length == 0)
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.NameRequired, DeviceField.Name)));
                }
            }

            if (problems.Count > 0)
            {
                return Task.FromResult(DeviceWriteResult.Failure(problems));
            }

            foreach (var u in updates)
            {
                var list = _channels[u.DeviceId];
                var i = FindChannel(u.DeviceId, u.Kind, u.Index);
                list[i] = list[i] with
                {
                    Name = u.Name?.Trim() ?? list[i].Name,
                    Contact = u.Contact ?? list[i].Contact,
                };
            }

            Audit(actor, "Sửa kênh", $"{updates.Count} kênh");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(updates.Select(u => u.DeviceId).Distinct().ToList()));
        }
    }

    private Task<DeviceWriteResult> AddChannelsInMemory(IReadOnlyList<ChannelDraft> channels, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(channels);
        lock (_gate)
        {
            var problems = new List<(int, DeviceProblem)>();
            var pending = new HashSet<(Guid, ChannelKind, int)>();
            for (var p = 0; p < channels.Count; p++)
            {
                var c = channels[p];
                var device = _devices.FirstOrDefault(d => d.Id == c.DeviceId);
                if (device is null || device.Deleted)
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.NotFound, DeviceField.Device)));
                }
                else if (!InRange(Profile(device.Settings.ProfileId), c.Kind, c.Index))
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.ChannelInvalid, DeviceField.ChannelIndex)));
                }
                else if (FindChannel(c.DeviceId, c.Kind, c.Index) >= 0 || !pending.Add((c.DeviceId, c.Kind, c.Index)))
                {
                    problems.Add((p, new DeviceProblem(DeviceIssue.ChannelDuplicate, DeviceField.ChannelIndex)));
                }
            }

            if (problems.Count > 0 || channels.Count == 0)
            {
                return Task.FromResult(DeviceWriteResult.Failure(problems));
            }

            foreach (var group in channels.GroupBy(c => c.DeviceId))
            {
                var added = group.Select(c => new ChannelRecord(c.DeviceId, c.Kind, c.Index,
                    c.Name.Trim().Length > 0 ? c.Name.Trim() : DefaultChannelName(c.Kind, c.Index), c.Contact, null, null));
                _channels[group.Key] = Sorted(_channels[group.Key].Concat(added));
            }

            Audit(actor, "Thêm kênh",
                string.Join(", ", channels.Take(20).Select(c => $"{NameOf(c.DeviceId)}/{DeviceWorkbook.KindText(c.Kind)}{c.Index}")));
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(channels.Select(c => c.DeviceId).Distinct().ToList()));
        }
    }

    public ChannelDeleteImpact PreviewDeleteChannels(IReadOnlyList<ChannelKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        lock (_gate)
        {
            var targets = keys
                .Select(k => FindChannel(k.DeviceId, k.Kind, k.Index) is var i and >= 0 ? _channels[k.DeviceId][i] : null)
                .OfType<ChannelRecord>()
                .Select(ChannelKey.Of)
                .ToList();
            var rules = FindRules(targets);
            return new ChannelDeleteImpact(targets.Count, rules?.Count(r => r.Input is not null), rules?.Count(r => r.Input is null), MapUsage?.CountItems(targets));
        }
    }

    private Task<DeviceWriteResult> DeleteChannelsInMemory(IReadOnlyList<ChannelKey> keys, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(keys);
        lock (_gate)
        {
            for (var p = 0; p < keys.Count; p++)
            {
                if (FindChannel(keys[p].DeviceId, keys[p].Kind, keys[p].Index) < 0)
                {
                    return Fail(p, DeviceIssue.ChannelNotFound);
                }
            }

            if (keys.Count == 0)
            {
                return Task.FromResult(DeviceWriteResult.Failure([]));
            }

            if (FindRules(keys) is not { } rules)
            {
                return Fail(0, DeviceIssue.RulesUnavailable);
            }

            var set = keys.Select(k => (k.DeviceId, k.Kind, k.Index)).ToHashSet();
            foreach (var deviceId in keys.Select(k => k.DeviceId).Distinct())
            {
                _channels[deviceId] = [.. _channels[deviceId].Where(c => !set.Contains((c.DeviceId, c.Kind, c.Index)))];
            }

            Audit(actor, "Xoá kênh",
                string.Join(", ", keys.Take(20).Select(ChannelText)));
            AuditLostRules(actor, rules);
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(keys.Select(k => k.DeviceId).Distinct().ToList()));
        }
    }

    /// <summary>
    /// Luật dùng các kênh sắp xoá (gọi trong khoá). null = danh mục luật chưa nạp: không biết sẽ mất luật nào ⇒ không cho xoá kênh — ở CSDL luật mất theo kênh, mất mà không để lại
    /// dấu vết.
    /// </summary>
    private IReadOnlyList<ChannelRuleUsage>? FindRules(IReadOnlyCollection<ChannelKey> channels) =>
        RuleUsage is null || channels.Count == 0 ? [] : RuleUsage.FindRules(channels);

    /// <summary>Nhật ký luật mất theo kênh, cùng giao dịch với xoá kênh. Mỗi luật một dòng: gom vào dòng "Xoá kênh" thì bị cắt ở 1000 ký tự.</summary>
    private void AuditLostRules(AdminUser actor, IReadOnlyList<ChannelRuleUsage> rules)
    {
        foreach (var rule in rules)
        {
            if (rule.Input is { } input)
            {
                Audit(actor, RuleDeletedText, $"{rule.RuleName} ({ChannelText(input)})");
            }
            else
            {
                Audit(actor, RuleOutputRemovedText, $"{rule.RuleName}: {string.Join(", ", rule.Outputs.Select(ChannelText))}");
            }
        }
    }

    private string ChannelText(ChannelKey key) => $"{NameOf(key.DeviceId)}/{DeviceWorkbook.KindText(key.Kind)}{key.Index}";

    public ImportPreview PreviewImport(DeviceImportSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        lock (_gate)
        {
            return Plan(set).Preview;
        }
    }

    private Task<DeviceWriteResult> ApplyImportInMemory(DeviceImportSet set, AdminUser actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(set);
        lock (_gate)
        {
            // Kiểm lại toàn bộ trong khoá: dữ liệu có thể đã đổi sau bước xem trước
            var plan = Plan(set);
            if (!plan.Preview.CanApply)
            {
                var problems = plan.Preview.Rows
                    .Where(r => r.Action == ImportAction.Error)
                    .SelectMany(r => r.Problems.Select(p => (r.Row, p)))
                    .ToList();
                return Task.FromResult(DeviceWriteResult.Failure(problems));
            }

            // Site chưa có trong danh mục: tạo trước (id đã cấp lúc lập kế hoạch — thiết bị trong plan trỏ tới id này)
            foreach (var (siteId, siteName) in plan.NewSites)
            {
                _sites.Add(new DeviceSite(siteId, siteName, string.Empty, 1));
            }

            var ids = new List<Guid>();
            foreach (var draft in plan.Creates)
            {
                ids.Add(AddDevice(draft));
            }

            foreach (var (id, draft) in plan.Updates)
            {
                var i = _devices.FindIndex(d => d.Id == id);
                _devices[i] = WithSettings(_devices[i], draft);
                ids.Add(id);
            }

            foreach (var (channel, address) in plan.Channels)
            {
                // Thiết bị mới trong cùng tệp đã được thêm ở trên ⇒ tìm theo địa chỉ thấy cả thiết bị mới
                var deviceId = _devices.First(d => !d.Deleted && DeviceAddress.Of(d.Settings) == address).Id;
                var list = _channels[deviceId];
                var i = FindChannel(deviceId, channel.Kind, channel.Index);
                if (i < 0)
                {
                    // Kênh chưa có (trong dải hồ sơ — Plan đã kiểm) ⇒ thêm mới (GD-02c: kênh không tự sinh)
                    var name = string.IsNullOrEmpty(channel.Name) ? DefaultChannelName(channel.Kind, channel.Index) : channel.Name;
                    _channels[deviceId] = Sorted(list.Append(new ChannelRecord(deviceId, channel.Kind, channel.Index, name,
                        channel.Contact ?? ContactType.NormallyOpen, null, null)));
                    continue;
                }

                list[i] = list[i] with
                {
                    Name = string.IsNullOrEmpty(channel.Name) ? list[i].Name : channel.Name,
                    Contact = channel.Contact ?? list[i].Contact,
                };
            }

            Audit(actor, "Nhập Excel thiết bị",
                $"{plan.Creates.Count} thêm, {plan.Updates.Count} cập nhật, {plan.Channels.Count} kênh, {plan.NewSites.Count} site mới");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(DeviceDraft draft, CancellationToken cancellationToken)
    {
        if (_store is not null)
        {
            // Chế độ CSDL: không mở socket thứ hai tới thiết bị (chủ dự án chốt C4, DG-02) — thiết bị đã lưu thì trả trạng thái Device Gateway đang đọc.
            // "Không rõ" ≠ thất bại
            return TestFromLiveState(draft);
        }

        // Bản mẫu: không mở kết nối thật, chỉ giả thời gian chờ và kết quả theo địa chỉ
        await Task.Delay(TimeSpan.FromMilliseconds(700), _time, cancellationToken).ConfigureAwait(false);
        if (!DeviceBatchGenerator.TryParseIPv4(draft.Host, out var value))
        {
            return new ConnectionTestResult(ConnectionTestOutcome.Failed, "Địa chỉ không hợp lệ");
        }

        return (value & 0xFF) % 7 == 0
            ? new ConnectionTestResult(ConnectionTestOutcome.Failed, $"{draft.Host}:{draft.Port} không phản hồi (mẫu)")
            : new ConnectionTestResult(ConnectionTestOutcome.Succeeded, $"{draft.Host}:{draft.Port} phản hồi 12 ms, đọc 6 DI (mẫu)");
    }

    private ConnectionTestResult TestFromLiveState(DeviceDraft draft)
    {
        if (Volatile.Read(ref _live) is not { } liveStore)
        {
            return new ConnectionTestResult(ConnectionTestOutcome.Unknown, "chưa kiểm được: Device Gateway không chạy (không kết nối thiết bị)");
        }

        DeviceRecord? device;
        lock (_gate)
        {
            device = _devices.FirstOrDefault(d => !d.Deleted
                && string.Equals(d.Settings.Host.Trim(), draft.Host?.Trim(), StringComparison.Ordinal)
                && d.Settings.Port == draft.Port && d.Settings.UnitId == draft.UnitId);
        }

        if (device is null)
        {
            return new ConnectionTestResult(ConnectionTestOutcome.Unknown, "chưa kiểm được: thiết bị chưa lưu — Device Gateway chỉ đọc thiết bị đã lưu");
        }

        if (!device.Settings.Enabled)
        {
            return new ConnectionTestResult(ConnectionTestOutcome.Unknown, "chưa kiểm được: thiết bị đang tắt");
        }

        var live = liveStore.Get(device.Id);
        return live?.State switch
        {
            DeviceConnectionState.Connected => new ConnectionTestResult(ConnectionTestOutcome.Succeeded,
                $"{draft.Host}:{draft.Port} đang kết nối (Device Gateway), lần cuối có tín hiệu {live.LastReadAt?.ToLocalTime():HH:mm:ss}"),
            DeviceConnectionState.Disconnected => new ConnectionTestResult(ConnectionTestOutcome.Failed,
                $"{draft.Host}:{draft.Port} mất kết nối: {live.LastError ?? "không rõ lỗi"}"),
            _ => new ConnectionTestResult(ConnectionTestOutcome.Unknown, $"{draft.Host}:{draft.Port} đang kết nối, chưa có kết quả"),
        };
    }

    /// <summary>Một nhịp giả lập (bộ hẹn giờ gọi; test gọi trực tiếp): đổi vài kênh DI, thỉnh thoảng một thiết bị mất / có kết nối.</summary>
    internal void SimulateTick()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (_devices.Count == 0)
            {
                return;
            }

            for (var i = 0; i < _devices.Count; i++)
            {
                // Thiết bị vừa bật / khôi phục: hết "chưa rõ" sau một nhịp
                if (_devices[i].State == DeviceConnectionState.Unknown && !_devices[i].Deleted && _devices[i].Settings.Enabled)
                {
                    Reconnect(i, now);
                }
            }

            // Mất kết nối giả lập tự có lại sau vài nhịp (không thì số thiết bị mất kết nối trôi dần lên ~50 % — lỗi đã gặp 2026-11-21)
            foreach (var id in _reconnectIn.Keys.ToList())
            {
                if (--_reconnectIn[id] > 0)
                {
                    continue;
                }

                _reconnectIn.Remove(id);
                var i = _devices.FindIndex(d => d.Id == id);
                if (i >= 0 && _devices[i].State == DeviceConnectionState.Disconnected && !_devices[i].Deleted && _devices[i].Settings.Enabled)
                {
                    Reconnect(i, now);
                }
            }

            var changes = _random.Next(1, 4);
            for (var n = 0; n < changes; n++)
            {
                var i = _random.Next(_devices.Count);
                var device = _devices[i];
                if (device.State != DeviceConnectionState.Connected)
                {
                    continue;
                }

                // Chỉ đổi kênh DI đang có (kênh do người dùng thêm, có thể thiếu / không liên tục)
                var list = _channels[device.Id];
                var c = list.Length == 0 ? -1 : _random.Next(list.Length);
                if (c >= 0 && list[c].Kind == ChannelKind.DigitalInput)
                {
                    list[c] = list[c] with { Value = !(list[c].Value ?? false), ChangedAt = now };
                    _devices[i] = device with { LastReadAt = now };
                }
            }

            if (_random.Next(6) == 0)
            {
                // Chỉ thiết bị đang kết nối mới mất kết nối; có lại sau 3–10 nhịp. Thiết bị mất kết nối sẵn từ đầu giữ nguyên (luôn có vài dòng đỏ).
                var i = _random.Next(_devices.Count);
                var device = _devices[i];
                if (!device.Deleted && device.Settings.Enabled && device.State == DeviceConnectionState.Connected)
                {
                    _devices[i] = device with { State = DeviceConnectionState.Disconnected };
                    _reconnectIn[device.Id] = _random.Next(3, 11);

                    // Mất kết nối: giá trị kênh không còn tin được → chưa rõ
                    var list = _channels[device.Id];
                    for (var c = 0; c < list.Length; c++)
                    {
                        list[c] = list[c] with { Value = null };
                    }
                }
            }

            _deviceSnapshot = null;
            _channelSnapshot = null;
            Interlocked.Increment(ref _liveVersion);
        }
    }

    /// <summary>Có (lại) kết nối: đọc được ngay ảnh chụp đầu ⇒ kênh có giá trị (không để "Đang kết nối" mà kênh vẫn "Chưa rõ"). Gọi trong khoá.</summary>
    private void Reconnect(int index, DateTimeOffset now)
    {
        var device = _devices[index];
        _devices[index] = device with { State = DeviceConnectionState.Connected, LastReadAt = now };
        var list = _channels[device.Id];
        for (var c = 0; c < list.Length; c++)
        {
            if (list[c].Value is null)
            {
                list[c] = list[c] with { Value = false };
            }
        }
    }

    private sealed record ImportPlan(
        ImportPreview Preview,
        List<DeviceDraft> Creates,
        List<(Guid Id, DeviceDraft Draft)> Updates,
        List<(ChannelImportRow Row, DeviceAddress Address)> Channels,
        List<(Guid Id, string Name)> NewSites);

    /// <summary>
    /// Lập kế hoạch nhập (gọi trong khoá). GD-02e: dòng khớp thiết bị đang có theo địa chỉ IP + cổng + unit (không còn mã) — địa chỉ chưa có
    /// ⇒ thêm mới; hai dòng cùng địa chỉ ⇒ lỗi trùng trong tệp. Kênh tìm thiết bị theo địa chỉ trên trạng thái SAU khi nhập.
    /// </summary>
    private ImportPlan Plan(DeviceImportSet set)
    {
        var rows = new List<ImportPreviewRow>();
        var creates = new List<DeviceDraft>();
        var updates = new List<(Guid, DeviceDraft)>();
        var channels = new List<(ChannelImportRow, DeviceAddress)>();
        var newSites = new List<(Guid Id, string Name)>();

        // GD-02f: cột Site ghi tên — khớp danh mục không phân biệt hoa / thường; tên chưa có ⇒ cấp id mới, tạo khi áp dụng.
        // null = tệp không có cột (giữ site cũ / thiết bị mới không có site); "" = bỏ site
        Guid? ResolveSite(string? name, Guid? current, List<DeviceProblem> problems)
        {
            if (name is null)
            {
                return current;
            }

            name = name.Trim();
            // GD-05g: ô trống, "Local" hoặc tên hiện tại của site Local ⇒ Local (không tạo site mới)
            if (name.Length == 0 || DeviceSite.SameName(name, DeviceSite.ReservedLocalName) || DeviceSite.SameName(name, _local.Name))
            {
                return null;
            }

            if (name.Length > DeviceSite.MaxNameLength)
            {
                problems.Add(new DeviceProblem(DeviceIssue.SiteTextTooLong, DeviceField.Site));
                return current;
            }

            if (_sites.FirstOrDefault(s => DeviceSite.SameName(s.Name, name)) is { } existing)
            {
                return existing.Id;
            }

            var pending = newSites.FirstOrDefault(s => DeviceSite.SameName(s.Name, name));
            if (pending.Id != Guid.Empty)
            {
                return pending.Id;
            }

            var id = Guid.NewGuid();
            newSites.Add((id, name));
            return id;
        }

        var active = _devices.Where(d => !d.Deleted).ToList();
        var activeAddresses = active.Select(d => DeviceAddress.Of(d.Settings)).ToList();
        var deviceRows = set.Devices
            .Select(r => (Row: r, Address: ResolveAddress(r.Host, r.Port, r.UnitId, Profile(r.ProfileId)?.DefaultPort, activeAddresses)))
            .ToList();
        var duplicateAddresses = deviceRows
            .Where(r => r.Address is not null)
            .GroupBy(r => r.Address!.Value)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        // Trạng thái sau khi nhập theo địa chỉ: thiết bị đang có (đã thay bản cập nhật) + thiết bị mới → kênh trong tệp tìm thiết bị ở đây
        var final = new Dictionary<DeviceAddress, DeviceDraft>();
        foreach (var device in active)
        {
            final.TryAdd(DeviceAddress.Of(device.Settings), device.Settings);
        }

        foreach (var (row, address) in deviceRows)
        {
            var problems = new List<DeviceProblem>(row.Problems);
            var changed = new List<DeviceField>();
            var action = ImportAction.Error;

            if (address is not { } key)
            {
                problems.Add(new DeviceProblem(DeviceIssue.HostInvalid, DeviceField.Host));
            }
            else if (duplicateAddresses.Contains(key))
            {
                problems.Add(new DeviceProblem(DeviceIssue.DuplicateInFile, DeviceField.Host));
            }
            else
            {
                var existing = active.FirstOrDefault(d => DeviceAddress.Of(d.Settings) == key);
                DeviceDraft draft;
                if (existing is not null)
                {
                    draft = Normalize(Merge(existing.Settings, row) with
                    {
                        Host = key.Host,
                        Port = key.Port,
                        UnitId = key.UnitId,
                        SiteId = ResolveSite(row.SiteName, existing.Settings.SiteId, problems),
                    });
                    changed = Diff(existing.Settings, draft);
                    action = changed.Count == 0 ? ImportAction.Unchanged : ImportAction.Update;
                }
                else
                {
                    var profile = Profile(row.ProfileId);
                    draft = Normalize(new DeviceDraft(
                        row.Name ?? string.Empty,
                        profile?.Id ?? row.ProfileId ?? string.Empty,
                        key.Host,
                        key.Port,
                        key.UnitId,
                        ResolveSite(row.SiteName, null, problems),
                        row.Enabled ?? true,
                        row.PollIntervalMs ?? 500,
                        row.Note ?? string.Empty));
                    action = ImportAction.Create;
                }

                final[key] = draft;
                problems.AddRange(ValidateFields(draft, newSites.Select(s => s.Id)));
                if (problems.Count == 0 && action == ImportAction.Create)
                {
                    creates.Add(draft);
                }
                else if (problems.Count == 0 && action == ImportAction.Update)
                {
                    updates.Add((existing!.Id, draft));
                }
            }

            rows.Add(new ImportPreviewRow(ImportSheet.Devices, row.Row, address?.ToString() ?? row.Host?.Trim() ?? string.Empty,
                problems.Count > 0 ? ImportAction.Error : action, changed, problems));
        }

        var channelRows = set.Channels
            .Select(c => (Row: c, Address: ResolveAddress(c.DeviceHost, c.DevicePort, c.DeviceUnitId, null, final.Keys)))
            .ToList();
        var duplicateChannels = channelRows
            .Where(c => c.Address is not null)
            .GroupBy(c => (c.Address!.Value, c.Row.Kind, c.Row.Index))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();
        var seenChannels = new HashSet<(DeviceAddress, ChannelKind, int)>();

        foreach (var (row, address) in channelRows)
        {
            var problems = new List<DeviceProblem>(row.Problems);
            var label = $"{address?.ToString() ?? row.DeviceHost.Trim()}/{DeviceWorkbook.KindText(row.Kind)}{row.Index}";
            var changed = new List<DeviceField>();
            var action = ImportAction.Error;

            if (address is not { } key || !final.TryGetValue(key, out var device))
            {
                problems.Add(new DeviceProblem(DeviceIssue.ChannelDeviceUnknown, DeviceField.Device));
            }
            else if (duplicateChannels.Contains((key, row.Kind, row.Index)))
            {
                problems.Add(new DeviceProblem(DeviceIssue.DuplicateInFile, DeviceField.ChannelIndex));
            }
            else if (!InRange(Profile(device.ProfileId), row.Kind, row.Index))
            {
                problems.Add(new DeviceProblem(DeviceIssue.ChannelInvalid, DeviceField.ChannelIndex));
            }
            else
            {
                // Tên kênh để trống = giữ tên cũ (kênh luôn phải có tên)
                var existingDevice = active.FirstOrDefault(d => DeviceAddress.Of(d.Settings) == key);
                var current = existingDevice is null ? null : _channels[existingDevice.Id].FirstOrDefault(c => c.Kind == row.Kind && c.Index == row.Index);
                var defaultName = DefaultChannelName(row.Kind, row.Index);
                if (!string.IsNullOrEmpty(row.Name) && row.Name != (current?.Name ?? defaultName))
                {
                    changed.Add(DeviceField.Name);
                }

                if (row.Contact is not null && row.Contact != (current?.Contact ?? ContactType.NormallyOpen))
                {
                    changed.Add(DeviceField.Contact);
                }

                action = current is null ? ImportAction.Create : changed.Count == 0 ? ImportAction.Unchanged : ImportAction.Update;
                if (seenChannels.Add((key, row.Kind, row.Index)) && action != ImportAction.Unchanged)
                {
                    channels.Add((row, key));
                }
            }

            if (problems.Count > 0)
            {
                action = ImportAction.Error;
            }

            rows.Add(new ImportPreviewRow(ImportSheet.Channels, row.Row, label, action, changed, problems));
        }

        return new ImportPlan(new ImportPreview(rows, [.. newSites.Select(s => s.Name)]), creates, updates, channels, newSites);
    }

    /// <summary>
    /// Địa chỉ của một dòng nhập (null nếu không ghi IP). Tệp không ghi cổng / unit: nếu đúng một thiết bị trong <paramref name="known"/> có IP đó
    /// (và khớp phần đã ghi) thì lấy địa chỉ của thiết bị đó — tránh tạo thiết bị thứ hai cùng IP khi thiết bị dùng cổng khác 502; không thì
    /// cổng mặc định của mã hiệu (<paramref name="defaultPort"/>, không rõ ⇒ 502) và unit 1.
    /// </summary>
    private static DeviceAddress? ResolveAddress(string? host, int? port, int? unitId, int? defaultPort, IEnumerable<DeviceAddress> known)
    {
        host = host?.Trim();
        if (string.IsNullOrEmpty(host))
        {
            return null;
        }

        if (port is null || unitId is null)
        {
            var matches = known
                .Where(a => a.Host == host && (port is null || a.Port == port) && (unitId is null || a.UnitId == unitId))
                .Take(2)
                .ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }
        }

        return new DeviceAddress(host, port ?? defaultPort ?? DeviceAddress.DefaultPort, unitId ?? DeviceAddress.DefaultUnitId);
    }

    private static DeviceDraft Merge(DeviceDraft current, DeviceImportRow row) => current with
    {
        Name = row.Name ?? current.Name,
        ProfileId = row.ProfileId ?? current.ProfileId,
        Host = row.Host ?? current.Host,
        Port = row.Port ?? current.Port,
        UnitId = row.UnitId ?? current.UnitId,
        Enabled = row.Enabled ?? current.Enabled,
        PollIntervalMs = row.PollIntervalMs ?? current.PollIntervalMs,
        Note = row.Note ?? current.Note,
    };

    private static List<DeviceField> Diff(DeviceDraft a, DeviceDraft b)
    {
        var changed = new List<DeviceField>();
        void Check(bool same, DeviceField field)
        {
            if (!same)
            {
                changed.Add(field);
            }
        }

        Check(a.Name == b.Name, DeviceField.Name);
        Check(string.Equals(a.ProfileId, b.ProfileId, StringComparison.OrdinalIgnoreCase), DeviceField.Profile);
        Check(a.Host == b.Host, DeviceField.Host);
        Check(a.Port == b.Port, DeviceField.Port);
        Check(a.UnitId == b.UnitId, DeviceField.UnitId);
        Check(a.SiteId == b.SiteId, DeviceField.Site);
        Check(a.Enabled == b.Enabled, DeviceField.Enabled);
        Check(a.PollIntervalMs == b.PollIntervalMs, DeviceField.PollInterval);
        Check(a.Note == b.Note, DeviceField.Note);
        return changed;
    }

    /// <summary>
    /// Kiểm một thiết bị so với các thiết bị khác (<paramref name="others"/> gồm cả đã xoá). Không còn mã (GD-02e): chỉ chặn trùng địa chỉ với
    /// thiết bị chưa xoá (thiết bị đã xoá cùng địa chỉ thì khôi phục sẽ báo trùng — như trước).
    /// </summary>
    private List<DeviceProblem> Validate(DeviceDraft draft, IReadOnlyList<DeviceRecord> others)
    {
        var problems = ValidateFields(draft);
        if (others.Any(d => !d.Deleted && SameAddress(d.Settings, draft)))
        {
            problems.Add(new DeviceProblem(DeviceIssue.AddressDuplicate, DeviceField.Host));
        }

        return problems;
    }

    /// <param name="pendingSites">Site sẽ tạo cùng lô (nhập Excel) — coi như đã có.</param>
    private List<DeviceProblem> ValidateFields(DeviceDraft draft, IEnumerable<Guid>? pendingSites = null)
    {
        var problems = new List<DeviceProblem>();
        if (draft.SiteId is { } siteId && !SiteExists(siteId) && pendingSites?.Contains(siteId) != true)
        {
            problems.Add(new DeviceProblem(DeviceIssue.SiteNotFound, DeviceField.Site));
        }

        if (draft.Name.Length == 0)
        {
            problems.Add(new DeviceProblem(DeviceIssue.NameRequired, DeviceField.Name));
        }

        if (Profile(draft.ProfileId) is null)
        {
            problems.Add(new DeviceProblem(DeviceIssue.ProfileUnknown, DeviceField.Profile));
        }

        if (!DeviceBatchGenerator.TryParseIPv4(draft.Host, out _))
        {
            problems.Add(new DeviceProblem(DeviceIssue.HostInvalid, DeviceField.Host));
        }

        if (draft.Port is < 1 or > 65535)
        {
            problems.Add(new DeviceProblem(DeviceIssue.PortInvalid, DeviceField.Port));
        }

        if (draft.UnitId is < 0 or > 247)
        {
            problems.Add(new DeviceProblem(DeviceIssue.UnitInvalid, DeviceField.UnitId));
        }

        if (draft.PollIntervalMs is < MinPollMs or > MaxPollMs)
        {
            problems.Add(new DeviceProblem(DeviceIssue.PollIntervalInvalid, DeviceField.PollInterval));
        }

        return problems;
    }

    /// <summary>Hai thiết bị cùng IP + cổng + unit = cùng một bộ ADAM → không cho (không hai kết nối tới một ADAM).</summary>
    private static bool SameAddress(DeviceDraft a, DeviceDraft b) =>
        a.Host.Trim().Length > 0 && DeviceAddress.Of(a) == DeviceAddress.Of(b);

    /// <summary>Thiết bị trong nhật ký thao tác: tên + địa chỉ (không còn mã — GD-02e).</summary>
    private static string Describe(DeviceDraft draft) => $"{draft.Name} ({DeviceAddress.Of(draft)})";

    private bool SiteExists(Guid id) => _sites.Exists(s => s.Id == id);

    private DeviceProfile? Profile(string? id) =>
        Profiles.FirstOrDefault(p => string.Equals(p.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    private DeviceDraft Normalize(DeviceDraft d)
    {
        var profile = Profile(d.ProfileId);
        return d with
        {
            Name = d.Name?.Trim() ?? string.Empty,
            ProfileId = profile?.Id ?? d.ProfileId?.Trim() ?? string.Empty,
            Host = d.Host?.Trim() ?? string.Empty,
            Note = d.Note?.Trim() ?? string.Empty,
        };
    }

    private List<int> IndexesOf(IReadOnlyList<Guid> ids, out int missingPosition)
    {
        var result = new List<int>();
        missingPosition = -1;
        for (var p = 0; p < ids.Count; p++)
        {
            var i = _devices.FindIndex(d => d.Id == ids[p]);
            if (i < 0 || _devices[i].Deleted)
            {
                missingPosition = p;
                return [];
            }

            result.Add(i);
        }

        return result;
    }

    private int FindChannel(Guid deviceId, ChannelKind kind, int index) =>
        _channels.TryGetValue(deviceId, out var list) ? Array.FindIndex(list, c => c.Kind == kind && c.Index == index) : -1;

    private static Task<DeviceWriteResult> Fail(int position, DeviceIssue issue, DeviceField? field = null) =>
        Task.FromResult(DeviceWriteResult.Failure([(position, new DeviceProblem(issue, field))]));

    private Guid AddDevice(DeviceDraft draft)
    {
        var id = Guid.NewGuid();
        _devices.Add(NewRecord(id, draft));
        _channels[id] = [];   // GD-02c: thiết bị mới chưa có kênh — người dùng thêm ở tab Kênh
        return id;
    }

    private static DeviceRecord NewRecord(Guid id, DeviceDraft draft) =>
        new(id, 1, draft, false, draft.Enabled ? DeviceConnectionState.Unknown : DeviceConnectionState.Disabled, null);

    private static DeviceRecord WithSettings(DeviceRecord old, DeviceDraft draft)
    {
        var state = !draft.Enabled ? DeviceConnectionState.Disabled
            : !old.Settings.Enabled || old.Settings.Host != draft.Host || old.Settings.Port != draft.Port || old.Settings.UnitId != draft.UnitId
                ? DeviceConnectionState.Unknown
                : old.State;
        return old with { Settings = draft, Revision = old.Revision + 1, State = state };
    }

    /// <summary>Số kênh trong dải hồ sơ: 0 … số DI / DO − 1 (ADAM-6060: 0–5).</summary>
    private static bool InRange(DeviceProfile? profile, ChannelKind kind, int index) =>
        profile is not null && index >= 0 && index < (kind == ChannelKind.DigitalInput ? profile.DigitalInputs : profile.DigitalOutputs);

    /// <summary>Kênh của một thiết bị luôn xếp DI trước DO, theo số kênh.</summary>
    private static ChannelRecord[] Sorted(IEnumerable<ChannelRecord> channels) => [.. channels.OrderBy(c => c.Kind).ThenBy(c => c.Index)];

    private string NameOf(Guid deviceId) =>
        _devices.FirstOrDefault(d => d.Id == deviceId)?.Settings is { } s ? Describe(s) : deviceId.ToString();

    private static string DefaultChannelName(ChannelKind kind, int index) => $"{DeviceWorkbook.KindText(kind)}{index}";

    private void ConfigurationChanged()
    {
        _deviceSnapshot = null;
        _channelSnapshot = null;
        _siteSnapshot = null;
        Interlocked.Increment(ref _configurationVersion);
        Interlocked.Increment(ref _liveVersion);
    }

    private void Seed(int count)
    {
        var now = _time.GetUtcNow();
        var siteIds = SiteNames.Select(name =>
        {
            var site = new DeviceSite(Guid.NewGuid(), name, string.Empty, 1);
            _sites.Add(site);
            return site.Id;
        }).ToArray();
        var perSite = new int[SiteNames.Length];
        for (var i = 0; i < count; i++)
        {
            var site = i % SiteNames.Length;
            var number = ++perSite[site];
            var area = AreaNames[number % AreaNames.Length];
            var enabled = i % 37 != 36;
            var draft = new DeviceDraft(
                // Tên có tiền tố địa điểm để không trùng giữa các địa điểm
                $"{SitePrefixes[site]} {area.ToLowerInvariant()} {number:00}",
                Adam6060.Id,
                $"192.168.{10 + (i / 200)}.{10 + (i % 200)}",
                Adam6060.DefaultPort,
                1,
                // Mỗi 29 thiết bị có một thiết bị chưa gắn site — để thử bộ lọc "Chưa có site"
                i % 29 == 28 ? null : siteIds[site],
                enabled,
                500,
                i % 11 == 0 ? "Lắp 2025, tủ điện tầng 1" : string.Empty);
            var id = Guid.NewGuid();
            var state = !enabled ? DeviceConnectionState.Disabled
                : i % 23 == 22 ? DeviceConnectionState.Disconnected
                : DeviceConnectionState.Connected;
            var deleted = i == 7;
            _devices.Add(new DeviceRecord(id, 1, draft, deleted, deleted ? DeviceConnectionState.Disabled : state,
                state == DeviceConnectionState.Connected ? now : now.AddMinutes(-42)));

            // Thiết bị mẫu có sẵn đủ kênh (số kênh đếm từ 0 — GD-02c); thiết bị thêm mới thì chưa có kênh
            var channels = new List<ChannelRecord>();
            for (var n = 0; n < Adam6060.DigitalInputs; n++)
            {
                channels.Add(new ChannelRecord(id, ChannelKind.DigitalInput, n, InputNames[n],
                    n < 2 ? ContactType.NormallyClosed : ContactType.NormallyOpen,
                    state == DeviceConnectionState.Connected ? false : null,
                    null));
            }

            for (var n = 0; n < Adam6060.DigitalOutputs; n++)
            {
                channels.Add(new ChannelRecord(id, ChannelKind.DigitalOutput, n, OutputNames[n], ContactType.NormallyOpen,
                    state == DeviceConnectionState.Connected ? false : null, null));
            }

            _channels[id] = [.. channels];
        }
    }
}
