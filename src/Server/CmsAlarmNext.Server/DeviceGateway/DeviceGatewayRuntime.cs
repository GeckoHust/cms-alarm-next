using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;
using CmsAlarmNext.DeviceGateway.Drivers.Adam;
using CmsAlarmNext.Server.Ui.Data;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Server.DeviceGateway;

/// <summary>
/// Chạy Device Gateway trong tiến trình Server (DG-02): nguồn cấu hình = danh mục thiết bị, sink = <see cref="DeviceLiveStore"/>.
/// Chỉ dựng ở chế độ CSDL <c>cmsnext</c> (chủ dự án chốt C1); <c>--no-device-gateway</c> tắt (C2). Chuyển sang <c>BackgroundService</c> khi có host hai chế độ.
/// </summary>
internal sealed class DeviceGatewayRuntime : IAsyncDisposable
{
    /// <summary>Thời gian chờ dừng khi thoát giao diện; quá hạn thì log rồi thoát (không treo thoát).</summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    private readonly DeviceGatewayEngine _engine;
    private readonly IDeviceGatewayConfigurationSource _source;
    private readonly IDeviceCatalog _catalog;
    private readonly IUiErrorReporter _errors;
    private readonly CancellationTokenSource _stopping = new();
    private Task? _run;

    public DeviceGatewayRuntime(
        IDeviceCatalog catalog,
        Func<bool> catalogLoaded,
        DeviceLiveStore live,
        ILoggerFactory loggerFactory,
        IUiErrorReporter errors,
        DriverRegistry? registry = null,
        DeviceGatewayOptions? options = null,
        TimeProvider? time = null,
        TimeSpan? configurationPollInterval = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        Live = live;
        _catalog = catalog;
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
        registry ??= CreateRegistry();
        _engine = new DeviceGatewayEngine(registry, live, loggerFactory, options, time);
        _source = new CatalogConfigurationSource(
            catalog, catalogLoaded, loggerFactory.CreateLogger<CatalogConfigurationSource>(), time, configurationPollInterval);
    }

    public DeviceLiveStore Live { get; }

    /// <summary>Đang chạy (đã <see cref="Start"/>, chưa dừng, chưa lỗi).</summary>
    public bool IsRunning => _run is { IsCompleted: false };

    public IReadOnlyCollection<Guid> ActiveConnectionIds => _engine.ActiveConnectionIds;

    /// <summary>Driver có sẵn: ADAM-60xx (Modbus TCP). Driver khác thêm ở đây khi có (GĐ3).</summary>
    public static DriverRegistry CreateRegistry()
    {
        var registry = new DriverRegistry();
        registry.Register(AdamDriverInfo.DriverKey, () => new Adam60xxDriver());
        return registry;
    }

    public void Start()
    {
        if (_run is not null)
        {
            return;
        }

        _run = Task.Run(() => RunAsync(_stopping.Token));
    }

    /// <summary>Trạng thái vai trò cho Tổng quan: Lỗi khi engine dừng bất thường, Cảnh báo khi có thiết bị mất kết nối.</summary>
    public HealthState GetHealth() => _run switch
    {
        null => HealthState.Off,
        { IsCompleted: true } => _stopping.IsCancellationRequested ? HealthState.Off : HealthState.Error,
        // Đếm theo danh mục đã phủ trạng thái sống: thiết bị đã tắt / xoá khi đang mất kết nối hiện "Đã tắt", không còn kéo vai trò sang Cảnh báo
        _ => _catalog.GetDevices().Any(d => !d.Deleted && d.State == DeviceConnectionState.Disconnected) ? HealthState.Warning : HealthState.Ok,
    };

    /// <summary>Gửi lệnh tới thiết bị (để dành G1-A5; DG-02 chưa có giao diện gọi).</summary>
    public Task<CommandResult> ExecuteAsync(Guid deviceId, DeviceCommand command, CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(deviceId, command, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        if (_run is not null)
        {
            try
            {
                await _run.WaitAsync(ShutdownTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                _errors.Report("Dừng Device Gateway", new TimeoutException($"Chưa dừng xong sau {ShutdownTimeout.TotalSeconds:0} giây — bỏ qua", ex));
                return;
            }
        }

        await _engine.DisposeAsync().ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _engine.RunAsync(_source, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Thoát giao diện
        }
        catch (Exception ex)
        {
            // Engine tự bắt lỗi nguồn cấu hình / worker; tới đây là lỗi ngoài dự kiến — báo rõ, không làm sập Server
            // (GetHealth trả Lỗi vì task kết thúc khi chưa huỷ)
            _errors.Report("Device Gateway dừng vì lỗi", ex);
        }
    }
}
