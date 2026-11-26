using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using CmsAlarmNext.DeviceGateway.Abstractions;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.DeviceProbe;

/// <summary>Tham số dòng lệnh dạng <c>--ten gia-tri</c> / cờ <c>--ten</c>.</summary>
internal sealed class ProbeArgs
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    public ProbeArgs(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                Positional.Add(args[i]);
                continue;
            }

            var hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            _values[args[i][2..]] = hasValue ? args[++i] : null;
        }
    }

    public List<string> Positional { get; } = [];

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Get(string name) => _values.TryGetValue(name, out var value) ? value : null;

    public string Require(string name) =>
        Get(name) ?? throw new ArgumentException($"Thiếu --{name}");

    public int GetInt(string name, int defaultValue) =>
        Get(name) is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : defaultValue;
}

/// <summary>Sink in sự kiện ra console và cho phép chờ sự kiện thoả điều kiện.</summary>
internal sealed class ConsoleSink : IDeviceSignalSink
{
    private readonly ConcurrentBag<Waiter> _waiters = [];

    public bool Quiet { get; set; }

    public ValueTask PublishAsync(DeviceGatewayEvent gatewayEvent, CancellationToken cancellationToken)
    {
        if (!Quiet)
        {
            Console.WriteLine($"{gatewayEvent.OccurredAt.ToLocalTime():HH:mm:ss.fff}  {Describe(gatewayEvent)}");
        }

        foreach (var waiter in _waiters)
        {
            if (!waiter.Completion.Task.IsCompleted && waiter.Predicate(gatewayEvent))
            {
                waiter.Completion.TrySetResult(gatewayEvent);
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Đăng ký chờ trước khi gây ra sự kiện (tránh lỡ sự kiện tới sớm).</summary>
    public Task<DeviceGatewayEvent> WaitFor(Func<DeviceGatewayEvent, bool> predicate)
    {
        var waiter = new Waiter(predicate);
        _waiters.Add(waiter);
        return waiter.Completion.Task;
    }

    private static string Describe(DeviceGatewayEvent e) => e switch
    {
        PointChange p => $"{(p.Kind == PointKind.Input ? "DI" : "DO")}{p.Index}: " +
                         (p.IsBaseline ? $"đọc nền = {OnOff(p.NewValue)}" : $"{OnOff(p.OldValue!.Value)} → {OnOff(p.NewValue)}") +
                         $"  (#{p.Sequence})",
        ConnectionStatusChange s => $"Kết nối: {s.State} {s.Detail}",
        CommandCompleted c => $"Đối soát lệnh {c.Result.CommandId}: {c.Result.Outcome} {c.Result.Detail}",
        _ => e.ToString(),
    };

    private static string OnOff(bool value) => value ? "ON" : "off";

    private sealed record Waiter(Func<DeviceGatewayEvent, bool> Predicate)
    {
        public TaskCompletionSource<DeviceGatewayEvent> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

/// <summary>Nguồn cấu hình cố định một kết nối (DeviceProbe không có Directory).</summary>
internal sealed class StaticConfigurationSource(DeviceGatewayConfiguration configuration) : IDeviceGatewayConfigurationSource
{
    public ValueTask<DeviceGatewayConfiguration> GetCurrentAsync(CancellationToken cancellationToken) => ValueTask.FromResult(configuration);

    public async IAsyncEnumerable<DeviceGatewayConfiguration> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return configuration;
        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Logger console tối thiểu (không thêm gói Microsoft.Extensions.Logging.Console).</summary>
internal sealed class ConsoleLoggerFactory(LogLevel minimumLevel) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => new ConsoleLogger(categoryName, minimumLevel);

    public void AddProvider(ILoggerProvider provider)
    {
    }

    public void Dispose()
    {
    }

    private sealed class ConsoleLogger(string category, LogLevel minimumLevel) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= minimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var name = category[(category.LastIndexOf('.') + 1)..];
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  [{logLevel}] {name}: {formatter(state, exception)}");
            if (exception is not null)
            {
                Console.WriteLine("    " + exception.Message);
            }
        }
    }
}
