using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Tests;

public class DeviceGatewayEventTests
{
    private static readonly Guid Connection = Guid.Parse("00000000-0000-0000-0000-000000000007");

    private static readonly DateTimeOffset At = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Point_change_without_old_value_is_baseline()
    {
        var change = new PointChange(Connection, 1, PointKind.Input, 0, OldValue: null, NewValue: true, Sequence: 1, At);

        Assert.True(change.IsBaseline);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Point_change_with_old_value_is_transition(bool oldValue, bool newValue)
    {
        var change = new PointChange(Connection, 1, PointKind.Input, 3, oldValue, newValue, Sequence: 2, At);

        Assert.False(change.IsBaseline);
    }

    [Fact]
    public void Forwarded_panel_event_uses_signal_time()
    {
        var signal = new PanelEvent(NodeId: 1, ReceivedAt: At, Code: "130", Partition: 1, Zone: 5, User: null, DeviceTime: null);

        var forwarded = new PanelEventReceived(ConnectionId: Connection, signal);

        Assert.Equal(At, forwarded.OccurredAt);
        Assert.Equal(Connection, forwarded.ConnectionId);
    }
}
