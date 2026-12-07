using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Presentation.Operator;

/// <summary>Tab vùng giữa màn trực ban.</summary>
public enum CenterTab
{
    Map = 0,
    Incident = 1,
    Site = 2,

    /// <summary>Tổng quan trong cửa sổ chính (TQ-01b) — cùng <see cref="OperatorViewModel.Dashboard"/> với cửa sổ riêng.</summary>
    Dashboard = 3,
}

/// <summary>
/// Màn hình trực ban cố định: site (trái), bản đồ / chi tiết vụ / chi tiết site / tổng quan (giữa), hàng đợi (phải), nhật ký (dưới).
/// TB-02: nạp một ảnh chụp, chỉ xem; TB-10: tab Bản đồ (<see cref="OperatorMapViewModel"/>). Luồng realtime + store ở TB-05, thao tác ở TB-06…TB-08.
/// </summary>
public sealed partial class OperatorViewModel : ObservableObject, IPageLoad, IDisposable
{
    private readonly IMonitorFeed _feed;
    private readonly ILocalizer _localizer;
    private readonly ILogger _logger;
    private MonitorSnapshot? _snapshot;
    private IReadOnlyList<EventLineViewModel> _eventLines = [];
    private Dictionary<SiteKey, SiteItemViewModel> _sitesByKey = new();
    private string? _loadErrorKey;

    private readonly IDashboardWindowService? _dashboardWindow;

    /// <param name="dashboardWindow">Mở cửa sổ Tổng quan; null = không có nút Tổng quan (vd test không cần).</param>
    /// <param name="time">Đồng hồ cho thời gian chờ trên Tổng quan; null = giờ hệ thống.</param>
    public OperatorViewModel(
        IMonitorFeed feed,
        ILocalizer localizer,
        UserSession session,
        OperatorMapViewModel map,
        ILogger<OperatorViewModel> logger,
        IDashboardWindowService? dashboardWindow = null,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(logger);
        _feed = feed;
        _localizer = localizer;
        _logger = logger;
        Session = session;
        Sites = new SiteListViewModel(localizer);
        Queue = new AlarmQueueViewModel(localizer);
        Log = new EventLogViewModel();
        Map = map;
        _dashboardWindow = dashboardWindow;
        Dashboard = new DashboardViewModel(localizer, time ?? TimeProvider.System);
        Map.AutoJumped += OnMapAutoJumped;
        Sites.PropertyChanged += OnSitesChanged;
        Queue.PropertyChanged += OnQueueChanged;
        _localizer.PropertyChanged += OnLocalizerChanged;
    }

    public UserSession Session { get; }

    public SiteListViewModel Sites { get; }

    public AlarmQueueViewModel Queue { get; }

    public EventLogViewModel Log { get; }

    public OperatorMapViewModel Map { get; }

    /// <summary>Số liệu Tổng quan (tab giữa và cửa sổ riêng) — cùng ảnh chụp với hàng đợi (TQ-01).</summary>
    public DashboardViewModel Dashboard { get; }

    public bool CanOpenDashboard => _dashboardWindow is not null;

    /// <summary>Nút "Tổng quan" trên thanh công cụ: mở cửa sổ (một bản), đã mở thì đưa lên trước.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenDashboard))]
    private void OpenDashboard() => _dashboardWindow?.Show(Dashboard);

