using System.Diagnostics;
using System.Globalization;
using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;
using CmsAlarmNext.DeviceGateway.Drivers.Adam;
using CmsAlarmNext.DeviceProbe;
using Microsoft.Extensions.Logging;

// DeviceProbe — chạy thử driver độc lập, không cần Server. Lệnh ghi thiết bị bắt buộc --allow-output.
// KHÔNG chạy khi CMS cũ / tiện ích Advantech đang kết nối cùng bộ ADAM.
const string Usage = """
    Cách dùng:
      DeviceProbe --info                                      liệt kê model driver hỗ trợ (không kết nối thiết bị)
      DeviceProbe --watch   --host <ip> [--seconds N] [--poll 300]    in sự kiện Device Gateway (chỉ đọc)
      DeviceProbe --set-output <kênh> <on|off> --host <ip> --allow-output     bật/tắt một DO, đọc lại
      DeviceProbe --latency --host <ip> --allow-output [--do 0] [--di 0] [--count 10] [--poll 100]
                                                              đo DO→DI (cần nối dây DO sang DI)
    """;

var probeArgs = new ProbeArgs(args);
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

try
{
    if (probeArgs.Has("info"))
    {
        return Info();
    }

    if (probeArgs.Has("watch"))
    {
        return await WatchAsync(probeArgs, cancel.Token);
    }

    if (probeArgs.Has("set-output"))
    {
        return await SetOutputAsync(probeArgs, cancel.Token);
    }

    if (probeArgs.Has("latency"))
    {
        return await LatencyAsync(probeArgs, cancel.Token);
    }

    Console.WriteLine(Usage);
    return 1;
}
catch (OperationCanceledException) when (cancel.IsCancellationRequested)
{
    Console.WriteLine("Đã dừng (Ctrl+C).");
    return 130;
}
catch (Exception ex) when (ex is ArgumentException or FormatException)
{
    Console.WriteLine("Lỗi tham số: " + ex.Message);
    Console.WriteLine(Usage);
    return 1;
}
catch (Exception ex) when (ex is TimeoutException or IOException or System.Net.Sockets.SocketException)
{
    Console.WriteLine("Lỗi kết nối thiết bị: " + ex.Message);
    return 5;
}

static int Info()
{
    Console.WriteLine($"Driver: {AdamDriverInfo.DriverKey} (Modbus TCP, FC01 / FC05)");
    foreach (var model in Adam60xxModel.Supported.Values)
    {
        Console.WriteLine($"  {model.Name}: {model.InputCount} DI (coil {model.InputAddress}…), {model.OutputCount} DO (coil {model.OutputAddress}…)");
    }

    return 0;
}

static async Task<int> WatchAsync(ProbeArgs a, CancellationToken cancellationToken)
{
    await using var probe = Probe.Start(a, a.GetInt("poll", 300));
    var seconds = a.GetInt("seconds", 0);
    Console.WriteLine(seconds > 0 ? $"Theo dõi {seconds} s…" : "Theo dõi tới khi Ctrl+C…");
    await Task.Delay(seconds > 0 ? TimeSpan.FromSeconds(seconds) : Timeout.InfiniteTimeSpan, cancellationToken);
    return 0;
}

static async Task<int> SetOutputAsync(ProbeArgs a, CancellationToken cancellationToken)
{
    RequireAllowOutput(a);
    var channel = int.Parse(a.Require("set-output"), CultureInfo.InvariantCulture);
    var on = a.Positional.FirstOrDefault()?.ToLowerInvariant() switch
    {
        "on" => true,
        "off" => false,
        _ => throw new ArgumentException("Trạng thái phải là on hoặc off"),
    };

    await using var probe = Probe.Start(a, a.GetInt("poll", 300));
    await probe.WaitConnectedAsync(cancellationToken);

    var readBack = probe.Sink.WaitFor(e => e is PointChange { Kind: PointKind.Output } p && p.Index == channel && p.NewValue == on);
    var command = new SetOutputCommand(Guid.NewGuid(), 1, channel, on);
    var stopwatch = Stopwatch.StartNew();
    var result = await probe.Engine.ExecuteAsync(probe.ConnectionId, command, cancellationToken);
    Console.WriteLine($"Lệnh DO{channel} = {(on ? "ON" : "off")}: {result.Outcome} {result.Detail} ({stopwatch.ElapsedMilliseconds} ms)");

    var completed = await Task.WhenAny(readBack, Task.Delay(TimeSpan.FromSeconds(3), cancellationToken));
    Console.WriteLine(completed == readBack
        ? $"Đọc lại: DO{channel} = {(on ? "ON" : "off")} sau {stopwatch.ElapsedMilliseconds} ms — ĐÚNG"
        : $"Đọc lại: không thấy DO{channel} đổi sang {(on ? "ON" : "off")} trong 3 s (có thể đã ở trạng thái đó từ trước — xem dòng đọc nền)");
    return result.Outcome == CommandOutcome.Succeeded ? 0 : 3;
}

