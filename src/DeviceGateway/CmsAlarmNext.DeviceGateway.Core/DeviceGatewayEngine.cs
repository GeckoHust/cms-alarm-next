using System.Collections.Concurrent;
using CmsAlarmNext.DeviceGateway.Abstractions;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>
/// Lõi Device Gateway: áp cấu hình từ Directory, mỗi kết nối bật một worker, chuyển lệnh tới đúng kết nối.
/// Server (G1-I1) chạy <see cref="RunAsync"/> trong một hosted service và cài <c>IDeviceCommandSender</c> gọi <see cref="ExecuteAsync"/>.
/// </summary>
public sealed class DeviceGatewayEngine : IAsyncDisposable
{
    private readonly DriverRegistry _registry;
    private readonly IDeviceSignalSink _sink;
    private readonly DeviceGatewayOptions _options;
    private readonly TimeProvider _time;
    private readonly Func<double> _random;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _applyLock = new(1, 1);
    private readonly ConnectPacer _pacer;
    private readonly ConcurrentDictionary<Guid, ConnectionWorker> _workers = new();
    private readonly Dictionary<Guid, ConnectionRuntimeState> _states = [];
    private readonly Dictionary<Guid, SequenceCounter> _sequences = [];
    private long? _appliedVersion;

    public DeviceGatewayEngine(
        DriverRegistry registry,
        IDeviceSignalSink sink,
        ILoggerFactory loggerFactory,
        DeviceGatewayOptions? options = null,
        TimeProvider? time = null,
        Func<double>? random = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _registry = registry;
        _sink = sink;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<DeviceGatewayEngine>();
        _options = options ?? new DeviceGatewayOptions();
        _time = time ?? TimeProvider.System;
        _random = random ?? Random.Shared.NextDouble;
        _pacer = new ConnectPacer(_options.ConnectSpacing, _time);
    }

    /// <summary>Mã các kết nối đang có worker chạy.</summary>
    public IReadOnlyCollection<Guid> ActiveConnectionIds => [.. _workers.Keys];