    /// <summary>Bản đồ đã tự chuyển tới báo động mới khi đang xem tab khác: dấu đỏ trên tab Bản đồ (không chiếm vùng giữa — chủ dự án chốt 2026-12-06).</summary>
    [ObservableProperty]
    public partial bool MapAttention { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CenterTabIndex))]
    public partial CenterTab CenterTab { get; set; }

    /// <summary>Chỉ số tab cho <c>TabControl.SelectedIndex</c>.</summary>
    public int CenterTabIndex
    {
        get => (int)CenterTab;
        set => CenterTab = Enum.IsDefined((CenterTab)value) ? (CenterTab)value : CenterTab.Map;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIncident))]
    public partial IncidentDetailViewModel? Incident { get; private set; }

    public bool HasIncident => Incident is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSiteDetail))]
    public partial SiteDetailViewModel? SiteDetail { get; private set; }

    public bool HasSiteDetail => SiteDetail is not null;

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    public bool HasLoadError => _loadErrorKey is not null;

    public string? LoadErrorText => _loadErrorKey is null ? null : _localizer[_loadErrorKey];

    public int NewAlarmCount => Queue.NewAlarmCount;

    public string NewAlarmText => DisplayFormat.Format(_localizer, "Operator_NewAlarms", NewAlarmCount);

    /// <summary>Số điểm đang báo động / sự cố (khung chỗ bản đồ hiện tạm đến TB-09).</summary>
    public int ActiveIncidentCount => Queue.AlarmCount + Queue.FaultCount;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        // Bản đồ nạp và hỏi lại riêng (không chờ ảnh chụp trực ban), dừng khi Dispose
        Map.Start();
        IsLoading = true;
        SetLoadError(null);
        try
        {
            Apply(await _feed.GetSnapshotAsync(cancellationToken));
        }
        catch (ServerNotSupportedException ex)
        {
            _logger.LogWarning(ex, "Server chưa hỗ trợ API trực ban (người dùng {User})", Session.UserName);
            SetLoadError("Operator_Error_NotSupported");
            Dashboard.SetUnavailable("Operator_Error_NotSupported");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Báo không có dữ liệu (không giả vờ đang sống); chi tiết vào log.
            _logger.LogError(ex, "Không tải được ảnh chụp trực ban (người dùng {User})", Session.UserName);
            SetLoadError("Operator_Error_Load");
            Dashboard.SetUnavailable("Operator_Error_Load");
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void Dispose()
    {
        // Đăng xuất: cửa sổ Tổng quan đóng theo phiên.
        _dashboardWindow?.Close();
        Dashboard.Dispose();
        Map.AutoJumped -= OnMapAutoJumped;
        Map.Dispose();
        Sites.PropertyChanged -= OnSitesChanged;
        Queue.PropertyChanged -= OnQueueChanged;
        _localizer.PropertyChanged -= OnLocalizerChanged;
    }

    private void Apply(MonitorSnapshot snapshot)
    {
        _snapshot = snapshot;
        var statusBySite = snapshot.Status.ToDictionary(s => s.Site);
        var open = snapshot.OpenIncidents.Where(i => i.State != IncidentState.Closed).ToList();

        _sitesByKey = snapshot.Sites.ToDictionary(
            s => s.Site,
            s => new SiteItemViewModel(
                s,
                statusBySite.GetValueOrDefault(s.Site),
                open.Count(i => i.Site == s.Site && i.Kind == IncidentKind.Alarm),
                open.Count(i => i.Site == s.Site && i.Kind == IncidentKind.Fault),
                _localizer));

        _eventLines = snapshot.RecentEvents.Select(e => new EventLineViewModel(e, SiteName(e.Site), _localizer)).ToList();

        Sites.Load(_sitesByKey.Values);
        Queue.Load(open.Select(i => new IncidentItemViewModel(i, SiteName(i.Site), _localizer)));
        Log.Load(_eventLines);
        Dashboard.Update(snapshot);
        Incident = null;
        SiteDetail = null;

        // Chi tiết vụ / site vừa bị xoá ⇒ về Bản đồ; đang xem Tổng quan thì ở lại (số liệu đã cập nhật theo ảnh chụp mới).
        if (CenterTab != CenterTab.Dashboard)
        {
            CenterTab = CenterTab.Map;
        }
        OnPropertyChanged(nameof(NewAlarmCount));
        OnPropertyChanged(nameof(NewAlarmText));
        OnPropertyChanged(nameof(ActiveIncidentCount));
    }

    partial void OnCenterTabChanged(CenterTab value)
    {
        if (value == CenterTab.Map)
        {
            MapAttention = false;
        }
    }

    private void OnMapAutoJumped(object? sender, EventArgs e)
    {
        if (CenterTab != CenterTab.Map)
        {
            MapAttention = true;
        }
    }

    private string SiteName(SiteKey key) => _sitesByKey.TryGetValue(key, out var site) ? site.Name : key.Value.ToString();

    private void OnQueueChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Chỉ phản ứng khi chọn một vụ; bỏ chọn do đổi tab hàng đợi thì giữ chi tiết đang xem.
        if (e.PropertyName == nameof(AlarmQueueViewModel.Selected) && Queue.Selected is { } item)
        {
            ShowIncident(item);
        }
    }

    private void OnSitesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SiteListViewModel.Selected) && Sites.Selected is { } site)
        {
            ShowSite(site);
        }
    }

    private void ShowIncident(IncidentItemViewModel item)
    {
        var timeline = _eventLines
            .Where(l => l.Event.IncidentId == item.Id)
            .OrderBy(l => l.Event.At)
            .ThenBy(l => l.Event.Id)
            .ToList();
        Incident = new IncidentDetailViewModel(item, timeline, _localizer);
        CenterTab = CenterTab.Incident;
    }

    private void ShowSite(SiteItemViewModel site)
    {
        var devices = (_snapshot?.Devices ?? [])
            .Where(d => d.Site == site.Key)
            .Select(d => new DeviceItemViewModel(d, _localizer))
            .ToList();
        var events = _eventLines
            .Where(l => l.Event.Site == site.Key)
            .OrderByDescending(l => l.Event.At)
            .ThenByDescending(l => l.Event.Id)
            .Take(20)
            .ToList();
        SiteDetail = new SiteDetailViewModel(site, devices, events, _localizer);
        CenterTab = CenterTab.Site;
    }

    private void SetLoadError(string? key)
    {
        _loadErrorKey = key;
        OnPropertyChanged(nameof(HasLoadError));
        OnPropertyChanged(nameof(LoadErrorText));
    }

    private void OnLocalizerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Sites.RefreshTexts();
        Queue.RefreshTexts();
        foreach (var line in _eventLines)
        {
            line.RefreshTexts();
        }

        Incident?.RefreshTexts();
        SiteDetail?.RefreshTexts();
        OnPropertyChanged(nameof(NewAlarmText));
        OnPropertyChanged(nameof(LoadErrorText));
    }
}
