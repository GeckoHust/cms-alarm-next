using System.Collections.ObjectModel;
using CMSAlarmNext.Client.Presentation.Modules.Monitoring;
using CMSAlarmNext.Client.Presentation.Modules.Alarms;
using CMSAlarmNext.Client.Presentation.Modules.Notifications;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
using CMSAlarmNext.Client.Presentation.Navigation;
namespace CMSAlarmNext.Client.Presentation.Modules.Home;

public record ModuleItem(string Key, string Title, string Description, string Group, string Icon, bool Favorite, bool StartsGroup)
{
    public string FavoriteGlyph => Favorite ? "★" : "☆";
}
public record Destination(string Title, string Context, string Message);
public sealed class ClientViewModel : ObservableObject, IDisposable
{
    private readonly IMockBackend _backend;
    private readonly ICameraCatalog? _cameras;
    private readonly ICameraViewStore? _cameraViews;
    private readonly IPreferences _preferences;
    private readonly ITheme _theme;
    private readonly TimeProvider _clock;
    private readonly IClientLog? _log;
    private readonly IAlarmService? _alarms;
    private readonly IAlarmSimulator? _simulator;
    private readonly IMonitoringService? _monitoring;
    private readonly IArmService? _arm;
    private readonly IArmConfirmation? _confirmation;
    private readonly IMonitoringSimulator? _stationSimulator;
    private readonly SynchronizationContext? _ui;
    private AlarmPopupManager? _popup;
    private NotificationCenter? _center;
    private CancellationTokenSource? _login;
    private int _loginGeneration;
    private bool _disposed;
    private bool _rememberAccount = true;
    private DemoSession? _session;
    private bool _busy, _collapsed, _notifications, _muted, _dark = true;
    private string _account = "operator", _endpoint = "mock://local", _profile = "Operator", _errorKey = "", _search = "";
    private readonly HashSet<string> _favorites = [];
    private readonly List<string> _recent = [];
    public IText Text { get; }
    public WorkspaceManager Workspaces { get; } = new();
    public ObservableCollection<ModuleItem> Modules { get; } = [];
    public ObservableCollection<ModuleItem> Favorites { get; } = [];
    public ObservableCollection<ModuleItem> Recent { get; } = [];
    public ObservableCollection<Choice> Profiles { get; } = [];
    public DemoSession? Session { get => _session; private set { SetProperty(ref _session, value); OnPropertyChanged(nameof(IsLoggedIn)); OnPropertyChanged(nameof(DisplayName)); OnPropertyChanged(nameof(RoleLabel)); } }
    public bool IsLoggedIn => Session is not null;
    public string DisplayName => Session?.Account ?? "";
    public string RoleLabel => Text["Profile" + (Session?.Profile ?? Profile)];
    public string Account { get => _account; set => SetProperty(ref _account, value); }
    public bool RememberAccount { get => _rememberAccount; set => SetProperty(ref _rememberAccount, value); }
    public string Endpoint { get => _endpoint; set => SetProperty(ref _endpoint, value); }
    public string Profile { get => _profile; set { if (!string.IsNullOrEmpty(value)) SetProperty(ref _profile, value); } }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }
    public string Error => string.IsNullOrEmpty(_errorKey) ? "" : Text[_errorKey];
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) RebuildModules(); } }
    public bool Collapsed { get => _collapsed; set { if (SetProperty(ref _collapsed, value)) OnPropertyChanged(nameof(SidebarWidth)); } }
    public double SidebarWidth => IsCameraFullscreen ? 0 : Collapsed ? 56 : 230;
    public bool NotificationsOpen { get => _notifications; set { if (SetProperty(ref _notifications, value)) OnPropertyChanged(nameof(IsNotificationsVisible)); } }
    // Một trạng thái Tắt tiếng cho cả phiên: nút ở header và nút trên popup (V2-05 Q2); popup tự bật lại khi có vụ mới.
    public bool Muted { get => Popup?.Muted ?? _muted; set { if (Popup is { } popup) popup.Muted = value; else _muted = value; OnPropertyChanged(); } }
    public bool Dark { get => _dark; set { if (SetProperty(ref _dark, value)) _theme.SetDark(value); } }
    public string CurrentTitle => Workspaces.Selected is { } w ? Text[w.Module] : Text["NoPermission"];
    public bool IsCameraViewer => Workspaces.Selected?.Content is CameraViewModel;
    public bool IsNotificationsVisible => NotificationsOpen && !IsCameraFullscreen;
    public bool IsCameraFullscreen => Workspaces.Selected?.Content is CameraViewModel { IsFullscreen: true };
    // Bản V2 trước có hai module "Cameras" (danh mục) và "CameraViewer"; đã gộp còn "CameraViewer" — đổi khoá cũ trong cấu hình đã lưu.
    private static string MigrateModule(string module) => module == "Cameras" ? "CameraViewer" : module;
    public bool IsHome => Workspaces.Selected?.Module == "Home";
    public bool IsDashboard => Workspaces.Selected?.Content is DashboardViewModel;
    public bool IsDestination => Workspaces.Selected?.Content is Destination;
    public bool IsMonitoring => CurrentContent is MonitoringViewModel and not StationDetailViewModel;
    public bool IsStationDetail => CurrentContent is StationDetailViewModel;
    public bool IsAlarms => Workspaces.Selected?.Content is AlarmCenterViewModel;
    // Popup báo động của phiên (UI-08); null khi chưa đăng nhập hoặc không có dịch vụ vụ báo động.
    public AlarmPopupManager? Popup
    {
        get => _popup;
        private set
        {
            if (_popup is not null) _popup.PropertyChanged -= PopupChanged;
            if (SetProperty(ref _popup, value) && value is not null) value.PropertyChanged += PopupChanged;
            OnPropertyChanged(nameof(Muted));
        }
    }
    // Notification Center của phiên (UI-02); null khi chưa đăng nhập.
    public NotificationCenter? Notifications
    {
        get => _center;
        private set
        {
            if (_center is not null) _center.PropertyChanged -= CenterChanged;
            if (SetProperty(ref _center, value) && value is not null) value.PropertyChanged += CenterChanged;
            OnPropertyChanged(nameof(NotificationCount));
        }
    }
    public object? CurrentContent => Workspaces.Selected?.Content;
    public DashboardViewModel? Dashboard => Workspaces.Items.Select(w => w.Content).OfType<DashboardViewModel>().FirstOrDefault();
    // Badge ⚑ = số vụ chưa nhận của phiên (V2-05 Q1), không phụ thuộc tab Dashboard; chưa biết ⇒ "—".
    public string NotificationCount => Notifications?.Badge ?? "—";
    public string DataTimestamp => Dashboard?.Updated ?? "—";
    public IAsyncRelayCommand<string> OpenCommand { get; }
    public IRelayCommand<string> FavoriteCommand { get; }
    public IRelayCommand ToggleThemeCommand { get; }
    public IRelayCommand ToggleLanguageCommand { get; }
    public IRelayCommand LogoutCommand { get; }
    public IRelayCommand CancelLoginCommand { get; }
    public IRelayCommand<Workspace> CloseWorkspaceCommand { get; }
    public IRelayCommand CloseOthersCommand { get; }
    public IRelayCommand PinCommand { get; }
    public IRelayCommand MoveLeftCommand { get; }
    public IRelayCommand MoveRightCommand { get; }
    public IRelayCommand ToggleSidebarCommand { get; }
    public IRelayCommand ToggleNotificationsCommand { get; }
    public IRelayCommand ToggleMuteCommand { get; }
    public IRelayCommand ProbeCommand { get; }
    public string ProbeResult { get; private set; } = "";
    public ClientViewModel(IMockBackend backend, IPreferences preferences, IText text, ITheme theme, TimeProvider clock, IClientLog? log = null, ICameraCatalog? cameras = null, ICameraViewStore? cameraViews = null,
        IAlarmService? alarms = null, IAlarmSimulator? simulator = null, IMonitoringService? monitoring = null, IArmService? arm = null, IArmConfirmation? confirmation = null, IMonitoringSimulator? stationSimulator = null)
    {
        _backend = backend; _preferences = preferences; Text = text; _theme = theme; _clock = clock;
        _log = log; _cameras = cameras; _cameraViews = cameraViews; _alarms = alarms; _simulator = simulator;
        _monitoring = monitoring; _arm = arm; _confirmation = confirmation; _stationSimulator = stationSimulator;
        _ui = SynchronizationContext.Current; // sự kiện vụ có thể tới từ luồng khác — chuyển về luồng giao diện
        var remembered = preferences.Load("__login");
        Account = remembered.Account; Endpoint = remembered.Endpoint;
        Dark = remembered.Dark; Text.SetLanguage(remembered.Language);
        OpenCommand = new AsyncRelayCommand<string>(async key => { if (key is not null) await OpenAndLoadAsync(key); });
        FavoriteCommand = new RelayCommand<string>(key => { if (key is null) return; if (!_favorites.Add(key)) _favorites.Remove(key); RebuildModules(); });
        ToggleThemeCommand = new RelayCommand(() => Dark = !Dark);
        ToggleLanguageCommand = new RelayCommand(() => Text.SetLanguage(Text.Language == "vi" ? "en-US" : "vi"));
        LogoutCommand = new RelayCommand(Logout);
        CancelLoginCommand = new RelayCommand(() => { _login?.Cancel(); });
        CloseWorkspaceCommand = new RelayCommand<Workspace>(workspace => { Workspaces.Close(workspace); UpdateCurrent(); });
        CloseOthersCommand = new RelayCommand(() => { Workspaces.CloseOthers(); UpdateCurrent(); });
        PinCommand = new RelayCommand(() => { if (Workspaces.Selected is { } w) w.Pinned = !w.Pinned; });
        MoveLeftCommand = new RelayCommand(() => Workspaces.Move(-1));
        MoveRightCommand = new RelayCommand(() => Workspaces.Move(1));
        ToggleSidebarCommand = new RelayCommand(() => Collapsed = !Collapsed);
        ToggleNotificationsCommand = new RelayCommand(() => NotificationsOpen = !NotificationsOpen);
        ToggleMuteCommand = new RelayCommand(() => Muted = !Muted);
        ProbeCommand = new RelayCommand(() => { ProbeResult = Text["MockProbe"]; OnPropertyChanged(nameof(ProbeResult)); });
        Text.PropertyChanged += LanguageChanged;
        Workspaces.PropertyChanged += WorkspaceChanged;
        RebuildModules();
    }
    public async Task LoginAsync(string password)
    {
        if (Busy) return;
        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out _)) { SetError("InvalidEndpoint"); return; }
        _login?.Dispose(); var tokenSource = _login = new CancellationTokenSource(); var generation = ++_loginGeneration;
        Busy = true; SetError("");
        try
        {
            var session = await _backend.LoginAsync(Account, password, Profile, tokenSource.Token);
            if (tokenSource.IsCancellationRequested || generation != _loginGeneration) return;
            Session = session;
            Popup?.Dispose();
            Popup = _alarms is null ? null : new AlarmPopupManager(_alarms, session, Text, _clock, (m, c) => Open(m, c), _log, _ui);
            Notifications?.Dispose();
            Notifications = new NotificationCenter(_alarms, _monitoring, session, Text, _clock, (m, c) => Open(m, c) is not null, _log, _ui);
            _ = Notifications.RefreshAsync();
            _preferences.Save("__login", RememberAccount ? new(Dark, Text.Language, Account, Endpoint) : new());
            var pref = _preferences.Load("account:" + session.Account);
            Dark = pref.Dark; _theme.SetDark(Dark); Text.SetLanguage(pref.Language);
            _favorites.Clear(); foreach (var item in (pref.Favorites ?? []).Select(MigrateModule)) if (session.Capabilities.Contains(item)) _favorites.Add(item);
            _recent.Clear(); _recent.AddRange((pref.Recent ?? []).Select(MigrateModule).Where(session.Capabilities.Contains).Distinct().Take(8));
            RebuildModules();
            if (session.Capabilities.Contains("Home")) Open("Home");
            var restored = new HashSet<string>();
            foreach (var saved in (pref.Workspaces ?? []).Take(12))
            {
                var module = MigrateModule(saved.Module);
                if (!session.Capabilities.Contains(module) || !string.IsNullOrEmpty(saved.Context) || !restored.Add(module)) continue;
                var w = Open(module);
                if (w is null) continue;
                w.Pinned = saved.Pinned;
                if (w.Content is DashboardViewModel dash)
                {
                    dash.Scope = saved.Scope == "*" || saved.Scope == "none" || Guid.TryParse(saved.Scope, out var id) && session.AllowedSites.Contains(id) ? saved.Scope : "none";
                    dash.Hours = saved.Hours;
                }
            }
            var dashboard = Dashboard;
            if (dashboard is not null) await dashboard.RefreshAsync();
            UpdateCurrent();
        }
        catch (OperationCanceledException) when (tokenSource.IsCancellationRequested) { SetError("Cancelled"); }
        catch (DemoLoginException e) { SetError(e.ResourceKey); }
        catch (Exception e) { _log?.Error("Đăng nhập mô phỏng", e); if (generation == _loginGeneration) SetError("Error"); }
        finally { if (generation == _loginGeneration) Busy = false; }
    }
    public Workspace? Open(string module, string context = "")
    {
        if (Session is not { } session || !session.Capabilities.Contains(module)) return null;
        // Báo động mở kèm bộ lọc (Dashboard, popup): dùng chung một tab Báo động, áp bộ lọc vào đó.
        if (module == "Alarms" && context.Length > 0 && _alarms is not null)
        {
            var alarms = Open("Alarms");
            (alarms?.Content as AlarmCenterViewModel)?.ApplyContext(context);
            return alarms;
        }
        if (module == "CameraViewer" && context.StartsWith("camera=") && Guid.TryParse(context[7..], out var cameraId))
        {
            var camera = Open("CameraViewer"); (camera?.Content as CameraViewModel)?.ShowCamera(cameraId); return camera;
        }
        if (module == "Monitoring" && context.Length > 0)
        {
            if (!context.StartsWith("site=") || !Guid.TryParse(context[5..], out var siteId) || !session.AllowedSites.Contains(siteId)) return null;
            context = "site=" + siteId;
        }
        var w = Workspaces.Open(module, context, session.Capabilities, workspace =>
        {
            if (module == "Dashboard")
            {
                var vm = new DashboardViewModel(_backend, session, Text, _clock, (m, c) => Open(m, c), _log, _backend as IStatisticsService);
                vm.PropertyChanged += DashboardChanged;
                return vm;
            }
            if (module == "Alarms" && _alarms is not null)
            {
                var alarmVm = new AlarmCenterViewModel(_alarms, session, Text, _clock, (m, c) => Open(m, c), _log, _simulator, _ui);
                _ = alarmVm.RefreshAsync();
                return alarmVm;
            }
            if (module == "Monitoring" && _monitoring is not null)
            {
                MonitoringViewModel monitor = context.StartsWith("site=") && _arm is not null
                    ? new StationDetailViewModel(Guid.Parse(context[5..]), _monitoring, _arm, session, Text, (m, c) => Open(m, c), _confirmation, _alarms, _cameras, _stationSimulator, _log)
                    : new MonitoringViewModel(_monitoring, session, Text, (m, c) => Open(m, c), _alarms, _log);
                if (monitor is StationDetailViewModel detail)
                {
                    detail.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(detail.Name)) workspace.Caption = " · " + detail.Name; };
                    detail.ArmUnresolved += (_, correlation) => Notifications?.ReportArmUnknown(detail.SiteId, detail.Name, correlation);
                }
                _ = monitor.RefreshAsync();
                return monitor;
            }
            if (module == "CameraViewer")
            {
                var cameraVm = new CameraViewModel(_cameras, session, Text, _cameraViews, _log);
                cameraVm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CameraViewModel.IsFullscreen)) UpdateCurrent(); };
                return cameraVm;
            }
            return module == "Home" ? null : new Destination(Text[module], context, Text["NotImplemented"]);
        });
        _recent.Remove(module); _recent.Insert(0, module); if (_recent.Count > 8) _recent.RemoveAt(8);
        RebuildModules(); UpdateCurrent();
        return w;
    }
    public async Task OpenAndLoadAsync(string module)
    {
        var w = Open(module);
        if (w?.Content is DashboardViewModel vm) await vm.RefreshAsync();
        if (w?.Content is AlarmCenterViewModel alarms) await alarms.RefreshAsync();
        if (w?.Content is MonitoringViewModel monitor) await monitor.RefreshAsync();
    }
    private void DashboardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DashboardViewModel.Updated)) OnPropertyChanged(nameof(DataTimestamp));
    }
    private void WorkspaceChanged(object? sender, PropertyChangedEventArgs e) => UpdateCurrent();
    private void PopupChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(AlarmPopupManager.Muted)) OnPropertyChanged(nameof(Muted)); }
    private void CenterChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(NotificationCenter.Badge)) OnPropertyChanged(nameof(NotificationCount)); }
    private void UpdateCurrent()
    {
        OnPropertyChanged(nameof(IsCameraFullscreen)); OnPropertyChanged(nameof(IsNotificationsVisible)); OnPropertyChanged(nameof(IsCameraViewer)); OnPropertyChanged(nameof(SidebarWidth));  OnPropertyChanged(nameof(CurrentTitle)); OnPropertyChanged(nameof(IsHome)); OnPropertyChanged(nameof(IsDashboard));
        OnPropertyChanged(nameof(IsMonitoring)); OnPropertyChanged(nameof(IsStationDetail)); OnPropertyChanged(nameof(IsDestination)); OnPropertyChanged(nameof(IsAlarms)); OnPropertyChanged(nameof(CurrentContent)); OnPropertyChanged(nameof(Dashboard));
        OnPropertyChanged(nameof(NotificationCount));
        OnPropertyChanged(nameof(DataTimestamp));
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        RebuildModules();
        foreach (var w in Workspaces.Items)
            if (w.Content is Destination) w.Content = new Destination(Text[w.Module], w.Context, Text["NotImplemented"]);
        OnPropertyChanged(nameof(Error)); OnPropertyChanged(nameof(RoleLabel)); UpdateCurrent();
    }
    private void RebuildModules()
    {
        Profiles.Clear(); foreach (var key in new[] { "Operator", "Restricted", "NoAccess" }) Profiles.Add(new(key, Text["Profile" + key]));
        OnPropertyChanged(nameof(Profile));
        Modules.Clear(); Favorites.Clear(); Recent.Clear();
        if (Session is null) return;
        var icons = new[] { "⌂", "▦", "◉", "▷", "⚑", "⌖", "◇", "▤", "↔", "⚙", "≡", "▥", "♡", "♙", "☷" };
        var keys = new[] { "Home", "Dashboard", "Monitoring", "CameraViewer", "Alarms", "Maps", "Organizations", "Devices", "Inputs", "Automation", "Events", "Reports", "Health", "Users", "Settings" };
        var all = keys.Select((key, i) => new ModuleItem(key, Text[key], Text[key + "Description"],
            Text[i < 2 ? "WorkspaceGroup" : i < 6 ? "OperationsGroup" : i < 10 ? "ManagementGroup" : i < 12 ? "AnalyticsGroup" : "SystemGroup"], icons[i], _favorites.Contains(key), i is 0 or 2 or 6 or 10 or 12))
            .Where(m => Session.Capabilities.Contains(m.Key)).ToArray();
        foreach (var item in all.Where(m => string.IsNullOrWhiteSpace(Search) || m.Title.Contains(Search, StringComparison.CurrentCultureIgnoreCase))) Modules.Add(item);
        foreach (var item in all.Where(m => m.Favorite)) Favorites.Add(item);
        foreach (var key in _recent) if (all.FirstOrDefault(m => m.Key == key) is { } item) Recent.Add(item);
    }
    private void SetError(string key) { _errorKey = key; OnPropertyChanged(nameof(Error)); }
    public void SavePreferences()
    {
        if (Session is null) return;
        foreach (var w in Workspaces.Items)
            if (w.Content is DashboardViewModel vm) { w.Scope = vm.Scope; w.Hours = vm.Hours; }
        _preferences.Save("account:" + Session.Account, new(Dark, Text.Language, Account, Endpoint,
            Workspaces.Save(), _favorites.ToArray(), _recent.ToArray()));
    }
    public void Logout()
    {
        SavePreferences(); ++_loginGeneration; _login?.Cancel(); Busy = false;
        Popup?.Dispose(); Popup = null; Notifications?.Dispose(); Notifications = null;
        Workspaces.Clear(); Session = null; _favorites.Clear(); _recent.Clear(); Search = ""; NotificationsOpen = false;
        Muted = false; RebuildModules(); UpdateCurrent();
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SavePreferences(); ++_loginGeneration; _login?.Cancel(); _login?.Dispose();
        Popup?.Dispose(); Popup = null; Notifications?.Dispose(); Notifications = null;
        Workspaces.Dispose(); Text.PropertyChanged -= LanguageChanged; Workspaces.PropertyChanged -= WorkspaceChanged;
    }
}
