using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class ServerStatusViewModelTests
{
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeHealthProbe _probe = new();

    [Fact]
    public void Starts_unknown()
    {
        using var vm = Create();

        Assert.Equal(ServerState.Unknown, vm.State);
        Assert.Equal("[vi] Server_Status_Unknown", vm.StatusText);
    }

    [Fact]
    public async Task Single_failure_does_not_mark_offline()
    {
        using var vm = Create();
        Enqueue(true, false);

        await vm.CheckOnceAsync(CancellationToken.None);
        await vm.CheckOnceAsync(CancellationToken.None);

        Assert.Equal(ServerState.Online, vm.State);
    }

    [Fact]
    public async Task Two_consecutive_failures_mark_offline_and_success_recovers()
    {
        using var vm = Create();
        Enqueue(true, false, false, true);

        for (var i = 0; i < 3; i++)
        {
            await vm.CheckOnceAsync(CancellationToken.None);
        }

        Assert.Equal(ServerState.Offline, vm.State);
        Assert.Equal("[vi] Server_Status_Offline", vm.StatusText);

        await vm.CheckOnceAsync(CancellationToken.None);
        Assert.Equal(ServerState.Online, vm.State);
    }

    [Fact]
    public async Task Failure_counter_resets_after_success()
    {
        using var vm = Create();
        Enqueue(true, false, true, false);

        for (var i = 0; i < 4; i++)
        {
            await vm.CheckOnceAsync(CancellationToken.None);
        }

        Assert.Equal(ServerState.Online, vm.State);
    }

    [Fact]
    public async Task Run_polls_every_interval_until_cancelled()
    {
        var time = new FakeTimeProvider();
        using var vm = new ServerStatusViewModel(_probe, _localizer, time);
        Enqueue(true, false, false);
        using var cancel = new CancellationTokenSource();

        var run = vm.RunAsync(cancel.Token);
        Assert.Equal(ServerState.Online, vm.State);

        // Đẩy thời gian từng bước tới khi đủ 2 lần lỗi (bộ hẹn giờ có thể đăng ký sau lần đẩy đầu).
        await WaitUntil(() =>
        {
            time.Advance(ServerStatusViewModel.Interval);
            return vm.State == ServerState.Offline;
        });

        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public void Status_text_follows_language_switch()
    {
        using var vm = Create();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _localizer.SetLanguage(Languages.English);

        Assert.Contains(nameof(ServerStatusViewModel.StatusText), raised);
        Assert.Equal("[en] Server_Status_Unknown", vm.StatusText);
    }

    private ServerStatusViewModel Create() => new(_probe, _localizer, new FakeTimeProvider());

    private void Enqueue(params bool[] results)
    {
        foreach (var result in results)
        {
            _probe.Results.Enqueue(result);
        }
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Điều kiện không đạt trong 5 s");
            await Task.Delay(10);
        }
    }
}
