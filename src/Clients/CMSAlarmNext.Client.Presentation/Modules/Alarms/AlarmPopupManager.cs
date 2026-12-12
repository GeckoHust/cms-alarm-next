using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Presentation.Modules.Alarms;

// Popup báo động (UI-08): một popup cho cả phiên, hàng đợi theo ưu tiên. Đóng popup / tắt tiếng KHÔNG đổi trạng thái vụ.
public sealed class AlarmPopupManager : ObservableObject, IDisposable
{
    private readonly IAlarmService _service;
    private readonly DemoSession _session;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;
    private readonly Action<string, string> _navigate;
    private readonly IClientLog? _log;
    private readonly SynchronizationContext? _ui;
    private readonly List<AlarmRecord> _queue = [];
    // Vụ đã từng hiện (hoặc đã bỏ qua) — không bật lại khi vụ cập nhật.
    private readonly HashSet<Guid> _shown = [];
    private readonly CancellationTokenSource _life = new();
    private AlarmRecord? _current;
    private bool _muted, _busy, _disposed;
    private string _message = "";
    public IText Text { get; }
    public IAsyncRelayCommand AcknowledgeCommand { get; }
    public IRelayCommand OpenCenterCommand { get; }
    public IRelayCommand MuteCommand { get; }
    public IRelayCommand DismissCommand { get; }
    public AlarmRecord? Current => _current;
    public bool IsVisible => _current is not null;
    public int QueueCount => _queue.Count;
    public string QueueText => string.Format(CultureInfo.CurrentCulture, Text["PopupQueue"], _queue.Count);
    // Q1: chỉ chỉ báo, chưa phát âm thanh thật. Tắt tiếng tới vụ mới kế tiếp. Dùng chung với nút Tắt tiếng ở header (V2-05 Q2).
    public bool Muted { get => _muted; set { if (SetProperty(ref _muted, value)) OnPropertyChanged(nameof(IsAlerting)); } }
    public bool IsAlerting => IsVisible && !Muted;
    public bool Busy { get => _busy; private set { if (SetProperty(ref _busy, value)) AcknowledgeCommand.NotifyCanExecuteChanged(); } }
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public int Group => _current is null ? 2 : StatisticsProjection.Group(_current.Priority);
    public bool IsFault => _current?.Kind == IncidentKind.Fault;
    public string Title => _current is null ? "" : $"P{_current.Priority} · {Text["AlarmType" + (string.IsNullOrWhiteSpace(_current.AlarmType) ? StatisticsProjection.OtherType : _current.AlarmType)]}";
    public string KindLabel => _current is null ? "" : Text[_current.Kind.ToString()];
    public string Site => _current is null ? "" : Text["Station"] + " " + _current.SiteName;
    public string Source => _current?.Source ?? "";
    public string Time => _current is null ? "" : TimeZoneInfo.ConvertTime(_current.RaisedAt, _zone).ToString("dd/MM HH:mm:ss", CultureInfo.InvariantCulture);
    public string AlertText => Text[IsAlerting ? "PopupAlerting" : "Muted"];

    public AlarmPopupManager(IAlarmService service, DemoSession session, IText text, TimeProvider clock, Action<string, string> navigate,
        IClientLog? log = null, SynchronizationContext? ui = null, TimeZoneInfo? zone = null)
    {
        _service = service; _session = session; Text = text; _clock = clock; _navigate = navigate; _log = log; _ui = ui;
        _zone = zone ?? TimeZoneInfo.Local;
        AcknowledgeCommand = new AsyncRelayCommand(AcknowledgeAsync, () => IsVisible && !Busy);
        OpenCenterCommand = new RelayCommand(() =>
        {
            if (_current is not { } r) return;
            _navigate("Alarms", "incident=" + r.Id + ";site=" + r.SiteId);
            Next();
        });
        MuteCommand = new RelayCommand(() => Muted = true);
        DismissCommand = new RelayCommand(Next);
        _service.Changed += ServiceChanged;
        Text.PropertyChanged += LanguageChanged;
    }

