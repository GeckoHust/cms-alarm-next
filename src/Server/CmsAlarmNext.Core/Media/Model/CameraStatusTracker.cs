namespace CmsAlarmNext.Core.Media.Model;

/// <summary>
/// Luật trạng thái camera (kế hoạch camera mục 4, "Trạng thái"; thuần, một luồng dùng một lúc). Nguyên tắc: không biết thì là <b>Chưa rõ</b> kèm lý do, không bao giờ suy thành
/// mất kết nối; mất kết nối phải thấy liên tiếp (<see cref="VmsMisses"/> lần với VMS Pro, <see cref="CoreMisses"/> lần với VMS Core) hoặc có câu trả lời rõ. Kết quả gắn với id +
/// revision của camera: sửa camera thì đếm lại từ đầu.
/// </summary>
public sealed class CameraStatusTracker
{
    /// <summary>VMS Pro báo -1 bao nhiêu lần liên tiếp thì coi là mất kết nối.</summary>
    public const int VmsMisses = 2;

    /// <summary>Luồng vắng bao nhiêu lần lấy danh sách liên tiếp thì coi là mất kết nối.</summary>
    public const int CoreMisses = 3;

    /// <summary>Quá lâu không có lần hỏi nào xong (hỏi bị kẹt) ⇒ số liệu cũ không dùng được nữa.</summary>
    public static readonly TimeSpan VmsStaleAfter = TimeSpan.FromSeconds(90);

    public static readonly TimeSpan CoreStaleAfter = TimeSpan.FromSeconds(30);

    /// <summary>Luồng vừa đăng ký: chờ có hình.</summary>
    public static readonly TimeSpan RegisterGrace = TimeSpan.FromSeconds(15);

    private readonly Dictionary<Guid, Entry> _entries = [];

    /// <summary>Tính trạng thái mọi camera chưa xoá.</summary>
    /// <param name="servers">Lần hỏi gần nhất của từng máy chủ VMS Pro.</param>
    /// <param name="core">VMS Core ngay lúc này; <paramref name="streams"/> là ảnh chụp ở nhịp trước.</param>
    public IReadOnlyDictionary<Guid, CameraStatus> Update(
        CameraCatalogState catalog,
        IReadOnlyDictionary<Guid, VmsServerObservation> servers,
        VmsCoreStatus core,
        DirectStreamSnapshot streams,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(servers);
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(streams);
        var statuses = new Dictionary<Guid, CameraStatus>();
        foreach (var camera in catalog.Cameras.Values.Where(c => !c.Deleted))
        {
            if (!_entries.TryGetValue(camera.Id, out var entry) || entry.Revision != camera.Revision)
            {
                _entries[camera.Id] = entry = new Entry(camera.Revision);
            }

            entry.Status = !camera.Settings.Enabled ? entry.Settle(CameraStatus.Disabled)
                : camera.Settings.Connection is VmsProConnection vms ? OfVms(entry, vms, Observation(catalog, servers, vms.ServerId), now)
                : OfDirect(entry, camera, core, streams, now);
            statuses[camera.Id] = entry.Status;
        }

        foreach (var id in _entries.Keys.Where(id => !statuses.ContainsKey(id)).ToList())
        {
            _entries.Remove(id);
        }

        return statuses;
    }

    /// <summary>Chỉ dùng kết quả hỏi bằng đúng cấu hình máy chủ hiện tại.</summary>
    private static VmsServerObservation? Observation(
        CameraCatalogState catalog, IReadOnlyDictionary<Guid, VmsServerObservation> servers, Guid serverId) =>
        servers.TryGetValue(serverId, out var observation)
        && catalog.Servers.TryGetValue(serverId, out var server) && server.Revision == observation.ServerRevision
            ? observation
            : null;

