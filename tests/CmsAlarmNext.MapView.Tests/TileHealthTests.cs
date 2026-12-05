namespace CmsAlarmNext.MapView.Tests;

/// <summary>GIS-01: đếm ô nền lỗi liên tiếp — 5 ô ⇒ lỗi, 1 ô tải được ⇒ bình thường; an toàn luồng.</summary>
public sealed class TileHealthTests
{
    [Fact]
    public void Five_failures_in_a_row_mark_the_source_failing_and_one_success_clears_it()
    {
        var health = new TileHealth();
        var events = 0;
        health.Changed += () => events++;

        for (var i = 0; i < TileHealth.FailureThreshold - 1; i++)
        {
            health.ReportFailure();
        }

        Assert.Equal((false, 4, 0), (health.IsFailing, health.ConsecutiveFailures, events));
        health.ReportFailure();
        Assert.Equal((true, 1), (health.IsFailing, events));
        health.ReportFailure();
        Assert.Equal(1, events);   // chỉ báo khi đổi

        health.ReportSuccess();
        Assert.Equal((false, 0, 2), (health.IsFailing, health.ConsecutiveFailures, events));
    }

    [Fact]
    public void A_success_in_between_restarts_the_count()
    {
        var health = new TileHealth();
        for (var i = 0; i < 20; i++)
        {
            health.ReportFailure();
            health.ReportFailure();
            health.ReportSuccess();
        }

        Assert.False(health.IsFailing);
    }

    [Fact]
    public void Reset_clears_a_failing_source()
    {
        var health = new TileHealth();
        for (var i = 0; i < 6; i++)
        {
            health.ReportFailure();
        }

        health.Reset();
        Assert.Equal((false, 0), (health.IsFailing, health.ConsecutiveFailures));
    }

    [Fact]
    public async Task Reports_from_many_threads_end_in_a_consistent_state()
    {
        var health = new TileHealth();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                health.ReportFailure();
            }
        })));

        Assert.Equal((true, 16000), (health.IsFailing, health.ConsecutiveFailures));
    }
}