static async Task<int> LatencyAsync(ProbeArgs a, CancellationToken cancellationToken)
{
    RequireAllowOutput(a);
    var doChannel = a.GetInt("do", 0);
    var diChannel = a.GetInt("di", 0);
    var count = a.GetInt("count", 10);
    var poll = a.GetInt("poll", 100);

    await using var probe = Probe.Start(a, poll);
    await probe.WaitConnectedAsync(cancellationToken);
    probe.Sink.Quiet = true;

    var samples = new List<double>();
    try
    {
        for (var i = 0; i < count * 2; i++)
        {
            var on = i % 2 == 0;
            var seen = probe.Sink.WaitFor(e => e is PointChange { Kind: PointKind.Input, IsBaseline: false } p
                                               && p.Index == diChannel && p.NewValue == on);
            var stopwatch = Stopwatch.StartNew();
            var result = await probe.Engine.ExecuteAsync(probe.ConnectionId, new SetOutputCommand(Guid.NewGuid(), 1, doChannel, on), cancellationToken);
            if (result.Outcome != CommandOutcome.Succeeded)
            {
                Console.WriteLine($"Lệnh lỗi: {result.Outcome} {result.Detail}");
                return 3;
            }

            if (await Task.WhenAny(seen, Task.Delay(TimeSpan.FromSeconds(3), cancellationToken)) != seen)
            {
                Console.WriteLine($"DI{diChannel} không đổi trong 3 s sau khi đặt DO{doChannel} = {(on ? "ON" : "off")} — kiểm dây nối DO→DI.");
                return 4;
            }

            samples.Add(stopwatch.Elapsed.TotalMilliseconds);
            Console.WriteLine($"#{i + 1,2} DO{doChannel}={(on ? "ON " : "off")} → DI{diChannel}: {stopwatch.Elapsed.TotalMilliseconds,7:0.0} ms");
            await Task.Delay(200, cancellationToken);
        }
    }
    finally
    {
        // An toàn: luôn trả DO về off.
        var off = await probe.Engine.ExecuteAsync(probe.ConnectionId, new SetOutputCommand(Guid.NewGuid(), 1, doChannel, false), CancellationToken.None);
        Console.WriteLine($"Trả DO{doChannel} về off: {off.Outcome}");
    }

    Console.WriteLine($"Độ trễ DO→DI (gồm chu kỳ đọc {poll} ms): min {samples.Min():0.0} / tb {samples.Average():0.0} / max {samples.Max():0.0} ms, n = {samples.Count}");
    return 0;
}

static void RequireAllowOutput(ProbeArgs a)
{
    if (!a.Has("allow-output"))
    {
        throw new ArgumentException("Lệnh ghi thiết bị cần --allow-output");
    }
}

/// <summary>Một DeviceGatewayEngine thật chạy driver ADAM mới với một kết nối.</summary>
internal sealed class Probe : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _run;
    private readonly Task<DeviceGatewayEvent> _connected;

    private Probe(ProbeArgs a, int pollMs)
    {
        var host = a.Require("host");
        var port = a.GetInt("port", 502);
        var registry = new DriverRegistry();
        registry.Register(AdamDriverInfo.DriverKey, () => new Adam60xxDriver());
        var loggerFactory = new ConsoleLoggerFactory(a.Has("verbose") ? LogLevel.Debug : LogLevel.Warning);
        Engine = new DeviceGatewayEngine(registry, Sink, loggerFactory);

        var definition = new ConnectionDefinition(
            ConnectionId,
            AdamDriverInfo.DriverKey,
            new ConnectionSettings(host, port, TimeSpan.FromMilliseconds(pollMs)),
            [new NodeDefinition(1, "Adam6060")]);
        _connected = Sink.WaitFor(e => e is ConnectionStatusChange { State: ConnectionState.Connected });
        _run = Engine.RunAsync(new StaticConfigurationSource(new DeviceGatewayConfiguration(1, [definition])), _stop.Token);
        Console.WriteLine($"Device Gateway → {host}:{port}, chu kỳ {pollMs} ms, mã kết nối {ConnectionId}");
    }

    /// <summary>Mã kết nối sinh mới mỗi lần chạy (DG-01: mã kết nối kiểu Guid).</summary>
    public Guid ConnectionId { get; } = Guid.NewGuid();

    public ConsoleSink Sink { get; } = new();

    public DeviceGatewayEngine Engine { get; }

    public static Probe Start(ProbeArgs a, int pollMs) => new(a, pollMs);

    public async Task WaitConnectedAsync(CancellationToken cancellationToken)
    {
        if (await Task.WhenAny(_connected, Task.Delay(TimeSpan.FromSeconds(15), cancellationToken)) != _connected)
        {
            throw new TimeoutException("Không kết nối được thiết bị trong 15 s");
        }

        // Chờ thêm một chu kỳ để lần đọc nền in xong.
        await Task.Delay(500, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _run;
        await Engine.DisposeAsync();
        _stop.Dispose();
    }
}
