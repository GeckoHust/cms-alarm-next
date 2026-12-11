using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Modules.Dashboard;

public record Choice(string Key, string Label)
{
    public override string ToString() => Label;
}
public record PeriodChoice(string Key, string Label, bool Selected);
public record SiteRow(Guid Id, string Name, string Protection, string ArmKey, string Connection, string LinkKey, string Count);
public record AlarmRow(Guid Id, Guid SiteId, string Priority, int Group, string Site, string Source, string State, string Time, string Wait);
// Dữ liệu đã chiếu cho biểu đồ — View chỉ vẽ. ColorIndex: nhóm ưu tiên (0 Cao, 1 Trung bình, 2 Thấp) hoặc trạng thái (0 Mới, 1 Đã nhận, 2 Đã đóng).
public record ChartSegment(string Key, string Label, int Value, int ColorIndex, string Tooltip);
public record ChartColumn(string Label, IReadOnlyList<ChartSegment> Segments) { public int Total => Segments.Sum(s => s.Value); }
public record ChartPoint(string Label, IReadOnlyList<int> Values, bool Future, string Tooltip) { public int Total => Values.Sum(); }
public record BarRow(string Key, string Label, string Value, double Fraction, IReadOnlyList<ChartSegment> Segments, string Tooltip);
public record PriorityCard(string Label, string Range, string Value, int ColorIndex);
public record StateSlice(string Key, string Label, string Value, string Percent, int ColorIndex);

