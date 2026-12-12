using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Presentation.Modules.Notifications;

// Một tin trong Notification Center. Đã đọc / chưa đọc chỉ là trạng thái thông báo, không đổi trạng thái vụ.
public sealed class NotificationItem : ObservableObject
{
    private readonly IText _text;
    private readonly TimeZoneInfo _zone;
    private AlarmRecord? _incident;
    private bool _read;
    internal NotificationItem(NotificationKind kind, Guid siteId, string siteName, DateTimeOffset time, IText text, TimeZoneInfo zone,
        AlarmRecord? incident = null, ArmState? arm = null, string? detail = null)
    {
        Kind = kind; SiteId = siteId; SiteName = siteName; Time = time; _text = text; _zone = zone; _incident = incident; Arm = arm; Detail = detail;
    }
    public NotificationKind Kind { get; }
    public NotificationGroup Group => Kind is NotificationKind.Alarm or NotificationKind.Fault ? NotificationGroup.Alarm : NotificationGroup.System;
    public Guid SiteId { get; }
    public string SiteName { get; }
    public DateTimeOffset Time { get; }
    public Guid? IncidentId => _incident?.Id;
    public AlarmRecord? Incident => _incident;
    public ArmState? Arm { get; }
    // Tài khoản đổi ARM (ArmChangedByOther) hoặc mã lệnh (ArmUnknown).
    public string? Detail { get; }
    public bool IsRead { get => _read; internal set { if (SetProperty(ref _read, value)) OnPropertyChanged(nameof(IsUnread)); } }
    public bool IsUnread => !_read;
    // Màu dải bên trái: High / Medium / Low theo nhóm ưu tiên của vụ; Warning / Info cho tin hệ thống.
    public string Tone => _incident is { } r ? StatisticsProjection.Group(r.Priority) switch { 0 => "High", 1 => "Medium", _ => "Low" }
        : Kind is NotificationKind.StationOffline or NotificationKind.ArmUnknown ? "Warning" : "Info";
    public string Title => Kind switch
    {
        NotificationKind.Alarm or NotificationKind.Fault when _incident is { } r =>
            $"P{r.Priority} · {_text["AlarmType" + (string.IsNullOrWhiteSpace(r.AlarmType) ? StatisticsProjection.OtherType : r.AlarmType)]}",
        NotificationKind.StationOffline => _text["NotifStationOffline"],
        NotificationKind.StationOnline => _text["NotifStationOnline"],
        NotificationKind.ArmChangedByOther => string.Format(CultureInfo.CurrentCulture, _text["NotifArmChanged"], _text["Mon" + (Arm ?? ArmState.Unknown)], Detail ?? "—"),
        NotificationKind.ArmUnknown => _text["NotifArmUnknown"],
        _ => "",
    };
    public string Subtitle => _text["Station"] + " " + SiteName + (_incident is { } r ? " · " + r.Source : Kind == NotificationKind.ArmUnknown ? " · " + Detail : "");
    public string Status => _incident is not { } r ? _text[Group == NotificationGroup.Alarm ? "Alarm" : "NotifSystem"] : r.State switch
    {
        IncidentState.New => _text[r.Kind.ToString()],
        IncidentState.Acknowledged => string.Format(CultureInfo.CurrentCulture, _text["NotifAcknowledgedBy"], r.AcknowledgedBy ?? "—"),
        _ => _text["NotifIncidentClosed"],
    };
    public string TimeText => TimeZoneInfo.ConvertTime(Time, _zone).ToString("dd/MM HH:mm:ss", CultureInfo.InvariantCulture);
    internal void Update(AlarmRecord record)
    {
        if (_incident is not null && record.Version < _incident.Version) return;
        _incident = record; OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(Incident));
    }
    internal void Refresh() => OnPropertyChanged(string.Empty);
}

