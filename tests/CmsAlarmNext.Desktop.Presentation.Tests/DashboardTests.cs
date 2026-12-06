using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class SiteSeverityRuleTests
{
    [Theory]
    [InlineData(ArmState.Armed, LinkHealth.Online, 1, 1, SiteSeverity.Alarm)]
    [InlineData(ArmState.Unknown, LinkHealth.Offline, 0, 1, SiteSeverity.Fault)]
    [InlineData(ArmState.Unknown, LinkHealth.Offline, 0, 0, SiteSeverity.Offline)]
    [InlineData(ArmState.Unknown, LinkHealth.Online, 0, 0, SiteSeverity.Unknown)]
    [InlineData(ArmState.Disarmed, LinkHealth.Unknown, 0, 0, SiteSeverity.Unknown)]
    [InlineData(ArmState.Unknown, LinkHealth.Degraded, 0, 0, SiteSeverity.Unknown)]
    [InlineData(ArmState.Armed, LinkHealth.Degraded, 0, 0, SiteSeverity.Degraded)]
    [InlineData(ArmState.Armed, LinkHealth.Online, 0, 0, SiteSeverity.Normal)]
    [InlineData(ArmState.Disarmed, LinkHealth.Online, 0, 0, SiteSeverity.Normal)]
    public void Worst_state_wins(ArmState arm, LinkHealth link, int alarms, int faults, SiteSeverity expected)
    {
        Assert.Equal(expected, SiteSeverityRule.Evaluate(arm, link, alarms, faults));
    }
}

public class DashboardSummaryTests
{
    private static readonly DateTimeOffset Now = StaticMonitorFeed.Now;

    [Fact]
    public void Counts_sample_world()
    {
        var summary = DashboardSummary.From(SampleWorld.Create(Now));

        Assert.Equal(Now, summary.AsOf);
        Assert.Equal(17, summary.OpenAlarms);
        Assert.Equal(16, summary.NewAlarms);
        Assert.Equal(1, summary.AcknowledgedAlarms);
        Assert.Equal(3, summary.OpenFaults);
        Assert.Equal(2, summary.NewFaults);

        Assert.Equal(12, summary.Sites);
        Assert.Equal(8, summary.SitesArmed);
        Assert.Equal(3, summary.SitesDisarmed);

        // Hải Phòng: ARM không rõ — đếm riêng, không gộp vào DISARM.
        Assert.Equal(1, summary.SitesArmUnknown);
        Assert.Equal(1, summary.SitesOffline);
        Assert.Equal(1, summary.SitesDegraded);
        Assert.Equal(1, summary.SitesLinkUnknown);

        Assert.Equal(14, summary.Devices);
        Assert.Equal(12, summary.DevicesOnline);
        Assert.Equal(2, summary.DevicesOffline);
        Assert.Equal(0, summary.DevicesOther);
    }

    [Fact]
    public void Sites_worst_first_then_name()
    {
        var states = DashboardSummary.From(SampleWorld.Create(Now)).SiteStates;

        Assert.Equal(states.OrderByDescending(s => s.Severity), states, ReferenceEqualityComparer.Instance);
        Assert.Equal(5, states.Count(s => s.Severity == SiteSeverity.Alarm));
        Assert.Equal(
            new HashSet<SiteKey> { SampleWorld.BacNinh, SampleWorld.HaiPhong },
            states.Where(s => s.Severity == SiteSeverity.Fault).Select(s => s.Site).ToHashSet());
        Assert.Equal(SiteSeverity.Unknown, states.Single(s => s.Site == SampleWorld.MyDinh).Severity);
        Assert.Equal(SiteSeverity.Normal, states.Single(s => s.Site == SiteKey.Local).Severity);

        // Trong nhóm Bình thường: Local đầu.
        Assert.Equal(SiteKey.Local, states.First(s => s.Severity == SiteSeverity.Normal).Site);
    }

    [Fact]
    public void Longest_waiting_oldest_first()
    {
        var summary = DashboardSummary.From(SampleWorld.Create(Now));

        Assert.Equal(DashboardSummary.DefaultWaitingCount, summary.LongestWaiting.Count);
        Assert.Equal(summary.LongestWaiting.OrderBy(i => i.RaisedAt), summary.LongestWaiting);
        Assert.Equal(Now.AddMinutes(-66), summary.LongestWaiting[0].RaisedAt);
        Assert.Equal(summary.LongestWaiting[0], summary.OldestUnacknowledged);
    }

    [Fact]
    public void Acknowledged_incident_is_not_oldest_unacknowledged()
    {
        var site = new SiteKey(Guid.NewGuid());
        var acknowledged = Incident(site, Now.AddHours(-2), IncidentState.Acknowledged);
        var fresh = Incident(site, Now.AddMinutes(-1), IncidentState.New);
        var snapshot = Snapshot([new SiteDto(site, "A", null)], [], [acknowledged, fresh]);

        var summary = DashboardSummary.From(snapshot);

        Assert.Equal(acknowledged, summary.LongestWaiting[0]);
        Assert.Equal(fresh, summary.OldestUnacknowledged);
    }

