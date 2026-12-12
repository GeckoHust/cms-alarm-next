using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Presentation.Modules.Alarms;

public record AlarmItem(Guid Id, string Time, string Priority, int Group, string Kind, bool IsFault, string Site, string Source, string Type,
    string State, string StateKey, string AckBy, string Wait);
public record KpiCard(string Key, string Label, string Value, string ColorKey);
public record DetailField(string Label, string Value);
public record TimelineItem(string Time, string Title, string Text, string KindKey);

// Alarm Center (UI-07): danh sách vụ theo quyền, chi tiết, Nhận / Ghi chú / Đóng. Vụ mới không đổi dòng đang chọn.
public sealed class AlarmCenterViewModel : ObservableObject, IDisposable
{
    private static readonly string[] GroupKeys = ["PriorityHigh", "PriorityMedium", "PriorityLow"];
    private static readonly IncidentState[] States = [IncidentState.New, IncidentState.Acknowledged, IncidentState.Closed];
    private readonly IAlarmService _service;
    private readonly IAlarmSimulator? _simulator;
    private readonly DemoSession _session;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;
    private readonly Action<string, string> _navigate;
    private readonly IClientLog? _log;
    private readonly SynchronizationContext? _ui;
    private readonly Dictionary<Guid, AlarmRecord> _records = [];
    private readonly Dictionary<Guid, AlarmRecord> _pending = [];
    private readonly CancellationTokenSource _life = new();
    private CancellationTokenSource? _request;
    private int _generation;
    private bool _disposed, _rebuilding, _busy;
    private AlarmFilter _filter = new();
    private DemoScenario _scenario;
    private DataState _state = DataState.Loading;
    private AlarmItem? _selected;
    private Guid? _focus;
    private DateTimeOffset? _updated;
    private string _noteText = "", _closeNote = "", _closeCode = "", _result = "", _resultKind = "";
    public IText Text { get; }
    public ObservableCollection<AlarmItem> Rows { get; } = [];
    public ObservableCollection<Choice> ScopeOptions { get; } = [];
    public ObservableCollection<Choice> PeriodOptions { get; } = [];
    public ObservableCollection<Choice> PriorityOptions { get; } = [];
    public ObservableCollection<Choice> KindOptions { get; } = [];
    public ObservableCollection<Choice> StateOptions { get; } = [];
    public ObservableCollection<Choice> ScenarioOptions { get; } = [];
    public ObservableCollection<Choice> CloseCodeOptions { get; } = [];
    public IReadOnlyList<KpiCard> Kpis { get; private set; } = [];
    public IReadOnlyList<DetailField> Details { get; private set; } = [];
    public IReadOnlyList<TimelineItem> Timeline { get; private set; } = [];
    public IAsyncRelayCommand RefreshCommand { get; }
    public IRelayCommand ResetFilterCommand { get; }
    public IRelayCommand ShowNewCommand { get; }
    public IAsyncRelayCommand AcknowledgeCommand { get; }
    public IAsyncRelayCommand AddNoteCommand { get; }
    public IAsyncRelayCommand CloseCommand { get; }
    public IRelayCommand ReturnCommand { get; }
    public IRelayCommand OpenStationCommand { get; }
    public IRelayCommand DemoRaiseCommand { get; }
    public IRelayCommand DemoBurstCommand { get; }
    public IRelayCommand DemoTakeCommand { get; }
    public IRelayCommand DemoUnknownCommand { get; }
    public AlarmFilter Filter => _filter;
    public bool IsDemo => _simulator is not null;
    public DataState State { get => _state; private set { if (SetProperty(ref _state, value)) { OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(ListMessage)); } } }
    public string Status => Text[State.ToString()];
    public string ListMessage => State switch
    {
        DataState.NoPermission => Text["NoPermission"],
        DataState.Error => Text["Error"],
        DataState.Loading when _records.Count == 0 => Text["Loading"],
        _ when IncidentSorter.Sites(_filter.Scope, _session.AllowedSites).Count == 0 => Text["NoSitesInScope"],
        _ when Rows.Count == 0 => Text["NoAlarmsMatch"],
        _ => ""
    };
    public string Updated => _updated is null ? "—" : _updated.Value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    public string PeriodNote => string.Format(CultureInfo.CurrentCulture, Text["AlarmPeriodNote"], Text["Period" + _filter.Period]);
    public int PendingCount => _pending.Count;
    public bool HasPending => _pending.Count > 0;
    public string PendingText => string.Format(CultureInfo.CurrentCulture, Text["PendingAlarms"], _pending.Count);
    public bool Busy { get => _busy; private set { if (SetProperty(ref _busy, value)) NotifyCommands(); } }
    public string ResultMessage { get => _result; private set => SetProperty(ref _result, value); }
    // "ok" / "warn" / "error" — View tô màu theo đây.
    public string ResultKind { get => _resultKind; private set => SetProperty(ref _resultKind, value); }
    public string NoteText { get => _noteText; set { if (SetProperty(ref _noteText, value)) NotifyCommands(); } }
    public string CloseNote { get => _closeNote; set { if (SetProperty(ref _closeNote, value)) NotifyCommands(); } }
    public Choice? SelectedCloseCode { get => CloseCodeOptions.FirstOrDefault(c => c.Key == _closeCode); set { _closeCode = value?.Key ?? ""; OnPropertyChanged(); NotifyCommands(); } }
    public AlarmRecord? SelectedRecord => _selected is null ? null : _records.GetValueOrDefault(_selected.Id);
    public bool HasSelection => SelectedRecord is not null;
    public bool CanAcknowledge => !Busy && SelectedRecord is { State: IncidentState.New };
    public bool CanAddNote => !Busy && SelectedRecord is { State: not IncidentState.Closed } && !string.IsNullOrWhiteSpace(NoteText);
    // Q3: đóng phải nhận trước (và do chính mình nhận); mã "Khác" bắt buộc ghi chú.
    public bool CanClose => !Busy && SelectedRecord is { State: IncidentState.Acknowledged } r && r.AcknowledgedBy == _session.Account
        && Enum.TryParse<CloseCode>(_closeCode, out var code) && (code != CloseCode.Other || !string.IsNullOrWhiteSpace(CloseNote));
    public string DetailTitle => SelectedRecord is { } r ? $"P{r.Priority} · {TypeLabel(r)}" : Text["SelectAlarm"];
    public AlarmItem? SelectedRow
    {
        get => _selected;
        set
        {
            if (_rebuilding) return; // ListBox ghi null khi danh sách dựng lại — giữ lựa chọn theo Id
            if (SetProperty(ref _selected, value)) { NoteText = ""; CloseNote = ""; ResultMessage = ""; ProjectDetail(); }
        }
    }
    public Choice? SelectedScope { get => ScopeOptions.FirstOrDefault(c => c.Key == _filter.Scope); set { if (value is not null) SetFilter(_filter with { Scope = value.Key }); } }
    public Choice? SelectedPeriod { get => PeriodOptions.FirstOrDefault(c => c.Key == _filter.Period.ToString()); set { if (value is not null && Enum.TryParse<StatsPeriod>(value.Key, out var p) && p != _filter.Period) { SetFilter(_filter with { Period = p }); _ = RefreshAsync(); } } }
    public Choice? SelectedPriority { get => PriorityOptions.FirstOrDefault(c => c.Key == _filter.Priority); set { if (value is not null) SetFilter(_filter with { Priority = value.Key }); } }
    public Choice? SelectedKind { get => KindOptions.FirstOrDefault(c => c.Key == _filter.Kind); set { if (value is not null) SetFilter(_filter with { Kind = value.Key }); } }
    public Choice? SelectedState { get => StateOptions.FirstOrDefault(c => c.Key == _filter.State); set { if (value is not null) SetFilter(_filter with { State = value.Key }); } }
    public Choice? SelectedScenario { get => ScenarioOptions.FirstOrDefault(c => c.Key == _scenario.ToString()); set { if (value is not null && Enum.TryParse<DemoScenario>(value.Key, out var s)) _scenario = s; } }
    public string Search { get => _filter.Search; set { if (value is not null && value != _filter.Search) SetFilter(_filter with { Search = value }); } }
    // Bộ lọc nguồn / loại đến từ Dashboard (không có ô chọn riêng) — hiện để người trực biết và bỏ được.
    public string ExtraFilter => _filter.SourceKey is { } s ? Text["Source"] + ": " + s : _filter.TypeKey is { } t ? Text["Type"] + ": " + Text["AlarmType" + t] : "";

    public AlarmCenterViewModel(IAlarmService service, DemoSession session, IText text, TimeProvider clock, Action<string, string> navigate,
        IClientLog? log = null, IAlarmSimulator? simulator = null, SynchronizationContext? ui = null, TimeZoneInfo? zone = null)
    {
        _service = service; _session = session; Text = text; _clock = clock; _navigate = navigate; _log = log; _simulator = simulator; _ui = ui;
        _zone = zone ?? TimeZoneInfo.Local;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);
        ResetFilterCommand = new RelayCommand(() => SetFilter(new AlarmFilter(Period: _filter.Period)));
        ShowNewCommand = new RelayCommand(ShowNew);
        AcknowledgeCommand = new AsyncRelayCommand(AcknowledgeAsync, () => CanAcknowledge);
        AddNoteCommand = new AsyncRelayCommand(AddNoteAsync, () => CanAddNote);
        CloseCommand = new AsyncRelayCommand(CloseAsync, () => CanClose);
        OpenStationCommand = new RelayCommand(() => { if (SelectedRecord is { } r) _navigate("Monitoring", "site=" + r.SiteId); }, () => SelectedRecord is not null && _session.Capabilities.Contains("Monitoring"));
        ReturnCommand = new RelayCommand(() => Report("warn", Text["ReturnUnsupported"]));
        DemoRaiseCommand = new RelayCommand(() => _simulator?.RaiseDemo(1));
        DemoBurstCommand = new RelayCommand(() => _simulator?.RaiseDemo(100));
        DemoTakeCommand = new RelayCommand(() =>
        {
            if (SelectedRecord is { } r && _simulator?.TakeByOther(r.Id) == true) Report("warn", Text["DemoTakenByOther"]);
            else Report("warn", Text["DemoTakeNeedsNew"]);
        });
        DemoUnknownCommand = new RelayCommand(() => { _simulator?.FailNextWithUnknown(); Report("warn", Text["DemoUnknownArmed"]); });
        _service.Changed += ServiceChanged;
        Text.PropertyChanged += LanguageChanged;
        RebuildChoices();
        Rebuild();
    }

    // Mở từ màn khác (Dashboard, popup): áp bộ lọc và chọn vụ khi đã nạp.
    public void ApplyContext(string context)
    {
        var (filter, incident) = IncidentSorter.Parse(context, _filter);
        var periodChanged = filter.Period != _filter.Period;
        _focus = incident;
        SetFilter(filter);
        if (periodChanged) _ = RefreshAsync();
        else FocusPending();
    }

    public async Task RefreshAsync()
    {
        if (_disposed) return;
        _request?.Cancel(); _request?.Dispose();
        var request = _request = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        var generation = ++_generation;
        if (_session.AllowedSites.Count == 0) { _records.Clear(); _pending.Clear(); State = DataState.NoPermission; Rebuild(); return; }
        State = DataState.Loading;
        try
        {
            var page = await _service.QueryAlarmsAsync(new(_session.AllowedSites, Since(), _scenario), request.Token);
            if (_disposed || generation != _generation) return;
            Post(() =>
            {
                if (_disposed || generation != _generation) return;
                _records.Clear(); _pending.Clear();
                foreach (var r in page.Items.Where(r => _session.AllowedSites.Contains(r.SiteId))) _records[r.Id] = r;
                _updated = page.UpdatedAt;
                State = _records.Count == 0 ? DataState.Empty : DataState.Current;
                RebuildChoices(); Rebuild(); FocusPending();
                OnPropertyChanged(nameof(Updated)); OnPropertyChanged(nameof(PendingCount)); OnPropertyChanged(nameof(HasPending)); OnPropertyChanged(nameof(PendingText));
            });
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (_disposed || generation != _generation) return;
            _log?.Error("Nạp Alarm Center mô phỏng; kỳ=" + _filter.Period, e);
            // Có dữ liệu trước đó ⇒ giữ, đánh dấu cũ; không có ⇒ lỗi (không hiện danh sách rỗng như "không có vụ").
            Post(() => { State = _records.Count == 0 ? DataState.Error : DataState.Stale; Rebuild(); });
        }
    }

    private DateTimeOffset Since() => StatisticsProjection.For(_filter.Period, _clock.GetUtcNow(), _zone).Start;
    private void Post(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => action(), null);
    }

    private void ServiceChanged(object? sender, AlarmChangedEventArgs e) => Post(() =>
    {
        if (_disposed || !_session.AllowedSites.Contains(e.Record.SiteId)) return;
        var r = e.Record;
        if (_records.TryGetValue(r.Id, out var known))
        {
            if (r.Version <= known.Version) return; // bản cũ / trùng không ghi đè
            _records[r.Id] = r; Rebuild();
            return;
        }
        if (_pending.TryGetValue(r.Id, out var waiting) && r.Version <= waiting.Version) return;
        // Vụ mới chưa đưa vào lưới: chỉ báo "N vụ mới" để không xô dòng đang xem.
        _pending[r.Id] = r;
        OnPropertyChanged(nameof(PendingCount)); OnPropertyChanged(nameof(HasPending)); OnPropertyChanged(nameof(PendingText));
        if (_focus == r.Id) FocusPending();
    });

    private void ShowNew()
    {
        foreach (var r in _pending.Values) if (!_records.TryGetValue(r.Id, out var known) || known.Version < r.Version) _records[r.Id] = r;
        _pending.Clear();
        if (State == DataState.Empty && _records.Count > 0) State = DataState.Current;
        OnPropertyChanged(nameof(PendingCount)); OnPropertyChanged(nameof(HasPending)); OnPropertyChanged(nameof(PendingText));
        Rebuild();
    }

    private void FocusPending()
    {
        if (_focus is not { } id) return;
        if (_pending.ContainsKey(id)) ShowNew();
        if (Rows.FirstOrDefault(r => r.Id == id) is { } row) { _focus = null; SelectedRow = row; }
    }

    private void SetFilter(AlarmFilter filter)
    {
        if (filter.Scope != "*" && IncidentSorter.Sites(filter.Scope, _session.AllowedSites).Count == 0) filter = filter with { Scope = "none" };
        _filter = filter;
        foreach (var name in new[] { nameof(SelectedScope), nameof(SelectedPeriod), nameof(SelectedPriority), nameof(SelectedKind), nameof(SelectedState),
            nameof(Search), nameof(ExtraFilter), nameof(PeriodNote), nameof(Filter) })
            OnPropertyChanged(name);
        Rebuild();
    }

    private void Rebuild()
    {
        var keep = _selected?.Id;
        var since = Since();
        var items = IncidentSorter.Apply(_records.Values, _filter, _session.AllowedSites, since);
        var now = _clock.GetUtcNow();
        _rebuilding = true;
        try
        {
            Rows.Clear();
            foreach (var r in items) Rows.Add(Item(r, now));
        }
        finally { _rebuilding = false; }
        _selected = keep is { } id ? Rows.FirstOrDefault(r => r.Id == id) : null;
        if (keep is not null && _selected is null) { NoteText = ""; CloseNote = ""; ResultMessage = ""; } // vụ đang chọn không còn trong danh sách: bỏ kết quả lệnh cũ
        OnPropertyChanged(nameof(SelectedRow));
        var counts = IncidentSorter.Count(_records.Values, _filter.Scope, _session.AllowedSites, since);
        var known = State is DataState.Current or DataState.Empty or DataState.Stale;
        Kpis = GroupKeys.Select((k, g) => new KpiCard("group:" + g, Text[k] + " (" + new[] { "P4–P3", "P2", "P1–P0" }[g] + ")", known ? Format(counts.ByGroup[g]) : "—", new[] { "Critical", "Warning", "Low" }[g]))
            .Concat(States.Select((s, i) => new KpiCard("state:" + s, Text[s.ToString()], known ? Format(counts.ByState[i]) : "—", new[] { "Critical", "Warning", "Success" }[i])))
            .ToArray();
        OnPropertyChanged(nameof(Kpis)); OnPropertyChanged(nameof(ListMessage));
        ProjectDetail();
    }

    private string Format(int value) => value.ToString("N0", CultureInfo.GetCultureInfo(Text.Language == "vi" ? "vi-VN" : "en-US"));
    private string Time(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, _zone).ToString("dd/MM HH:mm:ss", CultureInfo.InvariantCulture);
    private string TypeLabel(AlarmRecord r) => Text["AlarmType" + (string.IsNullOrWhiteSpace(r.AlarmType) ? StatisticsProjection.OtherType : r.AlarmType)];
    private static string Wait(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        return span.TotalDays >= 1 ? $"{(int)span.TotalDays}d {span.Hours}h" : span.TotalHours >= 1 ? $"{(int)span.TotalHours}h {span.Minutes:00}m" : $"{span.Minutes}m";
    }
    private AlarmItem Item(AlarmRecord r, DateTimeOffset now) => new(r.Id, Time(r.RaisedAt), "P" + r.Priority, StatisticsProjection.Group(r.Priority),
        Text[r.Kind.ToString()], r.Kind == IncidentKind.Fault, r.SiteName, r.Source, TypeLabel(r), Text[r.State.ToString()], r.State.ToString(),
        r.AcknowledgedBy ?? "—", r.State == IncidentState.Closed ? "—" : Wait(now - r.RaisedAt));

    private void ProjectDetail()
    {
        var r = SelectedRecord;
        Details = r is null ? [] :
        [
            new(Text["Priority"], $"P{r.Priority} · {Text[GroupKeys[StatisticsProjection.Group(r.Priority)]]}"),
            new(Text["Kind"], Text[r.Kind.ToString()]),
            new(Text["Type"], TypeLabel(r)),
            new(Text["Station"], r.SiteName),
            new(Text["Source"], r.Source),
            new(Text["Time"], Time(r.RaisedAt)),
            new(Text["State"], Text[r.State.ToString()]),
            new(Text["AcknowledgedBy"], r.AcknowledgedBy ?? "—"),
            new(Text["CloseResult"], r.CloseCode is { } c ? Text["CloseCode" + c] : "—"),
            new(Text["RecordVersion"], r.Version.ToString(CultureInfo.InvariantCulture)),
        ];
        Timeline = r is null ? [] : r.Timeline.OrderBy(t => t.At).Select(t => new TimelineItem(Time(t.At), Text["Timeline" + t.Kind] + " · " + t.Actor,
            t.Kind == TimelineKind.Closed && r.CloseCode is { } code ? Text["CloseCode" + code] + (t.Text.Length > 0 ? " — " + t.Text : "") : t.Text, t.Kind.ToString())).ToArray();
        foreach (var name in new[] { nameof(Details), nameof(Timeline), nameof(SelectedRecord), nameof(HasSelection), nameof(DetailTitle) }) OnPropertyChanged(name);
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanAcknowledge)); OnPropertyChanged(nameof(CanAddNote)); OnPropertyChanged(nameof(CanClose));
        OpenStationCommand?.NotifyCanExecuteChanged(); AcknowledgeCommand?.NotifyCanExecuteChanged(); AddNoteCommand?.NotifyCanExecuteChanged(); CloseCommand?.NotifyCanExecuteChanged();
    }

    private Task AcknowledgeAsync() => RunAsync("Acknowledge", (r, id, token) => _service.AcknowledgeAsync(r.Id, r.Version, _session.Account, id, token),
        r => r.State == IncidentState.Acknowledged && r.AcknowledgedBy == _session.Account, "AlarmAcknowledged", () => { });
    private Task AddNoteAsync()
    {
        var note = NoteText.Trim();
        return RunAsync("AddNote", (r, id, token) => _service.AddNoteAsync(r.Id, r.Version, _session.Account, note, id, token),
            r => r.Timeline.Any(t => t.Kind == TimelineKind.Note && t.Actor == _session.Account && t.Text == note), "NoteAdded", () => NoteText = "");
    }
    private Task CloseAsync()
    {
        if (!Enum.TryParse<CloseCode>(_closeCode, out var code)) return Task.CompletedTask;
        var note = string.IsNullOrWhiteSpace(CloseNote) ? null : CloseNote.Trim();
        return RunAsync("Close", (r, id, token) => _service.CloseAsync(r.Id, r.Version, _session.Account, code, note, id, token),
            r => r.State == IncidentState.Closed, "AlarmClosed", () => { CloseNote = ""; SelectedCloseCode = null; });
    }

    // Chạy lệnh vụ: Succeeded ⇒ áp kết quả; Rejected ⇒ hiện lý do + trạng thái mới nhất; Unknown ⇒ đọc lại tối đa 3 lần, không gửi lại lệnh.
    private async Task RunAsync(string operation, Func<AlarmRecord, string, CancellationToken, Task<CommandResult>> send, Func<AlarmRecord, bool> applied,
        string successKey, Action onSuccess)
    {
        if (SelectedRecord is not { } record || _disposed) return;
        var correlation = Guid.NewGuid().ToString("N")[..12];
        Busy = true;
        try
        {
            var result = await send(record, correlation, _life.Token);
            switch (result.Outcome)
            {
                case CommandOutcome.Succeeded:
                    if (result.Current is { } current) Post(() => Accept(current));
                    Post(() => { onSuccess(); Report("ok", Text[successKey] + " · " + correlation); });
                    break;
                case CommandOutcome.Rejected:
                    if (result.Current is { } latest) Post(() => Accept(latest));
                    var holder = result.Current?.AcknowledgedBy ?? "—";
                    Post(() => Report("warn", string.Format(CultureInfo.CurrentCulture, Text["Reason" + (result.ReasonKey ?? "Unknown")], holder) + " · " + correlation));
                    break;
                default:
                    Post(() => Report("warn", Text["CommandUnknown"] + " · " + correlation));
                    await ReconcileAsync(record.Id, applied, correlation, onSuccess);
                    break;
            }
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested) { }
        catch (Exception e)
        {
            _log?.Error($"Lệnh {operation} vụ {record.Id}; mã lệnh={correlation}", e);
            Post(() => Report("error", Text["CommandFailed"] + " · " + correlation));
        }
        finally { Post(() => Busy = false); }
    }

    private async Task ReconcileAsync(Guid id, Func<AlarmRecord, bool> applied, string correlation, Action onSuccess)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                if (await _service.GetAlarmAsync(id, _session.AllowedSites, _life.Token) is { } latest)
                {
                    var ok = applied(latest);
                    Post(() =>
                    {
                        Accept(latest);
                        if (ok) onSuccess();
                        Report(ok ? "ok" : "warn", Text[ok ? "ReconciledApplied" : "ReconciledNotApplied"] + " · " + correlation);
                    });
                    return;
                }
            }
            catch (OperationCanceledException) when (_life.IsCancellationRequested) { return; }
            catch (Exception e) { _log?.Error($"Đối soát vụ {id}; mã lệnh={correlation}; lần {attempt}", e); }
            await Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), _life.Token);
        }
        Post(() => Report("error", Text["ReconcileFailed"] + " · " + correlation));
    }

    private void Accept(AlarmRecord r)
    {
        if (_disposed || !_session.AllowedSites.Contains(r.SiteId)) return;
        if (_records.TryGetValue(r.Id, out var known) && known.Version > r.Version) return;
        _records[r.Id] = r;
        if (_pending.Remove(r.Id)) { OnPropertyChanged(nameof(PendingCount)); OnPropertyChanged(nameof(HasPending)); OnPropertyChanged(nameof(PendingText)); }
        Rebuild();
    }

    private void Report(string kind, string message) { ResultKind = kind; ResultMessage = message; }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        RebuildChoices(); Rebuild();
        foreach (var name in new[] { nameof(Status), nameof(PeriodNote), nameof(PendingText), nameof(ExtraFilter), nameof(DetailTitle) }) OnPropertyChanged(name);
    }

    private void RebuildChoices()
    {
        ScopeOptions.Clear(); ScopeOptions.Add(new("*", Text["AllSites"])); ScopeOptions.Add(new("none", Text["NoSites"]));
        PeriodOptions.Clear(); foreach (var p in Enum.GetValues<StatsPeriod>()) PeriodOptions.Add(new(p.ToString(), Text["Period" + p]));
        PriorityOptions.Clear(); PriorityOptions.Add(new("*", Text["AllPriorities"]));
        for (var g = 0; g < GroupKeys.Length; g++) PriorityOptions.Add(new(g.ToString(CultureInfo.InvariantCulture), Text[GroupKeys[g]]));
        KindOptions.Clear(); KindOptions.Add(new("*", Text["AllKinds"])); KindOptions.Add(new("Alarm", Text["Alarm"])); KindOptions.Add(new("Fault", Text["Fault"]));
        StateOptions.Clear(); foreach (var s in new[] { "Open", "New", "Acknowledged", "Closed", "*" }) StateOptions.Add(new(s, Text[s == "*" ? "AllStates" : s == "Open" ? "OpenState" : s]));
        ScenarioOptions.Clear(); foreach (var s in new[] { DemoScenario.Normal, DemoScenario.Empty, DemoScenario.Error }) ScenarioOptions.Add(new(s.ToString(), Text["Scenario" + s]));
        CloseCodeOptions.Clear(); foreach (var c in Enum.GetValues<CloseCode>()) CloseCodeOptions.Add(new(c.ToString(), Text["CloseCode" + c]));
        // Tên trạm lấy từ vụ đã nạp (Mock); Server thật sẽ có danh mục trạm riêng.
        foreach (var site in _records.Values.Select(r => (r.SiteId, r.SiteName)).Distinct().OrderBy(s => s.SiteName, StringComparer.Ordinal))
            ScopeOptions.Add(new(site.SiteId.ToString(), Text["Station"] + " " + site.SiteName));
        foreach (var name in new[] { nameof(SelectedScope), nameof(SelectedPeriod), nameof(SelectedPriority), nameof(SelectedKind), nameof(SelectedState),
            nameof(SelectedScenario), nameof(SelectedCloseCode) })
            OnPropertyChanged(name);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; ++_generation;
        _service.Changed -= ServiceChanged; Text.PropertyChanged -= LanguageChanged;
        // Không Dispose _life: lệnh đang chạy còn đọc token; chỉ huỷ.
        _life.Cancel(); _request?.Cancel(); _request?.Dispose();
    }
}
