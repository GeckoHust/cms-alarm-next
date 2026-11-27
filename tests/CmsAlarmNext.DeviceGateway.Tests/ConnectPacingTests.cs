using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;
using CmsAlarmNext.DeviceGateway.Tests.Fakes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.DeviceGateway.Tests;

/// <summary>
/// DG-02 (bổ sung B + D): giãn nhịp bắt đầu kết nối để nhiều thiết bị không dồn cùng lúc; thử lại hỏng liên tiếp không làm tràn log.
/// Thời gian giả, driver giả — không mở mạng.
/// </summary>
public sealed class ConnectPacingTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Pacer_hands_out_turns_spaced_apart_and_resets_when_idle()
    {
        var time = new FakeTimeProvider(Start);
        var pacer = new ConnectPacer(TimeSpan.FromMilliseconds(50), time);

        Assert.Equal([0, 50, 100], new[] { pacer.Reserve(), pacer.Reserve(), pacer.Reserve() }.Select(t => t.TotalMilliseconds));

        // Lâu không ai xin: lượt kế tiếp được ngay
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.Zero, pacer.Reserve());
    }

    [Fact]
    public void Zero_spacing_never_waits()
    {
        var pacer = new ConnectPacer(TimeSpan.Zero, new FakeTimeProvider(Start));

        Assert.All(Enumerable.Range(0, 5), _ => Assert.Equal(TimeSpan.Zero, pacer.Reserve()));
    }

    [Fact]
    public async Task Many_connections_start_one_per_spacing_not_all_at_once()
    {
        var time = new FakeTimeProvider(Start);
        var hub = new FakeDeviceHub();
        var registry = new DriverRegistry();
        registry.Register(FakeDeviceHub.DriverKey, hub.CreateDriver);
        var options = new DeviceGatewayOptions { StartupJitter = TimeSpan.Zero, ConnectSpacing = TimeSpan.FromMilliseconds(100) };
        await using var engine = new DeviceGatewayEngine(registry, new RecordingSink(), Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance,
            options, time, () => 0.5);
        var hosts = Enumerable.Range(0, 10).Select(i => $"adam-{i}").ToList();

        await engine.ApplyAsync(new DeviceGatewayConfiguration(1, [.. hosts.Select(Definition)]), CancellationToken.None);

        int Connected() => hosts.Sum(h => hub[h].ConnectCount);
        await Eventually(() => Connected() == 1);
        await Task.Delay(50);
        Assert.Equal(1, Connected());

        for (var expected = 2; expected <= hosts.Count; expected++)
        {
            time.Advance(TimeSpan.FromMilliseconds(100));
            await Eventually(() => Connected() == expected);
            await Task.Delay(10);
            Assert.Equal(expected, Connected());
        }
    }

    [Fact]
    public async Task Repeated_connect_failures_log_one_warning_then_only_debug()
    {
        var time = new FakeTimeProvider(Start);
        var hub = new FakeDeviceHub();
        hub["dead"].Reachable = false;
        var registry = new DriverRegistry();
        registry.Register(FakeDeviceHub.DriverKey, hub.CreateDriver);
        var logs = new RecordingLoggerFactory();
        var sink = new RecordingSink();
        var options = new DeviceGatewayOptions { StartupJitter = TimeSpan.Zero, ConnectSpacing = TimeSpan.Zero };
        await using var engine = new DeviceGatewayEngine(registry, sink, logs, options, time, () => 0.5);

        await engine.ApplyAsync(new DeviceGatewayConfiguration(1, [Definition("dead")]), CancellationToken.None);

        // Backoff 1, 2, 4, 8, 16 s (random = 0.5 ⇒ không lệch): đẩy thời gian từng bước nhỏ tới khi đã thử ≥ 5 lần
        await Eventually(() => logs.Count(LogLevel.Debug, "thử kết nối lại") >= 5, time);

        Assert.Equal(1, logs.Count(LogLevel.Warning, "mất kết nối"));
        Assert.Contains(sink.OfType<ConnectionStatusChange>(), s => s.State == ConnectionState.Disconnected);
        Assert.Equal(1, logs.Count(LogLevel.Information, "Disconnected"));
        Assert.True(logs.Count(LogLevel.Debug, "mất kết nối") >= 4);
    }

    private static ConnectionDefinition Definition(string host) =>
        new(Guid.NewGuid(), FakeDeviceHub.DriverKey, new ConnectionSettings(host, 502, TimeSpan.Zero), [new NodeDefinition(1, "Adam6060")]);

    private static async Task Eventually(Func<bool> condition, FakeTimeProvider? advance = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Điều kiện không đạt trong 10 s");
            advance?.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Delay(2);
        }
    }

    /// <summary>Ghi lại mức + nội dung log (đủ để đếm).</summary>
    private sealed class RecordingLoggerFactory : ILoggerFactory, ILogger
    {
        private readonly List<(LogLevel Level, string Message)> _entries = [];

        public int Count(LogLevel level, string text)
        {
            lock (_entries)
            {
                return _entries.Count(e => e.Level == level && e.Message.Contains(text, StringComparison.Ordinal));
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_entries)
            {
                _entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}
