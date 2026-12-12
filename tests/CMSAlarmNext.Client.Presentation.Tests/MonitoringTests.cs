using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Monitoring;
namespace CMSAlarmNext.Client.Presentation.Tests;

public class MonitoringTests
{
    internal static readonly Guid Id = Guid.Empty;
    internal static readonly DemoSession Session = new("test", "Operator", new HashSet<Guid> { Id }, new HashSet<string> { "Monitoring", "Arm", "Alarms", "CameraViewer" });
    internal static StationSummary Row(Guid? id = null, ArmState arm = ArmState.Disarmed, LinkState link = LinkState.Online, int alarms = 0, string name = "ST-01")
        => new(new(id ?? Id, name, 1, arm, link, 1, DateTimeOffset.UtcNow, true), 4, 4, 24, alarms, alarms, 0, alarms == 0 ? null : 4);
    internal static MonitoringSnapshot Snapshot(params StationSummary[] rows) => new(DateTimeOffset.UtcNow, rows, [], []);
    [Fact] public void Unknown_is_neither_disarmed_nor_offline_and_permission_is_fail_closed()
    {
        var row = Row(arm: ArmState.Unknown, link: LinkState.Unknown);
        Assert.True(StationFilter.Matches(row, StationQuickFilter.Unknown));
        Assert.False(StationFilter.Matches(row, StationQuickFilter.Disarmed));
        Assert.False(StationFilter.Matches(row, StationQuickFilter.Offline));
        Assert.Empty(StationFilter.Apply([row], new HashSet<Guid>(), "", 0, null, StationQuickFilter.All, false));
    }
    [Fact] public void Exceptions_sort_before_normal_and_search_region_stay_scoped()
    {
        var rows = new[] { Row(name: "A"), Row(Guid.NewGuid(), link: LinkState.Degraded, name:"B"), Row(Guid.NewGuid(), arm:ArmState.Unknown, name:"C"), Row(Guid.NewGuid(), link:LinkState.Offline, name:"D"), Row(Guid.NewGuid(), alarms:1,name:"E") };
        var scope = rows.Select(r => r.Station.Id).ToHashSet();
        Assert.Equal(new[] { "E", "D", "C", "B", "A" }, StationFilter.Apply(rows, scope, "", 0, null, StationQuickFilter.All, false).Select(r => r.Station.Name));
        Assert.Single(StationFilter.Apply(rows, scope, "c", 1, null, StationQuickFilter.All, true));
        Assert.Empty(StationFilter.Apply(rows, scope, "", 2, null, StationQuickFilter.All, true));
    }
    [Fact] public async Task Latest_response_wins_and_disposal_ignores_late_result()
    {
        var service = new Deferred(); using var vm = new MonitoringViewModel(service, Session, new Text(), (_, _) => { });
        var first = vm.RefreshAsync(); var second = vm.RefreshAsync();
        service.Pending[1].SetResult(Snapshot(Row(name:"New"))); await second;
        service.Pending[0].SetResult(Snapshot(Row(name:"Old"))); await first;
        Assert.Equal("New", vm.Selected!.Name);
        var third = vm.RefreshAsync(); vm.Dispose(); service.Pending[2].SetResult(Snapshot(Row(name:"Late"))); await third;
        Assert.Equal("New", vm.Selected!.Name);
    }
    [Fact] public async Task No_permission_never_queries_including_repeated_refresh()
    {
        var service = new Deferred(); using var vm = new MonitoringViewModel(service, Session with { AllowedSites = new HashSet<Guid>() }, new Text(), (_, _) => { });
        await vm.RefreshAsync(); await vm.RefreshAsync(); Assert.Empty(service.Pending); Assert.Equal(DataState.NoPermission, vm.State);
    }
    [Fact] public async Task Error_preserves_last_known_time_and_modes_share_selection()
    {
        var service = new Deferred(); using var vm = new MonitoringViewModel(service, Session, new Text(), (_, _) => { });
        var query = vm.RefreshAsync(); service.Pending[0].SetResult(Snapshot(Row())); await query;
        var selected = vm.Selected; var timestamp = vm.Updated;
        vm.Mode = "List"; Assert.Same(selected, vm.Selected);
        query = vm.RefreshAsync(); service.Pending[1].SetException(new InvalidOperationException()); await query;
        Assert.Equal(DataState.Stale, vm.State); Assert.Equal(timestamp, vm.Updated); Assert.Equal(Id, vm.Selected!.Id);
    }
    [Fact] public async Task Counts_and_selection_follow_same_scope_after_refresh()
    {
        var service = new Immediate { Data = Snapshot(Row(alarms: 1)) }; using var vm = new MonitoringViewModel(service, Session, new Text(), (_, _) => { });
        await vm.RefreshAsync(); Assert.Equal(1, vm.Filters.Single(f => f.Filter == StationQuickFilter.Alarm).Count);
        service.Data = Snapshot(Row(alarms: 3)); await vm.RefreshAsync(); Assert.Equal(Id, vm.Selected!.Id); Assert.Equal(3, vm.Selected.Value.OpenAlarms);
        vm.Search = "missing"; Assert.Empty(vm.Stations); Assert.All(vm.Filters, f => Assert.Equal(0, f.Count));
    }
    [Theory]
    [InlineData(ArmState.Armed, LinkState.Online, 0, StationVisualState.Armed)]
    [InlineData(ArmState.Disarmed, LinkState.Online, 0, StationVisualState.Disarmed)]
    [InlineData(ArmState.Unknown, LinkState.Unknown, 0, StationVisualState.Unknown)]
    [InlineData(ArmState.Armed, LinkState.Offline, 0, StationVisualState.Armed)]
    [InlineData(ArmState.Armed, LinkState.Online, 1, StationVisualState.Alarm)]
    [InlineData(ArmState.Disarmed, LinkState.Offline, 1, StationVisualState.Alarm)]
    [InlineData(ArmState.Unknown, LinkState.Unknown, 1, StationVisualState.Alarm)]
    public void Color_uses_open_cases_before_arm_without_overwriting_connection(ArmState arm, LinkState link, int open, StationVisualState expected)
    {
        var row = new StationRow(Row(arm: arm, link: link, alarms: open), new Text());
        Assert.Equal(expected, row.VisualState); Assert.Equal("Mon" + arm, row.Arm); Assert.Equal("Mon" + link, row.Link);
    }
    [Fact] public async Task Tree_state_updates_in_place_and_acknowledged_cases_stay_alarm_until_all_closed()
    {
        var row = Row(arm: ArmState.Armed, alarms: 2);
        var service = new Immediate { Data = Snapshot(row) };
        using var vm = new MonitoringViewModel(service, Session, new Text(), (_, _) => { });
        await vm.RefreshAsync(); var node = vm.Regions[0].Stations[0];
        vm.SelectRegion(node);
        var notifications = 0; node.PropertyChanged += (_, _) => notifications++;
        service.Data = Snapshot(row with { NewAlarms = 0, AcknowledgedAlarms = 2 }); await vm.RefreshAsync();
        Assert.Same(node, vm.Regions[0].Stations[0]); Assert.True(notifications > 0);
        Assert.Equal(StationVisualState.Alarm, node.VisualState); Assert.Equal(node.VisualState, vm.Selected!.VisualState);
        service.Data = Snapshot(row with { OpenAlarms = 1, NewAlarms = 0, AcknowledgedAlarms = 1 }); await vm.RefreshAsync(); Assert.Equal(StationVisualState.Alarm, node.VisualState);
        service.Data = Snapshot(row with { OpenAlarms = 0, NewAlarms = 0, AcknowledgedAlarms = 0, HighestPriority = null }); await vm.RefreshAsync();
        Assert.Equal(StationVisualState.Armed, node.VisualState); Assert.Equal(node.VisualState, vm.Selected!.VisualState); Assert.Same(node, vm.Regions[0].Stations[0]);
        service.Data = Snapshot(Row(arm: ArmState.Disarmed)); await vm.RefreshAsync(); Assert.Equal(StationVisualState.Disarmed, node.VisualState);
        service.Data = Snapshot(Row(arm: ArmState.Unknown)); await vm.RefreshAsync(); Assert.Equal(StationVisualState.Unknown, node.VisualState);
    }
    internal sealed class Text : IText
    {
        public string this[string key] => key;
        public string Language => "vi";
        public event PropertyChangedEventHandler? PropertyChanged;
        public void SetLanguage(string language) => PropertyChanged?.Invoke(this, new(nameof(Language)));
    }
    internal sealed class Immediate : IMonitoringService
    {
        public MonitoringSnapshot Data = Snapshot(Row());
        public event EventHandler<StationChangedEventArgs>? Changed;
        public void Raise(StationChangedEventArgs? e = null) => Changed?.Invoke(this, e ?? new(null, (Data.Stations.Count > 0 ? Data.Stations[0] : Row()).Station, null));
        public Task<MonitoringSnapshot> QueryAsync(DemoSession session, DemoScenario scenario, CancellationToken cancellationToken) => Task.FromResult(Data);
    }
    private sealed class Deferred : IMonitoringService
    {
        public List<TaskCompletionSource<MonitoringSnapshot>> Pending { get; } = [];
        public event EventHandler<StationChangedEventArgs>? Changed { add { } remove { } }
        public Task<MonitoringSnapshot> QueryAsync(DemoSession session, DemoScenario scenario, CancellationToken cancellationToken) { var task = new TaskCompletionSource<MonitoringSnapshot>(); Pending.Add(task); return task.Task; }
    }
}
