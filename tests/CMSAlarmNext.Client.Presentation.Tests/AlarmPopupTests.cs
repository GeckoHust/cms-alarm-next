using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Alarms;

namespace CMSAlarmNext.Client.Presentation.Tests;

// Popup V2-02: một popup cho cả phiên, hàng đợi ưu tiên, đóng / tắt tiếng không đổi trạng thái vụ.
public class AlarmPopupTests
{
    private static readonly DemoSession Session = new("me", "Operator", new HashSet<Guid> { FakeAlarms.SiteA }, new HashSet<string> { "Alarms" });
    private static AlarmPopupManager Create(FakeAlarms f, Action<string, string>? navigate = null) =>
        new(f, Session, new KeyText(), new FixedTime(), navigate ?? ((_, _) => { }), zone: TimeZoneInfo.Utc);

    [Fact] public void Burst_of_one_hundred_shows_one_popup_and_queues_the_rest()
    {
        var f = new FakeAlarms();
        using var popup = Create(f);
        for (var i = 0; i < 100; i++) f.Raise(f.Create(2 + i % 3), true);
        Assert.True(popup.IsVisible); Assert.Equal(99, popup.QueueCount);
        Assert.Equal(4, popup.Current!.Priority);
    }

    [Fact] public void Low_priority_and_out_of_scope_do_not_pop()
    {
        var f = new FakeAlarms();
        using var popup = Create(f);
        f.Raise(f.Create(1), true); f.Raise(f.Create(0), true); f.Raise(f.Create(4, FakeAlarms.SiteB), true);
        Assert.False(popup.IsVisible); Assert.Equal(0, popup.QueueCount);
    }

    [Fact] public void Priority_four_preempts_and_lower_returns_to_queue()
    {
        var f = new FakeAlarms();
        using var popup = Create(f);
        var p2 = f.Create(2); var p4 = f.Create(4);
        f.Raise(p2, true); f.Raise(p4, true);
        Assert.Equal(p4.Id, popup.Current!.Id); Assert.Equal(1, popup.QueueCount);
        popup.DismissCommand.Execute(null);
        Assert.Equal(p2.Id, popup.Current!.Id);
    }

    [Fact] public void Dismiss_and_mute_never_change_incident_state()
    {
        var f = new FakeAlarms();
        using var popup = Create(f);
        var a = f.Create(3); f.Raise(a, true);
        popup.MuteCommand.Execute(null);
        Assert.True(popup.Muted); Assert.False(popup.IsAlerting);
        popup.DismissCommand.Execute(null);
        Assert.False(popup.IsVisible);
        Assert.Equal(0, f.AckCalls + f.CloseCalls + f.NoteCalls);
        Assert.Equal(IncidentState.New, f.Items[a.Id].State);
        f.Raise(a, true);                                  // đã hiện rồi ⇒ không bật lại
        Assert.False(popup.IsVisible);
        f.Raise(f.Create(2), true);                        // vụ mới bật lại chỉ báo
        Assert.False(popup.Muted); Assert.True(popup.IsAlerting);
    }

    [Fact] public void Incident_acknowledged_elsewhere_leaves_popup_and_queue()
    {
        var f = new FakeAlarms();
        using var popup = Create(f);
        var a = f.Create(4); var b = f.Create(3); var c = f.Create(2);
        f.Raise(a, true); f.Raise(b, true); f.Raise(c, true);
        f.Raise(b with { State = IncidentState.Acknowledged, Version = 2 }, false);
        Assert.Equal(1, popup.QueueCount);
        f.Raise(a with { State = IncidentState.Acknowledged, Version = 2 }, false);
        Assert.Equal(c.Id, popup.Current!.Id); Assert.Equal(0, popup.QueueCount);
    }

    [Fact] public async Task Acknowledge_from_popup_advances_and_open_center_navigates()
    {
        var f = new FakeAlarms();
        string? target = null;
        using var popup = Create(f, (m, c) => target = m + "|" + c);
        var a = f.Create(4); var b = f.Create(3);
        f.Raise(a, true); f.Raise(b, true);
        await popup.AcknowledgeCommand.ExecuteAsync(null);
        Assert.Equal(1, f.AckCalls); Assert.Equal(b.Id, popup.Current!.Id);
        popup.OpenCenterCommand.Execute(null);
        Assert.Equal("Alarms|incident=" + b.Id + ";site=" + b.SiteId, target);
        Assert.False(popup.IsVisible);
        Assert.Equal(IncidentState.New, f.Items[b.Id].State);
    }

    [Fact] public async Task Unknown_acknowledge_reads_back_once()
    {
        var f = new FakeAlarms();
        using var popup = Create(f);
        var a = f.Create(4); f.Raise(a, true);
        f.AckResult = (_, _) => new(CommandOutcome.Unknown, "c");
        await popup.AcknowledgeCommand.ExecuteAsync(null);
        Assert.Equal(1, f.AckCalls); Assert.Equal(1, f.GetCalls);
        Assert.True(popup.IsVisible); Assert.StartsWith("ReconciledNotApplied", popup.Message);
    }

    [Fact] public void Logout_closes_popup_and_ignores_later_events()
    {
        var f = new FakeAlarms();
        var popup = Create(f);
        f.Raise(f.Create(4), true); f.Raise(f.Create(3), true);
        popup.Dispose();
        Assert.False(popup.IsVisible); Assert.Equal(0, popup.QueueCount);
        f.Raise(f.Create(4), true);
        Assert.False(popup.IsVisible);
    }
}