// Notification Center của phiên (UI-02): gom tin báo động + hệ thống, đếm vụ chưa nhận cho badge ở header.
// Tạo khi đăng nhập, huỷ khi đăng xuất. Không thực thi lệnh nào trên vụ / trạm — chỉ mở màn tương ứng.
public sealed class NotificationCenter : ObservableObject, IDisposable
{
    public const int DefaultCapacity = 500;
    private readonly IAlarmService? _alarms;
    private readonly IMonitoringService? _monitoring;
    private readonly DemoSession _session;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;
    private readonly Func<string, string, bool> _navigate;
    private readonly IClientLog? _log;
    private readonly SynchronizationContext? _ui;
    private readonly int _capacity;
    private readonly string _sourceKey;
    private readonly List<NotificationItem> _items = [];
    private readonly Dictionary<Guid, NotificationItem> _byIncident = [];
    // Bản mới nhất (theo version) của các vụ chưa đóng — nguồn của badge.
    private readonly Dictionary<Guid, AlarmRecord> _incidents = [];
    private readonly ConcurrentQueue<Action<List<NotificationItem>>> _pending = new();
    private readonly CancellationTokenSource _life = new();
    private int _scheduled;
    private bool _incidentsKnown, _unreadOnly, _disposed;
    private NotificationFilter _filter;
    private string _message = "";
    public IText Text { get; }
    // Danh sách đang hiển thị (đã lọc), mới nhất trước.
    public ObservableCollection<NotificationItem> Visible { get; } = [];
    public IReadOnlyList<NotificationItem> Items => _items;
    public IReadOnlyList<NotificationTab> Tabs { get; private set; } = [];
    public NotificationFilter Filter { get => _filter; set { if (SetProperty(ref _filter, value)) { RebuildVisible(); Recount(); } } }
    public bool UnreadOnly { get => _unreadOnly; set { if (SetProperty(ref _unreadOnly, value)) { RebuildVisible(); Recount(); } } }
    // Số vụ chưa nhận trong phạm vi được cấp quyền; null khi chưa biết (chưa tải, lỗi, không có quyền xem vụ) — không hiện 0.
    public int? Unacknowledged { get; private set; }
    public string Badge => Unacknowledged?.ToString(CultureInfo.InvariantCulture) ?? "—";
    public bool IsEmpty => Visible.Count == 0;
    public string EmptyText => Text[_unreadOnly ? "NotifNoUnread" : "NotifEmpty"];
    public string SourceText => Text[_sourceKey];
    public string Message { get => _message; private set { if (SetProperty(ref _message, value)) OnPropertyChanged(nameof(HasMessage)); } }
    public bool HasMessage => _message.Length > 0;
    public IRelayCommand<NotificationItem> OpenCommand { get; }
    public IRelayCommand MarkAllReadCommand { get; }
    public IRelayCommand<NotificationFilter> SetFilterCommand { get; }

    public NotificationCenter(IAlarmService? alarms, IMonitoringService? monitoring, DemoSession session, IText text, TimeProvider clock,
        Func<string, string, bool> navigate, IClientLog? log = null, SynchronizationContext? ui = null, TimeZoneInfo? zone = null,
        int capacity = DefaultCapacity, string sourceKey = "NotifSourceMock")
    {
        _alarms = alarms; _monitoring = monitoring; _session = session; Text = text; _clock = clock; _navigate = navigate;
        _log = log; _ui = ui; _zone = zone ?? TimeZoneInfo.Local; _capacity = Math.Max(1, capacity); _sourceKey = sourceKey;
        OpenCommand = new RelayCommand<NotificationItem>(Open);
        MarkAllReadCommand = new RelayCommand(MarkAllRead);
        SetFilterCommand = new RelayCommand<NotificationFilter>(f => Filter = f);
        // Đăng ký trước khi tải để không lỡ sự kiện; bản trùng được gộp theo version.
        if (_alarms is not null) _alarms.Changed += AlarmChanged;
        if (_monitoring is not null) _monitoring.Changed += StationChanged;
        Text.PropertyChanged += LanguageChanged;
        Recount();
    }