    /// <summary>
    /// Theo dõi cấu hình và áp từng bản mới tới khi huỷ. Nguồn cấu hình lỗi → ghi log, giữ các kết nối đang chạy, thử theo dõi lại có backoff.
    /// Khi kết thúc dừng mọi kết nối.
    /// </summary>
    public async Task RunAsync(IDeviceGatewayConfigurationSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            var attempt = 0;
            while (true)
            {
                try
                {
                    await foreach (var configuration in source.WatchAsync(cancellationToken).ConfigureAwait(false))
                    {
                        attempt = 0;
                        await ApplyAsync(configuration, cancellationToken).ConfigureAwait(false);
                    }

                    // Nguồn kết thúc mà không huỷ: giữ nguyên kết nối, theo dõi lại.
                    _logger.LogWarning("Nguồn cấu hình Device Gateway kết thúc — theo dõi lại");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Nguồn cấu hình Device Gateway lỗi — giữ các kết nối đang chạy, thử lại");
                }

                var delay = BackoffPolicy.GetDelay(attempt++, _random(), _options);
                await Task.Delay(delay, _time, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Server dừng.
        }
        finally
        {
            await StopAllAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Áp một bản cấu hình: chỉ khởi động lại kết nối có thay đổi. Bản cũ hơn hoặc trùng phiên bản bị bỏ qua.</summary>
    public async Task ApplyAsync(DeviceGatewayConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        await _applyLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_appliedVersion is { } applied && configuration.Version <= applied)
            {
                _logger.LogInformation("Bỏ qua cấu hình phiên bản {Version} (đã áp {Applied})", configuration.Version, applied);
                return;
            }

            var desired = new Dictionary<Guid, ConnectionDefinition>();
            foreach (var connection in configuration.Connections.Where(c => c.Enabled))
            {
                if (!desired.TryAdd(connection.ConnectionId, connection))
                {
                    _logger.LogError("Cấu hình phiên bản {Version} có kết nối {ConnectionId} trùng — chỉ dùng định nghĩa đầu tiên",
                        configuration.Version, connection.ConnectionId);
                }
            }

            // Kết nối bị xoá hoặc tắt: dừng, bỏ trạng thái (bật lại = thiết bị mới, đọc nền lại).
            foreach (var connectionId in _workers.Keys.Where(id => !desired.ContainsKey(id)).ToList())
            {
                await StopWorkerAsync(connectionId, cancellationToken).ConfigureAwait(false);
                _states.Remove(connectionId);
                _logger.LogInformation("Kết nối {ConnectionId}: dừng (bị xoá / tắt trong cấu hình)", connectionId);
            }

            foreach (var definition in desired.Values)
            {
                var state = GetOrCreateState(definition.ConnectionId);
                if (_workers.TryGetValue(definition.ConnectionId, out var current))
                {
                    var change = ConnectionDefinitionComparer.Compare(current.Definition, definition);
                    if (change == ConnectionDefinitionChange.None)
                    {
                        continue;
                    }

                    await StopWorkerAsync(definition.ConnectionId, cancellationToken).ConfigureAwait(false);
                    if (change == ConnectionDefinitionChange.Identity)
                    {
                        state.ResetForNewDefinition();
                    }

                    _logger.LogInformation("Kết nối {ConnectionId}: áp định nghĩa mới ({Change})", definition.ConnectionId, change);
                }

                StartWorker(definition, state);
            }

            _appliedVersion = configuration.Version;
        }
        finally
        {
            _applyLock.Release();
        }
    }

    /// <summary>
    /// Gửi lệnh tới kết nối. Kết nối không có / chưa sẵn sàng → <see cref="CommandOutcome.Failed"/> ngay;
    /// lệnh có thể đã tới thiết bị mà không rõ kết quả → <see cref="CommandOutcome.Unknown"/>, sau đó phát <see cref="CommandCompleted"/>.
    /// </summary>
    public Task<CommandResult> ExecuteAsync(Guid connectionId, DeviceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _workers.TryGetValue(connectionId, out var worker)
            ? worker.ExecuteAsync(command, cancellationToken)
            : Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Failed, "Kết nối không có hoặc đang tắt"));
    }

    public async ValueTask DisposeAsync()
    {
        await StopAllAsync().ConfigureAwait(false);
        _applyLock.Dispose();
    }

    private ConnectionRuntimeState GetOrCreateState(Guid connectionId)
    {
        if (!_states.TryGetValue(connectionId, out var state))
        {
            if (!_sequences.TryGetValue(connectionId, out var sequence))
            {
                sequence = new SequenceCounter();
                _sequences.Add(connectionId, sequence);
            }

            state = new ConnectionRuntimeState(sequence);
            _states.Add(connectionId, state);
        }

        return state;
    }

    private void StartWorker(ConnectionDefinition definition, ConnectionRuntimeState state)
    {
        var worker = new ConnectionWorker(
            definition, state, _registry, _sink, _options, _time, _random, _loggerFactory.CreateLogger<ConnectionWorker>(), _pacer);
        _workers[definition.ConnectionId] = worker;
        worker.Start();
    }

    private async Task StopWorkerAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        if (_workers.TryRemove(connectionId, out var worker))
        {
            await worker.StopAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task StopAllAsync()
    {
        var workers = _workers.Values.ToList();
        _workers.Clear();

        // Server đang dừng: không chờ sink vô hạn khi phát CommandCompleted cuối.
        using var timeout = new CancellationTokenSource(_options.StopTimeout, _time);
        try
        {
            await Task.WhenAll(workers.Select(w => w.StopAsync(timeout.Token))).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Dừng Device Gateway: hết thời gian chờ các kết nối dừng");
        }
    }
}
