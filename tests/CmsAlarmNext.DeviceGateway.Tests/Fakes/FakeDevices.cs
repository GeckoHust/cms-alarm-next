using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Tests.Fakes;

/// <summary>Bộ thiết bị giả theo Host. Driver giả tra thiết bị theo <see cref="ConnectionSettings.Host"/>.</summary>
internal sealed class FakeDeviceHub
{
    public const string DriverKey = "fake";

    private readonly ConcurrentDictionary<string, FakeDevice> _devices = new(StringComparer.OrdinalIgnoreCase);

    public FakeDevice this[string host] => _devices.GetOrAdd(host, _ => new FakeDevice());

    public IDeviceDriver CreateDriver() => new FakeDriver(this);
}

/// <summary>Thiết bị giả: test đẩy tín hiệu, rút kết nối, điều khiển kết quả lệnh.</summary>
internal sealed class FakeDevice
{
    private readonly Lock _lock = new();
    private Channel<DriverSignal>? _session;
    private int _connectCount;

    public bool Reachable { get; set; } = true;

    public int ConnectCount => Volatile.Read(ref _connectCount);

    public bool IsAttached
    {
        get
        {
            lock (_lock)
            {
                return _session is not null;
            }
        }
    }

    /// <summary>Kết quả lệnh; mặc định thành công.</summary>
    public Func<DeviceCommand, CancellationToken, Task<CommandResult>> OnExecute { get; set; } =
        (command, _) => Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Succeeded));

    public void Send(DriverSignal signal)
    {
        lock (_lock)
        {
            if (_session is null || !_session.Writer.TryWrite(signal))
            {
                throw new InvalidOperationException("Thiết bị giả chưa có phiên kết nối");
            }
        }
    }

    /// <summary>Rút kết nối: luồng tín hiệu của phiên hiện tại kết thúc bằng lỗi.</summary>
    public void Drop()
    {
        lock (_lock)
        {
            _session?.Writer.TryComplete(new IOException("Thiết bị giả mất kết nối"));
            _session = null;
        }
    }

    internal Channel<DriverSignal> Attach()
    {
        if (!Reachable)
        {
            throw new IOException("Thiết bị giả không tới được");
        }

        var channel = Channel.CreateUnbounded<DriverSignal>();
        lock (_lock)
        {
            _session = channel;
        }

        Interlocked.Increment(ref _connectCount);
        return channel;
    }

    internal void Detach(Channel<DriverSignal> channel)
    {
        lock (_lock)
        {
            channel.Writer.TryComplete();
            if (ReferenceEquals(_session, channel))
            {
                _session = null;
            }
        }
    }
}

internal sealed class FakeDriver(FakeDeviceHub hub) : IDeviceDriver
{
    private FakeDevice? _device;
    private Channel<DriverSignal>? _channel;

    public string DriverKey => FakeDeviceHub.DriverKey;

    public bool IsConnected => _channel is not null;

    public Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
    {
        _device = hub[settings.Host];
        _channel = _device.Attach();
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<DriverSignal> ReadSignalsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = _channel ?? throw new InvalidOperationException("Chưa kết nối");
        await foreach (var signal in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return signal;
        }
    }

    public Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken cancellationToken) =>
        _device?.OnExecute(command, cancellationToken) ?? throw new InvalidOperationException("Chưa kết nối");

    public ValueTask DisposeAsync()
    {
        if (_device is not null && _channel is not null)
        {
            _device.Detach(_channel);
        }

        _channel = null;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Sink ghi lại mọi sự kiện theo thứ tự nhận.</summary>
internal sealed class RecordingSink : IDeviceSignalSink
{
    private readonly Lock _lock = new();
    private readonly List<DeviceGatewayEvent> _events = [];

    public IReadOnlyList<DeviceGatewayEvent> Events
    {
        get
        {
            lock (_lock)
            {
                return [.. _events];
            }
        }
    }

    public IReadOnlyList<T> OfType<T>()
        where T : DeviceGatewayEvent => [.. Events.OfType<T>()];

    public ValueTask PublishAsync(DeviceGatewayEvent gatewayEvent, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _events.Add(gatewayEvent);
        }

        return ValueTask.CompletedTask;
    }
}
