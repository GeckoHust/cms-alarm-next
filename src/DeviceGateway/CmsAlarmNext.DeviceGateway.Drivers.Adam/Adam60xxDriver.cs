using System.Globalization;
using System.Runtime.CompilerServices;
using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Drivers.Adam;

/// <summary>Bảng địa chỉ Modbus (địa chỉ giao thức, đánh số từ 0) của một model ADAM-60xx.</summary>
public sealed record Adam60xxModel(string Name, ushort InputAddress, int InputCount, ushort OutputAddress, int OutputCount)
{
    /// <summary>
    /// ADAM-6060: 6 DI / 6 DO. Driver cũ dùng thư viện Advantech đánh số từ 1: DI = coil 1, DO = coil 17
    /// (<c>Adam60xx.cs</c>, <c>RefreshDIO</c> / <c>SetOutput</c>) → địa chỉ giao thức DI 0, DO 16. Đã đối chiếu trên ADAM-6060 thật 2026-11-20 (G1-B1).
    /// </summary>
    public static readonly Adam60xxModel Adam6060 = new("Adam6060", 0, 6, 16, 6);

    /// <summary>ADAM-6060W: cùng bảng địa chỉ với ADAM-6060 (driver cũ dùng chung đường đọc).</summary>
    public static readonly Adam60xxModel Adam6060W = Adam6060 with { Name = "Adam6060W" };

    /// <summary>Model đã hỗ trợ. Thêm model = thêm dòng sau khi đối chiếu trên thiết bị thật.</summary>
    public static IReadOnlyDictionary<string, Adam60xxModel> Supported { get; } =
        new Dictionary<string, Adam60xxModel>(StringComparer.OrdinalIgnoreCase)
        {
            [Adam6060.Name] = Adam6060,
            [Adam6060W.Name] = Adam6060W,
        };
}

/// <summary>
/// Driver ADAM-60xx qua Modbus TCP (kết nối trực tiếp, không qua thư viện Advantech).
/// <c>ConnectionSettings.Options</c>: <c>model</c> (mặc định Adam6060), <c>nodeId</c> (mặc định 1),
/// <c>unitId</c> (mặc định 1), <c>requestTimeoutMs</c> (mặc định 1000 như driver cũ).
/// </summary>
public sealed class Adam60xxDriver : IDeviceDriver
{
    /// <summary>Chu kỳ đọc tối thiểu — tránh dồn yêu cầu vào thiết bị khi cấu hình sai.</summary>
    public static readonly TimeSpan MinimumPollInterval = TimeSpan.FromMilliseconds(100);

    private readonly TimeProvider _time;
    private ModbusTcpClient? _client;
    private Adam60xxModel? _model;
    private int _nodeId = 1;
    private TimeSpan _pollInterval;

    public Adam60xxDriver()
        : this(TimeProvider.System)
    {
    }

    public Adam60xxDriver(TimeProvider time)
    {
        _time = time;
    }

    public string DriverKey => AdamDriverInfo.DriverKey;

    public bool IsConnected => _client?.IsConnected == true;

    public async Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var modelName = GetOption(settings, "model") ?? Adam60xxModel.Adam6060.Name;
        if (!Adam60xxModel.Supported.TryGetValue(modelName, out var model))
        {
            throw new NotSupportedException(
                $"Model '{modelName}' chưa hỗ trợ (hỗ trợ: {string.Join(", ", Adam60xxModel.Supported.Keys)})");
        }

        var unitId = byte.Parse(GetOption(settings, "unitId") ?? "1", CultureInfo.InvariantCulture);
        var timeoutMs = int.Parse(GetOption(settings, "requestTimeoutMs") ?? "1000", CultureInfo.InvariantCulture);
        _nodeId = int.Parse(GetOption(settings, "nodeId") ?? "1", CultureInfo.InvariantCulture);
        _pollInterval = settings.PollInterval < MinimumPollInterval ? MinimumPollInterval : settings.PollInterval;
        _model = model;

        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
        }

        var client = new ModbusTcpClient(TimeSpan.FromMilliseconds(timeoutMs), unitId);
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _client = client;
    }

    /// <summary>Đọc DI + DO mỗi chu kỳ. Lỗi đọc ném ra ngoài — Device Gateway coi là mất kết nối và kết nối lại.</summary>
    public async IAsyncEnumerable<DriverSignal> ReadSignalsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var client = _client ?? throw new InvalidOperationException("Chưa kết nối");
        var model = _model!;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var startedAt = _time.GetTimestamp();

            var inputs = await client.ReadCoilsAsync(model.InputAddress, (ushort)model.InputCount, cancellationToken).ConfigureAwait(false);
            var outputs = await client.ReadCoilsAsync(model.OutputAddress, (ushort)model.OutputCount, cancellationToken).ConfigureAwait(false);
            yield return new PointSnapshot(_nodeId, _time.GetUtcNow(), inputs, outputs);

            // Chu kỳ tính từ lúc bắt đầu đọc — thời gian đọc không cộng dồn vào chu kỳ.
            var remaining = _pollInterval - _time.GetElapsedTime(startedAt);
            if (remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining, _time, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Bật/tắt đầu ra. Thiết bị từ chối (mã lỗi Modbus) hoặc kênh sai → <see cref="CommandOutcome.Failed"/>;
    /// hết giờ / lỗi mạng → <see cref="CommandOutcome.Unknown"/> (không tự gửi lại — Device Gateway đối soát).
    /// </summary>
    public async Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var client = _client;
        var model = _model;
        if (client is null || model is null || !client.IsConnected)
        {
            return new CommandResult(command.CommandId, CommandOutcome.Failed, "Chưa kết nối");
        }

        if (command is not SetOutputCommand set)
        {
            return new CommandResult(command.CommandId, CommandOutcome.Failed, $"Lệnh {command.GetType().Name} không hỗ trợ");
        }

        if (set.OutputIndex < 0 || set.OutputIndex >= model.OutputCount)
        {
            return new CommandResult(command.CommandId, CommandOutcome.Failed, $"Kênh DO {set.OutputIndex} ngoài dải 0–{model.OutputCount - 1}");
        }

        try
        {
            await client.WriteSingleCoilAsync((ushort)(model.OutputAddress + set.OutputIndex), set.On, cancellationToken).ConfigureAwait(false);
            return new CommandResult(command.CommandId, CommandOutcome.Succeeded);
        }
        catch (ModbusException ex)
        {
            return new CommandResult(command.CommandId, CommandOutcome.Failed, ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Hết giờ, lỗi mạng, kết nối đã đóng… — lệnh có thể đã tới thiết bị.
            return new CommandResult(command.CommandId, CommandOutcome.Unknown, ex.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
            _client = null;
        }
    }

    private static string? GetOption(ConnectionSettings settings, string key) =>
        settings.Options is not null && settings.Options.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
}