    [Fact]
    public void Missing_status_is_unknown_and_closed_incidents_are_ignored()
    {
        var site = new SiteKey(Guid.NewGuid());
        var closed = Incident(site, Now.AddMinutes(-5), IncidentState.Closed);
        var snapshot = Snapshot([new SiteDto(site, "Không có trạng thái", null)], [], [closed]);

        var summary = DashboardSummary.From(snapshot);

        var state = Assert.Single(summary.SiteStates);
        Assert.Equal(ArmState.Unknown, state.Arm);
        Assert.Equal(LinkHealth.Unknown, state.Link);
        Assert.Equal(SiteSeverity.Unknown, state.Severity);
        Assert.Equal(0, summary.OpenAlarms);
        Assert.Equal(1, summary.SitesArmUnknown);
        Assert.Equal(0, summary.SitesDisarmed);
        Assert.Null(summary.OldestUnacknowledged);
        Assert.Empty(summary.LongestWaiting);
    }

    [Fact]
    public void Duplicate_status_or_site_does_not_throw()
    {
        var site = new SiteKey(Guid.NewGuid());
        var snapshot = Snapshot(
            [new SiteDto(site, "A", null), new SiteDto(site, "A (trùng)", null)],
            [new SiteStatusDto(site, ArmState.Armed, 1, LinkHealth.Online, null, null), new SiteStatusDto(site, ArmState.Disarmed, 2, LinkHealth.Offline, null, null)],
            []);

        var summary = DashboardSummary.From(snapshot);

        Assert.Equal(1, summary.Sites);
        Assert.Equal(ArmState.Armed, summary.SiteStates[0].Arm);
    }

    internal static MonitorSnapshot Snapshot(
        IReadOnlyList<SiteDto> sites, IReadOnlyList<SiteStatusDto> status, IReadOnlyList<IncidentDto> incidents) =>
        new(Now, sites, status, [], incidents, []);

    internal static IncidentDto Incident(SiteKey site, DateTimeOffset raisedAt, IncidentState state, IncidentKind kind = IncidentKind.Alarm) =>
        new(
            Guid.NewGuid(),
            1,
            kind,
            2,
            state,
            site,
            "DI1",
            EventCodes.Alarm,
            raisedAt,
            raisedAt,
            1,
            state == IncidentState.New ? null : new UserRef("trucban2", "trucban2"),
            state == IncidentState.New ? null : raisedAt.AddMinutes(1));
}

public class DashboardViewModelTests
{
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeTimeProvider _time = new(StaticMonitorFeed.Now);

    [Fact]
    public void Before_data_tiles_show_dash_not_zero()
    {
        using var vm = new DashboardViewModel(_localizer, _time);

        Assert.False(vm.HasData);
        Assert.False(vm.IsUnavailable);
        Assert.Equal("[vi] Dashboard_Loading", vm.StatusText);
        Assert.Equal(DashboardViewModel.NoValue, vm.UpdatedText);
        Assert.All(vm.Tiles, t =>
        {
            Assert.Equal(DashboardViewModel.NoValue, t.Value);
            Assert.Equal(DashboardTone.Unknown, t.Tone);
        });
        Assert.False(vm.ShowNoWaiting);
    }

    [Fact]
    public void Unavailable_shows_reason()
    {
        using var vm = new DashboardViewModel(_localizer, _time);

        vm.SetUnavailable("Operator_Error_NotSupported");

        Assert.True(vm.IsUnavailable);
        Assert.Equal("[vi] Operator_Error_NotSupported", vm.StatusText);
        Assert.All(vm.Tiles, t => Assert.Equal(DashboardViewModel.NoValue, t.Value));
    }

    [Fact]
    public void Unavailable_after_data_keeps_numbers()
    {
        using var vm = new DashboardViewModel(_localizer, _time);
        vm.Update(SampleWorld.Create(StaticMonitorFeed.Now));

        vm.SetUnavailable("Operator_Error_Load");

        Assert.True(vm.HasData);
        Assert.False(vm.IsUnavailable);
        Assert.Equal("17", vm.AlarmsTile.Value);
    }

