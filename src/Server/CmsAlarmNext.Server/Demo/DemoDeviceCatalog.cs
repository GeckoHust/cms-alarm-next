using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Danh mục thiết bị MẪU (GD-02), chạy trong bộ nhớ: không mở socket, không đọc / ghi CSDL. Tự đổi trạng thái giả (kênh DI đổi,
/// thiết bị mất / có lại kết nối) để xem trang Thiết bị "sống" và thử walk test.
/// Luật ở đây (địa chỉ trùng, nhập nguyên khối khớp theo địa chỉ…) chỉ để xem giao diện — <b>không phải đặc tả</b>; luật thật viết trong UseCase
/// có test theo bảng kịch bản (kế hoạch mục 11), không chép code này sang Core.
/// </summary>
internal sealed class DemoDeviceCatalog : IDeviceCatalog, IDisposable
{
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

    // Thiết bị mất kết nối giả lập → số nhịp còn lại tới khi có lại
    private readonly Dictionary<Guid, int> _reconnectIn = [];
    private readonly ITimer? _timer;
    private DeviceRecord[]? _deviceSnapshot;
    private ChannelRecord[]? _channelSnapshot;
    private long _configurationVersion = 1;
    private long _liveVersion = 1;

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

    public IReadOnlyList<DeviceProfile> Profiles { get; } = [Adam6060];

    public long ConfigurationVersion => Interlocked.Read(ref _configurationVersion);

    public long LiveVersion => Interlocked.Read(ref _liveVersion);

    public void Dispose() => _timer?.Dispose();

    public IReadOnlyList<DeviceRecord> GetDevices()
    {
        lock (_gate)
        {
            return _deviceSnapshot ??= [.. _devices];
        }
    }

    public IReadOnlyList<ChannelRecord> GetChannels()
    {
        lock (_gate)
        {
            return _channelSnapshot ??= [.. _devices.SelectMany(d => _channels[d.Id])];
        }
    }

    public IReadOnlyList<string> GetSites() => SiteNames;

    public IReadOnlyList<string> GetAreas() => AreaNames;

    /// <summary>Số liệu cho thẻ Thiết bị ở Tổng quan (không tính thiết bị đã xoá; "chưa rõ" không tính là mất kết nối).</summary>
    public DeviceSummary GetSummary()
    {
        lock (_gate)
        {
            var live = _devices.Where(d => !d.Deleted).ToList();
            return new DeviceSummary(
                live.Count,
                live.Count(d => d.State == DeviceConnectionState.Connected),
                live.Count(d => d.State == DeviceConnectionState.Disconnected),
                live.Count(d => d.State == DeviceConnectionState.Disabled));
        }
    }

    public Task<DeviceWriteResult> SaveAsync(Guid? id, long expectedRevision, DeviceDraft draft, AdminUser actor, CancellationToken cancellationToken)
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
                _audit.Record(actor.Login, AuditSource.ServerConsole, "Thêm thiết bị", Describe(draft));
            }
            else
            {
                var old = _devices[index];
                _devices[index] = WithSettings(old, draft);
                if (old.Settings.ProfileId != draft.ProfileId)
                {
                    // Đổi hồ sơ: bỏ kênh nằm ngoài dải của hồ sơ mới, giữ kênh còn hợp lệ (không tự thêm kênh)
                    var profile = Profile(draft.ProfileId);
                    _channels[old.Id] = [.. _channels[old.Id].Where(c => InRange(profile, c.Kind, c.Index))];
                }

                savedId = old.Id;
                _audit.Record(actor.Login, AuditSource.ServerConsole, "Sửa thiết bị", Describe(draft));
            }

            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success([savedId]));
        }
    }

    public Task<DeviceWriteResult> CreateManyAsync(IReadOnlyList<DeviceDraft> drafts, AdminUser actor, CancellationToken cancellationToken)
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
            _audit.Record(actor.Login, AuditSource.ServerConsole, "Thêm hàng loạt", $"{ids.Count} thiết bị: {Describe(normalized[0])} … {Describe(normalized[^1])}");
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

    public Task<DeviceWriteResult> UpdateManyAsync(IReadOnlyList<Guid> ids, DevicePatch patch, AdminUser actor, CancellationToken cancellationToken)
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

            foreach (var i in indexes)
            {
                var s = _devices[i].Settings;
                _devices[i] = WithSettings(_devices[i], s with
                {
                    Site = patch.Site?.Trim() ?? s.Site,
                    Area = patch.Area?.Trim() ?? s.Area,
                    PollIntervalMs = patch.PollIntervalMs ?? s.PollIntervalMs,
                    Enabled = patch.Enabled ?? s.Enabled,
                });
            }

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Sửa hàng loạt", $"{indexes.Count} thiết bị");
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
            var zoned = targets.SelectMany(d => _channels[d.Id]).Where(c => c.Zone.Length > 0).ToList();
            // Dữ liệu mẫu: mỗi vùng một luật; mỗi thiết bị có khu vực có một biểu tượng trên bản đồ
            return new DeleteImpact(
                targets.Count,
                zoned.Count,
                zoned.Select(c => c.Zone).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                targets.Count(d => d.Settings.Area.Length > 0));
        }
    }

    public Task<DeviceWriteResult> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken)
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

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Xoá thiết bị", string.Join(", ", indexes.Select(i => Describe(_devices[i].Settings)).Take(20)));
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    public Task<DeviceWriteResult> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken)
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

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Khôi phục thiết bị", $"{ids.Count} thiết bị");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    public Task<DeviceWriteResult> UpdateChannelsAsync(IReadOnlyList<ChannelUpdate> updates, AdminUser actor, CancellationToken cancellationToken)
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
                    Zone = u.Zone?.Trim() ?? list[i].Zone,
                };
            }

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Sửa kênh", $"{updates.Count} kênh");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(updates.Select(u => u.DeviceId).Distinct().ToList()));
        }
    }

    public Task<DeviceWriteResult> AddChannelsAsync(IReadOnlyList<ChannelDraft> channels, AdminUser actor, CancellationToken cancellationToken)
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
                    c.Name.Trim().Length > 0 ? c.Name.Trim() : DefaultChannelName(c.Kind, c.Index), c.Contact, c.Zone.Trim(), null, null));
                _channels[group.Key] = Sorted(_channels[group.Key].Concat(added));
            }

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Thêm kênh",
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
                .ToList();
            var zoned = targets.Where(c => c.Zone.Length > 0).ToList();
            // Dữ liệu mẫu: mỗi vùng một luật
            return new ChannelDeleteImpact(targets.Count, zoned.Count, zoned.Select(c => c.Zone).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    public Task<DeviceWriteResult> DeleteChannelsAsync(IReadOnlyList<ChannelKey> keys, AdminUser actor, CancellationToken cancellationToken)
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

            var set = keys.Select(k => (k.DeviceId, k.Kind, k.Index)).ToHashSet();
            foreach (var deviceId in keys.Select(k => k.DeviceId).Distinct())
            {
                _channels[deviceId] = [.. _channels[deviceId].Where(c => !set.Contains((c.DeviceId, c.Kind, c.Index)))];
            }

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Xoá kênh",
                string.Join(", ", keys.Take(20).Select(k => $"{NameOf(k.DeviceId)}/{DeviceWorkbook.KindText(k.Kind)}{k.Index}")));
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(keys.Select(k => k.DeviceId).Distinct().ToList()));
        }
    }

    public ImportPreview PreviewImport(DeviceImportSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        lock (_gate)
        {
            return Plan(set).Preview;
        }
    }

    public Task<DeviceWriteResult> ApplyImportAsync(DeviceImportSet set, AdminUser actor, CancellationToken cancellationToken)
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
                        channel.Contact ?? ContactType.NormallyOpen, channel.Zone ?? string.Empty, null, null)));
                    continue;
                }

                list[i] = list[i] with
                {
                    Name = string.IsNullOrEmpty(channel.Name) ? list[i].Name : channel.Name,
                    Contact = channel.Contact ?? list[i].Contact,
                    Zone = channel.Zone ?? list[i].Zone,
                };
            }

            _audit.Record(actor.Login, AuditSource.ServerConsole, "Nhập Excel thiết bị",
                $"{plan.Creates.Count} thêm, {plan.Updates.Count} cập nhật, {plan.Channels.Count} kênh");
            ConfigurationChanged();
            return Task.FromResult(DeviceWriteResult.Success(ids));
        }
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(DeviceDraft draft, CancellationToken cancellationToken)
    {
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
        List<(ChannelImportRow Row, DeviceAddress Address)> Channels);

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
                    draft = Normalize(Merge(existing.Settings, row) with { Host = key.Host, Port = key.Port, UnitId = key.UnitId });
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
                        row.Site ?? string.Empty,
                        row.Area ?? string.Empty,
                        row.Enabled ?? true,
                        row.PollIntervalMs ?? 500,
                        row.Note ?? string.Empty));
                    action = ImportAction.Create;
                }

                final[key] = draft;
                problems.AddRange(ValidateFields(draft));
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

                if (row.Zone is not null && row.Zone != (current?.Zone ?? string.Empty))
                {
                    changed.Add(DeviceField.Zone);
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

        return new ImportPlan(new ImportPreview(rows), creates, updates, channels);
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
        Site = row.Site ?? current.Site,
        Area = row.Area ?? current.Area,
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
        Check(a.Site == b.Site, DeviceField.Site);
        Check(a.Area == b.Area, DeviceField.Area);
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

    private List<DeviceProblem> ValidateFields(DeviceDraft draft)
    {
        var problems = new List<DeviceProblem>();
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
            Site = d.Site?.Trim() ?? string.Empty,
            Area = d.Area?.Trim() ?? string.Empty,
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
        Interlocked.Increment(ref _configurationVersion);
        Interlocked.Increment(ref _liveVersion);
    }

    private void Seed(int count)
    {
        var now = _time.GetUtcNow();
        var width = count > 999 ? 4 : 3;
        var perSite = new int[SiteNames.Length];
        for (var i = 0; i < count; i++)
        {
            var site = i % SiteNames.Length;
            var number = ++perSite[site];
            // Nhãn ngắn chỉ để đặt tên vùng mẫu (thiết bị không còn mã — GD-02e)
            var tag = $"{SitePrefixes[site]}-{number.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(width, '0')}";
            var area = AreaNames[number % AreaNames.Length];
            var enabled = i % 37 != 36;
            var draft = new DeviceDraft(
                // Tên có tiền tố địa điểm để không trùng giữa các địa điểm
                $"{SitePrefixes[site]} {area.ToLowerInvariant()} {number:00}",
                Adam6060.Id,
                $"192.168.{10 + (i / 200)}.{10 + (i % 200)}",
                Adam6060.DefaultPort,
                1,
                SiteNames[site],
                area,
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
                    n < 4 ? $"{tag} {InputNames[n]}" : string.Empty,
                    state == DeviceConnectionState.Connected ? false : null,
                    null));
            }

            for (var n = 0; n < Adam6060.DigitalOutputs; n++)
            {
                channels.Add(new ChannelRecord(id, ChannelKind.DigitalOutput, n, OutputNames[n], ContactType.NormallyOpen, string.Empty,
                    state == DeviceConnectionState.Connected ? false : null, null));
            }

            _channels[id] = [.. channels];
        }
    }
}
