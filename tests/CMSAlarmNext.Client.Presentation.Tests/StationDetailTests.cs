using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Monitoring;
namespace CMSAlarmNext.Client.Presentation.Tests;

public class StationDetailTests
{
    private static StationDetailViewModel Create(ArmStub arm, Confirm? confirm = null, DemoSession? session = null, StationSummary? row = null) => new(MonitoringTests.Id,
        new MonitoringTests.Immediate { Data = MonitoringTests.Snapshot(row ?? MonitoringTests.Row()) }, arm, session ?? MonitoringTests.Session, new MonitoringTests.Text(), (_, _) => { }, confirm ?? new Confirm());
    [Theory] [InlineData(true)] [InlineData(false)]
    public async Task Unknown_reconciles_by_command_id_without_resending(bool applied)
    {
        var arm = new ArmStub { Applied = applied }; using var vm = Create(arm); await vm.RefreshAsync();
        await vm.ArmCommand.ExecuteAsync("Armed");
        Assert.Equal(1, arm.Sent); Assert.Equal(applied ? 1 : 3, arm.Reads);
        Assert.Equal(applied ? "MonArmSucceeded" : "MonArmUnknown", vm.Message);
        if (!applied) { Assert.False(vm.ArmCommand.CanExecute("Armed")); Assert.True(vm.ReconcileCommand.CanExecute(null)); }
    }
    [Fact] public async Task Same_target_without_matching_command_does_not_confirm_success()
    {
        var arm = new ArmStub { Applied = true, OtherCommand = true }; using var vm = Create(arm); await vm.RefreshAsync();
        await vm.ArmCommand.ExecuteAsync("Armed"); Assert.Equal("MonArmUnknown", vm.Message); Assert.Equal(3, arm.Reads);
    }
    [Fact] public async Task Confirmation_is_targeted_and_pending_blocks_second_send()
    {
        var confirmation = new Confirm { Deferred = new() }; var arm = new ArmStub(); using var vm = Create(arm, confirmation); await vm.RefreshAsync();
        var send = vm.ArmCommand.ExecuteAsync("Armed");
        Assert.True(vm.Busy); Assert.False(vm.ArmCommand.CanExecute("Armed")); Assert.Equal("ST-01", confirmation.Request!.StationName);
        confirmation.Deferred.SetResult(false); await send; Assert.Equal(0, arm.Sent); Assert.False(vm.Busy);
    }
    [Theory] [InlineData(LinkState.Offline)] [InlineData(LinkState.Unknown)]
    public async Task Offline_and_unknown_links_disable_commands(LinkState link)
    {
        using var vm = Create(new(), row: MonitoringTests.Row(link:link)); await vm.RefreshAsync(); Assert.False(vm.ArmCommand.CanExecute("Armed"));
    }
    [Fact] public async Task Missing_arm_permission_hides_command_and_foreign_site_is_denied()
    {
        using var vm = Create(new(), session: MonitoringTests.Session with { Capabilities = new HashSet<string> { "Monitoring" } }); await vm.RefreshAsync(); Assert.False(vm.ShowArm);
        using var denied = Create(new(), session: MonitoringTests.Session with { AllowedSites = new HashSet<Guid>() }); await denied.RefreshAsync(); Assert.Equal(DataState.NoPermission, denied.State); Assert.Empty(denied.Devices);
    }
    [Fact] public async Task Conflict_after_confirmation_keeps_captured_version_and_projects_new_state()
    {
        var data = new MonitoringTests.Immediate();
        var confirmation = new Confirm { Deferred = new() };
        var arm = new ArmStub { Reject = true };
        using var vm = new StationDetailViewModel(MonitoringTests.Id, data, arm, MonitoringTests.Session, new MonitoringTests.Text(), (_, _) => { }, confirmation);
        await vm.RefreshAsync(); var send = vm.ArmCommand.ExecuteAsync("Armed");
        var changed = MonitoringTests.Row() with { Station = MonitoringTests.Row().Station with { Arm = ArmState.Armed, Version = 2 } };
        data.Data = MonitoringTests.Snapshot(changed); await vm.RefreshAsync();
        confirmation.Deferred.SetResult(true); await send;
        Assert.Equal(1, arm.LastRequest!.Version); Assert.Equal("VersionConflict", vm.Message); Assert.Equal("MonArmed", vm.Arm); Assert.False(vm.Busy);
    }
    [Fact] public async Task Revoked_site_is_cleared_and_never_widens_scope()
    {
        var allowed = new HashSet<Guid> { MonitoringTests.Id };
        using var vm = Create(new(), session: MonitoringTests.Session with { AllowedSites = allowed });
        await vm.RefreshAsync(); Assert.Single(vm.Stations);
        allowed.Clear(); await vm.RefreshAsync();
        Assert.Equal(DataState.NoPermission, vm.State); Assert.Empty(vm.Stations); Assert.False(vm.ShowArm); Assert.False(vm.ArmCommand.CanExecute("Armed"));
    }
    private sealed class Confirm : IArmConfirmation
    {
        public TaskCompletionSource<bool>? Deferred;
        public ArmConfirmation? Request;
        public Task<bool> ConfirmAsync(ArmConfirmation request, CancellationToken cancellationToken) { Request = request; return Deferred?.Task ?? Task.FromResult(true); }
    }
    private sealed class ArmStub : IArmService
    {
        public int Sent, Reads;
        public bool Applied, OtherCommand, Reject;
        public ArmRequest? LastRequest => _request;
        private ArmRequest? _request;
        public Task<ArmResult> SetArmAsync(DemoSession session, ArmRequest request, CancellationToken cancellationToken) { Sent++; _request = request; return Task.FromResult(new ArmResult(Reject ? CommandOutcome.Rejected : CommandOutcome.Unknown, request.CorrelationId, Reject ? "VersionConflict" : null)); }
        public Task<StationState?> ReadStationAsync(DemoSession session, Guid stationId, CancellationToken cancellationToken)
        {
            Reads++; var state = MonitoringTests.Row().Station;
            return Task.FromResult<StationState?>(Applied ? state with { Version = 2, Arm = ArmState.Armed, LastCommandId = OtherCommand ? "other" : _request!.CorrelationId } : state);
        }
    }
}
