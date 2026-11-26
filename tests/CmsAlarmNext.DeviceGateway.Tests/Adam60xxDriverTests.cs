using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Drivers.Adam;
using CmsAlarmNext.DeviceGateway.Tests.Fakes;

namespace CmsAlarmNext.DeviceGateway.Tests;

/// <summary>Driver ADAM-60xx với Modbus TCP server giả trên loopback (G1-B1). Không cần thiết bị.</summary>
public sealed class Adam60xxDriverTests : IAsyncLifetime
{
    private readonly FakeModbusServer _server = new();
    private readonly Adam60xxDriver _driver = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _driver.DisposeAsync();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task Snapshot_reads_inputs_from_coil_0_and_outputs_from_coil_16()
    {
        _server.Coils[1] = true;   // DI1
        _server.Coils[16] = true;  // DO0
        _server.Coils[6] = true;   // ngoài dải DI — không được đọc lẫn
        await ConnectAsync();

        var snapshot = await FirstSnapshotAsync();

        Assert.Equal([false, true, false, false, false, false], snapshot.Inputs);
        Assert.Equal([true, false, false, false, false, false], snapshot.Outputs);
        Assert.Equal(1, snapshot.NodeId);
        Assert.Contains(_server.Requests, r => r is { Function: 0x01, Address: 0, Value: 6 });
        Assert.Contains(_server.Requests, r => r is { Function: 0x01, Address: 16, Value: 6 });
    }

    [Fact]
    public async Task Set_output_writes_single_coil_at_16_plus_channel()
    {
        await ConnectAsync();

        var result = await _driver.ExecuteAsync(new SetOutputCommand(Guid.NewGuid(), 1, 3, true), CancellationToken.None);

        Assert.Equal(CommandOutcome.Succeeded, result.Outcome);
        Assert.True(_server.Coils[19]);
        Assert.Contains(_server.Requests, r => r is { Function: 0x05, Address: 19, Value: 0xFF00 });
    }

    [Fact]
    public async Task Device_exception_response_is_failed()
    {
        await ConnectAsync();
        _server.WriteException = 2;

        var result = await _driver.ExecuteAsync(new SetOutputCommand(Guid.NewGuid(), 1, 0, true), CancellationToken.None);

        Assert.Equal(CommandOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Hanging_device_makes_command_unknown_not_failed()
    {
        await ConnectAsync(requestTimeoutMs: 200);
        _server.HangOnWrite = true;

        var result = await _driver.ExecuteAsync(new SetOutputCommand(Guid.NewGuid(), 1, 0, true), CancellationToken.None);

        Assert.Equal(CommandOutcome.Unknown, result.Outcome);
        Assert.False(_driver.IsConnected);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public async Task Output_channel_out_of_range_is_failed_without_writing(int channel)
    {
        await ConnectAsync();

        var result = await _driver.ExecuteAsync(new SetOutputCommand(Guid.NewGuid(), 1, channel, true), CancellationToken.None);

        Assert.Equal(CommandOutcome.Failed, result.Outcome);
        Assert.DoesNotContain(_server.Requests, r => r.Function == 0x05);
    }

    [Fact]
    public async Task Command_before_connect_is_failed()
    {
        var result = await _driver.ExecuteAsync(new SetOutputCommand(Guid.NewGuid(), 1, 0, true), CancellationToken.None);

        Assert.Equal(CommandOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Unsupported_model_is_rejected_on_connect()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() => ConnectAsync(model: "Adam6050"));
    }

    [Fact]
    public async Task Node_id_comes_from_options()
    {
        await ConnectAsync(nodeId: 4);

        var snapshot = await FirstSnapshotAsync();

        Assert.Equal(4, snapshot.NodeId);
    }

    private static readonly Guid ConnectionId = Guid.Parse("00000000-0000-0000-0000-000000000009");

    [Fact]
    public async Task Engine_with_adam_driver_reports_baseline_change_and_output_command()
    {
        var registry = new CmsAlarmNext.DeviceGateway.Core.DriverRegistry();
        registry.Register(AdamDriverInfo.DriverKey, () => new Adam60xxDriver());
        var sink = new RecordingSink();
        await using var engine = new CmsAlarmNext.DeviceGateway.Core.DeviceGatewayEngine(
            registry, sink, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        var definition = new ConnectionDefinition(
            ConnectionId, AdamDriverInfo.DriverKey, new ConnectionSettings("127.0.0.1", _server.Port, TimeSpan.FromMilliseconds(100)), [new NodeDefinition(1, "Adam6060")]);
        await engine.ApplyAsync(new DeviceGatewayConfiguration(1, [definition]), CancellationToken.None);

        await Eventually(() => sink.OfType<PointChange>().Count == 12);
        Assert.All(sink.OfType<PointChange>(), c => Assert.True(c.IsBaseline));

        _server.Coils[2] = true;
        await Eventually(() => sink.OfType<PointChange>().Any(c => c is { Kind: PointKind.Input, Index: 2, OldValue: false, NewValue: true }));

        var result = await engine.ExecuteAsync(ConnectionId, new SetOutputCommand(Guid.NewGuid(), 1, 5, true), CancellationToken.None);
        Assert.Equal(CommandOutcome.Succeeded, result.Outcome);
        await Eventually(() => sink.OfType<PointChange>().Any(c => c is { Kind: PointKind.Output, Index: 5, NewValue: true }));
        Assert.True(_server.Coils[21]);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Điều kiện không đạt trong 10 s");
            await Task.Delay(20);
        }
    }

    private Task ConnectAsync(int requestTimeoutMs = 1000, string model = "Adam6060", int nodeId = 1) =>
        _driver.ConnectAsync(
            new ConnectionSettings(
                "127.0.0.1",
                _server.Port,
                TimeSpan.FromMilliseconds(100),
                new Dictionary<string, string>
                {
                    ["model"] = model,
                    ["nodeId"] = nodeId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["requestTimeoutMs"] = requestTimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture),
                }),
            CancellationToken.None);

    private async Task<PointSnapshot> FirstSnapshotAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var signal in _driver.ReadSignalsAsync(timeout.Token))
        {
            return Assert.IsType<PointSnapshot>(signal);
        }

        throw new InvalidOperationException("Không có ảnh chụp");
    }
}
