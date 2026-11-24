using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;

namespace CmsAlarmNext.Server.Media;

/// <summary>
/// Theo dõi trạng thái camera (CAM-06): hỏi từng máy chủ VMS Pro <see cref="VmsInterval"/> một lần (lệch ngẫu nhiên, lỗi thì giãn tới <see cref="MaxBackoff"/>) và đọc ảnh chụp
/// VMS Core; luật ở <see cref="CameraStatusTracker"/> / <see cref="VmsServerWatch"/>. Máy chủ không có camera đang bật thì không hỏi. Sửa cấu hình máy chủ ⇒ hỏi lại ngay, bỏ
/// kết quả cũ. Chỉ ghi log khi lỗi đổi hoặc hết lỗi. Không giữ mật khẩu: đọc từ danh mục mỗi lần hỏi.
/// </summary>
internal sealed class CameraStatusMonitor : ICameraStatusSource, IAsyncDisposable
{
    internal static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan VmsInterval = TimeSpan.FromSeconds(15);
    internal static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan MaxJitter = TimeSpan.FromSeconds(3);
    private const int MaxConcurrentPolls = 8;

    private readonly CameraCatalogService _catalog;
    private readonly IVmsProApi _vms;
    private readonly IDirectCameraRuntime? _runtime;
    private readonly Action<string> _log;
    private readonly Action<string, Exception> _report;
    private readonly TimeProvider _time;
    private readonly Func<double> _jitter;
    private readonly CameraStatusTracker _tracker = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _tickGate = new(1, 1);
    private readonly SemaphoreSlim _pollThrottle = new(MaxConcurrentPolls, MaxConcurrentPolls);
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, ServerEntry> _servers = [];
    private readonly HashSet<Task> _running = [];
    private IReadOnlyDictionary<Guid, CameraStatus> _statuses = new Dictionary<Guid, CameraStatus>();
    private long _version;
    private Task? _loop;

    /// <param name="runtime">VMS Core; null = không có camera trực tiếp để theo dõi.</param>
    /// <param name="jitter">0…1 (test truyền hằng số).</param>
    public CameraStatusMonitor(
        CameraCatalogService catalog,
        IVmsProApi vms,
        IDirectCameraRuntime? runtime,
        Action<string> log,
        Action<string, Exception> report,
        TimeProvider? time = null,
        Func<double>? jitter = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _vms = vms ?? throw new ArgumentNullException(nameof(vms));
        _runtime = runtime;
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _time = time ?? TimeProvider.System;
        _jitter = jitter ?? Random.Shared.NextDouble;
    }

    public long Version => Interlocked.Read(ref _version);

    public IReadOnlyDictionary<Guid, CameraStatus> Statuses => Volatile.Read(ref _statuses);

