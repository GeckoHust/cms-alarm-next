using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class TextSearchTests
{
    [Theory]
    [InlineData("Cầu Giấy", "cau giay")]
    [InlineData("Đống Đa", "dong da")]
    [InlineData("KHO LẠNH Hưng Yên", "kho lanh hung yen")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Fold_removes_diacritics_and_case(string? text, string expected)
    {
        Assert.Equal(expected, TextSearch.Fold(text));
    }

    [Theory]
    [InlineData("cau giay", true)]
    [InlineData("CẦU", true)]
    [InlineData("giay   cau", true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("cau xyz", false)]
    [InlineData("dong da", false)]
    public void All_terms_must_match(string query, bool expected)
    {
        Assert.Equal(expected, TextSearch.Matches(TextSearch.Fold("Văn phòng Cầu Giấy, Hà Nội"), query));
    }
}

public class OperatorViewModelTests
{
    private readonly FakeLocalizer _localizer = new();

    [Fact]
    public async Task Load_fills_sites_queue_and_log()
    {
        using var vm = Create();

        await vm.LoadAsync(CancellationToken.None);

        var snapshot = SampleWorld.Create(StaticMonitorFeed.Now);
        Assert.False(vm.IsLoading);
        Assert.False(vm.HasLoadError);
        Assert.Equal(12, vm.Sites.All.Count);
        Assert.Equal(12, vm.Sites.Items.Count);
        Assert.Equal(snapshot.OpenIncidents.Count(i => i.Kind == IncidentKind.Alarm), vm.Queue.AlarmCount);
        Assert.Equal(snapshot.OpenIncidents.Count(i => i.Kind == IncidentKind.Fault), vm.Queue.FaultCount);
        Assert.Equal(
            snapshot.OpenIncidents.Count(i => i.Kind == IncidentKind.Alarm && i.State == IncidentState.New),
            vm.NewAlarmCount);
        Assert.Equal(snapshot.RecentEvents.Count, vm.Log.Lines.Count);
        Assert.Equal(CenterTab.Map, vm.CenterTab);
        Assert.Equal(vm.Queue.AlarmCount + vm.Queue.FaultCount, vm.ActiveIncidentCount);
    }

    [Fact]
    public async Task Local_site_is_first_then_sites_by_name()
    {
        using var vm = await LoadedAsync();

        Assert.True(vm.Sites.Items[0].IsLocal);
        var rest = vm.Sites.Items.Skip(1).Select(s => s.Name).ToList();
        Assert.Equal(rest.Order(StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("vi-VN"), true)), rest);
    }

    [Fact]
    public async Task Site_counts_come_from_open_incidents()
    {
        using var vm = await LoadedAsync();

        var hungYen = Site(vm, SampleWorld.HungYen);
        Assert.Equal(12, hungYen.AlarmCount);
        Assert.True(hungYen.HasAlarms);

        var bacNinh = Site(vm, SampleWorld.BacNinh);
        Assert.Equal(0, bacNinh.AlarmCount);
        Assert.Equal(1, bacNinh.FaultCount);
        Assert.Equal(LinkHealth.Degraded, bacNinh.Link);
    }

    [Fact]
    public async Task Search_ignores_diacritics_and_matches_address()
    {
        using var vm = await LoadedAsync();

        vm.Sites.SearchText = "cau giay";

        Assert.Contains(vm.Sites.Items, s => s.Key == SampleWorld.CauGiay);
        Assert.Contains(vm.Sites.Items, s => s.Key == SampleWorld.HoaSen); // địa chỉ ở Cầu Giấy
        Assert.DoesNotContain(vm.Sites.Items, s => s.Key == SampleWorld.LongBien);
        Assert.False(vm.Sites.IsEmpty);

        vm.Sites.SearchText = "khong co site nay";

        Assert.True(vm.Sites.IsEmpty);
    }

    [Fact]
    public async Task Only_with_alarms_filter_keeps_sites_having_alarms()
    {
        using var vm = await LoadedAsync();

        vm.Sites.OnlyWithAlarms = true;

        Assert.NotEmpty(vm.Sites.Items);
        Assert.All(vm.Sites.Items, s => Assert.True(s.HasAlarms));
        Assert.DoesNotContain(vm.Sites.Items, s => s.Key == SampleWorld.BacNinh); // chỉ có sự cố
    }

    [Fact]
    public async Task Filtering_out_selected_site_clears_list_selection_but_keeps_detail()
    {
        using var vm = await LoadedAsync();
        vm.Sites.Selected = Site(vm, SampleWorld.DongDa);

        vm.Sites.OnlyWithAlarms = true;

        Assert.Null(vm.Sites.Selected);
        Assert.Equal(SampleWorld.DongDa, vm.SiteDetail?.Site.Key);
    }

    [Fact]
    public async Task Queue_orders_by_priority_then_oldest_first()
    {
        using var vm = await LoadedAsync();

        var items = vm.Queue.Items.ToList();

        Assert.False(vm.Queue.ShowFaults);
        Assert.All(items, i => Assert.Equal(IncidentKind.Alarm, i.Kind));
        for (var n = 1; n < items.Count; n++)
        {
            var (before, after) = (items[n - 1], items[n]);
            Assert.True(
                before.Priority > after.Priority
                || (before.Priority == after.Priority && before.Incident.RaisedAt <= after.Incident.RaisedAt),
                $"{before.SourceName} trước {after.SourceName}");
        }
    }

    [Fact]
    public async Task Fault_tab_shows_faults_and_select_switches_tab()
    {
        using var vm = await LoadedAsync();
        var fault = vm.Queue.All.First(i => i.Kind == IncidentKind.Fault);

        vm.Queue.Select(fault.Id);

        Assert.True(vm.Queue.ShowFaults);
        Assert.False(vm.Queue.IsAlarmTab);
        Assert.All(vm.Queue.Items, i => Assert.Equal(IncidentKind.Fault, i.Kind));
        Assert.Same(fault, vm.Queue.Selected);

        vm.Queue.IsAlarmTab = true;

        Assert.Null(vm.Queue.Selected);
        Assert.Same(fault, vm.Incident?.Item); // chi tiết đang xem giữ nguyên
    }

    [Fact]
    public async Task Selecting_incident_opens_incident_tab_with_its_timeline()
    {
        using var vm = await LoadedAsync();
        var repeated = vm.Queue.All.First(i => i.Incident.Occurrences > 1);

        vm.Queue.Select(repeated.Id);

        Assert.Equal(CenterTab.Incident, vm.CenterTab);
        Assert.Equal((int)CenterTab.Incident, vm.CenterTabIndex);
        Assert.True(vm.HasIncident);
        Assert.Same(repeated, vm.Incident!.Item);
        Assert.Equal(repeated.Incident.Occurrences, vm.Incident.Timeline.Count);
        Assert.All(vm.Incident.Timeline, l => Assert.Equal(repeated.Id, l.Event.IncidentId));
        Assert.Equal(vm.Incident.Timeline.OrderBy(l => l.Event.At).ToList(), vm.Incident.Timeline);
    }

    [Fact]
    public async Task Dashboard_is_fourth_center_tab_and_stays_selected_on_reload()
    {
        using var vm = await LoadedAsync();

        vm.CenterTabIndex = 3;

        Assert.Equal(CenterTab.Dashboard, vm.CenterTab);
        Assert.Equal(12, vm.Dashboard.AllSites.Count);

        // Nạp lại ảnh chụp: đang xem Tổng quan thì ở lại; đang xem chi tiết vụ (đã bị xoá) thì về Bản đồ.
        await vm.LoadAsync(CancellationToken.None);
        Assert.Equal(CenterTab.Dashboard, vm.CenterTab);

        vm.Queue.Select(vm.Queue.All.First().Id);
        Assert.Equal(CenterTab.Incident, vm.CenterTab);
        await vm.LoadAsync(CancellationToken.None);
        Assert.Equal(CenterTab.Map, vm.CenterTab);

        vm.CenterTabIndex = 4;   // chỉ số lạ ⇒ Bản đồ
        Assert.Equal(CenterTab.Map, vm.CenterTab);
    }

    [Fact]
    public async Task Acknowledged_incident_shows_owner()
    {
        using var vm = await LoadedAsync();
        var taken = vm.Queue.All.First(i => i.Incident.Owner is not null && i.Kind == IncidentKind.Alarm);

        vm.Queue.Select(taken.Id);

        Assert.False(taken.IsNew);
        Assert.True(taken.HasOwner);
        Assert.Equal("[vi] Incident_OwnerFormat", taken.OwnerText);
        Assert.Contains(vm.Incident!.Timeline, l => l.Event.Code == EventCodes.Acknowledged && l.Event.Actor == "trucban2");
    }

    [Fact]
    public async Task Selecting_site_opens_site_tab_with_devices_and_recent_events()
    {
        using var vm = await LoadedAsync();

        vm.Sites.Selected = Site(vm, SampleWorld.LongBien);

        Assert.Equal(CenterTab.Site, vm.CenterTab);
        Assert.Equal(2, vm.SiteDetail!.Devices.Count);
        Assert.False(vm.SiteDetail.HasNoDevices);
        Assert.NotEmpty(vm.SiteDetail.RecentEvents);
        Assert.All(vm.SiteDetail.RecentEvents, l => Assert.Equal(SampleWorld.LongBien, l.Event.Site));
        Assert.Equal(vm.SiteDetail.RecentEvents.OrderByDescending(l => l.Event.At).ToList(), vm.SiteDetail.RecentEvents);
        Assert.NotNull(vm.SiteDetail.ArmChangedText);

        vm.Sites.Selected = Site(vm, SampleWorld.MyDinh);

        Assert.True(vm.SiteDetail!.HasNoDevices);
        Assert.Null(vm.SiteDetail.ArmChangedText);
    }

    [Fact]
    public async Task Site_without_status_is_unknown_not_disarmed()
    {
        var site = new SiteDto(new SiteKey(Guid.NewGuid()), "Site lạ", null);
        var snapshot = new MonitorSnapshot(StaticMonitorFeed.Now, [site], [], [], [], []);
        using var vm = Create(new StaticMonitorFeed(() => snapshot));

        await vm.LoadAsync(CancellationToken.None);

        var item = Assert.Single(vm.Sites.Items);
        Assert.Equal(ArmState.Unknown, item.Arm);
        Assert.Equal(LinkHealth.Unknown, item.Link);
        Assert.Equal("[vi] Arm_Unknown", item.ArmText);
        Assert.True(vm.Queue.IsEmpty);
    }

    [Fact]
    public async Task Server_without_api_shows_not_supported()
    {
        using var vm = Create(StaticMonitorFeed.Throwing(new ServerNotSupportedException()));

        await vm.LoadAsync(CancellationToken.None);

        Assert.True(vm.HasLoadError);
        Assert.Equal("[vi] Operator_Error_NotSupported", vm.LoadErrorText);
        Assert.False(vm.IsLoading);
        Assert.Empty(vm.Sites.Items);
    }

    [Fact]
    public async Task Unexpected_error_shows_load_error_and_text_follows_language()
    {
        using var vm = Create(StaticMonitorFeed.Throwing(new HttpRequestException("mất mạng")));

        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal("[vi] Operator_Error_Load", vm.LoadErrorText);

        _localizer.SetLanguage(Languages.English);

        Assert.Equal("[en] Operator_Error_Load", vm.LoadErrorText);
    }

    [Fact]
    public async Task Cancellation_is_not_reported_as_error()
    {
        using var vm = Create();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vm.LoadAsync(cts.Token));

        Assert.False(vm.HasLoadError);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Reload_clears_previous_error()
    {
        var fail = true;
        using var vm = Create(new StaticMonitorFeed(() => fail
            ? throw new InvalidOperationException("lỗi")
            : SampleWorld.Create(StaticMonitorFeed.Now)));
        await vm.LoadAsync(CancellationToken.None);
        Assert.True(vm.HasLoadError);

        fail = false;
        await vm.LoadAsync(CancellationToken.None);

        Assert.False(vm.HasLoadError);
        Assert.Null(vm.LoadErrorText);
        Assert.NotEmpty(vm.Sites.Items);
    }

    [Fact]
    public async Task Language_switch_refreshes_visible_texts()
    {
        using var vm = await LoadedAsync();
        vm.Queue.Select(vm.Queue.All.First().Id);
        vm.Sites.Selected = vm.Sites.Items[0];
        var site = vm.Sites.Items[0];
        var line = vm.Log.Lines[0];
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _localizer.SetLanguage(Languages.English);

        Assert.StartsWith("[en]", site.ArmText, StringComparison.Ordinal);
        Assert.StartsWith("[en]", vm.Queue.Selected!.StateText, StringComparison.Ordinal);
        Assert.StartsWith("[en]", vm.Queue.AlarmTabText, StringComparison.Ordinal);
        Assert.StartsWith("[en]", line.EventText, StringComparison.Ordinal);
        Assert.Contains(nameof(OperatorViewModel.NewAlarmText), raised);
        Assert.StartsWith("[en]", vm.NewAlarmText, StringComparison.Ordinal);
    }

    [Fact]
    public void Site_and_queue_panes_start_expanded_and_toggle()
    {
        // Mỗi lần vào màn trực ban (ViewModel mới) hai vùng đều mở — không nhớ trạng thái thu gọn (TB-15 Q2).
        using var vm = Create();
        var raised = new List<string?>();
        vm.Queue.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.True(vm.Sites.IsExpanded);
        Assert.True(vm.Queue.IsExpanded);

        vm.Sites.ToggleExpandedCommand.Execute(null);
        vm.Queue.ToggleExpandedCommand.Execute(null);

        Assert.False(vm.Sites.IsExpanded);
        Assert.False(vm.Queue.IsExpanded);
        Assert.Contains(nameof(AlarmQueueViewModel.IsExpanded), raised);

        vm.Sites.ToggleExpandedCommand.Execute(null);

        Assert.True(vm.Sites.IsExpanded);
        Assert.False(vm.Queue.IsExpanded);
    }

    [Fact]
    public async Task Collapsed_rail_counts_sites_with_open_incidents_regardless_of_filter()
    {
        using var vm = await LoadedAsync();
        var incidents = SampleWorld.Create(StaticMonitorFeed.Now).OpenIncidents;
        var withAlarms = incidents.Where(i => i.Kind == IncidentKind.Alarm).Select(i => i.Site).Distinct().Count();
        var withFaults = incidents.Where(i => i.Kind == IncidentKind.Fault).Select(i => i.Site).Distinct().Count();
        Assert.True(withAlarms > 1);
        Assert.True(withFaults > 0);

        Assert.Equal(withAlarms, vm.Sites.SitesWithAlarms);
        Assert.Equal(withFaults, vm.Sites.SitesWithFaults);

        vm.Sites.SearchText = "cau giay";
        vm.Sites.OnlyWithAlarms = true;

        Assert.Equal(withAlarms, vm.Sites.SitesWithAlarms);
        Assert.Equal(withFaults, vm.Sites.SitesWithFaults);
    }

    [Fact]
    public void Dispose_unsubscribes_from_localizer()
    {
        var vm = Create();
        Assert.Equal(3, _localizer.SubscriberCount);   // màn trực ban + tab Bản đồ + Tổng quan (TQ-01)

        vm.Dispose();

        Assert.Equal(0, _localizer.SubscriberCount);
    }

    private static SiteItemViewModel Site(OperatorViewModel vm, SiteKey key) => vm.Sites.All.Single(s => s.Key == key);

    private async Task<OperatorViewModel> LoadedAsync()
    {
        var vm = Create();
        await vm.LoadAsync(CancellationToken.None);
        return vm;
    }

    private OperatorViewModel Create(StaticMonitorFeed? feed = null) => new(
        feed ?? new StaticMonitorFeed(),
        _localizer,
        new UserSession("trucban1", "trucban1"),
        new OperatorMapViewModel(new UnsupportedMapApi(), new FakePreferences(), _localizer, new FakeTimeProvider(), NullLogger<OperatorMapViewModel>.Instance),
        NullLogger<OperatorViewModel>.Instance);
}
