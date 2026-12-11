using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Alarms;

namespace CMSAlarmNext.Client.Presentation.Tests;

// Alarm Center V2-02: sắp xếp, lọc fail-closed, vụ mới không cướp lựa chọn, xung đột version, Unknown ⇒ đọc lại.
public class AlarmCenterTests
{
    private static readonly DemoSession Session = new("me", "Operator", new HashSet<Guid> { FakeAlarms.SiteA, FakeAlarms.SiteB }, new HashSet<string> { "Alarms" });
    private static AlarmCenterViewModel Create(FakeAlarms service, DemoSession? session = null) =>
        new(service, session ?? Session, new KeyText(), new FixedTime(), (_, _) => { }, zone: TimeZoneInfo.Utc);

    [Fact] public void Sort_puts_highest_priority_then_longest_wait_first()
    {
        var f = new FakeAlarms();
        var low = f.Add(0, minutesAgo: 90); var oldP4 = f.Add(4, minutesAgo: 30); var newP4 = f.Add(4, minutesAgo: 1); var p2 = f.Add(2, minutesAgo: 60);
        Assert.Equal([oldP4.Id, newP4.Id, p2.Id, low.Id], IncidentSorter.Sort(f.Items.Values).Select(a => a.Id));
    }

    [Fact] public void Filter_is_fail_closed_and_keeps_old_open_incidents()
    {
        var f = new FakeAlarms();
        var oldOpen = f.Add(3, minutesAgo: 60 * 24 * 10);
        var oldClosed = f.Add(3, IncidentState.Closed, minutesAgo: 60 * 24 * 10);
        var other = f.Add(4, site: FakeAlarms.SiteB);
        var since = FakeAlarms.Now.AddDays(-1);
        var all = IncidentSorter.Apply(f.Items.Values, new AlarmFilter(State: "*"), Session.AllowedSites, since);
        Assert.Contains(all, a => a.Id == oldOpen.Id); Assert.DoesNotContain(all, a => a.Id == oldClosed.Id);
        Assert.Empty(IncidentSorter.Apply(f.Items.Values, new AlarmFilter(State: "*"), new HashSet<Guid>(), since));
        Assert.Empty(IncidentSorter.Apply(f.Items.Values, new AlarmFilter(Scope: "none", State: "*"), Session.AllowedSites, since));
        Assert.Empty(IncidentSorter.Apply(f.Items.Values, new AlarmFilter(Scope: Guid.NewGuid().ToString(), State: "*"), Session.AllowedSites, since));
        Assert.Equal([other.Id], IncidentSorter.Apply(f.Items.Values, new AlarmFilter(Scope: FakeAlarms.SiteB.ToString()), Session.AllowedSites, since).Select(a => a.Id));
    }

    [Fact] public void Context_from_dashboard_and_popup_is_parsed()
    {
        var (f1, i1) = IncidentSorter.Parse("scope=*;period=Week;filter=state:New;group:0", new AlarmFilter());
        Assert.Equal(("New", "0", StatsPeriod.Week), (f1.State, f1.Priority, f1.Period)); Assert.Null(i1);
        var (f2, _) = IncidentSorter.Parse("scope=*;period=Day;filter=source:ST-01 · ADAM-6050 · DI-01", new AlarmFilter());
        Assert.Equal("ST-01 · ADAM-6050 · DI-01", f2.SourceKey); Assert.Equal("*", f2.State);
        var id = Guid.NewGuid();
        var (f3, i3) = IncidentSorter.Parse("incident=" + id + ";site=" + FakeAlarms.SiteA, new AlarmFilter(Scope: "none"));
        Assert.Equal(id, i3); Assert.Equal("*", f3.Scope);
        var (f4, _) = IncidentSorter.Parse("filter=state:Bogus;period=Nope", new AlarmFilter(Period: StatsPeriod.Month));
        Assert.Equal(("Open", StatsPeriod.Month), (f4.State, f4.Period));
    }