    private bool CanSeeAlarms => _alarms is not null && _session.Capabilities.Contains("Alarms");
    private bool CanSeeStations => _session.Capabilities.Contains("Monitoring");

    // Tải các vụ chưa đóng để có số vụ chưa nhận. Lỗi ⇒ badge giữ "—".
    public async Task RefreshAsync()
    {
        if (!CanSeeAlarms || _disposed) return;
        try
        {
            var page = await _alarms!.QueryAlarmsAsync(new AlarmQuery(_session.AllowedSites, _clock.GetUtcNow(), DemoScenario.Normal), _life.Token);
            Post(() =>
            {
                if (_disposed) return;
                foreach (var record in page.Items) if (_session.AllowedSites.Contains(record.SiteId)) Merge(record);
                _incidentsKnown = true;
                Recount();
            });
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested) { }
        catch (Exception e) { _log?.Error("Tải vụ chưa nhận cho Notification Center, tài khoản " + _session.Account, e); }
    }

    // Lệnh ARM của chính người trực có kết quả không rõ sau khi đã đọc lại (StationDetailViewModel.ArmUnresolved).
    public void ReportArmUnknown(Guid siteId, string siteName, string correlationId) => Enqueue(added =>
    {
        if (CanSeeStations && _session.AllowedSites.Contains(siteId))
            added.Add(new(NotificationKind.ArmUnknown, siteId, siteName, _clock.GetUtcNow(), Text, _zone, detail: correlationId));
    });

    private void AlarmChanged(object? sender, AlarmChangedEventArgs e) => Enqueue(added => OnAlarm(e.Record, e.IsNew, added));
    private void StationChanged(object? sender, StationChangedEventArgs e) => Enqueue(added => OnStation(e, added));

    private void OnAlarm(AlarmRecord record, bool isNew, List<NotificationItem> added)
    {
        if (!CanSeeAlarms || !_session.AllowedSites.Contains(record.SiteId)) return;
        Merge(record);
        if (_byIncident.TryGetValue(record.Id, out var item)) { item.Update(record); return; }
        if (!isNew) return;
        item = new(record.Kind == IncidentKind.Fault ? NotificationKind.Fault : NotificationKind.Alarm, record.SiteId, record.SiteName, record.RaisedAt, Text, _zone, record);
        _byIncident[record.Id] = item;
        added.Add(item);
    }

    private void OnStation(StationChangedEventArgs e, List<NotificationItem> added)
    {
        var (before, now) = (e.Previous, e.Current);
        if (before is null || !CanSeeStations || !_session.AllowedSites.Contains(now.Id)) return;
        if (now.Link == LinkState.Offline && before.Link != LinkState.Offline)
            added.Add(new(NotificationKind.StationOffline, now.Id, now.Name, now.UpdatedAt, Text, _zone));
        else if (before.Link == LinkState.Offline && now.Link is LinkState.Online or LinkState.Degraded)
            added.Add(new(NotificationKind.StationOnline, now.Id, now.Name, now.UpdatedAt, Text, _zone));
        // ARM do chính mình đổi đã có kết quả ở Chi tiết trạm — chỉ báo khi người khác / thiết bị đổi.
        if (before.Arm != now.Arm && now.Arm is ArmState.Armed or ArmState.Disarmed && !string.Equals(e.Actor, _session.Account, StringComparison.Ordinal))
            added.Add(new(NotificationKind.ArmChangedByOther, now.Id, now.Name, now.UpdatedAt, Text, _zone, arm: now.Arm, detail: e.Actor));
    }

    private void Merge(AlarmRecord record)
    {
        if (_incidents.TryGetValue(record.Id, out var known) && record.Version < known.Version) return;
        if (record.State == IncidentState.Closed) _incidents.Remove(record.Id);
        else _incidents[record.Id] = record;
    }

