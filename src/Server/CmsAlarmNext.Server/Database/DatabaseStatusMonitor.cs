using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Database;

/// <summary>
/// Kiểm sức khoẻ CSDL định kỳ trên luồng nền và giữ kết quả gần nhất cho giao diện (giao diện hỏi mỗi giây, phải trả ngay — không đọc CSDL
/// trong lời gọi). Chưa kiểm xong lần nào ⇒ "chưa rõ". Lỗi bất ngờ ghi qua <see cref="IUiErrorReporter"/>, vòng kiểm vẫn chạy tiếp.
/// </summary>
internal sealed class DatabaseStatusMonitor : IDisposable
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(10);

    private readonly DatabaseOptions _options;
    private readonly Func<CancellationToken, Task<DatabaseHealthReport>> _runCheck;
    private readonly IUiErrorReporter _errors;
    private readonly CancellationTokenSource _stop = new();
    private DatabaseStatus _current;
    private DatabaseHealthState? _lastState;
    private Task? _loop;

    public DatabaseStatusMonitor(DatabaseOptions options, IUiErrorReporter errors)
        : this(options, errors, null)
    {
    }

    /// <param name="runCheck">Thay hàm kiểm (test); null = <see cref="DatabaseHealthCheck"/> thật.</param>
    internal DatabaseStatusMonitor(DatabaseOptions options, IUiErrorReporter errors, Func<CancellationToken, Task<DatabaseHealthReport>>? runCheck)
    {
        _options = options;
        var check = new DatabaseHealthCheck(options);
        _runCheck = runCheck ?? (token => check.CheckAsync(cancellationToken: token));
        _errors = errors;
        _current = new DatabaseStatus(options.Endpoint, options.Database, HealthState.Unknown);
    }

    public DatabaseStatus Current => Volatile.Read(ref _current);

    public void Start(TimeSpan? interval = null)
    {
        _loop ??= Task.Run(() => RunAsync(interval ?? DefaultInterval, _stop.Token));
    }

    /// <summary>Kiểm một lần và cập nhật kết quả (vòng nền gọi; test gọi trực tiếp).</summary>
    public async Task<DatabaseHealthReport> CheckOnceAsync(CancellationToken cancellationToken = default)
    {
        DatabaseHealthReport report;
        try
        {
            report = await _runCheck(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Lỗi bất ngờ (review Q1): không giữ kết quả cũ (có thể là "Tốt") — lần kiểm này không biết ⇒ chưa rõ, ghi log đủ ngữ cảnh
            _errors.Report($"Kiểm CSDL {_options.Database} ({_options.Endpoint}) lỗi bất ngờ", ex);
            report = new DatabaseHealthReport(DatabaseHealthState.Unknown, _options.Database, _options.Endpoint, TimeSpan.Zero, [], ex.Message,
                DateTimeOffset.UtcNow);
            Volatile.Write(ref _current, new DatabaseStatus(_options.Endpoint, _options.Database, HealthState.Unknown));
            _lastState = report.State;
            return report;
        }

        Volatile.Write(ref _current, new DatabaseStatus(_options.Endpoint, _options.Database, ToHealth(report.State)));
        if (report.State != _lastState && report.State != DatabaseHealthState.Healthy)
        {
            // Chỉ ghi khi trạng thái đổi sang không tốt — tránh lặp log mỗi 10 giây
            _errors.Report($"CSDL {_options.Database} ({_options.Endpoint}): {report.State}",
                new InvalidOperationException(report.Error ?? string.Join(", ", report.PendingMigrations)));
        }

        _lastState = report.State;
        return report;
    }

    public void Dispose()
    {
        _stop.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Vòng nền dừng do huỷ — bình thường khi thoát
        }

        _stop.Dispose();
    }

    internal static HealthState ToHealth(DatabaseHealthState state) => state switch
    {
        DatabaseHealthState.Healthy => HealthState.Ok,
        DatabaseHealthState.Degraded => HealthState.Warning,
        DatabaseHealthState.Unhealthy => HealthState.Error,
        _ => HealthState.Unknown,
    };

    private async Task RunAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await CheckOnceAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _errors.Report($"Kiểm CSDL {_options.Database}", ex);
            }
        }
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
    }
}