    [Theory] [InlineData(4, true)] [InlineData(2, true)] [InlineData(1, false)] [InlineData(0, false)]
    public void Popup_only_for_priority_two_and_above(int priority, bool expected)
    {
        var r = new FakeAlarms().Add(priority);
        Assert.Equal(expected, IncidentSorter.PopupEligible(r, Session.AllowedSites));
        Assert.False(IncidentSorter.PopupEligible(r, new HashSet<Guid>()));
    }

    [Fact] public async Task New_incident_does_not_move_selection_until_shown()
    {
        var f = new FakeAlarms(); var a = f.Add(2); var b = f.Add(1);
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.SelectedRow = vm.Rows.Single(r => r.Id == b.Id);
        var before = vm.Rows.Select(r => r.Id).ToArray();
        var urgent = f.Create(4);
        f.Raise(urgent, true); f.Raise(urgent, true); // trùng không tăng số
        Assert.Equal(1, vm.PendingCount); Assert.True(vm.HasPending);
        Assert.Equal(before, vm.Rows.Select(r => r.Id));
        Assert.Equal(b.Id, vm.SelectedRow!.Id);
        vm.ShowNewCommand.Execute(null);
        Assert.Equal(urgent.Id, vm.Rows[0].Id); Assert.Equal(b.Id, vm.SelectedRow!.Id); Assert.Equal(0, vm.PendingCount);
        _ = a;
    }

    [Fact] public async Task Older_version_does_not_overwrite_and_other_site_is_ignored()
    {
        var f = new FakeAlarms(); var a = f.Add(3);
        using var vm = Create(f, Session with { AllowedSites = new HashSet<Guid> { FakeAlarms.SiteA } });
        await vm.RefreshAsync();
        f.Raise(a with { Version = 3, State = IncidentState.Acknowledged, AcknowledgedBy = "x" }, false);
        f.Raise(a with { Version = 2 }, false);
        vm.SelectedState = vm.StateOptions.Single(c => c.Key == "*");
        Assert.Equal("Acknowledged", vm.Rows.Single().StateKey);
        f.Raise(f.Create(4, FakeAlarms.SiteB), true);
        Assert.Equal(0, vm.PendingCount);
    }

    [Fact] public async Task Acknowledge_then_close_follow_rules()
    {
        var f = new FakeAlarms(); var a = f.Add(3);
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.SelectedRow = vm.Rows.Single();
        Assert.True(vm.CanAcknowledge); Assert.False(vm.CanClose);
        await vm.AcknowledgeCommand.ExecuteAsync(null);
        Assert.Equal(IncidentState.Acknowledged, vm.SelectedRecord!.State); Assert.Equal("ok", vm.ResultKind);
        vm.SelectedCloseCode = vm.CloseCodeOptions.Single(c => c.Key == "Other");
        Assert.False(vm.CanClose);                       // "Khác" bắt buộc ghi chú
        vm.CloseNote = "Khách báo nhầm";
        Assert.True(vm.CanClose);
        await vm.CloseCommand.ExecuteAsync(null);
        Assert.Equal(1, f.CloseCalls); Assert.Equal(IncidentState.Closed, f.Items[a.Id].State);
    }

    [Fact] public async Task Cannot_close_incident_held_by_another_operator()
    {
        var f = new FakeAlarms(); f.Add(3, IncidentState.Acknowledged, ackBy: "operator-2");
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.SelectedRow = vm.Rows.Single();
        vm.SelectedCloseCode = vm.CloseCodeOptions[0];
        Assert.False(vm.CanAcknowledge); Assert.False(vm.CanClose);
    }

    [Fact] public async Task Version_conflict_shows_latest_state_without_retry()
    {
        var f = new FakeAlarms(); var a = f.Add(4);
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.SelectedRow = vm.Rows.Single();
        var taken = f.Items[a.Id] = a with { State = IncidentState.Acknowledged, AcknowledgedBy = "operator-2", Version = 2 };
        f.AckResult = (_, _) => new(CommandOutcome.Rejected, "c", "VersionConflict", taken);
        await vm.AcknowledgeCommand.ExecuteAsync(null);
        Assert.Equal(1, f.AckCalls);
        Assert.Equal("operator-2", vm.SelectedRecord!.AcknowledgedBy);
        Assert.Equal("warn", vm.ResultKind); Assert.StartsWith("ReasonVersionConflictoperator-2", vm.ResultMessage);
    }