    // Sự kiện tới từ luồng bất kỳ: xếp hàng, mỗi lô chỉ một lần chuyển về luồng giao diện (vụ dồn dập không làm giật UI).
    private void Enqueue(Action<List<NotificationItem>> work)
    {
        if (_disposed) return;
        _pending.Enqueue(work);
        if (Interlocked.Exchange(ref _scheduled, 1) == 0) Post(Flush);
    }

    private void Flush()
    {
        Interlocked.Exchange(ref _scheduled, 0);
        if (_disposed) { _pending.Clear(); return; }
        var added = new List<NotificationItem>();
        while (_pending.TryDequeue(out var work)) work(added);
        foreach (var item in added)
        {
            _items.Insert(0, item);
            if (Passes(item)) Visible.Insert(0, item);
        }
        while (_items.Count > _capacity)
        {
            var old = _items[^1];
            _items.RemoveAt(_items.Count - 1);
            Visible.Remove(old);
            if (old.IncidentId is { } id && _byIncident.TryGetValue(id, out var current) && current == old) _byIncident.Remove(id);
        }
        Recount();
    }

    private void Post(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => action(), null);
    }

    private static bool Matches(NotificationItem item, NotificationFilter filter)
        => filter == NotificationFilter.All || (filter == NotificationFilter.Alarm) == (item.Group == NotificationGroup.Alarm);
    private bool Passes(NotificationItem item) => Matches(item, _filter) && (!_unreadOnly || !item.IsRead);
    public int UnreadCount(NotificationFilter filter) => _items.Count(i => !i.IsRead && Matches(i, filter));

    private void RebuildVisible()
    {
        Visible.Clear();
        foreach (var item in _items) if (Passes(item)) Visible.Add(item);
    }

    private void MarkAllRead()
    {
        foreach (var item in _items) if (Matches(item, _filter)) item.IsRead = true;
        if (_unreadOnly) RebuildVisible();
        Recount();
    }

    private void Open(NotificationItem? item)
    {
        if (item is null || _disposed) return;
        item.IsRead = true;
        var allowed = _session.AllowedSites.Contains(item.SiteId);
        var opened = allowed && (item.IncidentId is { } id
            ? _navigate("Alarms", "incident=" + id + ";site=" + item.SiteId)
            : _navigate("Monitoring", "site=" + item.SiteId));
        Message = opened ? "" : Text["NotifOpenFailed"];
        Recount();
    }

    private void Recount()
    {
        Unacknowledged = _incidentsKnown && CanSeeAlarms ? _incidents.Values.Count(r => r.State == IncidentState.New) : null;
        Tabs = [.. new[] { NotificationFilter.All, NotificationFilter.Alarm, NotificationFilter.System }.Select(f =>
        {
            var unread = UnreadCount(f);
            var name = Text["NotifTab" + f];
            return new NotificationTab(f, unread > 0 ? $"{name} ({unread})" : name, unread, f == _filter);
        })];
        foreach (var name in new[] { nameof(Tabs), nameof(Unacknowledged), nameof(Badge), nameof(IsEmpty), nameof(EmptyText), nameof(SourceText) })
            OnPropertyChanged(name);
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var item in _items) item.Refresh();
        if (_message.Length > 0) Message = Text["NotifOpenFailed"];
        Recount();
    }

    // Đăng xuất: bỏ hết tin của phiên, sự kiện tới sau đó bị bỏ qua.
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_alarms is not null) _alarms.Changed -= AlarmChanged;
        if (_monitoring is not null) _monitoring.Changed -= StationChanged;
        Text.PropertyChanged -= LanguageChanged;
        _life.Cancel();
        _pending.Clear(); _items.Clear(); _byIncident.Clear(); _incidents.Clear(); Visible.Clear();
        _incidentsKnown = false;
        Recount();
    }
}