    private void Post(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => action(), null);
    }

    private void ServiceChanged(object? sender, AlarmChangedEventArgs e) => Post(() => Receive(e.Record, e.IsNew));

    // Nhận vụ mới / vụ cập nhật. Công khai để kiểm thử; đường thật đi qua sự kiện của IAlarmService.
    public void Receive(AlarmRecord record, bool isNew)
    {
        if (_disposed) return;
        var index = _queue.FindIndex(r => r.Id == record.Id);
        if (!isNew || index >= 0 || _current?.Id == record.Id)
        {
            // Vụ đã được nhận / đóng ở nơi khác ⇒ bỏ khỏi hàng đợi và popup.
            if (record.State == IncidentState.New) { if (index >= 0) _queue[index] = record; else if (_current?.Id == record.Id) _current = record; Changed(); return; }
            if (index >= 0) _queue.RemoveAt(index);
            if (_current?.Id == record.Id) { _current = null; Advance(); }
            Changed();
            return;
        }
        if (_shown.Contains(record.Id) || !IncidentSorter.PopupEligible(record, _session.AllowedSites)) return;
        Muted = false; // vụ mới bật lại chỉ báo
        if (_current is null) { _current = record; _shown.Add(record.Id); }
        else if (record.Priority == 4 && _current.Priority < 4)
        {
            // Q6: P4 hiện ngay, vụ đang hiện quay về hàng đợi.
            _queue.Add(_current); _shown.Remove(_current.Id);
            _current = record; _shown.Add(record.Id);
        }
        else _queue.Add(record);
        Sort();
        Changed();
    }

    private void Sort()
    {
        var sorted = IncidentSorter.Sort(_queue).ToArray();
        _queue.Clear(); _queue.AddRange(sorted);
    }

    private void Next() { _current = null; Advance(); Changed(); }
    private void Advance()
    {
        if (_current is not null || _queue.Count == 0) return;
        _current = _queue[0]; _queue.RemoveAt(0); _shown.Add(_current.Id);
    }

    private async Task AcknowledgeAsync()
    {
        if (_current is not { } record) return;
        var correlation = Guid.NewGuid().ToString("N")[..12];
        Busy = true; Message = "";
        try
        {
            var result = await _service.AcknowledgeAsync(record.Id, record.Version, _session.Account, correlation, _life.Token);
            if (result.Outcome == CommandOutcome.Unknown)
            {
                // Không biết đã nhận chưa: đọc lại một lần; vẫn không rõ thì giữ popup để người trực xử lý ở Alarm Center.
                var latest = await _service.GetAlarmAsync(record.Id, _session.AllowedSites, _life.Token);
                Post(() =>
                {
                    if (latest is { State: not IncidentState.New }) Receive(latest, false);
                    else Message = Text[latest is null ? "ReconcileFailed" : "ReconciledNotApplied"] + " · " + correlation;
                });
                return;
            }
            Post(() =>
            {
                if (result.Current is { State: not IncidentState.New } current) Receive(current, false);
                else if (result.Outcome == CommandOutcome.Rejected)
                    Message = string.Format(CultureInfo.CurrentCulture, Text["Reason" + (result.ReasonKey ?? "Unknown")], result.Current?.AcknowledgedBy ?? "—") + " · " + correlation;
            });
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested) { }
        catch (Exception e)
        {
            _log?.Error($"Nhận vụ {record.Id} từ popup; mã lệnh={correlation}", e);
            Post(() => Message = Text["CommandFailed"] + " · " + correlation);
        }
        finally { Post(() => Busy = false); }
    }

    private void Changed()
    {
        if (_current is null) Message = "";
        foreach (var name in new[] { nameof(Current), nameof(IsVisible), nameof(QueueCount), nameof(QueueText), nameof(IsAlerting), nameof(Group), nameof(IsFault),
            nameof(Title), nameof(KindLabel), nameof(Site), nameof(Source), nameof(Time), nameof(AlertText) })
            OnPropertyChanged(name);
        AcknowledgeCommand.NotifyCanExecuteChanged();
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => Changed();

    // Đăng xuất / hết phiên: đóng mọi popup, bỏ hàng đợi.
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _service.Changed -= ServiceChanged; Text.PropertyChanged -= LanguageChanged;
        _life.Cancel();
        _queue.Clear(); _current = null; Changed();
    }
}
