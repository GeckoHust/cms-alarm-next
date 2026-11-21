using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Server.Database;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DatabaseStatusMonitorTests
{
    [Fact]
    public async Task Status_starts_unknown_then_shows_error_and_reports_only_on_change()
    {
        var errors = new RecordingErrorReporter();
        using var monitor = new DatabaseStatusMonitor(DatabaseOptions.Create("Host=127.0.0.1;Port=1;Database=cmsnext;Username=postgres"), errors);

        Assert.Equal(HealthState.Unknown, monitor.Current.State);   // chưa kiểm ⇒ chưa rõ, không phải "tốt"

        await monitor.CheckOnceAsync();
        await monitor.CheckOnceAsync();

        Assert.Equal(HealthState.Error, monitor.Current.State);
        Assert.Equal(("127.0.0.1:1", "cmsnext"), (monitor.Current.Endpoint, monitor.Current.Name));
        Assert.Single(errors.Reports);                               // lỗi lặp lại không ghi log mỗi lần
    }

    [Fact]
    public async Task Unexpected_error_after_healthy_turns_status_unknown_not_stale_ok()
    {
        // Review Q1: lần trước "Tốt", lần sau ném lỗi lạ → không được giữ "Tốt"
        var errors = new RecordingErrorReporter();
        var options = DatabaseOptions.Create("Host=localhost;Database=cmsnext;Username=postgres");
        var calls = 0;
        using var monitor = new DatabaseStatusMonitor(options, errors, _ => ++calls == 1
            ? Task.FromResult(new DatabaseHealthReport(DatabaseHealthState.Healthy, "cmsnext", "localhost:5432", TimeSpan.Zero, [], null, DateTimeOffset.UtcNow))
            : throw new IOException("không đọc được tệp chứng chỉ"));

        await monitor.CheckOnceAsync();
        Assert.Equal(HealthState.Ok, monitor.Current.State);

        var report = await monitor.CheckOnceAsync();

        Assert.Equal(DatabaseHealthState.Unknown, report.State);
        Assert.Equal(HealthState.Unknown, monitor.Current.State);
        Assert.Contains(errors.Reports, r => r.Exception is IOException);
    }

    [Theory]
    [InlineData(DatabaseHealthState.Healthy, HealthState.Ok)]
    [InlineData(DatabaseHealthState.Degraded, HealthState.Warning)]
    [InlineData(DatabaseHealthState.Unhealthy, HealthState.Error)]
    [InlineData(DatabaseHealthState.Unknown, HealthState.Unknown)]
    public void Health_maps_to_ui_state(DatabaseHealthState state, HealthState expected) =>
        Assert.Equal(expected, DatabaseStatusMonitor.ToHealth(state));
}