    public void Start() => _loop ??= Task.Run(() => RunAsync(_stop.Token));

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }

        await DrainAsync().ConfigureAwait(false);
    }

    /// <summary>Một nhịp (vòng nền gọi; test gọi trực tiếp).</summary>
    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        await _tickGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_catalog.IsLoaded)
            {
                return;
            }

            var catalog = _catalog.State;
            SyncServers(catalog);
            StartDuePolls();
            Publish(catalog);
        }
        finally
        {
            _tickGate.Release();
        }
    }

    /// <summary>Chờ các lần hỏi đang chạy xong (test, lúc đóng).</summary>
    internal async Task DrainAsync()
    {
        Task[] running;
        lock (_gate)
        {
            running = [.. _running];
        }

        await Task.WhenAll(running).ConfigureAwait(false);
    }

    /// <summary>Chỉ theo dõi máy chủ có camera đang bật; cấu hình máy chủ đổi ⇒ theo dõi lại từ đầu.</summary>
    private void SyncServers(CameraCatalogState catalog)
    {
        var wanted = catalog.Cameras.Values
            .Where(c => !c.Deleted && c.Settings.Enabled && c.Settings.Connection is VmsProConnection)
            .Select(c => (VmsProConnection)c.Settings.Connection)
            .GroupBy(v => v.ServerId)
            .Where(g => catalog.Servers.TryGetValue(g.Key, out var server) && !server.Deleted)
            .ToDictionary(g => g.Key, g => g.Select(v => v.ChannelId).Distinct().ToList());
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            foreach (var id in _servers.Keys.Where(id => !wanted.ContainsKey(id)).ToList())
            {
                _servers.Remove(id);
            }

            foreach (var (id, channels) in wanted)
            {
                var server = catalog.Servers[id];
                if (!_servers.TryGetValue(id, out var entry) || entry.Watch.ServerRevision != server.Revision)
                {
                    // Lệch ngẫu nhiên từ lần đầu: nhiều máy chủ không bị hỏi cùng lúc khi Server khởi động
                    entry = new ServerEntry(id, server.Settings.Name, new VmsServerWatch(server.Revision), now + (MaxJitter * _jitter()));
                    _servers[id] = entry;
                }

                entry.Channels = channels;
            }
        }
    }

    private void StartDuePolls()
    {
        var now = _time.GetUtcNow();
        List<ServerEntry> due;
        lock (_gate)
        {
            due = [.. _servers.Values.Where(s => !s.InFlight && now >= s.NextDue)];
            foreach (var entry in due)
            {
                entry.InFlight = true;
            }
        }

        foreach (var entry in due)
        {
            var task = Task.Run(() => PollAsync(entry, _stop.Token), CancellationToken.None);
            lock (_gate)
            {
                _running.Add(task);
            }

            _ = ForgetAsync(task);
        }
    }

    private async Task ForgetAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _running.Remove(task);
            }
        }
    }

    private async Task PollAsync(ServerEntry entry, CancellationToken cancellationToken)
    {
        VmsServerObservation? observation = null;
        try
        {
            await _pollThrottle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                observation = await AskAsync(entry, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _pollThrottle.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Server đang dừng
        }
        catch (Exception ex)
        {
            _report($"Theo dõi VMS Pro {entry.Name}", ex);
            observation = entry.Watch.Fail(CameraStatusReason.VmsInvalidResponse, _time.GetUtcNow());
        }
        finally
        {
            Settle(entry, observation);
        }
    }

    private async Task<VmsServerObservation> AskAsync(ServerEntry entry, CancellationToken cancellationToken)
    {
        var (credential, problem) = _catalog.GetVmsCredential(entry.Id);
        if (credential is null)
        {
            LogChange(entry, problem?.Issue.ToString() ?? "Thiếu mật khẩu", null);
            return entry.Watch.Fail(CameraStatusReason.VmsPasswordMissing, _time.GetUtcNow());
        }

        IReadOnlyList<Guid> channels;
        lock (_gate)
        {
            channels = entry.Channels;
        }

        try
        {
            var states = await _vms.GetStatesAsync(credential, userInitiated: false, cancellationToken).ConfigureAwait(false);
            if (entry.Watch.ApplyStates(states, channels, _time.GetUtcNow()))
            {
                await AskListAsync(entry, credential, cancellationToken).ConfigureAwait(false);
            }

            LogChange(entry, null, null);
            return entry.Watch.Complete(_time.GetUtcNow());
        }
        catch (VmsProException ex)
        {
            LogChange(entry, ex.Error.ToString(), ex);
            return entry.Watch.Fail(VmsProErrors.ToReason(ex.Error), _time.GetUtcNow());
        }
    }

    /// <summary>Không lấy được danh sách kênh: trạng thái vẫn dùng được, chỉ chưa kết luận được các kênh báo -1.</summary>
    private async Task AskListAsync(ServerEntry entry, VmsProCredential credential, CancellationToken cancellationToken)
    {
        try
        {
            var list = await _vms.GetChannelsAsync(credential, userInitiated: false, cancellationToken).ConfigureAwait(false);
            entry.Watch.ApplyList(list, _time.GetUtcNow());
            entry.LastListError = null;
        }
        catch (VmsProException ex)
        {
            if (entry.LastListError != ex.Error)
            {
                entry.LastListError = ex.Error;
                _report($"Lấy danh sách camera từ VMS Pro {entry.Name} (theo dõi trạng thái)", ex);
            }

            entry.Watch.ApplyListError(VmsProErrors.ToReason(ex.Error), _time.GetUtcNow());
        }
    }

    /// <summary>Ghi log một lần khi lỗi xuất hiện / đổi và một lần khi hết lỗi — không ghi mỗi 15 giây.</summary>
    private void LogChange(ServerEntry entry, string? error, Exception? exception)
    {
        if (entry.LastError == error)
        {
            return;
        }

        entry.LastError = error;
        if (error is null)
        {
            _log($"VMS Pro {entry.Name} đã trả lời lại");
        }
        else if (exception is not null)
        {
            _report($"Theo dõi VMS Pro {entry.Name} (sẽ thử lại)", exception);
        }
        else
        {
            _log($"VMS Pro {entry.Name}: không có mật khẩu dùng được ({error})");
        }
    }

    private void Settle(ServerEntry entry, VmsServerObservation? observation)
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            entry.InFlight = false;
            if (observation is null)
            {
                return;   // đang dừng
            }

            entry.Observation = observation;
            entry.Backoff = observation.Error is null
                ? VmsInterval
                : TimeSpan.FromTicks(Math.Min(entry.Backoff.Ticks * 2, MaxBackoff.Ticks));
            entry.NextDue = now + entry.Backoff + (MaxJitter * _jitter());
        }
    }

    private void Publish(CameraCatalogState catalog)
    {
        Dictionary<Guid, VmsServerObservation> observations;
        lock (_gate)
        {
            observations = _servers.Values.Where(s => s.Observation is not null).ToDictionary(s => s.Id, s => s.Observation!);
        }

        // Đọc ảnh chụp luồng trước trạng thái Core: Core vừa lên phiên mới thì phiên khác nhau ⇒ chưa rõ, không so nhầm với luồng của phiên cũ
        var streams = _runtime?.Streams ?? DirectStreamSnapshot.Empty;
        var core = _runtime?.Core ?? VmsCoreStatus.Stopped;
        var next = _tracker.Update(catalog, observations, core, streams, _time.GetUtcNow());
        var current = Statuses;
        if (next.Count == current.Count && next.All(s => current.TryGetValue(s.Key, out var old) && old == s.Value))
        {
            return;   // không đổi ⇒ giao diện không vẽ lại
        }

        Volatile.Write(ref _statuses, next);
        Interlocked.Increment(ref _version);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TickInterval, _time);
        do
        {
            try
            {
                await TickAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Vòng theo dõi không được chết vì một lỗi bất ngờ
                _report("Theo dõi trạng thái camera", ex);
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
                {
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
        while (!cancellationToken.IsCancellationRequested);
    }

    /// <summary>Một máy chủ đang theo dõi. <see cref="Watch"/> và các trường Last* chỉ lần hỏi đang chạy dùng; còn lại trong khoá.</summary>
    private sealed class ServerEntry(Guid id, string name, VmsServerWatch watch, DateTimeOffset nextDue)
    {
        public Guid Id { get; } = id;

        public string Name { get; } = name;

        public VmsServerWatch Watch { get; } = watch;

        public IReadOnlyList<Guid> Channels { get; set; } = [];

        public DateTimeOffset NextDue { get; set; } = nextDue;

        public TimeSpan Backoff { get; set; } = VmsInterval;

        public bool InFlight { get; set; }

        public VmsServerObservation? Observation { get; set; }

        public string? LastError { get; set; }

        public VmsProError? LastListError { get; set; }
    }
}
