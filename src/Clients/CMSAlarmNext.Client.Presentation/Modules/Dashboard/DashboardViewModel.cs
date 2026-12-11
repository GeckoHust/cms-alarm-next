using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Modules.Dashboard;

public record Choice(string Key, string Label)
{
    public override string ToString() => Label;
}
public record Metric(string Key, string Label, string Value);
public record SiteRow(Guid Id, string Name, string Protection, string Connection, string LinkKey, string Count);
public record AlarmRow(Guid Id, Guid SiteId, string Priority, string Site, string Source, string State, string Time);
public record Bar(string Label, int Count, double Height);
public sealed class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly IMockBackend _backend;
    private readonly DemoSession _session;
    private readonly TimeProvider _clock;
    private readonly Action<string, string> _navigate;
    private readonly IClientLog? _log;
    private CancellationTokenSource? _request;
    private int _generation;
    private bool _disposed;
    private string _scope = "*";
    private int _hours = 24;
    private DemoScenario _scenario;
    private DataState _state = DataState.Loading;
    private string _search = "";
    private SiteRow? _selectedSite;
    private AlarmRow? _selectedAlarm;
    private MonitorSnapshot? _snapshot;
    private bool _showCamera = true;
    public IText Text { get; }
    public ObservableCollection<Choice> ScopeOptions { get; } = [];
    public ObservableCollection<Choice> ScenarioOptions { get; } = [];
    public Choice? SelectedScope { get => ScopeOptions.FirstOrDefault(x => x.Key == Scope); set { if (value is not null) Scope = value.Key; } }
    public Choice? SelectedScenario { get => ScenarioOptions.FirstOrDefault(x => x.Key == ScenarioKey); set { if (value is not null) ScenarioKey = value.Key; } }
    public ObservableCollection<Metric> Metrics { get; } = [];
    public ObservableCollection<SiteRow> Sites { get; } = [];
    public ObservableCollection<AlarmRow> Alarms { get; } = [];
    public ObservableCollection<Bar> Bars { get; } = [];
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand<string> DrillCommand { get; }
    public IRelayCommand OpenSiteCommand { get; }
    public IRelayCommand OpenAlarmCommand { get; }
    public string Scope { get => _scope; set { if (value is not null && SetProperty(ref _scope, value)) Reproject(); } }
    public int Hours { get => _hours; set { if (SetProperty(ref _hours, value)) Reproject(); } }
    public DemoScenario Scenario { get => _scenario; set => SetProperty(ref _scenario, value); }
    public string ScenarioKey { get => Scenario.ToString(); set { if (Enum.TryParse<DemoScenario>(value, out var s)) { Scenario = s; OnPropertyChanged(); } } }
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) Reproject(); } }
    public bool ShowCamera { get => _showCamera; set => SetProperty(ref _showCamera, value); }
    public SiteRow? SelectedSite { get => _selectedSite; set => SetProperty(ref _selectedSite, value); }
    public AlarmRow? SelectedAlarm { get => _selectedAlarm; set => SetProperty(ref _selectedAlarm, value); }
    public DataState State { get => _state; private set { SetProperty(ref _state, value); OnPropertyChanged(nameof(Status)); } }
    public string Status => Text[State.ToString()];
    public string Updated => _snapshot is null ? "—" : _snapshot.UpdatedAt.ToLocalTime().ToString("HH:mm:ss zzz");
    public string Revision => _snapshot?.Revision.ToString() ?? "—";
    public string UnknownSummary { get; private set; } = "";
    public string StatisticsStatus => _snapshot?.SupportsStatistics == false ? Text["Unsupported"] : Text["Simulated"];
    public int NewCount { get; private set; }
    public DashboardViewModel(IMockBackend backend, DemoSession session, IText text, TimeProvider clock, Action<string, string> navigate, IClientLog? log = null)
    {
        _backend = backend; _session = session; Text = text; _clock = clock; _navigate = navigate;
        _log = log;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        DrillCommand = new RelayCommand<string>(key => _navigate(key switch { "SiteCount" or "ArmedCount" => "Monitoring", "DeviceCount" => "Devices", "InputCount" => "Inputs", _ => "Alarms" }, "scope=" + Scope + ";filter=" + key));
        OpenSiteCommand = new RelayCommand(() => { if (SelectedSite is { } s) _navigate("Monitoring", "site=" + s.Id); });
        OpenAlarmCommand = new RelayCommand(() => { if (SelectedAlarm is { } a) _navigate("Alarms", "incident=" + a.Id + ";site=" + a.SiteId); });
        Text.PropertyChanged += LanguageChanged;
        RebuildChoices();
        Reproject();
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) { RebuildChoices(); Reproject(); OnPropertyChanged(nameof(Status)); }
    private void RebuildChoices()
    {
        ScopeOptions.Clear(); ScopeOptions.Add(new("*", Text["AllSites"])); ScopeOptions.Add(new("none", Text["NoSites"]));
        if (_snapshot is not null)
            foreach (var s in _snapshot.Sites.Where(s => _session.AllowedSites.Contains(s.Id)))
                ScopeOptions.Add(new(s.Id.ToString(), Text["Station"] + " " + s.Name));
        ScenarioOptions.Clear();
        foreach (var s in Enum.GetValues<DemoScenario>()) ScenarioOptions.Add(new(s.ToString(), Text["Scenario" + s]));
        OnPropertyChanged(nameof(Scope));
        OnPropertyChanged(nameof(ScenarioKey));
        OnPropertyChanged(nameof(SelectedScope));
        OnPropertyChanged(nameof(SelectedScenario));
    }
    public async Task RefreshAsync()
    {
        if (_disposed) return;
        _request?.Cancel();
        _request?.Dispose();
        var request = _request = new CancellationTokenSource();
        var generation = ++_generation;
        State = DataState.Loading;
        try
        {
            if (_session.AllowedSites.Count == 0) { _snapshot = null; State = DataState.NoPermission; Reproject(); return; }
            var scenario = Scenario;
            var snapshot = await _backend.QueryAsync(scenario, request.Token);
            if (_disposed || generation != _generation) return;
            if (scenario == DemoScenario.Stale)
            {
                _snapshot ??= snapshot;
                State = DataState.Stale;
            }
            else
            {
                _snapshot = scenario == DemoScenario.Recover ? snapshot with { UpdatedAt = _clock.GetUtcNow() } : snapshot;
                State = snapshot.Sites.Count == 0 ? DataState.Empty : DataState.Current;
            }
            RebuildChoices(); Reproject();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (_disposed || generation != _generation) return;
            _log?.Error("Nạp Dashboard mô phỏng; phạm vi=" + Scope, e);
            State = _snapshot is null ? DataState.Error : DataState.Stale;
            Reproject();
        }
    }
    private void Reproject()
    {
        var siteId = SelectedSite?.Id; var alarmId = SelectedAlarm?.Id;
        Metrics.Clear(); Sites.Clear(); Alarms.Clear(); Bars.Clear();
        NewCount = 0;
        UnknownSummary = "";
        if (_snapshot is not null)
        {
            var scope = Scope == "*" ? SiteScope.All : Guid.TryParse(Scope, out var id) ? SiteScope.One(id) : SiteScope.None;
            var s = DashboardProjection.Filter(_snapshot, scope, _session.AllowedSites);
            var totals = DashboardProjection.Count(s);
            var values = new[] { totals.Sites.ToString(), totals.Devices.ToString(), totals.Inputs?.ToString() ?? "—",
                totals.OpenAlarms.ToString(), totals.NewAlarms.ToString(), totals.Armed.ToString() };
            AddMetrics(values);
            NewCount = totals.NewAlarms;
            UnknownSummary = Text["Unknown"] + " · " + Text["Protection"] + ": " + totals.UnknownArm + " · " + Text["Connection"] + ": " + totals.UnknownLink;
            foreach (var site in s.Sites.Where(site => string.IsNullOrEmpty(Search) || site.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)))
                Sites.Add(new(site.Id, Text["Station"] + " " + site.Name, Text[site.Arm.ToString()], Text[site.Link.ToString()], site.Link.ToString(),
                    DashboardProjection.Queue(s).Count(a => a.SiteId == site.Id).ToString()));
            foreach (var a in DashboardProjection.Queue(s))
                Alarms.Add(new(a.Id, a.SiteId, "P" + a.Priority, s.Sites.First(x => x.Id == a.SiteId).Name, a.Source, Text[a.State.ToString()], a.RaisedAt.ToLocalTime().ToString("HH:mm")));
            if (s.SupportsStatistics)
            {
                var trend = DashboardProjection.Trend(s, Hours);
                var max = Math.Max(1, trend.Max(b => b.Count));
                foreach (var b in trend) Bars.Add(new(b.At.ToLocalTime().ToString("HH:mm"), b.Count, 12 + 100d * b.Count / max));
            }
        }
        else AddMetrics(["—", "—", "—", "—", "—", "—"]);
        SelectedSite = Sites.FirstOrDefault(s => s.Id == siteId);
        SelectedAlarm = Alarms.FirstOrDefault(a => a.Id == alarmId);
        OnPropertyChanged(nameof(Updated)); OnPropertyChanged(nameof(Revision)); OnPropertyChanged(nameof(UnknownSummary));
        OnPropertyChanged(nameof(StatisticsStatus)); OnPropertyChanged(nameof(NewCount));
    }
    private void AddMetrics(string[] values)
    {
        var keys = new[] { "SiteCount", "DeviceCount", "InputCount", "OpenCount", "NewCount", "ArmedCount" };
        for (var i = 0; i < keys.Length; i++) Metrics.Add(new(keys[i], Text[keys[i]], values[i]));
    }
    public void Dispose()
    {
        _disposed = true; ++_generation; _request?.Cancel(); _request?.Dispose(); _request = null;
        Text.PropertyChanged -= LanguageChanged;
    }
}
