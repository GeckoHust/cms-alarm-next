using System.Collections.ObjectModel;
using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation.Dashboard;

/// <summary>Sắc thái ô số / thẻ site trên Tổng quan; View đổi sang màu (luôn kèm chữ / icon).</summary>
public enum DashboardTone
{
    /// <summary>Chưa có dữ liệu — xám, không bao giờ hiện như "bình thường".</summary>
    Unknown,
    Ok,
    Warning,
    Critical,
}

/// <summary>Một ô số ở hàng đầu Tổng quan.</summary>
public sealed partial class DashboardTileViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly string _titleKey;

    public DashboardTileViewModel(string titleKey, ILocalizer localizer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(titleKey);
        ArgumentNullException.ThrowIfNull(localizer);
        _titleKey = titleKey;
        _localizer = localizer;
    }

    public string Title => _localizer[_titleKey];

    [ObservableProperty]
    public partial string Value { get; private set; } = DashboardViewModel.NoValue;

    [ObservableProperty]
    public partial string Detail { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial DashboardTone Tone { get; private set; }

    internal void Set(string value, string detail, DashboardTone tone)
    {
        Value = value;
        Detail = detail;
        Tone = tone;
    }

    internal void RefreshTitle() => OnPropertyChanged(nameof(Title));
}

/// <summary>Thẻ một site trên lưới Tổng quan.</summary>
public sealed class DashboardSiteViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public DashboardSiteViewModel(DashboardSiteState state, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(localizer);
        State = state;
        _localizer = localizer;
    }

    public DashboardSiteState State { get; }

    public SiteKey Key => State.Site;

    public string Name => State.Name;

    public bool IsLocal => State.Site.IsLocal;

    public SiteSeverity Severity => State.Severity;

    public bool HasProblem => State.Severity > SiteSeverity.Normal;

    public ArmState Arm => State.Arm;

    public LinkHealth Link => State.Link;

    public int OpenAlarms => State.OpenAlarms;

    public int OpenFaults => State.OpenFaults;

    public string SeverityText => _localizer[State.Severity switch
    {
        SiteSeverity.Alarm => "Dashboard_Severity_Alarm",
        SiteSeverity.Fault => "Dashboard_Severity_Fault",
        SiteSeverity.Offline => "Dashboard_Severity_Offline",
        SiteSeverity.Unknown => "Dashboard_Severity_Unknown",
        SiteSeverity.Degraded => "Dashboard_Severity_Degraded",
        _ => "Dashboard_Severity_Normal",
    }];

    public string ArmText => DisplayFormat.Arm(State.Arm, _localizer);

    public string LinkText => DisplayFormat.Link(State.Link, _localizer);

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(SeverityText));
        OnPropertyChanged(nameof(ArmText));
        OnPropertyChanged(nameof(LinkText));
    }
}

/// <summary>Một dòng "vụ chờ lâu nhất"; thời gian chờ tính lại mỗi nhịp đồng hồ.</summary>
public sealed partial class DashboardWaitingViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public DashboardWaitingViewModel(IncidentDto incident, string siteName, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(localizer);
        Incident = incident;
        SiteName = siteName;
        _localizer = localizer;
    }

    public IncidentDto Incident { get; }

    public IncidentKind Kind => Incident.Kind;

    public bool IsNew => Incident.State == IncidentState.New;

    public string PriorityText => "P" + Incident.Priority.ToString(CultureInfo.InvariantCulture);

    public string KindText => _localizer[Incident.Kind == IncidentKind.Alarm ? "Incident_Kind_Alarm" : "Incident_Kind_Fault"];

    public string SiteName { get; }

    public string SourceName => Incident.SourceName;

    /// <summary>Người đã nhận; chưa ai nhận ⇒ chữ "Mới".</summary>
    public string OwnerText => Incident.Owner?.DisplayName ?? _localizer["Incident_State_New"];

    [ObservableProperty]
    public partial string WaitText { get; private set; } = string.Empty;

    internal void RefreshWait(DateTimeOffset now) => WaitText = DashboardViewModel.FormatWait(now - Incident.RaisedAt, _localizer);

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(OwnerText));
    }
}