    [Fact]
    public void Update_fills_tiles_sites_and_waiting()
    {
        using var vm = new DashboardViewModel(_localizer, _time);

        vm.Update(SampleWorld.Create(StaticMonitorFeed.Now));

        Assert.True(vm.HasData);
        Assert.Null(vm.StatusText);
        Assert.Equal("17", vm.AlarmsTile.Value);
        Assert.Equal(DashboardTone.Critical, vm.AlarmsTile.Tone);
        Assert.Equal("3", vm.FaultsTile.Value);
        Assert.Equal(DashboardTone.Warning, vm.FaultsTile.Tone);
        Assert.Equal("8 / 12", vm.ArmTile.Value);
        Assert.Equal(DashboardTone.Warning, vm.ArmTile.Tone);
        Assert.Equal("3", vm.LinkTile.Value);
        Assert.Equal(DashboardTone.Critical, vm.LinkTile.Tone);
        Assert.Equal("12 / 14", vm.DevicesTile.Value);
        Assert.Equal("1:06:00", vm.WaitingTile.Value);
        Assert.Equal(DashboardTone.Critical, vm.WaitingTile.Tone);
        Assert.StartsWith("P", vm.WaitingTile.Detail, StringComparison.Ordinal);

        Assert.Equal(12, vm.Sites.Count);
        Assert.Equal(5, vm.Waiting.Count);
        Assert.Equal("1:06:00", vm.Waiting[0].WaitText);
        Assert.False(vm.ShowNoWaiting);
    }

    [Fact]
    public void Clock_advances_wait_times()
    {
        using var vm = new DashboardViewModel(_localizer, _time);
        vm.Update(SampleWorld.Create(StaticMonitorFeed.Now));

        _time.Advance(TimeSpan.FromSeconds(5));
        vm.RefreshClock();

        Assert.Equal("1:06:05", vm.WaitingTile.Value);
        Assert.Equal("1:06:05", vm.Waiting[0].WaitText);
    }

    [Fact]
    public void Only_problems_hides_normal_sites()
    {
        using var vm = new DashboardViewModel(_localizer, _time);
        vm.Update(SampleWorld.Create(StaticMonitorFeed.Now));

        vm.OnlyProblems = true;

        Assert.Equal(8, vm.Sites.Count);
        Assert.All(vm.Sites, s => Assert.True(s.HasProblem));
        Assert.False(vm.ShowNoProblems);

        vm.OnlyProblems = false;
        Assert.Equal(12, vm.Sites.Count);
    }

    [Fact]
    public void Only_problems_with_all_normal_shows_message()
    {
        using var vm = new DashboardViewModel(_localizer, _time);
        var site = new SiteKey(Guid.NewGuid());
        vm.Update(DashboardSummaryTests.Snapshot(
            [new SiteDto(site, "A", null)], [new SiteStatusDto(site, ArmState.Armed, 1, LinkHealth.Online, null, null)], []));

        vm.OnlyProblems = true;

        Assert.Empty(vm.Sites);
        Assert.True(vm.ShowNoProblems);
        Assert.True(vm.ShowNoWaiting);
        Assert.Equal("[vi] Dashboard_WaitingNone", vm.WaitingTile.Value);
        Assert.Equal(DashboardTone.Ok, vm.WaitingTile.Tone);
        Assert.Equal("0", vm.AlarmsTile.Value);
        Assert.Equal(DashboardTone.Ok, vm.AlarmsTile.Tone);
    }

    [Fact]
    public void Language_change_refreshes_texts_and_dispose_unsubscribes()
    {
        var vm = new DashboardViewModel(_localizer, _time);
        vm.Update(SampleWorld.Create(StaticMonitorFeed.Now));

        _localizer.SetLanguage(Languages.English);

        Assert.Equal("[en] Dashboard_Tile_Alarms", vm.AlarmsTile.Title);
        Assert.StartsWith("[en] Dashboard_Severity_", vm.Sites[0].SeverityText, StringComparison.Ordinal);
        Assert.StartsWith("[en]", vm.UpdatedText, StringComparison.Ordinal);

        vm.Dispose();
        Assert.Equal(0, _localizer.SubscriberCount);
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(59, "00:59")]
    [InlineData(-30, "00:00")]
    [InlineData(3723, "1:02:03")]
    public void Wait_format(int seconds, string expected)
    {
        Assert.Equal(expected, DashboardViewModel.FormatWait(TimeSpan.FromSeconds(seconds), _localizer));
    }

    [Fact]
    public void Wait_format_days_uses_localized_pattern()
    {
        var localizer = new PatternLocalizer("{0}d {1}");

        Assert.Equal("2d 03:04:05", DashboardViewModel.FormatWait(new TimeSpan(2, 3, 4, 5), localizer));
    }

    /// <summary>Localizer trả cùng một mẫu cho mọi khoá — kiểm chuỗi định dạng.</summary>
    private sealed class PatternLocalizer(string pattern) : ILocalizer
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public string Language => Languages.English;

        public string this[string key] => pattern;

        public void SetLanguage(string language)
        {
        }
    }
}

public class OperatorDashboardTests
{
    private readonly FakeLocalizer _localizer = new();

