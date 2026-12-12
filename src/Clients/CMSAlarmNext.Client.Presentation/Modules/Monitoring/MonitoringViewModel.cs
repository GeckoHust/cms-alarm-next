using System.Collections.ObjectModel;
using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
namespace CMSAlarmNext.Client.Presentation.Modules.Monitoring;

public class MonitoringViewModel : ObservableObject, IDisposable
{
    private readonly IMonitoringService _service;
    private readonly IAlarmService? _alarms;
    private readonly SynchronizationContext? _ui;
    private CancellationTokenSource? _refresh;
    private CancellationTokenSource? _debounce;
    private int _generation;
    private string _search = "", _mode = "Grid";
    private int _region;
    private Guid? _site;
    private bool _byName, _rebuilding;
    private StationQuickFilter _filter;
    private StationRow? _selected;
    protected DemoSession Session;
    protected readonly IClientLog? Log;
    protected readonly CancellationTokenSource Lifetime = new();
    protected bool Disposed;
    protected MonitoringSnapshot? Snapshot;
    protected readonly Action<string, string> Navigate;
    public IText Text { get; }
    public ObservableCollection<StationRow> Stations { get; } = [];
    public ObservableCollection<RegionNode> Regions { get; } = [];
    public ObservableCollection<QuickChoice> Filters { get; } = [];
    public DemoScenario Scenario { get; set; }
    public DataState State { get; private set; } = DataState.Loading;
    public string Status => Text[State.ToString()];
    public string Updated => Snapshot?.UpdatedAt.ToLocalTime().ToString("dd/MM HH:mm:ss") ?? "—";
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) Project(); } }
    public bool ByName { get => _byName; set { if (SetProperty(ref _byName, value)) Project(); } }
    public string Mode { get => _mode; set { if (SetProperty(ref _mode, value)) { OnPropertyChanged(nameof(IsGrid)); OnPropertyChanged(nameof(IsList)); OnPropertyChanged(nameof(IsMap)); } } }
    public bool IsGrid => Mode == "Grid";
    public bool IsList => Mode == "List";
    public bool IsMap => Mode == "Map";
    public StationRow? Selected { get => _selected; set { if (_rebuilding && value is null) return; if (SetProperty(ref _selected, value)) OpenCommand.NotifyCanExecuteChanged(); } }
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand OpenCommand { get; }
    public IRelayCommand<StationRow> OpenRowCommand { get; }
    public IRelayCommand<QuickChoice> FilterCommand { get; }
    public IRelayCommand<string> ModeCommand { get; }
    public IRelayCommand AllRegionsCommand { get; }
    public MonitoringViewModel(IMonitoringService service, DemoSession session, IText text, Action<string, string> navigate, IAlarmService? alarms = null, IClientLog? log = null)
    {
        _service = service; Session = session; Text = text; Navigate = navigate; _alarms = alarms; Log = log; _ui = SynchronizationContext.Current;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        OpenCommand = new RelayCommand(() => Open(Selected!), () => Selected is not null);
        OpenRowCommand = new RelayCommand<StationRow>(r => { if (r is not null) Open(r); });
        FilterCommand = new RelayCommand<QuickChoice>(c => { if (c is not null) { _filter = c.Filter; Project(); } });
        ModeCommand = new RelayCommand<string>(m => Mode = m is "List" or "Map" ? m : "Grid");
        AllRegionsCommand = new RelayCommand(() => SelectRegion(null));
        service.Changed += Changed;
        if (alarms is not null) alarms.Changed += AlarmChanged;
        Text.PropertyChanged += LanguageChanged;
    }
    private void Open(StationRow row) { if (Session.AllowedSites.Contains(row.Id)) Navigate("Monitoring", "site=" + row.Id); }
    public void SelectRegion(object? node)
    {
        _region = node is RegionNode r ? r.Number : 0;
        _site = node is StationRow s ? s.Id : null;
        Project();
    }
    public virtual async Task RefreshAsync()
    {
        if (Disposed) return;
        var generation = ++_generation;
        _refresh?.Cancel();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
        _refresh = source;
        if (!Session.Capabilities.Contains("Monitoring") || Session.AllowedSites.Count == 0)
        { Snapshot = null; SetState(DataState.NoPermission); Project(); _refresh = null; return; }
        SetState(DataState.Loading);
        try
        {
            var result = await _service.QueryAsync(Session, Scenario, source.Token);
            if (Disposed || source.IsCancellationRequested || generation != _generation) return;
            // Một lần mất dữ liệu không thay thế last-known khi đang mô phỏng Stale.
            if (Scenario == DemoScenario.Stale && Snapshot is not null) SetState(DataState.Stale);
            else { Snapshot = result; SetState(Scenario == DemoScenario.Stale ? DataState.Stale : result.Stations.Count == 0 ? DataState.Empty : DataState.Current); }
            Project();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception e) { if (!Disposed && generation == _generation) { Log?.Error("Đọc giám sát trạm", e); SetState(Snapshot is null ? DataState.Error : DataState.Stale); } }
        finally { if (ReferenceEquals(_refresh, source)) _refresh = null; }
    }
    protected void SetState(DataState state) { State = state; OnPropertyChanged(nameof(State)); OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(Updated)); OnStateChanged(); }
    protected virtual void OnStateChanged() { }
    protected virtual void Project()
    {
        var source = Snapshot?.Stations ?? [];
        var id = Selected?.Id;
        var rows = StationFilter.Apply(source, Session.AllowedSites, Search, _region, _site, _filter, ByName);
        _rebuilding = true;
        Stations.Clear(); foreach (var s in rows) Stations.Add(new(s, Text));
        _rebuilding = false;
        Selected = Stations.FirstOrDefault(s => s.Id == id) ?? Stations.FirstOrDefault();
        Filters.Clear();
        var scope = StationFilter.Apply(source, Session.AllowedSites, Search, _region, _site, StationQuickFilter.All, ByName);
        foreach (var f in Enum.GetValues<StationQuickFilter>()) Filters.Add(new(f, Text["MonFilter" + f], scope.Count(s => StationFilter.Matches(s, f)), f == _filter));
        var tree = source.Where(s => Session.AllowedSites.Contains(s.Station.Id)).OrderBy(s => s.Station.Region).ToArray();
        if (!Regions.SelectMany(r => r.Stations).Select(s => (s.Id, s.Name, s.Region)).SequenceEqual(tree.Select(s => (s.Station.Id, s.Station.Name, string.Format(Text["MonRegion"], s.Station.Region)))))
        {
        Regions.Clear();
        foreach (var g in source.Where(s => Session.AllowedSites.Contains(s.Station.Id)).GroupBy(s => s.Station.Region).OrderBy(g => g.Key))
            Regions.Add(new(g.Key, string.Format(Text["MonRegion"], g.Key), g.Select(s => new StationRow(s, Text)).ToArray()));
        }
        // Giữ node cây để không mất chọn/mở rộng; cập nhật cả trạng thái khi cấu trúc không đổi.
        var states = tree.ToDictionary(s => s.Station.Id);
        foreach (var node in Regions.SelectMany(r => r.Stations)) node.Update(states[node.Id]);
        OnPropertyChanged(nameof(Updated));
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(IText.Language)) { Project(); OnPropertyChanged(nameof(Status)); } }
    private void AlarmChanged(object? sender, AlarmChangedEventArgs e) { if (Session.AllowedSites.Contains(e.Record.SiteId)) Changed(sender, EventArgs.Empty); }
    private void Changed(object? sender, EventArgs e)
    {
        void Queue()
        {
            if (Disposed) return;
            _debounce?.Cancel();
            _ = DebounceAsync();
        }
        if (_ui is not null) _ui.Post(_ => Queue(), null); else Queue();
    }
    private async Task DebounceAsync()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
        _debounce = source;
        try { await Task.Delay(100, source.Token); await RefreshAsync(); }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        finally { if (ReferenceEquals(_debounce, source)) _debounce = null; }
    }
    public virtual void Dispose()
    {
        if (Disposed) return;
        Disposed = true; Lifetime.Cancel(); _service.Changed -= Changed;
        if (_alarms is not null) _alarms.Changed -= AlarmChanged;
        Text.PropertyChanged -= LanguageChanged;
        Lifetime.Dispose();
    }
}
