using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.UseCases;

namespace CmsAlarmNext.Server.Media;

/// <summary>
/// Giữ cho VMS Core kéo đúng các camera trực tiếp đang bật (CAM-04): luồng chính <c>cam{guid}</c> và luồng phụ <c>cam{guid}_sub</c>. Danh mục đổi ⇒ thêm / gỡ / thay;
/// Core khởi động lại ⇒ đăng ký lại có nhịp, camera đang online trước; lần kéo đầu hỏng ⇒ thử lại (Core đã xoá proxy); đã nhận mà vắng ⇒ <b>không</b> thêm lại
/// (Core tự kéo lại). Luật ở <see cref="ProxyRules"/>.
/// </summary>
internal sealed class DirectStreamManager : IAsyncDisposable
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TestCoreWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan TestRemoveTimeout = TimeSpan.FromSeconds(10);

    private readonly CameraCatalogService _catalog;
    private readonly IVmsCoreHost _core;
    private readonly Action<string, Exception> _report;
    private readonly TimeProvider _time;
    private readonly Func<double> _jitter;
    private readonly TimeSpan _testPollDelay;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _rebuildThrottle = new(ProxyRules.RebuildConcurrency, ProxyRules.RebuildConcurrency);
    private readonly SemaphoreSlim _retryThrottle = new(ProxyRules.RetryConcurrency, ProxyRules.RetryConcurrency);
    private readonly SemaphoreSlim _tickGate = new(1, 1);
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, UnreadableCamera> _unreadable = [];
    private readonly HashSet<string> _removals = new(StringComparer.Ordinal);
    private readonly HashSet<Task> _running = [];
    private DirectStreamSnapshot _snapshot = DirectStreamSnapshot.Empty;
    private IReadOnlyDictionary<string, VmsCoreStream> _streams = new Dictionary<string, VmsCoreStream>();
    private DateTimeOffset? _listedAt;
    private long _listSequence;
    private long _catalogVersion = -1;
    private long _session;
    private int _tests;
    private Task? _loop;

    public DirectStreamManager(
        CameraCatalogService catalog,
        IVmsCoreHost core,
        Action<string, Exception> report,
        TimeProvider? time = null,
        Func<double>? jitter = null,
        TimeSpan? testPollDelay = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _time = time ?? TimeProvider.System;
        _jitter = jitter ?? Random.Shared.NextDouble;
        _testPollDelay = testPollDelay ?? TimeSpan.FromMilliseconds(500);
    }

    /// <summary>Ảnh chụp mới nhất — trả ngay từ bộ nhớ.</summary>
    public DirectStreamSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public void Start() => _loop ??= Task.Run(() => RunAsync(_stop.Token));

    /// <summary>Camera cho hook xác thực người xem RTSP; null = không phải camera trực tiếp đang có.</summary>
    public HookCamera? FindHookCamera(Guid cameraId) =>
        _catalog.State.Cameras.TryGetValue(cameraId, out var row) && !row.Deleted && CameraRules.IsDirect(row.Settings.Type)
            ? new HookCamera(row.Settings.Enabled, row.Settings.Username, _catalog.ReadSecret(row.ProtectedPassword))
            : null;

    /// <summary>Kiểm tra một camera trực tiếp qua VMS Core: kéo thử luồng chính bằng luồng tạm, luôn gỡ luồng tạm.</summary>
    public async Task<DirectTestResult> TestAsync(CameraDraft draft, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (RtspUrls.Streams(draft) is not { } streams)
        {
            throw new ArgumentException("Chỉ kiểm tra camera trực tiếp qua VMS Core", nameof(draft));
        }

        Interlocked.Increment(ref _tests);
        try
        {
            _core.SetWanted(true);
            if (await WaitForCoreAsync(cancellationToken).ConfigureAwait(false) is not { } connection)
            {
                return new DirectTestResult(DirectTestOutcome.CoreUnavailable, Fault: _core.Status.Fault);
            }

            var name = CoreStreamName.ForTest(Guid.NewGuid());
            try
            {
                var reply = await connection.Api
                    .AddProxyAsync(name, RtspUrls.WithCredentials(streams.Main, draft.Username, password), cancellationToken).ConfigureAwait(false);
                return reply.Outcome switch
                {
                    AddProxyOutcome.Ok => new DirectTestResult(
                        DirectTestOutcome.Succeeded, Stream: await FindStreamAsync(connection, name, cancellationToken).ConfigureAwait(false)),
                    AddProxyOutcome.Failed => new DirectTestResult(DirectTestOutcome.Failed, reply.Failure),
                    _ => new DirectTestResult(DirectTestOutcome.Unknown),
                };
            }
            finally
            {
                // Không theo lệnh huỷ của người dùng: luồng tạm phải được gỡ, nếu không Core kéo camera mãi
                await RemoveTestStreamAsync(connection, name).ConfigureAwait(false);
            }
        }
        finally
        {
            Interlocked.Decrement(ref _tests);
        }
    }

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
            RefreshDesired();
            bool wanted;
            lock (_gate)
            {
                wanted = _entries.Count > 0;
            }

            _core.SetWanted(wanted || Volatile.Read(ref _tests) > 0);
            if (_core.Connection is { } connection)
            {
                var rebuilding = AdoptSession(connection.Session);
                await RefreshStreamsAsync(connection, cancellationToken).ConfigureAwait(false);
                ConfirmFromList(connection.Session);
                await RemoveStaleAsync(connection, cancellationToken).ConfigureAwait(false);
                await StartAddsAsync(connection, rebuilding, cancellationToken).ConfigureAwait(false);
            }

            Publish();
        }
        finally
        {
            _tickGate.Release();
        }
    }

    /// <summary>Chờ các lệnh thêm luồng đang chạy xong (test, lúc đóng).</summary>
    internal async Task DrainAsync()
    {
        Task[] running;
        lock (_gate)
        {
            running = [.. _running];
        }

        await Task.WhenAll(running).ConfigureAwait(false);
    }

    /// <summary>Đối chiếu với danh mục (chỉ khi danh mục đổi — giải mã mật khẩu không chạy mỗi nhịp).</summary>
    private void RefreshDesired()
    {
        var version = _catalog.Version;
        if (version == _catalogVersion || !_catalog.IsLoaded)
        {
            return;   // chưa nạp được danh mục: không gỡ luồng nào dựa trên danh mục rỗng
        }

        var state = _catalog.State;
        var now = _time.GetUtcNow();
        var desired = new Dictionary<string, (CameraRow Camera, string Url)>(StringComparer.Ordinal);
        var unreadable = new Dictionary<Guid, UnreadableCamera>();
        foreach (var row in state.Cameras.Values.Where(c => !c.Deleted && c.Settings.Enabled && CameraRules.IsDirect(c.Settings.Type)))
        {
            var secret = _catalog.ReadSecret(row.ProtectedPassword);
            if (secret.State == SecretState.Undecryptable)
            {
                unreadable[row.Id] = new UnreadableCamera(row.Revision, now);
                continue;
            }

            var streams = RtspUrls.Streams(row.Settings)!;
            desired[CoreStreamName.Of(row.Id)] = (row, RtspUrls.WithCredentials(streams.Main, row.Settings.Username, secret.Value));
            if (streams.Sub is { } sub)
            {
                desired[CoreStreamName.Of(row.Id, sub: true)] = (row, RtspUrls.WithCredentials(sub, row.Settings.Username, secret.Value));
            }
        }

        lock (_gate)
        {
            foreach (var name in _entries.Keys.Where(n => !desired.ContainsKey(n)).ToList())
            {
                _entries.Remove(name);
                _removals.Add(name);
            }

            foreach (var (name, (camera, url)) in desired)
            {
                _removals.Remove(name);
                if (_entries.TryGetValue(name, out var entry))
                {
                    entry.Update(camera.Revision, url, now);
                }
                else
                {
                    _entries[name] = new Entry(name, camera.Id, camera.Revision, url, now);
                }
            }

            foreach (var id in _unreadable.Keys.Where(id => !unreadable.ContainsKey(id)).ToList())
            {
                _unreadable.Remove(id);
            }

            foreach (var (id, value) in unreadable)
            {
                if (!_unreadable.TryGetValue(id, out var known) || known.Revision != value.Revision)
                {
                    _unreadable[id] = value;
                }
            }
        }

        _catalogVersion = version;
    }

    /// <summary>Core vừa lên phiên mới: mọi luồng cũ đã mất, đăng ký lại hết ngay (không chờ hẹn thử lại của phiên trước).</summary>
    private bool AdoptSession(long session)
    {
        lock (_gate)
        {
            if (session == _session)
            {
                return false;
            }

            var now = _time.GetUtcNow();
            _session = session;
            _removals.Clear();
            foreach (var entry in _entries.Values)
            {
                entry.StartSession(_streams.ContainsKey(entry.Name), now);
            }

            _streams = new Dictionary<string, VmsCoreStream>();
            _listedAt = null;
            return true;
        }
    }

    private async Task RefreshStreamsAsync(VmsCoreConnection connection, CancellationToken cancellationToken)
    {
        // Lỗi lấy danh sách ≠ danh sách rỗng: giữ số liệu cũ, ListedAt cũ đi ⇒ bộ theo dõi tự chuyển "chưa rõ"
        if (await connection.Api.GetStreamsAsync(cancellationToken).ConfigureAwait(false) is { } streams)
        {
            _streams = streams;
            _listedAt = _time.GetUtcNow();
            _listSequence++;
        }
    }

    /// <summary>Lần thêm có kết quả chưa rõ (camera chậm hơn 10 s) mà luồng đã lên ⇒ nhận ngay, không chờ lần thử lại.</summary>
    private void ConfirmFromList(long session)
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            foreach (var entry in _entries.Values.Where(e => !e.InFlight && e.Book is { Confirmed: false }
                && ProxyRules.Matches(e.Book, session, e.Url) && _streams.ContainsKey(e.Name)))
            {
                entry.Accept(session, entry.Url, now);
            }
        }
    }

    private async Task RemoveStaleAsync(VmsCoreConnection connection, CancellationToken cancellationToken)
    {
        List<string> removals;
        lock (_gate)
        {
            removals = [.. _removals];
        }

        foreach (var name in removals)
        {
            if (await connection.Api.RemoveProxyAsync(name, cancellationToken).ConfigureAwait(false))
            {
                lock (_gate)
                {
                    _removals.Remove(name);
                }
            }
        }
    }

    private async Task StartAddsAsync(VmsCoreConnection connection, bool rebuilding, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        List<Entry> due;
        lock (_gate)
        {
            due = [.. _entries.Values
                .Where(e => !e.InFlight && ProxyRules.ShouldAdd(e.Book, connection.Session, e.Url, e.NextAttempt, now))
                .OrderByDescending(e => e.WasOnline)
                .ThenBy(e => e.Name, StringComparer.Ordinal)];
            foreach (var entry in due)
            {
                entry.InFlight = true;
            }
        }

        foreach (var entry in due)
        {
            var first = !entry.AttemptedInSession;
            var task = Task.Run(() => AddAsync(entry, connection, first ? _rebuildThrottle : _retryThrottle, _stop.Token), CancellationToken.None);
            lock (_gate)
            {
                _running.Add(task);
            }

            _ = ForgetAsync(task);
            if (rebuilding)
            {
                await Task.Delay(ProxyRules.RebuildPacing, _time, cancellationToken).ConfigureAwait(false);
            }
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

    private async Task AddAsync(Entry entry, VmsCoreConnection connection, SemaphoreSlim throttle, CancellationToken cancellationToken)
    {
        try
        {
            // Trần trước: camera mất mạng giữ suất tới 10 s không chặn camera khoẻ (hai trần riêng)
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await AddOnceAsync(entry, connection, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                throttle.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Server đang dừng
        }
        catch (Exception ex)
        {
            // Không ghi link (có tài khoản) — tên luồng đủ để tra camera
            _report($"Đăng ký luồng {entry.Name} với VMS Core", ex);
            Settle(entry, connection.Session, entry.Url, e => e.Retry(_time.GetUtcNow() + ProxyRules.RetryDelay(null, _jitter())));
        }
        finally
        {
            lock (_gate)
            {
                entry.InFlight = false;
            }
        }
    }

    private async Task AddOnceAsync(Entry entry, VmsCoreConnection connection, CancellationToken cancellationToken)
    {
        string url;
        ProxyRecord? book;
        lock (_gate)
        {
            // Camera vừa bị tắt / xoá trong lúc xếp hàng
            if (!_entries.TryGetValue(entry.Name, out var current) || !ReferenceEquals(current, entry))
            {
                return;
            }

            entry.AttemptedInSession = true;
            url = entry.Url;
            book = entry.Book;
        }

        var reply = await connection.Api.AddProxyAsync(entry.Name, url, cancellationToken).ConfigureAwait(false);
        if (reply.Outcome == AddProxyOutcome.AlreadyExists)
        {
            bool? online = book is { Confirmed: false } && ProxyRules.Matches(book, connection.Session, url)
                ? (await connection.Api.GetStreamsAsync(cancellationToken).ConfigureAwait(false))?.ContainsKey(entry.Name)
                : null;
            switch (ProxyRules.DecideAlreadyExists(book, connection.Session, url, online))
            {
                case AlreadyExistsDecision.Accept:
                    Settle(entry, connection.Session, url, e => e.Accept(connection.Session, url, _time.GetUtcNow()));
                    return;
                case AlreadyExistsDecision.RetryLater:
                    Settle(entry, connection.Session, url, e => e.Retry(_time.GetUtcNow() + ProxyRules.RetryDelay(null, _jitter())));
                    return;
                default:
                    if (!await connection.Api.RemoveProxyAsync(entry.Name, cancellationToken).ConfigureAwait(false))
                    {
                        Settle(entry, connection.Session, url, e => e.Retry(_time.GetUtcNow() + ProxyRules.RetryDelay(null, _jitter())));
                        return;
                    }

                    lock (_gate)
                    {
                        entry.Book = null;
                    }

                    reply = await connection.Api.AddProxyAsync(entry.Name, url, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }

        var now = _time.GetUtcNow();
        switch (reply.Outcome)
        {
            case AddProxyOutcome.Ok:
                Settle(entry, connection.Session, url, e => e.Accept(connection.Session, url, now));
                break;
            case AddProxyOutcome.Failed:
                Settle(entry, connection.Session, url, e => e.Fail(reply.Failure, now, now + ProxyRules.RetryDelay(reply.Failure, _jitter())));
                break;
            default:
                // Chưa rõ: Core có thể đang kéo — ghi sổ "chưa xác nhận" để lần sau đối chiếu, không coi là hỏng
                Settle(entry, connection.Session, url, e =>
                {
                    e.Book = ProxyRules.MergeUnknownAdd(e.Book, connection.Session, url);
                    e.Retry(now + ProxyRules.RetryDelay(null, _jitter()));
                });
                break;
        }
    }

    /// <summary>Áp kết quả nếu còn đúng phiên Core, đúng link và camera còn đó; không thì kết quả đã cũ.</summary>
    private void Settle(Entry entry, long session, string url, Action<Entry> apply)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(entry.Name, out var current) || !ReferenceEquals(current, entry))
            {
                // Camera bị tắt / xoá giữa lúc gửi: Core có thể vừa nhận ⇒ phải gỡ
                if (session == _session && !_entries.ContainsKey(entry.Name))
                {
                    _removals.Add(entry.Name);
                }

                return;
            }

            if (session != _session)
            {
                return;
            }

            if (!string.Equals(entry.Url, url, StringComparison.Ordinal))
            {
                // Cấu hình đổi giữa lúc gửi: ghi lại Core đang giữ link cũ để lần sau thay
                entry.Book = new ProxyRecord(session, url, true);
                return;
            }

            apply(entry);
        }
    }

    private void Publish()
    {
        lock (_gate)
        {
            var cameras = _entries.Values
                .Where(e => e.Name == CoreStreamName.Of(e.CameraId))   // trạng thái camera theo luồng chính
                .ToDictionary(e => e.CameraId, e => e.ToView());
            foreach (var (id, value) in _unreadable)
            {
                cameras[id] = new DirectStreamView(id, value.Revision, DirectStreamPhase.PasswordUnreadable, null, value.Since);
            }

            Volatile.Write(ref _snapshot, new DirectStreamSnapshot(_core.Status, _listedAt, _listSequence, _streams, cameras));
        }
    }

    private async Task<VmsCoreConnection?> WaitForCoreAsync(CancellationToken cancellationToken)
    {
        var deadline = _time.GetUtcNow() + TestCoreWait;
        while (_core.Connection is null)
        {
            if (_core.Status.State == VmsCoreState.Failed || _time.GetUtcNow() >= deadline)
            {
                return null;
            }

            await Task.Delay(_testPollDelay, cancellationToken).ConfigureAwait(false);
        }

        return _core.Connection;
    }

    private async Task<VmsCoreStream?> FindStreamAsync(VmsCoreConnection connection, string name, CancellationToken cancellationToken)
    {
        for (var i = 0; i < 4; i++)
        {
            if (await connection.Api.GetStreamsAsync(cancellationToken).ConfigureAwait(false) is { } streams
                && streams.TryGetValue(name, out var stream) && stream.HasVideo)
            {
                return stream;
            }

            await Task.Delay(_testPollDelay, cancellationToken).ConfigureAwait(false);
        }

        return null;   // Core báo kéo được nhưng chưa thấy thông tin hình — vẫn là thành công, chỉ thiếu codec
    }

    private async Task RemoveTestStreamAsync(VmsCoreConnection connection, string name)
    {
        using var limit = new CancellationTokenSource(TestRemoveTimeout);
        try
        {
            for (var i = 0; i < 2; i++)
            {
                if (await connection.Api.RemoveProxyAsync(name, limit.Token).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Rơi xuống hàng chờ gỡ
        }

        lock (_gate)
        {
            if (connection.Session == _session)
            {
                _removals.Add(name);   // nhịp sau gỡ tiếp cho tới khi Core xác nhận
            }
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(PollInterval, _time);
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
                _report("Quản lý luồng camera trực tiếp", ex);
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

    private sealed record UnreadableCamera(long Revision, DateTimeOffset Since);

    /// <summary>Một luồng cần có trên Core. Mọi trường đọc / ghi trong khoá <c>_gate</c>.</summary>
    private sealed class Entry(string name, Guid cameraId, long revision, string url, DateTimeOffset since)
    {
        public string Name { get; } = name;

        public Guid CameraId { get; } = cameraId;

        public long Revision { get; private set; } = revision;

        /// <summary>Link đầy đủ (có tài khoản) — không ghi log.</summary>
        public string Url { get; private set; } = url;

        public ProxyRecord? Book { get; set; }

        public DateTimeOffset? NextAttempt { get; private set; }

        public bool InFlight { get; set; }

        public bool AttemptedInSession { get; set; }

        public bool WasOnline { get; private set; }

        private DirectStreamPhase Phase { get; set; } = DirectStreamPhase.Registering;

        private StreamFailure? Failure { get; set; }

        private DateTimeOffset Since { get; set; } = since;

        public void Update(long newRevision, string newUrl, DateTimeOffset now)
        {
            Revision = newRevision;
            if (!string.Equals(Url, newUrl, StringComparison.Ordinal))
            {
                Url = newUrl;
                Reset(now);
            }
        }

        public void StartSession(bool wasOnline, DateTimeOffset now)
        {
            WasOnline = wasOnline;
            AttemptedInSession = false;
            Book = null;
            Reset(now);
        }

        public void Accept(long session, string acceptedUrl, DateTimeOffset now)
        {
            Book = new ProxyRecord(session, acceptedUrl, true);
            NextAttempt = null;
            Enter(DirectStreamPhase.Registered, null, now);
        }

        public void Fail(StreamFailure? failure, DateTimeOffset now, DateTimeOffset nextAttempt)
        {
            Book = null;   // Core xoá proxy khi lần kéo đầu hỏng
            NextAttempt = nextAttempt;
            Enter(DirectStreamPhase.Failed, failure, now);
        }

        public void Retry(DateTimeOffset nextAttempt) => NextAttempt = nextAttempt;

        public DirectStreamView ToView() => new(CameraId, Revision, Phase, Failure, Since);

        private void Reset(DateTimeOffset now)
        {
            NextAttempt = null;
            Enter(DirectStreamPhase.Registering, null, now);
        }

        private void Enter(DirectStreamPhase phase, StreamFailure? failure, DateTimeOffset now)
        {
            if (Phase != phase)
            {
                Since = now;
            }

            Phase = phase;
            Failure = failure;
        }
    }
}