    [Fact]
    public async Task Load_feeds_dashboard_with_same_counts_as_queue()
    {
        using var vm = Create(new StaticMonitorFeed(), new FakeDashboardWindow());

        await vm.LoadAsync(CancellationToken.None);

        Assert.True(vm.Dashboard.HasData);
        Assert.Equal(vm.Queue.AlarmCount, vm.Dashboard.Summary!.OpenAlarms);
        Assert.Equal(vm.Queue.FaultCount, vm.Dashboard.Summary.OpenFaults);
        Assert.Equal(vm.NewAlarmCount, vm.Dashboard.Summary.NewAlarms);
        Assert.Equal(vm.Sites.All.Count, vm.Dashboard.AllSites.Count);
    }

    [Theory]
    [InlineData(true, "Operator_Error_NotSupported")]
    [InlineData(false, "Operator_Error_Load")]
    public async Task Load_error_marks_dashboard_unavailable(bool notSupported, string key)
    {
        Exception error = notSupported ? new ServerNotSupportedException() : new InvalidOperationException("hỏng");
        using var vm = Create(StaticMonitorFeed.Throwing(error), new FakeDashboardWindow());

        await vm.LoadAsync(CancellationToken.None);

        Assert.True(vm.Dashboard.IsUnavailable);
        Assert.Equal("[vi] " + key, vm.Dashboard.StatusText);
    }

    [Fact]
    public void Open_command_shows_window_and_dispose_closes_it()
    {
        var window = new FakeDashboardWindow();
        var vm = Create(new StaticMonitorFeed(), window);

        Assert.True(vm.OpenDashboardCommand.CanExecute(null));
        vm.OpenDashboardCommand.Execute(null);
        vm.OpenDashboardCommand.Execute(null);

        Assert.Equal(2, window.Shown.Count);
        Assert.All(window.Shown, d => Assert.Same(vm.Dashboard, d));

        vm.Dispose();
        Assert.Equal(1, window.CloseCount);
    }

    [Fact]
    public void Without_window_service_command_is_disabled()
    {
        using var vm = Create(new StaticMonitorFeed(), null);

        Assert.False(vm.CanOpenDashboard);
        Assert.False(vm.OpenDashboardCommand.CanExecute(null));
    }

    private OperatorViewModel Create(StaticMonitorFeed feed, IDashboardWindowService? window) => new(
        feed,
        _localizer,
        new UserSession("trucban1", "trucban1"),
        new OperatorMapViewModel(new UnsupportedMapApi(), new FakePreferences(), _localizer, new FakeTimeProvider(), NullLogger<OperatorMapViewModel>.Instance),
        NullLogger<OperatorViewModel>.Instance,
        window,
        new FakeTimeProvider(StaticMonitorFeed.Now));

    private sealed class FakeDashboardWindow : IDashboardWindowService
    {
        public List<DashboardViewModel> Shown { get; } = [];

        public int CloseCount { get; private set; }

        public void Show(DashboardViewModel dashboard) => Shown.Add(dashboard);

        public void Close() => CloseCount++;
    }
}

public class WindowBoundsTests
{
    // Màn hình ảo 1920×1080 tại gốc toạ độ.
    [Theory]
    [InlineData(100, 100, 1280, 760, true)]
    [InlineData(1900, 100, 1280, 760, false)] // chỉ còn 20 px trong màn hình
    [InlineData(1800, 100, 1280, 760, true)] // còn 120 px
    [InlineData(2500, 100, 1280, 760, false)] // màn thứ hai đã rút
    [InlineData(100, -50, 1280, 760, false)] // thanh tiêu đề nằm ngoài mép trên
    [InlineData(100, 1050, 1280, 760, false)] // gần như ra khỏi mép dưới
    [InlineData(100, 100, 0, 760, false)]
    [InlineData(double.NaN, 100, 1280, 760, false)]
    public void Visible_on_screen(double left, double top, double width, double height, bool expected)
    {
        Assert.Equal(expected, new WindowBounds(left, top, width, height, false).IsVisibleOn(0, 0, 1920, 1080));
    }

    [Fact]
    public void Visible_on_left_secondary_monitor()
    {
        // Màn thứ hai bên trái: vùng ảo bắt đầu từ -1920.
        Assert.True(new WindowBounds(-1800, 50, 1280, 760, true).IsVisibleOn(-1920, 0, 3840, 1080));
    }

    [Fact]
    public void Preferences_round_trip_dashboard_bounds()
    {
        var path = Path.Combine(Path.GetTempPath(), "cms-dashboard-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var bounds = new WindowBounds(10, 20, 1300, 800, true);
            new JsonPreferencesStore(path).Update(p => p with { DashboardWindow = bounds });

            Assert.Equal(bounds, new JsonPreferencesStore(path).Current.DashboardWindow);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
