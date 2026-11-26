using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;

namespace CmsAlarmNext.DeviceGateway.Tests;

public class ChangeDetectorTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void First_snapshot_is_baseline_for_every_point()
    {
        var detector = new ChangeDetector();

        var changes = detector.Detect(new PointSnapshot(1, At, [true, false], [false]));

        Assert.Equal(3, changes.Count);
        Assert.All(changes, c => Assert.Null(c.OldValue));
        Assert.Equal([PointKind.Input, PointKind.Input, PointKind.Output], changes.Select(c => c.Kind));
    }

    [Fact]
    public void Same_snapshot_produces_no_change()
    {
        var detector = new ChangeDetector();
        detector.Detect(new PointSnapshot(1, At, [true, false], [false]));

        Assert.Empty(detector.Detect(new PointSnapshot(1, At, [true, false], [false])));
    }

    [Fact]
    public void Changed_point_reports_old_and_new_value()
    {
        var detector = new ChangeDetector();
        detector.Detect(new PointSnapshot(1, At, [true, false], [false]));

        var change = Assert.Single(detector.Detect(new PointSnapshot(1, At, [true, true], [false])));

        Assert.Equal(new DetectedChange(1, PointKind.Input, 1, false, true), change);
    }

    [Fact]
    public void Nodes_are_tracked_separately()
    {
        var detector = new ChangeDetector();
        detector.Detect(new PointSnapshot(1, At, [false], []));

        var changes = detector.Detect(new PointSnapshot(2, At, [false], []));

        Assert.Null(Assert.Single(changes).OldValue);
    }

    [Fact]
    public void Extra_channel_is_baseline_for_that_channel_only()
    {
        var detector = new ChangeDetector();
        detector.Detect(new PointSnapshot(1, At, [false], []));

        var changes = detector.Detect(new PointSnapshot(1, At, [true, true], []));

        Assert.Equal([(bool?)false, null], changes.Select(c => c.OldValue));
    }
}

public class BackoffPolicyTests
{
    private static readonly DeviceGatewayOptions Options = new();

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(4, 16)]
    [InlineData(5, 30)]
    [InlineData(1000, 30)]
    public void Delay_doubles_up_to_thirty_seconds_without_jitter(int attempt, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), BackoffPolicy.GetDelay(attempt, 0.5, Options));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.999)]
    public void Jitter_stays_within_twenty_percent_and_never_exceeds_cap(double random)
    {
        var low = BackoffPolicy.GetDelay(2, random, Options);
        var capped = BackoffPolicy.GetDelay(10, random, Options);

        Assert.InRange(low.TotalMilliseconds, 3200, 4800);
        Assert.InRange(capped.TotalSeconds, 24, 30);
    }
}

public class ConnectionDefinitionComparerTests
{
    private static ConnectionDefinition Definition(
        string host = "10.0.0.5",
        int pollMs = 300,
        IReadOnlyDictionary<string, string>? options = null,
        string model = "Adam6060") =>
        new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "adam60xx", new ConnectionSettings(host, 502, TimeSpan.FromMilliseconds(pollMs), options), [new NodeDefinition(1, model)]);

    [Fact]
    public void Equal_content_in_new_instances_is_no_change()
    {
        var a = Definition(options: new Dictionary<string, string> { ["k"] = "v" });
        var b = Definition(options: new Dictionary<string, string> { ["k"] = "v" });

        Assert.Equal(ConnectionDefinitionChange.None, ConnectionDefinitionComparer.Compare(a, b));
    }

    [Fact]
    public void Null_and_empty_options_are_equal()
    {
        var a = Definition(options: null);
        var b = Definition(options: new Dictionary<string, string>());

        Assert.Equal(ConnectionDefinitionChange.None, ConnectionDefinitionComparer.Compare(a, b));
    }

    [Fact]
    public void Poll_interval_only_change_is_detected()
    {
        Assert.Equal(ConnectionDefinitionChange.PollIntervalOnly, ConnectionDefinitionComparer.Compare(Definition(), Definition(pollMs: 500)));
    }

    [Fact]
    public void Host_option_or_node_change_is_identity_change()
    {
        Assert.Equal(ConnectionDefinitionChange.Identity, ConnectionDefinitionComparer.Compare(Definition(), Definition(host: "10.0.0.6")));
        Assert.Equal(ConnectionDefinitionChange.Identity, ConnectionDefinitionComparer.Compare(Definition(), Definition(model: "Adam6050")));
        Assert.Equal(
            ConnectionDefinitionChange.Identity,
            ConnectionDefinitionComparer.Compare(
                Definition(options: new Dictionary<string, string> { ["k"] = "v" }),
                Definition(options: new Dictionary<string, string> { ["k"] = "w" })));
    }
}