    [Fact] public async Task Unknown_result_reads_back_instead_of_resending()
    {
        var f = new FakeAlarms(); var a = f.Add(4);
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.SelectedRow = vm.Rows.Single();
        // Lệnh đã áp dụng phía "Server" nhưng phản hồi không rõ.
        f.AckResult = (current, _) => { f.Items[a.Id] = current with { State = IncidentState.Acknowledged, AcknowledgedBy = "me", Version = 2 }; return new(CommandOutcome.Unknown, "c"); };
        await vm.AcknowledgeCommand.ExecuteAsync(null);
        Assert.Equal(1, f.AckCalls); Assert.Equal(1, f.GetCalls);
        Assert.Equal(IncidentState.Acknowledged, vm.SelectedRecord!.State);
        Assert.Equal("ok", vm.ResultKind); Assert.StartsWith("ReconciledApplied", vm.ResultMessage);
        vm.SelectedState = vm.StateOptions.Single(c => c.Key == "New"); // vụ rời danh sách ⇒ không còn hiện kết quả lệnh cũ
        Assert.Null(vm.SelectedRow); Assert.Equal("", vm.ResultMessage);
    }

    [Fact] public async Task Unknown_not_applied_is_reported_not_assumed()
    {
        var f = new FakeAlarms(); f.Add(4);
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.SelectedRow = vm.Rows.Single();
        f.AckResult = (_, _) => new(CommandOutcome.Unknown, "c");
        await vm.AcknowledgeCommand.ExecuteAsync(null);
        Assert.Equal(IncidentState.New, vm.SelectedRecord!.State);
        Assert.Equal("warn", vm.ResultKind); Assert.StartsWith("ReconciledNotApplied", vm.ResultMessage);
    }

    [Fact] public async Task No_permission_and_errors_are_explicit()
    {
        var f = new FakeAlarms(); f.Add(4);
        using (var none = Create(f, Session with { AllowedSites = new HashSet<Guid>() }))
        {
            await none.RefreshAsync();
            Assert.Equal(0, f.Queries); Assert.Equal(DataState.NoPermission, none.State); Assert.Empty(none.Rows);
        }
        using var vm = Create(f);
        f.QueryError = new InvalidOperationException();
        await vm.RefreshAsync();
        Assert.Equal(DataState.Error, vm.State); Assert.All(vm.Kpis, k => Assert.Equal("—", k.Value));
        f.QueryError = null; await vm.RefreshAsync();
        f.QueryError = new InvalidOperationException(); await vm.RefreshAsync();
        Assert.Equal(DataState.Stale, vm.State); Assert.Single(vm.Rows);
    }

    [Fact] public async Task Applying_context_selects_incident_and_counts_by_period()
    {
        var f = new FakeAlarms(); f.Add(4); var target = f.Add(1, IncidentState.Closed, minutesAgo: 30);
        using var vm = Create(f);
        await vm.RefreshAsync();
        vm.ApplyContext("incident=" + target.Id + ";site=" + target.SiteId);
        Assert.Equal(target.Id, vm.SelectedRow?.Id);
        Assert.Equal("1", vm.Kpis.Single(k => k.Key == "state:Closed").Value);
        Assert.Equal("1", vm.Kpis.Single(k => k.Key == "group:0").Value);
    }

    [Fact] public async Task Disposed_center_ignores_events()
    {
        var f = new FakeAlarms(); f.Add(2);
        var vm = Create(f);
        await vm.RefreshAsync(); vm.Dispose();
        f.Raise(f.Create(4), true);
        Assert.Equal(0, vm.PendingCount);
    }
}