/// <summary>
/// Cửa sổ Tổng quan (dashboard) — chỉ xem. TQ-01: phần "hiện tại" tính từ ảnh chụp trực ban mà <see cref="OperatorViewModel"/>
/// đẩy sang (<see cref="Update"/>), cùng nguồn với hàng đợi. Chưa có dữ liệu ⇒ ô số hiện "—" kèm lý do, không hiện 0.
/// Thời gian chờ chạy theo <see cref="RefreshClock"/> (View gọi mỗi giây khi cửa sổ mở).
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject, IDisposable
{
    /// <summary>Giá trị khi chưa có dữ liệu.</summary>
    public const string NoValue = "—";

    private readonly ILocalizer _localizer;
    private readonly TimeProvider _time;
    private IReadOnlyList<DashboardSiteViewModel> _allSites = [];
    private string? _unavailableKey;

    public DashboardViewModel(ILocalizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _localizer = localizer;
        _time = time;
        AlarmsTile = new DashboardTileViewModel("Dashboard_Tile_Alarms", localizer);
        FaultsTile = new DashboardTileViewModel("Dashboard_Tile_Faults", localizer);
        ArmTile = new DashboardTileViewModel("Dashboard_Tile_Arm", localizer);
        LinkTile = new DashboardTileViewModel("Dashboard_Tile_Link", localizer);
        DevicesTile = new DashboardTileViewModel("Dashboard_Tile_Devices", localizer);
        WaitingTile = new DashboardTileViewModel("Dashboard_Tile_Waiting", localizer);
        _localizer.PropertyChanged += OnLocalizerChanged;
    }

    public DashboardTileViewModel AlarmsTile { get; }

    public DashboardTileViewModel FaultsTile { get; }

    public DashboardTileViewModel ArmTile { get; }

    public DashboardTileViewModel LinkTile { get; }

    public DashboardTileViewModel DevicesTile { get; }

    public DashboardTileViewModel WaitingTile { get; }

    public IEnumerable<DashboardTileViewModel> Tiles => [AlarmsTile, FaultsTile, ArmTile, LinkTile, DevicesTile, WaitingTile];

    /// <summary>Thẻ site đang hiện (sau lọc), xấu nhất trước.</summary>
    public ObservableCollection<DashboardSiteViewModel> Sites { get; } = [];

    public IReadOnlyList<DashboardSiteViewModel> AllSites => _allSites;

    public ObservableCollection<DashboardWaitingViewModel> Waiting { get; } = [];

    /// <summary>Lọc lưới: chỉ site có vấn đề (mức xấu nhất khác Bình thường).</summary>
    [ObservableProperty]
    public partial bool OnlyProblems { get; set; }

    public DashboardSummary? Summary { get; private set; }

    public bool HasData => Summary is not null;

    /// <summary>Chưa có dữ liệu: đang tải, hoặc lý do không có (Server chưa hỗ trợ, lỗi nạp).</summary>
    public string? StatusText => HasData ? null : _localizer[_unavailableKey ?? "Dashboard_Loading"];

    public bool IsUnavailable => !HasData && _unavailableKey is not null;

    public string UpdatedText => Summary is null
        ? NoValue
        : DisplayFormat.Format(_localizer, "Dashboard_Updated", DisplayFormat.Time(Summary.AsOf));

    public string SitesCountText => DisplayFormat.Format(_localizer, "Sites_Count", Sites.Count, _allSites.Count);

    /// <summary>Đang lọc "chỉ site có vấn đề" và không site nào có vấn đề.</summary>
    public bool ShowNoProblems => HasData && OnlyProblems && Sites.Count == 0 && _allSites.Count > 0;

    public bool ShowNoWaiting => HasData && Waiting.Count == 0;

    /// <summary>Nhận ảnh chụp mới (luồng UI).</summary>
    public void Update(MonitorSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var summary = DashboardSummary.From(snapshot);
        Summary = summary;
        _unavailableKey = null;

        _allSites = summary.SiteStates.Select(s => new DashboardSiteViewModel(s, _localizer)).ToList();
        var names = summary.SiteStates.ToDictionary(s => s.Site, s => s.Name);
        Waiting.Clear();
        foreach (var incident in summary.LongestWaiting)
        {
            Waiting.Add(new DashboardWaitingViewModel(
                incident, names.TryGetValue(incident.Site, out var name) ? name : incident.Site.Value.ToString(), _localizer));
        }

        ApplyFilter();
        RefreshTiles();
        RefreshClock();
        OnPropertyChanged(nameof(HasData));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsUnavailable));
        OnPropertyChanged(nameof(UpdatedText));
        OnPropertyChanged(nameof(ShowNoWaiting));
    }

    /// <summary>
    /// Không lấy được dữ liệu. Chưa có ảnh chụp nào ⇒ hiện lý do thay cho số. Đã có ⇒ giữ số cũ
    /// (đánh dấu "dữ liệu cũ" làm ở TQ-04).
    /// </summary>
    public void SetUnavailable(string reasonKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonKey);
        _unavailableKey = reasonKey;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsUnavailable));
    }

    /// <summary>Tính lại thời gian chờ theo giờ hiện tại.</summary>
    public void RefreshClock()
    {
        var now = _time.GetUtcNow();
        foreach (var line in Waiting)
        {
            line.RefreshWait(now);
        }

        RefreshWaitingTile(now);
    }

    public void Dispose() => _localizer.PropertyChanged -= OnLocalizerChanged;

    /// <summary>Thời gian chờ: <c>mm:ss</c>, từ 1 giờ <c>h:mm:ss</c>, từ 1 ngày "N ngày hh:mm:ss". Âm (lệch đồng hồ) ⇒ 00:00.</summary>
    public static string FormatWait(TimeSpan span, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        if (span.TotalDays >= 1)
        {
            return DisplayFormat.Format(
                localizer, "Dashboard_DaysFormat", span.Days, span.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture));
        }

        return span.TotalHours >= 1
            ? span.Hours.ToString(CultureInfo.InvariantCulture) + span.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture)
            : span.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    }

    partial void OnOnlyProblemsChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        Sites.Clear();
        foreach (var site in _allSites)
        {
            if (!OnlyProblems || site.HasProblem)
            {
                Sites.Add(site);
            }
        }

        OnPropertyChanged(nameof(SitesCountText));
        OnPropertyChanged(nameof(ShowNoProblems));
    }

    private void RefreshTiles()
    {
        if (Summary is not { } s)
        {
            foreach (var tile in Tiles)
            {
                tile.Set(NoValue, string.Empty, DashboardTone.Unknown);
            }

            return;
        }

        AlarmsTile.Set(
            Count(s.OpenAlarms),
            DisplayFormat.Format(_localizer, "Dashboard_AlarmsDetail", s.NewAlarms, s.AcknowledgedAlarms),
            s.OpenAlarms > 0 ? DashboardTone.Critical : DashboardTone.Ok);
        FaultsTile.Set(
            Count(s.OpenFaults),
            DisplayFormat.Format(_localizer, "Dashboard_FaultsDetail", s.NewFaults, s.OpenFaults - s.NewFaults),
            s.OpenFaults > 0 ? DashboardTone.Warning : DashboardTone.Ok);

        // ARM không rõ đếm riêng, không gộp vào DISARM; có site không rõ ⇒ cam.
        ArmTile.Set(
            Count(s.SitesArmed) + " / " + Count(s.Sites),
            DisplayFormat.Format(_localizer, "Dashboard_ArmDetail", s.SitesDisarmed, s.SitesArmUnknown),
            s.SitesArmUnknown > 0 ? DashboardTone.Warning : DashboardTone.Ok);

        var linkIssues = s.SitesOffline + s.SitesDegraded + s.SitesLinkUnknown;
        LinkTile.Set(
            Count(linkIssues),
            DisplayFormat.Format(_localizer, "Dashboard_LinkDetail", s.SitesOffline, s.SitesDegraded, s.SitesLinkUnknown),
            s.SitesOffline > 0 ? DashboardTone.Critical : linkIssues > 0 ? DashboardTone.Warning : DashboardTone.Ok);

        DevicesTile.Set(
            Count(s.DevicesOnline) + " / " + Count(s.Devices),
            DisplayFormat.Format(_localizer, "Dashboard_DevicesDetail", s.DevicesOffline, s.DevicesOther),
            s.DevicesOffline > 0 || s.DevicesOther > 0 ? DashboardTone.Warning : DashboardTone.Ok);

        RefreshWaitingTile(_time.GetUtcNow());
    }

    private void RefreshWaitingTile(DateTimeOffset now)
    {
        if (Summary is not { } s)
        {
            WaitingTile.Set(NoValue, string.Empty, DashboardTone.Unknown);
            return;
        }

        if (s.OldestUnacknowledged is not { } oldest)
        {
            WaitingTile.Set(_localizer["Dashboard_WaitingNone"], string.Empty, DashboardTone.Ok);
            return;
        }

        var site = s.SiteStates.FirstOrDefault(x => x.Site == oldest.Site)?.Name ?? oldest.Site.Value.ToString();
        WaitingTile.Set(
            FormatWait(now - oldest.RaisedAt, _localizer),
            "P" + oldest.Priority.ToString(CultureInfo.InvariantCulture) + " · " + site,
            oldest.Kind == IncidentKind.Alarm ? DashboardTone.Critical : DashboardTone.Warning);
    }

    private static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);

    private void OnLocalizerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        foreach (var tile in Tiles)
        {
            tile.RefreshTitle();
        }

        foreach (var site in _allSites)
        {
            site.RefreshTexts();
        }

        foreach (var line in Waiting)
        {
            line.RefreshTexts();
        }

        RefreshTiles();
        RefreshClock();
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(UpdatedText));
        OnPropertyChanged(nameof(SitesCountText));
    }
}
