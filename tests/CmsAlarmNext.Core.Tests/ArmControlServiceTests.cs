using System.Collections.Immutable;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.EventAlarm.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>GD-05b: ARM / DISARM theo site — chỉ ghi ARM / DISARM, chưa rõ không phải DISARM, revision, nhật ký.</summary>
public sealed class ArmControlServiceTests
{
    private static readonly Guid SiteA = Guid.NewGuid();
    private static readonly ArmGroup GroupA = new(SiteA);
    private static readonly ArmGroup Unassigned = new(null);
    private static readonly CatalogActor Operator = new("trucban", PermissionSet.FromRoles([new RoleGrant("Trực ban", false, [Permissions.ArmingControl])]));
    private static readonly CatalogActor Viewer = new("xem", PermissionSet.FromRoles([new RoleGrant("Xem", false, [Permissions.RulesManage])]));

    private readonly FakeArmStore _store = new();
    private readonly FakeSites _sites = new();
    private readonly List<(string Login, CatalogAuditEntry Entry)> _audit = [];
    private int _reloadRequests;

    [Fact]
    public async Task Not_loaded_means_unknown_everywhere_and_nothing_is_written()
    {
        var arms = Create();

        Assert.False(arms.IsLoaded);
        Assert.Equal(ArmState.Unknown, arms.States.Of(GroupA));
        Assert.Equal(ArmState.Unknown, arms.States.Of(Unassigned));
        Assert.Equal(0, arms.Snapshot.RevisionOf(GroupA));
        Assert.Equal(new ArmProblem(ArmIssue.SourceUnavailable), await arms.SetAsync(GroupA, ArmState.Disarmed, 0, Operator, default));
        Assert.Empty(_store.Saved);
        Assert.Equal(1, _reloadRequests);
    }

    [Fact]
    public async Task Read_error_turns_known_states_back_to_unknown_never_disarmed()
    {
        _store.Current = State((GroupA, ArmState.Armed, 3));
        var arms = await LoadedAsync();
        Assert.Equal(ArmState.Armed, arms.States.Of(GroupA));
        var version = arms.Version;

        _store.LoadFailure = new InvalidOperationException("mất kết nối");
        await Assert.ThrowsAsync<InvalidOperationException>(() => arms.ReloadAsync(default));

        Assert.False(arms.IsLoaded);
        Assert.Equal(ArmState.Unknown, arms.States.Of(GroupA));
        Assert.True(arms.Version > version);
    }

    [Fact]
    public async Task Arm_then_disarm_bumps_revision_and_writes_audit()
    {
        _sites.Names[SiteA] = "Kho A";
        var time = new FixedTime(new DateTimeOffset(2026, 11, 27, 8, 0, 0, TimeSpan.Zero));
        var arms = await LoadedAsync(time);

        Assert.Null(await arms.SetAsync(GroupA, ArmState.Armed, 0, Operator, default));
        Assert.Equal(new ArmGroupState(ArmState.Armed, 1, time.Now, "trucban"), arms.Snapshot.Find(GroupA));
        Assert.Null(await arms.SetAsync(GroupA, ArmState.Disarmed, 1, Operator, default));

        Assert.Equal((ArmState.Disarmed, 2L), (arms.States.Of(GroupA), arms.Snapshot.RevisionOf(GroupA)));
        Assert.Equal([0L, 1L], _store.Saved.Select(s => s.ExpectedRevision));
        Assert.Equal(
            [("trucban", new CatalogAuditEntry("site_armed", "ARM site", "Kho A: chưa rõ → ARM")),
                ("trucban", new CatalogAuditEntry("site_disarmed", "DISARM site", "Kho A: ARM → DISARM"))],
            _audit);
        Assert.Equal(_audit.Select(a => a.Entry), _store.Saved.Select(s => s.Audit));
    }

    [Theory]
    [InlineData(ArmState.Unknown)]
    [InlineData((ArmState)99)]
    public async Task Only_arm_or_disarm_can_be_written(ArmState target)
    {
        var arms = await LoadedAsync();

        Assert.Equal(new ArmProblem(ArmIssue.InvalidTarget), await arms.SetAsync(GroupA, target, 0, Operator, default));
        Assert.Empty(_store.Saved);
        Assert.Empty(_audit);
    }

    [Fact]
    public async Task Stale_revision_is_refused()
    {
        _store.Current = State((GroupA, ArmState.Disarmed, 4));
        var arms = await LoadedAsync();

        Assert.Equal(new ArmProblem(ArmIssue.ModifiedElsewhere), await arms.SetAsync(GroupA, ArmState.Armed, 3, Operator, default));
        Assert.Equal(new ArmProblem(ArmIssue.ModifiedElsewhere), await arms.SetAsync(Unassigned, ArmState.Armed, 1, Operator, default));
        Assert.Empty(_store.Saved);
        Assert.Equal(ArmState.Disarmed, arms.States.Of(GroupA));
    }

    [Fact]
    public async Task Setting_the_current_state_changes_nothing()
    {
        _store.Current = State((GroupA, ArmState.Armed, 2));
        var arms = await LoadedAsync();
        var version = arms.Version;

        Assert.Null(await arms.SetAsync(GroupA, ArmState.Armed, 2, Operator, default));

        Assert.Equal(2, arms.Snapshot.RevisionOf(GroupA));
        Assert.Equal(version, arms.Version);
        Assert.Empty(_store.Saved);
        Assert.Empty(_audit);
    }