    private static CameraStatus OfVms(Entry entry, VmsProConnection connection, VmsServerObservation? observation, DateTimeOffset now)
    {
        if (observation is null)
        {
            return entry.Settle(CameraStatus.NotChecked);
        }

        observation.Channels.TryGetValue(connection.ChannelId, out var channel);
        var name = channel?.Name ?? string.Empty;
        CameraStatus Unknown(CameraStatusReason reason) => new(CameraConnectionState.Unknown, reason, ChannelName: name);

        if (observation.Error is { } error)
        {
            return entry.Settle(Unknown(error));
        }

        if (now - observation.At > VmsStaleAfter)
        {
            return entry.Settle(Unknown(CameraStatusReason.VmsTimeout));
        }

        var known = observation.States.TryGetValue(connection.ChannelId, out var state);
        if (known && state is VmsChannelState.Connected or VmsChannelState.Recording)
        {
            return entry.Settle(new CameraStatus(
                CameraConnectionState.Connected, Codec: channel?.Codec ?? string.Empty, ChannelName: name, Recording: state == VmsChannelState.Recording));
        }

        if (known && state != VmsChannelState.Offline)
        {
            return entry.Settle(Unknown(CameraStatusReason.VmsStarting));
        }

        // -1 hoặc vắng: phải xem danh sách kênh lấy sau lúc đó mới biết là mất kết nối, tắt bên VMS hay vượt license
        entry.CountMiss(observation.Sequence);
        if (!observation.Explained.Contains(connection.ChannelId))
        {
            return entry.HoldOr(VmsMisses, Unknown(observation.ListError ?? CameraStatusReason.VmsOffline));
        }

        if (channel is null)
        {
            return entry.Settle(Unknown(CameraStatusReason.NotListedOnVms));
        }

        if (!channel.EnabledOnVms)
        {
            return entry.Settle(new CameraStatus(CameraConnectionState.DisabledOnVms, ChannelName: name));
        }

        if (channel.LicenseLimited)
        {
            return entry.Settle(Unknown(CameraStatusReason.VmsLicenseLimited));
        }

        if (!known)
        {
            return entry.Settle(Unknown(CameraStatusReason.VmsStarting));   // có trong danh sách, VMS chưa quan sát được
        }

        return entry.Misses >= VmsMisses
            ? new CameraStatus(CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline, ChannelName: name)
            : entry.HoldOr(VmsMisses, Unknown(CameraStatusReason.VmsOffline));
    }

    private static CameraStatus OfDirect(Entry entry, CameraRow camera, VmsCoreStatus core, DirectStreamSnapshot streams, DateTimeOffset now)
    {
        static CameraStatus Unknown(CameraStatusReason reason) => new(CameraConnectionState.Unknown, reason);

        streams.Cameras.TryGetValue(camera.Id, out var view);
        if (view is { Phase: DirectStreamPhase.PasswordUnreadable } && view.Revision == camera.Revision)
        {
            return entry.Settle(Unknown(CameraStatusReason.PasswordUnreadable));
        }

        if (core.State != VmsCoreState.Running)
        {
            return entry.Settle(Unknown(CameraStatusReason.CoreNotRunning));
        }

        // Ảnh chụp của phiên Core trước, hoặc của cấu hình camera trước: chưa nói được gì về phiên này
        if (core.Session != streams.Core.Session || view is null || view.Revision != camera.Revision)
        {
            return entry.Settle(Unknown(CameraStatusReason.Registering));
        }

        if (view.Phase == DirectStreamPhase.Failed)
        {
            // Lỗi không nhận dạng được chưa đủ để kết luận camera mất
            var reason = CameraStatus.ReasonOf(view.Failure);
            return entry.Settle(new CameraStatus(
                reason == CameraStatusReason.StreamFailed ? CameraConnectionState.Unknown : CameraConnectionState.Disconnected, reason));
        }

        if (view.Phase != DirectStreamPhase.Registered)
        {
            return entry.Settle(Unknown(CameraStatusReason.Registering));
        }

        if (streams.ListedAt is not { } listedAt || now - listedAt > CoreStaleAfter)
        {
            return entry.Settle(Unknown(CameraStatusReason.CoreDataStale));
        }

        if (streams.Streams.TryGetValue(CoreStreamName.Of(camera.Id), out var stream) && stream.HasVideo)
        {
            return entry.Settle(new CameraStatus(CameraConnectionState.Connected, Codec: stream.Codec, Width: stream.Width, Height: stream.Height));
        }

        if (now - view.Since < RegisterGrace)
        {
            return entry.Settle(Unknown(CameraStatusReason.Registering));
        }

        entry.CountMiss(streams.ListSequence);
        return entry.Misses >= CoreMisses
            ? new CameraStatus(CameraConnectionState.Disconnected, CameraStatusReason.StreamLost)
            : entry.HoldOr(CoreMisses, Unknown(CameraStatusReason.Registering));
    }

    private sealed class Entry(long revision)
    {
        private long? _countedSequence;

        public long Revision { get; } = revision;

        public CameraStatus Status { get; set; } = CameraStatus.NotChecked;

        public int Misses { get; private set; }

        /// <summary>Kết luận không phải "vắng": bỏ số lần vắng đã đếm.</summary>
        public CameraStatus Settle(CameraStatus status)
        {
            Misses = 0;
            _countedSequence = null;
            return status;
        }

        /// <summary>Đếm một lần vắng cho mỗi lần quan sát mới (đọc lại cùng một quan sát không đếm thêm).</summary>
        public void CountMiss(long sequence)
        {
            if (_countedSequence != sequence)
            {
                _countedSequence = sequence;
                Misses++;
            }
        }

        /// <summary>Đang có kết nối và chưa đủ số lần vắng ⇒ giữ; còn lại chưa rõ.</summary>
        public CameraStatus HoldOr(int needed, CameraStatus unknown) =>
            Misses < needed && Status.State == CameraConnectionState.Connected ? Status : unknown;
    }
}