public sealed class DashboardViewModel : ObservableObject, IDisposable
{
    private static readonly string[] GroupKeys = ["PriorityHigh", "PriorityMedium", "PriorityLow"];
    private static readonly string[] GroupRanges = ["P4–P3", "P2", "P1–P0"];
    private static readonly IncidentState[] States = [IncidentState.New, IncidentState.Acknowledged, IncidentState.Closed];
    private readonly IMockBackend _backend;
    private readonly IStatisticsService? _statistics;
    private readonly DemoSession _session;
    private readonly TimeProvider _clock;
    private readonly Action<string, string> _navigate;
    private readonly IClientLog? _log;
    private CancellationTokenSource? _request;
    private int _generation;
    private bool _disposed;
    private string _scope = "*";
    private StatsPeriod _period = StatsPeriod.Realtime;
    private int _refreshMinutes = 1;
    private DemoScenario _scenario;
    private DataState _state = DataState.Loading;
    private string _search = "";
    private SiteRow? _selectedSite;
    private AlarmRow? _selectedAlarm;
    private MonitorSnapshot? _snapshot;
    private AlarmStatistics? _stats;
    private IReadOnlySet<Guid>? _statsSites;
    private DateTimeOffset? _lastLoaded;
    public IText Text { get; }
    public ObservableCollection<Choice> ScopeOptions { get; } = [];
    public ObservableCollection<Choice> ScenarioOptions { get; } = [];
    public ObservableCollection<Choice> RefreshOptions { get; } = [];
    public ObservableCollection<PeriodChoice> PeriodOptions { get; } = [];
    public Choice? SelectedScope { get => ScopeOptions.FirstOrDefault(x => x.Key == Scope); set { if (value is not null) Scope = value.Key; } }
    public Choice? SelectedScenario { get => ScenarioOptions.FirstOrDefault(x => x.Key == ScenarioKey); set { if (value is not null) ScenarioKey = value.Key; } }
    public Choice? SelectedRefresh { get => RefreshOptions.FirstOrDefault(x => x.Key == RefreshMinutes.ToString(CultureInfo.InvariantCulture)); set { if (value is not null && int.TryParse(value.Key, out var m)) RefreshMinutes = m; } }
    public ObservableCollection<SiteRow> Sites { get; } = [];
    public ObservableCollection<AlarmRow> Alarms { get; } = [];
    public IReadOnlyList<ChartSegment> StateSegments { get; private set; } = [];
    public IReadOnlyList<StateSlice> StateSlices { get; private set; } = [];
    public IReadOnlyList<ChartPoint> TrendPoints { get; private set; } = [];
    public IReadOnlyList<PriorityCard> PriorityCards { get; private set; } = [];
    public IReadOnlyList<ChartColumn> PriorityColumns { get; private set; } = [];
    public IReadOnlyList<BarRow> SourceRows { get; private set; } = [];
    public IReadOnlyList<BarRow> TypeRows { get; private set; } = [];
    public IReadOnlyList<Choice> PriorityLegend { get; private set; } = [];
    public string TotalText { get; private set; } = "—";
    public bool HasStatistics { get; private set; }
    public string StatisticsMessage { get; private set; } = "";
    public bool HasTypes { get; private set; }
    public string TypesMessage { get; private set; } = "";
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand<string> DrillCommand { get; }
    public IRelayCommand<string> SetPeriodCommand { get; }
    public IRelayCommand OpenSiteCommand { get; }
    public IRelayCommand OpenAlarmCommand { get; }
    public string Scope { get => _scope; set { if (value is not null && SetProperty(ref _scope, value)) { Reproject(); _ = RefreshAsync(); } } }
    public StatsPeriod Period { get => _period; set { if (SetProperty(ref _period, value)) { OnPropertyChanged(nameof(Hours)); RebuildPeriods(); _ = RefreshAsync(); } } }
    // Giá trị lưu trong cấu hình workspace: 0 = thời gian thực, 24 = ngày, 168 = tuần, 720 = tháng; giá trị lạ ⇒ thời gian thực.
    public int Hours
    {
        get => Period switch { StatsPeriod.Day => 24, StatsPeriod.Week => 168, StatsPeriod.Month => 720, _ => 0 };
        set => Period = value switch { 24 => StatsPeriod.Day, 168 => StatsPeriod.Week, 720 => StatsPeriod.Month, _ => StatsPeriod.Realtime };
    }
    // 0 = tắt làm mới tự động.
    public int RefreshMinutes { get => _refreshMinutes; set { if (value is 0 or 1 or 5 && SetProperty(ref _refreshMinutes, value)) OnPropertyChanged(nameof(SelectedRefresh)); } }
    public DemoScenario Scenario { get => _scenario; set => SetProperty(ref _scenario, value); }
    public string ScenarioKey { get => Scenario.ToString(); set { if (Enum.TryParse<DemoScenario>(value, out var s)) { Scenario = s; OnPropertyChanged(); } } }
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) Reproject(); } }
    public SiteRow? SelectedSite { get => _selectedSite; set => SetProperty(ref _selectedSite, value); }
    public AlarmRow? SelectedAlarm { get => _selectedAlarm; set => SetProperty(ref _selectedAlarm, value); }
    public DataState State { get => _state; private set { SetProperty(ref _state, value); OnPropertyChanged(nameof(Status)); } }
    public string Status => Text[State.ToString()];
    public string Updated => _snapshot is null ? "—" : _snapshot.UpdatedAt.ToLocalTime().ToString("HH:mm:ss zzz", CultureInfo.InvariantCulture);
    public string Revision => _snapshot?.Revision.ToString(CultureInfo.InvariantCulture) ?? "—";
    public int NewCount { get; private set; }
    public DashboardViewModel(IMockBackend backend, DemoSession session, IText text, TimeProvider clock, Action<string, string> navigate,
        IClientLog? log = null, IStatisticsService? statistics = null)
    {
        _backend = backend; _session = session; Text = text; _clock = clock; _navigate = navigate;
        _log = log; _statistics = statistics;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        DrillCommand = new RelayCommand<string>(key => { if (!string.IsNullOrEmpty(key)) _navigate("Alarms", "scope=" + Scope + ";period=" + Period + ";filter=" + key); });
        SetPeriodCommand = new RelayCommand<string>(key => { if (Enum.TryParse<StatsPeriod>(key, out var p)) Period = p; });
        OpenSiteCommand = new RelayCommand(() => { if (SelectedSite is { } s) _navigate("Monitoring", "site=" + s.Id); });
        OpenAlarmCommand = new RelayCommand(() => { if (SelectedAlarm is { } a) _navigate("Alarms", "incident=" + a.Id + ";site=" + a.SiteId); });
        Text.PropertyChanged += LanguageChanged;
        RebuildChoices();
        Reproject();
    }
    private CultureInfo Culture => CultureInfo.GetCultureInfo(Text.Language == "vi" ? "vi-VN" : "en-US");
    private string Format(int value) => value.ToString("N0", Culture);
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) { RebuildChoices(); Reproject(); OnPropertyChanged(nameof(Status)); }
    private void RebuildChoices()
    {
        ScopeOptions.Clear(); ScopeOptions.Add(new("*", Text["AllSites"])); ScopeOptions.Add(new("none", Text["NoSites"]));
        if (_snapshot is not null)
            foreach (var s in _snapshot.Sites.Where(s => _session.AllowedSites.Contains(s.Id)))
                ScopeOptions.Add(new(s.Id.ToString(), Text["Station"] + " " + s.Name));
        ScenarioOptions.Clear();
        foreach (var s in Enum.GetValues<DemoScenario>()) ScenarioOptions.Add(new(s.ToString(), Text["Scenario" + s]));
        RefreshOptions.Clear();
        foreach (var m in new[] { 1, 5, 0 }) RefreshOptions.Add(new(m.ToString(CultureInfo.InvariantCulture), m == 0 ? Text["RefreshOff"] : m + " " + Text["Minutes"]));
        RebuildPeriods();
        PriorityLegend = GroupKeys.Select((k, i) => new Choice(i.ToString(CultureInfo.InvariantCulture), Text[k])).ToArray();
        OnPropertyChanged(nameof(PriorityLegend));
        OnPropertyChanged(nameof(Scope)); OnPropertyChanged(nameof(ScenarioKey));
        OnPropertyChanged(nameof(SelectedScope)); OnPropertyChanged(nameof(SelectedScenario)); OnPropertyChanged(nameof(SelectedRefresh));
    }
    private void RebuildPeriods()
    {
        PeriodOptions.Clear();
        foreach (var p in Enum.GetValues<StatsPeriod>()) PeriodOptions.Add(new(p.ToString(), Text["Period" + p], p == Period));
    }
    // Tập trạm thống kê = quyền ∩ phạm vi chọn; "none" hoặc trạm ngoài quyền ⇒ rỗng (fail-closed, không truy vấn).
    public IReadOnlySet<Guid> EffectiveSites() => Scope == "*" ? new HashSet<Guid>(_session.AllowedSites)
        : Guid.TryParse(Scope, out var id) && _session.AllowedSites.Contains(id) ? new HashSet<Guid> { id } : new HashSet<Guid>();
    public bool IsRefreshDue() => !_disposed && RefreshMinutes > 0 && State != DataState.Loading &&
        (_lastLoaded is null || _clock.GetUtcNow() - _lastLoaded.Value >= TimeSpan.FromMinutes(RefreshMinutes));
    public Task RefreshIfDueAsync() => IsRefreshDue() ? RefreshAsync() : Task.CompletedTask;
    public async Task RefreshAsync()
    {
        if (_disposed) return;
        _request?.Cancel();
        _request?.Dispose();
        var request = _request = new CancellationTokenSource();
        var generation = ++_generation;
        State = DataState.Loading;
        ProjectStatistics(); // kỳ / phạm vi đổi thì không giữ biểu đồ của lựa chọn cũ trong lúc chờ
        try
        {
            if (_session.AllowedSites.Count == 0) { _snapshot = null; _stats = null; State = DataState.NoPermission; Reproject(); return; }
            var scenario = Scenario;
            var sites = EffectiveSites();
            var snapshotTask = _backend.QueryAsync(scenario, request.Token);
            var statsTask = _statistics is null || sites.Count == 0 ? Task.FromResult<AlarmStatistics?>(null) : QueryStatisticsAsync(new(Period, sites, scenario), request.Token);
            await Task.WhenAll(snapshotTask, statsTask);
            if (_disposed || generation != _generation) return;
            var snapshot = await snapshotTask; var stats = await statsTask;
            if (scenario == DemoScenario.Stale)
            {
                _snapshot ??= snapshot;
                if (_stats is null || !Matches(_stats)) { _stats = stats; _statsSites = sites; }
                State = DataState.Stale;
            }
            else
            {
                _snapshot = scenario == DemoScenario.Recover ? snapshot with { UpdatedAt = _clock.GetUtcNow() } : snapshot;
                _stats = stats; _statsSites = sites;
                State = snapshot.Sites.Count == 0 ? DataState.Empty : DataState.Current;
            }
            _lastLoaded = _clock.GetUtcNow();
            RebuildChoices(); Reproject();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (_disposed || generation != _generation) return;
            _log?.Error("Nạp Dashboard mô phỏng; phạm vi=" + Scope + "; kỳ=" + Period, e);
            State = _snapshot is null ? DataState.Error : DataState.Stale;
            _lastLoaded = _clock.GetUtcNow();
            // Thống kê của kỳ / phạm vi khác không được hiển thị như số liệu của lựa chọn hiện tại.
            if (_stats is not null && !Matches(_stats)) _stats = null;
            Reproject();
        }
    }
    private async Task<AlarmStatistics?> QueryStatisticsAsync(StatisticsQuery query, CancellationToken token) => await _statistics!.QueryStatisticsAsync(query, token);
    private bool Matches(AlarmStatistics stats) => stats.Period == Period && _statsSites is not null && _statsSites.SetEquals(EffectiveSites());
    private void Reproject()
    {
        var siteId = SelectedSite?.Id; var alarmId = SelectedAlarm?.Id;
        Sites.Clear(); Alarms.Clear();
        NewCount = 0;
        if (_snapshot is not null)
        {
            var scope = Scope == "*" ? SiteScope.All : Guid.TryParse(Scope, out var id) ? SiteScope.One(id) : SiteScope.None;
            var s = DashboardProjection.Filter(_snapshot, scope, _session.AllowedSites);
            NewCount = DashboardProjection.Count(s).NewAlarms;
            var queue = DashboardProjection.Queue(s);
            var openBySite = queue.GroupBy(a => a.SiteId).ToDictionary(g => g.Key, g => g.Count());
            foreach (var site in s.Sites.Where(site => string.IsNullOrEmpty(Search) || site.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)))
                Sites.Add(new(site.Id, Text["Station"] + " " + site.Name, Text[site.Arm.ToString()], site.Arm.ToString(), Text[site.Link.ToString()], site.Link.ToString(),
                    site.Link == LinkState.Unknown ? "—" : Format(openBySite.GetValueOrDefault(site.Id))));
            var names = s.Sites.ToDictionary(x => x.Id, x => x.Name);
            var now = _snapshot.UpdatedAt;
            foreach (var a in queue)
                Alarms.Add(new(a.Id, a.SiteId, "P" + a.Priority, StatisticsProjection.Group(a.Priority), names.GetValueOrDefault(a.SiteId, "?"), a.Source,
                    Text[a.State.ToString()], a.RaisedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture), Wait(now - a.RaisedAt)));
        }
        SelectedSite = Sites.FirstOrDefault(s => s.Id == siteId);
        SelectedAlarm = Alarms.FirstOrDefault(a => a.Id == alarmId);
        ProjectStatistics();
        OnPropertyChanged(nameof(Updated)); OnPropertyChanged(nameof(Revision)); OnPropertyChanged(nameof(NewCount));
    }
    private static string Wait(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes:00}m" : $"{span.Minutes}m";
    }
    private void ProjectStatistics()
    {
        var stats = _stats is not null && Matches(_stats) ? _stats : null;
        StatisticsMessage = State == DataState.NoPermission ? Text["NoPermission"]
            : EffectiveSites().Count == 0 ? Text["NoSitesInScope"]
            : _statistics is null || stats is { Supported: false } ? Text["Unsupported"]
            : stats is null ? (State == DataState.Loading ? Text["Loading"] : Text["Error"])
            : stats.Total == 0 ? Text["Empty"] : "";
        HasStatistics = stats is { Supported: true } && stats.Total > 0;
        HasTypes = HasStatistics && stats!.SupportsTypes;
        TypesMessage = HasStatistics && !stats!.SupportsTypes ? Text["Unsupported"] : StatisticsMessage;
        if (!HasStatistics)
        {
            TotalText = stats is { Supported: true } ? "0" : "—";
            StateSegments = []; StateSlices = []; TrendPoints = []; PriorityColumns = []; SourceRows = []; TypeRows = [];
            PriorityCards = GroupKeys.Select((k, i) => new PriorityCard(Text[k], GroupRanges[i], stats is { Supported: true } ? "0" : "—", i)).ToArray();
        }
        else
        {
            var st = stats!;
            TotalText = Format(st.Total);
            var percents = StatisticsProjection.Percentages(st.ByState);
            StateSegments = States.Select((s, i) => new ChartSegment("state:" + s, Text[s.ToString()], st.ByState[i], i,
                $"{Text[s.ToString()]}: {Format(st.ByState[i])} ({percents[i]}%)")).ToArray();
            StateSlices = States.Select((s, i) => new StateSlice("state:" + s, Text[s.ToString()], Format(st.ByState[i]), percents[i] + "%", i)).ToArray();
            var daily = st.Period is StatsPeriod.Week or StatsPeriod.Month;
            TrendPoints = st.Trend.Select(b =>
            {
                var label = b.Start.ToLocalTime().ToString(daily ? "dd/MM" : "HH", CultureInfo.InvariantCulture);
                var title = daily ? b.Start.ToLocalTime().ToString("dd/MM", CultureInfo.InvariantCulture) : b.Start.ToLocalTime().ToString("HH:00", CultureInfo.InvariantCulture);
                var tip = b.Future ? title + " · " + Text["NotYet"]
                    : title + " · " + Format(b.Total) + " " + Text["Incidents"] + string.Concat(GroupKeys.Select((k, g) => Environment.NewLine + Text[k] + ": " + Format(b.ByGroup[g])));
                return new ChartPoint(label, b.ByGroup, b.Future, tip);
            }).ToArray();
            var byGroup = Enumerable.Range(0, StatisticsProjection.Groups).Select(g => st.ByStateGroup.Sum(x => x[g])).ToArray();
            PriorityCards = GroupKeys.Select((k, i) => new PriorityCard(Text[k], GroupRanges[i], Format(byGroup[i]), i)).ToArray();
            PriorityColumns = States.Select((s, i) => new ChartColumn(Text[s.ToString()], GroupKeys.Select((k, g) => new ChartSegment(
                "state:" + s + ";group:" + g, Text[k], st.ByStateGroup[i][g], g, $"{Text[s.ToString()]} · {Text[k]}: {Format(st.ByStateGroup[i][g])}")).ToArray())).ToArray();
            SourceRows = Rows(st.Sources, "source:", key => key, true);
            TypeRows = st.SupportsTypes ? Rows(st.Types, "type:", key => Text["AlarmType" + key], false) : [];
        }
        foreach (var name in new[] { nameof(TotalText), nameof(HasStatistics), nameof(StatisticsMessage), nameof(HasTypes), nameof(TypesMessage), nameof(StateSegments),
            nameof(StateSlices), nameof(TrendPoints), nameof(PriorityCards), nameof(PriorityColumns), nameof(SourceRows), nameof(TypeRows) })
            OnPropertyChanged(name);
    }
    private IReadOnlyList<BarRow> Rows(IReadOnlyList<StatRow> rows, string prefix, Func<string, string> label, bool stacked)
    {
        var max = Math.Max(1, rows.Select(r => r.Total).DefaultIfEmpty(0).Max());
        return rows.Select(r =>
        {
            var name = label(r.Key);
            var segments = stacked
                ? GroupKeys.Select((k, g) => new ChartSegment(prefix + r.Key, Text[k], r.ByGroup[g], g, "")).ToArray()
                : [new ChartSegment(prefix + r.Key, name, r.Total, 2, "")];
            var tip = name + " · " + Format(r.Total) + (stacked ? string.Concat(GroupKeys.Select((k, g) => Environment.NewLine + Text[k] + ": " + Format(r.ByGroup[g]))) : "");
            return new BarRow(prefix + r.Key, name, Format(r.Total), (double)r.Total / max, segments, tip);
        }).ToArray();
    }
    public void Dispose()
    {
        _disposed = true; ++_generation; _request?.Cancel(); _request?.Dispose(); _request = null;
        Text.PropertyChanged -= LanguageChanged;
    }
}