    [Fact]
    public async Task Without_arming_permission_nothing_is_written()
    {
        var arms = await LoadedAsync();

        Assert.Equal(new ArmProblem(ArmIssue.PermissionDenied), await arms.SetAsync(GroupA, ArmState.Armed, 0, Viewer, default));
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Missing_site_is_refused_but_unknown_site_is_left_to_the_database()
    {
        _sites.Missing.Add(SiteA);
        var arms = await LoadedAsync();
        Assert.Equal(new ArmProblem(ArmIssue.SiteNotFound), await arms.SetAsync(GroupA, ArmState.Armed, 0, Operator, default));
        Assert.Empty(_store.Saved);

        // Danh mục site chưa nạp: không coi là "không có" — ghi, khoá ngoại quyết định; nhật ký ghi mã site
        var other = Guid.NewGuid();
        Assert.Null(await arms.SetAsync(new ArmGroup(other), ArmState.Armed, 0, Operator, default));
        Assert.Equal($"{other}: chưa rõ → ARM", Assert.Single(_audit).Entry.Detail);
    }

    [Fact]
    public async Task Unassigned_group_has_its_own_state()
    {
        _store.Current = State((GroupA, ArmState.Armed, 1));
        var arms = await LoadedAsync();

        Assert.Null(await arms.SetAsync(Unassigned, ArmState.Disarmed, 0, Operator, default));

        Assert.Equal((ArmState.Disarmed, ArmState.Armed), (arms.States.Of(Unassigned), arms.States.Of(GroupA)));
        Assert.Equal("(Chưa có site): chưa rõ → DISARM", Assert.Single(_audit).Entry.Detail);
    }

    [Fact]
    public async Task Conflict_from_the_store_reloads_and_reports_modified_elsewhere()
    {
        var arms = await LoadedAsync();
        _store.NextProblem = new ArmProblem(ArmIssue.ModifiedElsewhere);
        _store.Current = State((GroupA, ArmState.Disarmed, 1));   // nơi khác vừa ghi

        Assert.Equal(new ArmProblem(ArmIssue.ModifiedElsewhere), await arms.SetAsync(GroupA, ArmState.Armed, 0, Operator, default));

        Assert.Equal((ArmState.Disarmed, 1L), (arms.States.Of(GroupA), arms.Snapshot.RevisionOf(GroupA)));
        Assert.Empty(_audit);
    }

    [Fact]
    public async Task Infrastructure_failure_while_saving_makes_every_group_unknown()
    {
        _store.Current = State((GroupA, ArmState.Armed, 1), (Unassigned, ArmState.Armed, 1));
        var arms = await LoadedAsync();
        _store.NextFailure = new TimeoutException("hết giờ lúc commit");

        await Assert.ThrowsAsync<TimeoutException>(() => arms.SetAsync(GroupA, ArmState.Disarmed, 1, Operator, default));

        Assert.False(arms.IsLoaded);
        Assert.Equal(ArmState.Unknown, arms.States.Of(GroupA));
        Assert.Equal(ArmState.Unknown, arms.States.Of(Unassigned));
        Assert.Equal(1, _reloadRequests);
        Assert.Empty(_audit);
    }

    [Fact]
    public void Rule_view_drops_rows_that_are_not_arm_or_disarm()
    {
        var state = State((GroupA, ArmState.Unknown, 1), (Unassigned, ArmState.Disarmed, 1));

        Assert.Equal([Unassigned], state.ToArmStates().Groups.Keys);
        Assert.Equal(ArmState.Unknown, state.ToArmStates().Of(GroupA));
    }

    private static ArmCatalogState State(params (ArmGroup Group, ArmState State, long Revision)[] rows) =>
        new(rows.ToImmutableDictionary(r => r.Group, r => new ArmGroupState(r.State, r.Revision, DateTimeOffset.UnixEpoch, "admin")));

    private ArmControlService Create(TimeProvider? time = null) =>
        new(_store, _sites, time, (login, entry) => _audit.Add((login, entry)), (_, _) => { }, () => _reloadRequests++);

    private async Task<ArmControlService> LoadedAsync(TimeProvider? time = null)
    {
        var arms = Create(time);
        await arms.ReloadAsync(default);
        return arms;
    }

    private sealed class FakeArmStore : IArmStateStore
    {
        public ArmCatalogState Current { get; set; } = ArmCatalogState.Empty;

        public List<(ArmGroup Group, long ExpectedRevision, ArmGroupState Next, CatalogAuditEntry Audit)> Saved { get; } = [];

        public ArmProblem? NextProblem { get; set; }

        public Exception? NextFailure { get; set; }

        public Exception? LoadFailure { get; set; }

        public string Name => "fake";

        public Task<ArmCatalogState> LoadAsync(CancellationToken cancellationToken) =>
            LoadFailure is null ? Task.FromResult(Current) : Task.FromException<ArmCatalogState>(LoadFailure);

        public Task<ArmProblem?> SaveAsync(
            ArmGroup group, long expectedRevision, ArmGroupState next, string actorLogin, CatalogAuditEntry audit, CancellationToken cancellationToken)
        {
            if (NextFailure is { } failure)
            {
                NextFailure = null;
                return Task.FromException<ArmProblem?>(failure);
            }

            if (NextProblem is { } problem)
            {
                NextProblem = null;
                return Task.FromResult<ArmProblem?>(problem);
            }

            Saved.Add((group, expectedRevision, next, audit));
            Current = new ArmCatalogState(Current.Groups.SetItem(group, next));
            return Task.FromResult<ArmProblem?>(null);
        }
    }

    private sealed class FakeSites : IArmSiteDirectory
    {
        public Dictionary<Guid, string> Names { get; } = [];

        public HashSet<Guid> Missing { get; } = [];

        public Lookup<string> FindSite(Guid siteId) =>
            Names.TryGetValue(siteId, out var name) ? Lookup<string>.Found(name) : Missing.Contains(siteId) ? Lookup<string>.Missing : Lookup<string>.Unknown;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now => now;

        public override DateTimeOffset GetUtcNow() => now;
    }
}
