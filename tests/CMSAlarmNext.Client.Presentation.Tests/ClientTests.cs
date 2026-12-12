using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
using CMSAlarmNext.Client.Presentation.Modules.Home;
using CMSAlarmNext.Client.Presentation.Navigation;

namespace CMSAlarmNext.Client.Presentation.Tests;
public class ClientTests
{
    private static readonly Guid SiteId = Guid.Empty;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
    private static readonly DemoSession Session = new("tester", "Operator", new HashSet<Guid> { SiteId }, new HashSet<string> { "Home", "Dashboard", "Alarms" });
    private static MonitorSnapshot Snapshot(int revision = 1)
    {
        var device = new Device(Guid.NewGuid(), SiteId, LinkState.Unknown);
        var alarm = new Incident(Guid.NewGuid(), SiteId, 4, IncidentKind.Alarm, IncidentState.New, Now.AddMinutes(-5), "DI");
        return new(revision, Now, [new(SiteId, "ST", ArmState.Unknown, LinkState.Unknown)], [device, device],
            [new(Guid.NewGuid(), device.Id)], [alarm, alarm, alarm with { Id = Guid.NewGuid(), Kind = IncidentKind.Fault },
            alarm with { Id = Guid.NewGuid(), State = IncidentState.Closed }]);
    }
    [Fact] public void Projection_deduplicates_and_separates_unknown_fault_closed()
    {
        var s = DashboardProjection.Filter(Snapshot(), SiteScope.All, Session.AllowedSites);
        var totals = DashboardProjection.Count(s);
        Assert.Equal(1, totals.Devices); Assert.Equal(1, totals.OpenAlarms); Assert.Equal(1, totals.NewAlarms);
        Assert.Equal(0, totals.Armed); Assert.Equal(1, totals.UnknownArm); Assert.Equal(1, totals.UnknownLink);
    }
    [Fact] public void Empty_scope_is_fail_closed_but_empty_guid_is_valid_site()
    {
        Assert.Empty(DashboardProjection.Filter(Snapshot(), SiteScope.None, Session.AllowedSites).Sites);
        Assert.Single(DashboardProjection.Filter(Snapshot(), SiteScope.One(Guid.Empty), Session.AllowedSites).Sites);
        Assert.Empty(DashboardProjection.Filter(Snapshot(), SiteScope.All, new HashSet<Guid>()).Sites);
    }
    [Fact] public void Priority_four_is_highest_and_queue_uses_oldest_first()
    {
        var s = Snapshot();
        var a = s.Incidents[0];
        s = s with { Incidents = [a with { Id = Guid.NewGuid(), Priority = 0 }, a, a with { Id = Guid.NewGuid(), RaisedAt = Now.AddHours(-1) }] };
        var queue = DashboardProjection.Queue(s);
        Assert.Equal(Now.AddHours(-1), queue[0].RaisedAt); Assert.Equal(4, queue[1].Priority); Assert.Equal(0, queue[2].Priority);
    }
    [Fact] public void Unsupported_inputs_are_not_zero()
    {
        Assert.Null(DashboardProjection.Count(Snapshot() with { SupportsInputs = false }).Inputs);
    }
    [Fact] public async Task Late_response_cannot_replace_newer_request()
    {
        var backend = new DeferredBackend();
        using var vm = new DashboardViewModel(backend, Session, new TextStub(), TimeProvider.System, (_, _) => { });
        var first = vm.RefreshAsync(); var second = vm.RefreshAsync();
        backend.Queries[1].SetResult(Snapshot(2)); await second;
        backend.Queries[0].SetResult(Snapshot(1)); await first;
        Assert.Equal("2", vm.Revision);
    }
    [Fact] public async Task Disposal_prevents_late_data_update()
    {
        var backend = new DeferredBackend();
        var vm = new DashboardViewModel(backend, Session, new TextStub(), TimeProvider.System, (_, _) => { });
        var query = vm.RefreshAsync(); vm.Dispose(); backend.Queries[0].SetResult(Snapshot()); await query;
        Assert.Equal("—", vm.Revision);
    }
    [Fact] public async Task Failure_after_snapshot_preserves_timestamp_and_marks_stale()
    {
        var backend = new DeferredBackend();
        using var vm = new DashboardViewModel(backend, Session, new TextStub(), TimeProvider.System, (_, _) => { });
        var query = vm.RefreshAsync(); backend.Queries[0].SetResult(Snapshot()); await query;
        var time = vm.Updated;
        query = vm.RefreshAsync(); backend.Queries[1].SetException(new InvalidOperationException()); await query;
        Assert.Equal(DataState.Stale, vm.State); Assert.Equal(time, vm.Updated); Assert.Equal("1", vm.Revision);
    }
    [Fact] public async Task No_permission_does_not_query_backend()
    {
        var backend = new DeferredBackend();
        using var vm = new DashboardViewModel(backend, Session with { AllowedSites = new HashSet<Guid>() }, new TextStub(), TimeProvider.System, (_, _) => { });
        await vm.RefreshAsync(); Assert.Empty(backend.Queries); Assert.Equal(DataState.NoPermission, vm.State);
    }
    [Fact] public void Workspace_is_unique_and_pinned_items_survive_close_others()
    {
        using var manager = new WorkspaceManager();
        var first = manager.Open("Home", "", Session.Capabilities, _ => null); first.Pinned = true;
        var second = manager.Open("Dashboard", "", Session.Capabilities, _ => null);
        Assert.Same(second, manager.Open("Dashboard", "", Session.Capabilities, _ => throw new Exception()));
        manager.CloseOthers(); Assert.Equal(2, manager.Items.Count);
        manager.Close(second); Assert.True(second.IsDisposed); Assert.Same(first, manager.Selected);
        Assert.Throws<UnauthorizedAccessException>(() => manager.Open("Users", "", Session.Capabilities, _ => null));
    }
    [Fact] public void Workspace_move_and_save_keep_order_and_pin()
    {
        using var manager = new WorkspaceManager();
        manager.Open("Home", "", Session.Capabilities, _ => null);
        var dash = manager.Open("Dashboard", "", Session.Capabilities, _ => null); dash.Pinned = true;
        manager.Move(-1); Assert.Equal("Dashboard", manager.Save()[0].Module); Assert.True(manager.Save()[0].Pinned);
    }
    [Fact] public void Workspace_move_at_edges_keeps_selection_and_null_is_ignored_while_tabs_remain()
    {
        using var manager = new WorkspaceManager();
        manager.Open("Home", "", Session.Capabilities, _ => null);
        var last = manager.Open("Dashboard", "", Session.Capabilities, _ => null);
        var moves = 0;
        manager.Items.CollectionChanged += (_, e) => { if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move) moves++; };
        manager.Move(1);                                    // đã ở cuối: không dời, không phát Move
        Assert.Equal(0, moves); Assert.Same(last, manager.Selected);
        manager.Move(-1); manager.Move(-1);                 // dời về đầu rồi bấm tiếp
        Assert.Equal(1, moves); Assert.Same(last, manager.Selected); Assert.Same(last, manager.Items[0]);
        manager.Selected = null;                            // ListBox ghi null khi tập tab đổi
        Assert.Same(last, manager.Selected);
        manager.Clear();
        Assert.Null(manager.Selected);
    }
    [Fact] public async Task Logout_cancels_pending_login_and_does_not_restore_session()
    {
        var backend = new DeferredBackend();
        using var vm = new ClientViewModel(backend, new MemoryPreferences(), new TextStub(), new ThemeStub(), TimeProvider.System);
        var login = vm.LoginAsync("demo"); vm.Logout(); backend.Login.SetResult(Session); await login;
        Assert.Null(vm.Session); Assert.Empty(vm.Workspaces.Items);
    }
    [Fact] public async Task Restore_discards_disallowed_workspace_and_context()
    {
        var preferences = new MemoryPreferences { Value = new(Workspaces: [new("Users", "", false), new("Alarms", "incident=secret", false), new("Home", "", false)]) };
        var backend = new DeferredBackend(); backend.Login.SetResult(Session);
        using var vm = new ClientViewModel(backend, preferences, new TextStub(), new ThemeStub(), TimeProvider.System);
        await vm.LoginAsync("demo"); Assert.Single(vm.Workspaces.Items); Assert.Equal("Home", vm.Workspaces.Selected!.Module);
        vm.Logout(); Assert.Null(vm.Session); Assert.Empty(vm.Modules);
    }
    [Fact] public async Task Notification_badge_is_session_wide_and_mute_is_shared_with_popup()
    {
        var alarms = new FakeAlarms(); alarms.Add(4); alarms.Add(3); alarms.Add(2, IncidentState.Acknowledged);
        var backend = new DeferredBackend(); backend.Login.SetResult(Session with { AllowedSites = new HashSet<Guid> { FakeAlarms.SiteA } });
        using var vm = new ClientViewModel(backend, new MemoryPreferences(), new TextStub(), new ThemeStub(), TimeProvider.System, alarms: alarms);
        Assert.Equal("—", vm.NotificationCount);
        await vm.LoginAsync("demo"); await vm.Notifications!.RefreshAsync();
        Assert.Null(vm.Dashboard); Assert.Equal("2", vm.NotificationCount);                // không cần tab Dashboard
        vm.ToggleMuteCommand.Execute(null); Assert.True(vm.Popup!.Muted); Assert.True(vm.Muted);
        vm.Popup.Muted = false; Assert.False(vm.Muted);
        vm.Logout(); Assert.Null(vm.Notifications); Assert.Equal("—", vm.NotificationCount); Assert.False(vm.Muted);
    }
    [Fact] public void Presentation_has_no_windows_or_server_reference()
    {
        var references = typeof(ClientViewModel).Assembly.GetReferencedAssemblies().Select(x => x.Name ?? "").ToArray();
        Assert.DoesNotContain(references, x => x.Contains("PresentationFramework") || x.Contains("WindowsBase") || x.Contains("CmsAlarmNext.Server") || x.Contains("Npgsql"));
    }
    [Fact] public async Task Window_and_container_can_dispose_viewmodel_twice()
    {
        var backend = new DeferredBackend(); backend.Login.SetResult(Session);
        var vm = new ClientViewModel(backend, new MemoryPreferences(), new TextStub(), new ThemeStub(), TimeProvider.System);
        await vm.LoginAsync("demo"); vm.Dispose(); vm.Dispose();
        Assert.Empty(vm.Workspaces.Items);
    }
    [Fact] public async Task Late_failure_is_ignored_after_replacement()
    {
        var backend = new DeferredBackend();
        using var vm = new DashboardViewModel(backend, Session, new TextStub(), TimeProvider.System, (_, _) => { });
        var first = vm.RefreshAsync(); var second = vm.RefreshAsync();
        backend.Queries[1].SetResult(Snapshot(2)); await second;
        backend.Queries[0].SetException(new InvalidOperationException()); await first;
        Assert.Equal(DataState.Current, vm.State); Assert.Equal("2", vm.Revision);
    }
    [Fact] public void Closing_tabs_preserves_home_pins_and_selects_neighbor()
    {
        using var manager = new WorkspaceManager();
        var home = manager.Open("Home", "", Session.Capabilities, _ => null);
        var dash = manager.Open("Dashboard", "", Session.Capabilities, _ => null);
        var alarm = manager.Open("Alarms", "", Session.Capabilities, _ => null);
        Assert.False(home.HasCloseButton); Assert.False(home.CanClose);
        manager.Close(home); Assert.Contains(home, manager.Items);
        dash.Pinned = true; manager.Close(dash); Assert.Contains(dash, manager.Items);
        Assert.False(dash.CanClose); dash.Pinned = false; Assert.True(dash.CanClose);
        manager.Close(dash); Assert.Same(alarm, manager.Selected); Assert.True(dash.IsDisposed);
        dash = manager.Open("Dashboard", "", Session.Capabilities, _ => null);
        manager.Selected = alarm; manager.Close(alarm); Assert.Same(dash, manager.Selected);
        manager.CloseOthers(); Assert.Contains(home, manager.Items);
        manager.Close(dash); Assert.Same(home, manager.Selected); Assert.Single(manager.Items);
    }
    [Fact] public async Task Restoring_without_home_adds_home_and_close_command_targets_its_parameter()
    {
        var preferences = new MemoryPreferences { Value = new(Workspaces: [new("Alarms", "", false)]) };
        var backend = new DeferredBackend(); backend.Login.SetResult(Session);
        using var vm = new ClientViewModel(backend, preferences, new TextStub(), new ThemeStub(), TimeProvider.System);
        await vm.LoginAsync("demo");
        var home = Assert.Single(vm.Workspaces.Items, w => w.Module == "Home");
        var alarm = vm.Workspaces.Selected!;
        vm.Open("Home"); vm.CloseWorkspaceCommand.Execute(alarm);
        Assert.True(alarm.IsDisposed); Assert.Same(home, vm.Workspaces.Selected);
        vm.CloseWorkspaceCommand.Execute(home); Assert.Single(vm.Workspaces.Items);
    }
    [Fact] public async Task Restore_maps_old_camera_catalog_key_to_single_camera_tab()
    {
        var session = Session with { Capabilities = new HashSet<string> { "Home", "CameraViewer" } };
        var preferences = new MemoryPreferences { Value = new(Workspaces: [new("Cameras", "", true), new("CameraViewer", "", false)],
            Favorites: ["Cameras"], Recent: ["Cameras", "CameraViewer"]) };
        var backend = new DeferredBackend(); backend.Login.SetResult(session);
        using var vm = new ClientViewModel(backend, preferences, new TextStub(), new ThemeStub(), TimeProvider.System);
        await vm.LoginAsync("demo");
        var camera = Assert.Single(vm.Workspaces.Items, w => w.Module == "CameraViewer");
        Assert.True(camera.Pinned); Assert.DoesNotContain(vm.Workspaces.Items, w => w.Module == "Cameras");
        Assert.Equal("CameraViewer", Assert.Single(vm.Favorites).Key);
        Assert.DoesNotContain(vm.Modules, m => m.Key == "Cameras");
        Assert.Single(vm.Recent, m => m.Key == "CameraViewer");
    }
    private sealed class DeferredBackend : IMockBackend
    {
        public List<TaskCompletionSource<MonitorSnapshot>> Queries { get; } = [];
        public TaskCompletionSource<DemoSession> Login { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<DemoSession> LoginAsync(string account, string password, string profile, CancellationToken cancellationToken) => Login.Task;
        public Task<MonitorSnapshot> QueryAsync(DemoScenario scenario, CancellationToken cancellationToken)
        { var query = new TaskCompletionSource<MonitorSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously); Queries.Add(query); return query.Task; }
    }
    private sealed class TextStub : IText
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public string this[string key] => key;
        public string Language { get; private set; } = "vi";
        public void SetLanguage(string language) { Language = language; PropertyChanged?.Invoke(this, new("Item[]")); }
    }
    private sealed class ThemeStub : ITheme { public bool IsDark { get; private set; } = true; public void SetDark(bool dark) => IsDark = dark; }
    private sealed class MemoryPreferences : IPreferences
    {
        public ClientPreferences Value { get; set; } = new();
        public ClientPreferences Load(string account) => Value;
        public void Save(string account, ClientPreferences preferences) { if (account != "__login") Value = preferences; }
    }
}
