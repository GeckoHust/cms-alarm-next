using System.Collections.ObjectModel;
using System.Drawing;
using System.Globalization;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CmsAlarmNext.MapView;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>Ảnh nền của bản đồ đang mở.</summary>
public enum MapImageStatus
{
    /// <summary>Bản đồ không có ảnh nền.</summary>
    None,
    Loading,
    Ready,

    /// <summary>Tải hết số lần thử, ảnh không còn, hoặc không giải mã được — có nút "Thử lại".</summary>
    Failed,
}

/// <summary>
/// Tab Bản đồ của màn trực ban (TB-10): cây bản đồ, bản đồ đang mở, cảnh để vẽ, tự chuyển khi báo động (quy tắc <see cref="MapJumpRule"/>, chọn bản đồ sâu nhất),
/// tải ảnh nền có thử lại. Trạng thái sống hỏi lại mỗi <see cref="RefreshInterval"/> tới khi có luồng realtime (TB-05). Chỉ dùng trên luồng giao diện.
/// </summary>
public sealed partial class OperatorMapViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    /// <summary>Chờ trước mỗi lần tải lại ảnh nền (sau lần đầu lỗi); hết danh sách thì báo lỗi.</summary>
    public static readonly IReadOnlyList<TimeSpan> ImageRetryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    private const int ImageCacheSize = 8;

    private readonly IMapApi _api;
    private readonly IPreferences _preferences;
    private readonly ILocalizer _localizer;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly IPlaceSearch? _placeSearch;
    private readonly IOfflineMapDialog? _offlineDialog;
    private readonly IMapTileCache? _tileCache;
    private readonly IMapServerProbe? _probe;
    private readonly IConfirmDialog? _confirm;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<Guid, MapNodeViewModel> _nodes = [];
    private readonly Dictionary<Guid, byte[]> _images = [];
    private readonly LinkedList<Guid> _imageOrder = new();
    private readonly Dictionary<Guid, byte[]> _icons = [];
    private readonly HashSet<Guid> _iconsTried = [];
    private CancellationTokenSource? _imageLoad;
    private MapCatalogTree _tree = MapCatalogTree.Empty;
    private long? _catalogVersion;
    private MapLiveDto? _live;
    private DateTimeOffset? _liveAt;
    private IReadOnlyList<MapAlarmDto> _alarms = [];
    private bool _alarmsSeen;
    private MapObjectRef? _showing;
    private Guid? _showingMap;
    private SizeF _decodedSize;
    private bool _refreshing;
    private bool _started;
    private bool _disposed;
    private string? _errorKey;
    private string? _imageErrorKey;
    private (string Text, Guid MapId, int Index)? _lastFind;

    /// <param name="placeSearch">Tìm địa điểm (Nominatim) khi không có mục khớp; null = chỉ tìm mục.</param>
    /// <param name="offlineDialog">Hộp "Bản đồ Offline"; null = không có nút cờ lê.</param>
    public OperatorMapViewModel(
        IMapApi api,
        IPreferences preferences,
        ILocalizer localizer,
        TimeProvider time,
        ILogger<OperatorMapViewModel> logger,
        IPlaceSearch? placeSearch = null,
        IOfflineMapDialog? offlineDialog = null,
        IMapTileCache? tileCache = null,
        IMapServerProbe? probe = null,
        IConfirmDialog? confirm = null)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _api = api;
        _preferences = preferences;
        _localizer = localizer;
        _time = time;
        _logger = logger;
        _placeSearch = placeSearch;
        _offlineDialog = offlineDialog;
        _tileCache = tileCache;
        _probe = probe;
        _confirm = confirm;
        BasemapOptions = [.. MapBasemaps.All.Select(k => new SettingsOption<string>(k, BasemapKey(k)))];
        RefreshBasemapNames();
        _localizer.PropertyChanged += OnLocalizerChanged;
        _preferences.Changed += OnPreferencesChanged;
    }

    /// <summary>Có báo động mới và đã tự chuyển bản đồ (màn trực ban gắn dấu khi đang xem tab khác).</summary>
    public event EventHandler? AutoJumped;

    /// <summary>Yêu cầu đưa một mục vào giữa khung (sau khi nhảy). Mục chưa vẽ được (ảnh đang tải) thì view giữ lại và làm khi xong.</summary>
    public event EventHandler<SceneKey>? CenterRequested;

    /// <summary>Đã lưu khung mặc định mới cho bản đồ GIS đang mở (VMC-3): view coi khung đang xem là "khung mặc định".</summary>
    public event EventHandler<MapGeoViewDto>? GeoViewSaved;

    /// <summary>Tìm được địa điểm (Nominatim): bay tới đó trên bản đồ GIS đang mở (VMC-2).</summary>
    public event EventHandler<GeoPlace>? PlaceRequested;

    public ObservableCollection<MapNodeViewModel> Nodes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMap), nameof(IsGeo), nameof(IsFloor), nameof(PathText), nameof(CanGoUp), nameof(Breadcrumb))]
    public partial MapDto? Current { get; private set; }

    partial void OnCurrentChanged(MapDto? value) => OnBasemapChanged();

    public bool HasMap => Current is not null;

    /// <summary>Bản đồ GIS: nền ô từ Map Server (GIS-05), khung nhìn mặc định ở <see cref="MapDto.Geo"/>.</summary>
    public bool IsGeo => Current?.Kind == MapKind.Geo;

    public bool IsFloor => Current?.Kind == MapKind.Floor;

    public string PathText => Current is { } map ? string.Join(" › ", _tree.Path(map.Id).Select(m => m.Name)) : string.Empty;

    public bool CanGoUp => Current is { } map && _tree.Path(map.Id).Count > 1;

    /// <summary>Đường dẫn từ gốc tới bản đồ đang xem — mỗi bản đồ cha bấm được (VMC-1, như VMSPro).</summary>
    public IReadOnlyList<MapCrumb> Breadcrumb => Current is { } map && _tree.Path(map.Id) is { } path
        ? [.. path.Select((m, i) => new MapCrumb(m.Id, m.Name, i == path.Count - 1))]
        : [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnplacedChildren), nameof(HasUnplacedChildren), nameof(CameraCount), nameof(HasCameras), nameof(CameraText))]
    public partial MapScene Scene { get; private set; } = MapScene.Empty;

    /// <summary>Bản đồ con của bản đồ đang xem chưa được đặt lên nó (không có mục liên kết) — vẫn mở được từ ô góc dưới (VMC-1).</summary>
    public IReadOnlyList<MapDto> UnplacedChildren
    {
        get
        {
            if (Current is not { } map)
            {
                return [];
            }

            var placed = Scene.Items.Where(i => i.Key.Kind == SceneItemKind.Link).Select(i => i.Key.Id).ToHashSet();
            return [.. _tree.Children(map.Id).Where(c => !placed.Contains(c.Id))];
        }
    }

    public bool HasUnplacedChildren => UnplacedChildren.Count > 0;

    /// <summary>Số camera trên bản đồ đang xem (huy hiệu cột nút).</summary>
    public int CameraCount => Scene.Items.Count(i => i.Key.Kind == SceneItemKind.Camera);

    public bool HasCameras => CameraCount > 0;

    public string CameraText => DisplayFormat.Format(_localizer, "Map_CameraCount", CameraCount);

    /// <summary>Kết quả Ctrl + kéo chọn vùng (VMC-1); rỗng = ẩn ô kết quả.</summary>
    public ObservableCollection<MapItemRow> SelectedItems { get; } = [];

    public bool HasSelection => SelectedItems.Count > 0;

    public string SelectionTitle => DisplayFormat.Format(_localizer, "Map_SelectionTitle", SelectedItems.Count);

    /// <summary>Mặt bằng: kéo giãn ảnh đầy khung thay vì vừa khung giữ tỉ lệ (nhớ theo máy).</summary>
    public bool FloorStretch
    {
        get => _preferences.Current.MapFloorStretch;
        set
        {
            if (value != FloorStretch)
            {
                _preferences.Update(p => p with { MapFloorStretch = value });
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Nguồn nền GIS Server trả (địa chỉ Map Server); null = Server chưa cấu hình Map Server.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TileBaseUrl))]
    public partial MapGeoSettingsDto? GeoSettings { get; private set; }

    partial void OnGeoSettingsChanged(MapGeoSettingsDto? value) => OnBasemapChanged();

    /// <summary>Các nền chọn được (Google ×4, OSM, Map Server — như VMSPro), tên theo ngôn ngữ hiện tại.</summary>
    public IReadOnlyList<SettingsOption<string>> BasemapOptions { get; }

    /// <summary>
    /// Nền đang chọn cho bản đồ GIS đang xem (VMC-2): chọn của máy này → nền của bản đồ (Server) → Google. Đặt ⇒ lưu theo máy cho bản đồ này;
    /// đặt đúng nền của bản đồ ⇒ bỏ ghi đè. Client chưa ghi được bản đồ (VMC-3).
    /// </summary>
    public string BasemapChoice
    {
        get => Current is { Kind: MapKind.Geo } map
            ? MapBasemaps.Normalize(_preferences.Current.MapBasemaps?.GetValueOrDefault(map.Id) ?? map.Geo?.Basemap)
            : MapBasemaps.GoogleMap;
        set
        {
            if (Current is not { Kind: MapKind.Geo } map || value is null || !MapBasemaps.All.Contains(value) || value == BasemapChoice)
            {
                return;
            }

            var own = MapBasemaps.Normalize(map.Geo?.Basemap);
            _preferences.Update(p =>
            {
                var next = new Dictionary<Guid, string>(p.MapBasemaps ?? new Dictionary<Guid, string>());
                if (value == own)
                {
                    next.Remove(map.Id);
                }
                else
                {
                    next[map.Id] = value;
                }

                return p with { MapBasemaps = next.Count == 0 ? null : next };
            });
            OnBasemapChanged();
        }
    }

    /// <summary>Nền vẽ thật: Map Server mà máy / Server chưa có địa chỉ ⇒ Google (như VMSPro — không để nền trắng).</summary>
    public string Basemap => BasemapChoice == MapBasemaps.MapServer && TileBaseUrl is null ? MapBasemaps.GoogleMap : BasemapChoice;

    /// <summary>Đã chọn Map Server nhưng chưa có địa chỉ — đang vẽ Google (dải báo).</summary>
    public bool IsMapServerFallback => IsGeo && BasemapChoice == MapBasemaps.MapServer && Basemap != MapBasemaps.MapServer;

    /// <summary>Tên nền đang vẽ (dải báo nền lỗi).</summary>
    public string BasemapName => _localizer[BasemapKey(Basemap)];

    /// <summary>Ô chọn nền đang hiện (nút bánh răng — như VMSPro; không nhớ).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBasemapPickerVisible), nameof(CanConfigureMapServer))]
    public partial bool ShowBasemapPicker { get; set; }

    public bool IsBasemapPickerVisible => IsGeo && ShowBasemapPicker;

    /// <summary>Nút cờ lê: đang chọn Map Server và ô chọn nền đang hiện (như VMSPro).</summary>
    public bool CanConfigureMapServer => IsBasemapPickerVisible && BasemapChoice == MapBasemaps.MapServer && _offlineDialog is not null;

    /// <summary>Chỉ dùng nền đã lưu trong bộ đệm (mất mạng). Chỉ với nền Internet; về Map Server thì tự tắt.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPrefetch))]
    public partial bool IsOffline { get; set; }

    partial void OnIsOfflineChanged(bool value)
    {
        if (value && !CanGoOffline)
        {
            IsOffline = false;
        }
    }

    /// <summary>Nút offline: nền Internet (Google / OSM) trên bản đồ GIS.</summary>
    public bool CanGoOffline => IsGeo && Basemap != MapBasemaps.MapServer;

    /// <summary>Nút tải trước: chỉ nền Google (OSM cấm tải hàng loạt — Q8), không đang offline / đang tải.</summary>
    public bool CanPrefetch => IsGeo && MapBasemaps.IsGoogle(Basemap) && !IsOffline && !IsPrefetching;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPrefetch))]
    public partial bool IsPrefetching { get; private set; }

    /// <summary>
    /// Nút ghim "Lưu khung đang xem làm mặc định" hiện (VMC-3): bản đồ GIS, nguồn cho phép (quyền sửa bản đồ — Q2, không rõ ⇒ ẩn), có hộp xác nhận.
    /// </summary>
    public bool CanSaveGeoView => IsGeo && _api.CanSaveGeoView && _confirm is not null;

    /// <summary>Đang lưu khung — nút ghim khoá (không gửi hai lần).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSaveGeoViewEnabled))]
    public partial bool IsSavingGeoView { get; private set; }

    public bool IsSaveGeoViewEnabled => !IsSavingGeoView;

    /// <summary>Địa chỉ Map Server dùng thật (kế hoạch GIS 4.5): ghi đè của máy này → địa chỉ Server trả; null = không tải nền.</summary>
    public string? TileBaseUrl => _preferences.Current.MapServerUrl ?? GeoSettings?.TileBaseUrl;

    /// <summary>Nền GIS sáng (<c>vms-bright</c>) theo tuỳ chọn máy; mặc định tối.</summary>
    public bool BrightTiles => _preferences.Current.MapBrightTiles;

    /// <summary>Chữ trong ô tìm mục (Enter ⇒ <see cref="FindCommand"/>).</summary>
    [ObservableProperty]
    public partial string FindText { get; set; } = string.Empty;

    /// <summary>Thông báo ngắn sau một thao tác (vd site chưa có mặt bằng); xoá khi mở bản đồ khác.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; private set; }

    public bool HasNotice => Notice is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImageLoading), nameof(HasImageError), nameof(ImageErrorText))]
    public partial MapImageStatus ImageStatus { get; private set; }

    /// <summary>Tệp ảnh nền của bản đồ đang mở (view tự giải mã); null khi chưa có.</summary>
    [ObservableProperty]
    public partial byte[]? ImageData { get; private set; }

    public bool IsImageLoading => ImageStatus == MapImageStatus.Loading;

    public bool HasImageError => ImageStatus == MapImageStatus.Failed;

    public string? ImageErrorText => HasImageError && _imageErrorKey is not null ? _localizer[_imageErrorKey] : null;

    /// <summary>Ảnh icon tự thêm theo khoá bộ vẽ (<c>custom:&lt;id N&gt;</c>).</summary>
    [ObservableProperty]
    public partial IReadOnlyDictionary<string, byte[]> CustomIcons { get; private set; } = new Dictionary<string, byte[]>();

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>Chưa nạp được danh mục: phủ cả vùng bản đồ.</summary>
    public bool HasLoadError => _errorKey is not null && _catalogVersion is null;

    /// <summary>Đã có bản đồ nhưng trạng thái không cập nhật được: dải cảnh báo, vẫn hiện trạng thái cũ (không giả vờ đang sống).</summary>
    public bool IsLiveStale => _errorKey is not null && _catalogVersion is not null;

    public string? ErrorText => _errorKey is null
        ? null
        : IsLiveStale && _liveAt is { } at
            ? DisplayFormat.Format(_localizer, "Map_Error_Stale", DisplayFormat.Time(at))
            : _localizer[_errorKey];

    public bool IsEmpty => _catalogVersion is not null && _tree.Count == 0;

    public bool AutoJump
    {
        get => _preferences.Current.MapAutoJump;
        set
        {
            if (value != AutoJump)
            {
                _preferences.Update(p => p with { MapAutoJump = value });
                OnPropertyChanged();
            }
        }
    }

    public bool ShowLabels
    {
        get => _preferences.Current.MapShowLabels;
        set
        {
            if (value != ShowLabels)
            {
                _preferences.Update(p => p with { MapShowLabels = value });
                OnPropertyChanged();
            }
        }
    }

    public bool CanTestAlarm => _api.CanTestAlarm;

    public int AlarmCount => _alarms.Count;

    public bool HasAlarms => AlarmCount > 0;

    public string AlarmText => DisplayFormat.Format(_localizer, "Map_AlarmCount", AlarmCount);

    /// <summary>Đầu vào vừa nhảy tới khi người dùng chưa chuyển bản đồ; null = không có.</summary>
    public MapObjectRef? ShowingAlarm => _showingMap is { } map && map == Current?.Id ? _showing : null;

    /// <summary>Bắt đầu nạp và hỏi lại định kỳ (một lần; dừng khi <see cref="Dispose"/>).</summary>
    public void Start()
    {
        if (_started || _disposed)
        {
            return;
        }

        _started = true;
        _ = RunAsync(_lifetime.Token);
    }

    /// <summary>
    /// Một lượt: danh mục (lần đầu hoặc khi Server báo phiên bản khác) + trạng thái sống. Lượt trước chưa xong thì bỏ lượt (không chồng lệnh).
    /// Không ném lỗi (trừ huỷ): lỗi hiện trên tab, giữ dữ liệu cũ.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        IsLoading = _catalogVersion is null;
        try
        {
            var catalog = _catalogVersion is null ? await _api.GetCatalogAsync(cancellationToken) : null;
            var live = await _api.GetLiveAsync(cancellationToken);
            if (catalog is null && live.CatalogVersion != _catalogVersion)
            {
                catalog = await _api.GetCatalogAsync(cancellationToken);
            }

            if (catalog is not null)
            {
                ApplyCatalog(catalog);
            }

            ApplyLive(live);
            SetError(null, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ServerNotSupportedException ex)
        {
            SetError("Map_Error_NotSupported", ex);
        }
        catch (Exception ex)
        {
            SetError(_catalogVersion is null ? "Map_Error_Load" : "Map_Error_Stale", ex);
        }
        finally
        {
            _refreshing = false;
            IsLoading = false;
        }
    }

    /// <summary>Mở bản đồ do người dùng chọn (ghi nhớ làm bản đồ mở gần nhất).</summary>
    public void Open(Guid mapId) => Open(mapId, remember: true);

    /// <summary>Bấm đúp một mục: liên kết ⇒ mở bản đồ con; Site ⇒ mở mặt bằng gốc của site (chưa có thì báo).</summary>
    public void OpenItem(SceneKey key)
    {
        if (key.Kind == SceneItemKind.Link && _tree.Find(key.Id) is not null)
        {
            Open(key.Id, remember: true);
        }
        else if (key.Kind == SceneItemKind.Site)
        {
            if (_tree.SiteRootMap(key.Id) is { } root)
            {
                Open(root.Id, remember: true);
            }
            else
            {
                var name = Scene.Items.FirstOrDefault(i => i.Key == key)?.Label.Text ?? string.Empty;
                Notice = DisplayFormat.Format(_localizer, "Map_SiteNoFloor", name);
            }
        }
    }

    /// <summary>
    /// Tìm mục trên bản đồ đang xem (GIS-05b, như Server UI): mục đầu tiên có tên chứa chữ gõ (không phân biệt hoa thường / dấu) ⇒ đưa vào giữa;
    /// tìm lại cùng chữ trên cùng bản đồ ⇒ mục khớp tiếp theo. false = không có mục nào khớp (kèm thông báo).
    /// </summary>
    public bool FindItem(string? text)
    {
        var search = text?.Trim() ?? string.Empty;
        if (search.Length == 0 || Current is not { } map)
        {
            return false;
        }

        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        var matches = Scene.Items
            .Where(i => i.Label.Text is { Length: > 0 } name && compare.IndexOf(name, search, options) >= 0)
            .Select(i => i.Key)
            .ToList();
        if (matches.Count == 0)
        {
            _lastFind = null;
            Notice = DisplayFormat.Format(_localizer, "Map_FindNone", search);
            return false;
        }

        var index = _lastFind is { } last && last.Text == search && last.MapId == map.Id ? (last.Index + 1) % matches.Count : 0;
        _lastFind = (search, map.Id, index);
        Notice = null;
        CenterRequested?.Invoke(this, matches[index]);
        return true;
    }

    /// <summary>Ô tìm (Enter): mục trên bản đồ trước; bản đồ GIS không có mục khớp ⇒ tìm địa điểm (Nominatim, Q4) rồi bay tới.</summary>
    [RelayCommand]
    private async Task FindAsync()
    {
        var text = FindText?.Trim() ?? string.Empty;
        if (FindItem(text) || !IsGeo || _placeSearch is null || text.Length == 0 || Current is not { } map)
        {
            return;
        }

        Notice = DisplayFormat.Format(_localizer, "Map_PlaceSearching", text);
        string notice;
        try
        {
            var place = await _placeSearch.SearchAsync(text, _lifetime.Token);
            if (Current?.Id != map.Id)
            {
                return;   // đã đổi bản đồ trong lúc tìm
            }

            if (place is not null)
            {
                Notice = null;
                PlaceRequested?.Invoke(this, place);
                return;
            }

            notice = DisplayFormat.Format(_localizer, "Map_PlaceNone", text);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            return;   // đóng màn
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException)
        {
            _logger.LogWarning(ex, "Không tìm được địa điểm trên bản đồ {MapId}", map.Id);
            notice = DisplayFormat.Format(_localizer, "Map_PlaceFailed", ex.Message);
        }

        if (Current?.Id == map.Id)
        {
            Notice = notice;
        }
    }

    [RelayCommand]
    private void ToggleBasemapPicker() => ShowBasemapPicker = !ShowBasemapPicker;

    [RelayCommand]
    private void ToggleOffline() => IsOffline = !IsOffline;

    /// <summary>Nút cờ lê: hộp "Bản đồ Offline" (địa chỉ, kiểu, bộ đệm) — lưu ⇒ tuỳ chọn máy đổi, nền áp ngay.</summary>
    [RelayCommand]
    private void ConfigureMapServer()
    {
        if (_offlineDialog is null)
        {
            return;
        }

        using var dialog = new OfflineMapViewModel(_localizer, _preferences, _tileCache, _probe);
        _offlineDialog.Show(dialog);
    }

    /// <summary>
    /// Lưu khung đang xem (view đưa tâm + zoom) làm khung mặc định của bản đồ GIS đang mở cho mọi máy trạm (VMC-3): hỏi xác nhận (C1) ⇒ ghi kèm revision ⇒
    /// nạp lại danh mục. Bản đồ vừa bị sửa nơi khác ⇒ nạp lại và báo, không ghi đè. true = đã lưu.
    /// </summary>
    public async Task<bool> SaveGeoViewAsync(double latitude, double longitude, double zoom)
    {
        if (!CanSaveGeoView || IsSavingGeoView || Current is not { Kind: MapKind.Geo, Geo: { } home } map || _confirm is null)
        {
            return false;
        }

        var keep = Math.Clamp(zoom, MapGeoViewDto.MinZoom, home.MaxZoom);
        if (!_confirm.Confirm(_localizer["Map_SaveViewTitle"], DisplayFormat.Format(_localizer, "Map_SaveViewConfirm", map.Name)))
        {
            return false;
        }

        IsSavingGeoView = true;
        string notice;
        MapGeoViewDto? saved = null;
        try
        {
            saved = (await _api.SaveGeoViewAsync(map.Id, map.Revision, latitude, longitude, keep, _lifetime.Token)).Geo;
            notice = _localizer["Map_SaveViewDone"];
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            return false;   // đóng màn
        }
        catch (MapConflictException)
        {
            notice = _localizer["Map_SaveViewConflict"];
        }
        catch (MapResourceNotFoundException)
        {
            notice = _localizer["Map_SaveViewGone"];
        }
        catch (Exception ex) when (ex is ServerNotSupportedException or HttpRequestException or TimeoutException or IOException or ArgumentException)
        {
            _logger.LogWarning(ex, "Không lưu được khung mặc định của bản đồ {MapId}", map.Id);
            notice = DisplayFormat.Format(_localizer, "Map_SaveViewFailed", ex.Message);
        }
        finally
        {
            IsSavingGeoView = false;
        }

        // Đã lưu / xung đột / bản đồ mất: nạp lại danh mục để có revision và khung mới (lỗi nạp thì vòng làm mới sau lo)
        await ReloadCatalogAsync();
        if (Current?.Id == map.Id || saved is null)
        {
            Notice = notice;
        }

        if (saved is not null && Current?.Id == map.Id)
        {
            GeoViewSaved?.Invoke(this, saved);
        }

        return saved is not null;
    }

    /// <summary>View bắt đầu tải trước (nút bị khoá tới khi xong).</summary>
    public void BeginPrefetch(int tiles)
    {
        IsPrefetching = true;
        Notice = DisplayFormat.Format(_localizer, "Map_PrefetchRunning", tiles);
    }

    /// <summary>Kết quả tải trước vùng đang xem (view tải ô vào bộ đệm GMap).</summary>
    public void ReportPrefetch(MapPrefetchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        IsPrefetching = false;
        Notice = result switch
        {
            { Error: { } error } => DisplayFormat.Format(_localizer, "Map_PrefetchFailed", error),
            { TooMany: true } => DisplayFormat.Format(_localizer, "Map_PrefetchTooMany", result.Tiles, MapPrefetchResult.MaxTiles),
            _ => DisplayFormat.Format(_localizer, "Map_PrefetchDone", result.Tiles - result.Failed, result.Failed),
        };
    }

    /// <summary>Ctrl + kéo chọn vùng xong: liệt kê mục trong vùng (theo thứ tự tên). Vùng trống ⇒ báo, không mở ô.</summary>
    public void ShowSelection(IEnumerable<SceneKey> keys)
    {
        var wanted = keys.ToHashSet();
        var rows = Scene.Items
            .Where(i => wanted.Contains(i.Key))
            .Select(i => new MapItemRow(i.Key, i.Label.Text))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        SelectedItems.Clear();
        foreach (var row in rows)
        {
            SelectedItems.Add(row);
        }

        Notice = rows.Count == 0 ? _localizer["Map_SelectionNone"] : null;
        OnSelectionChanged();
    }

    /// <summary>Bấm một dòng kết quả chọn vùng: bay tới mục đó.</summary>
    [RelayCommand]
    private void GoToItem(MapItemRow? row)
    {
        if (row is not null)
        {
            CenterRequested?.Invoke(this, row.Key);
        }
    }

    [RelayCommand]
    private void CloseSelection()
    {
        if (SelectedItems.Count > 0)
        {
            SelectedItems.Clear();
            OnSelectionChanged();
        }
    }

    /// <summary>Bấm một bản đồ trên đường dẫn / ô bản đồ con chưa đặt.</summary>
    [RelayCommand]
    private void OpenMap(Guid mapId) => Open(mapId, remember: true);

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionTitle));
    }

    [RelayCommand]
    private void GoUp()
    {
        if (Current is { } map && _tree.Path(map.Id) is { Count: > 1 } path)
        {
            Open(path[^2].Id, remember: true);
        }
    }

    /// <summary>Tới báo động ưu tiên cao nhất (người dùng bấm số báo động).</summary>
    [RelayCommand]
    private void ShowTopAlarm()
    {
        foreach (var alarm in _alarms.OrderByDescending(a => a.Priority).ThenByDescending(a => a.At))
        {
            if (AlarmMap(alarm.Input) is { } map)
            {
                GoToAlarm(alarm.Input, map.Id, remember: true);
                return;
            }
        }
    }

    [RelayCommand]
    private void RetryImage()
    {
        if (Current is { ImageId: not null } map && ImageStatus == MapImageStatus.Failed)
        {
            LoadImage(map, force: true);
        }
    }

    /// <summary>"Thử báo động" (chỉ nguồn cho phép — dữ liệu mẫu), rồi hỏi lại ngay để thấy kết quả.</summary>
    public async Task TestAlarmAsync(SceneKey key)
    {
        if (!CanTestAlarm || key.Kind != SceneItemKind.Input || _disposed)
        {
            return;
        }

        try
        {
            await _api.TestAlarmAsync(ClientSceneBuilder.ToRef(key), _lifetime.Token);
            await RefreshAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Đã đóng màn
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Thử báo động không được cho đầu vào {Device}/{Index}", key.Id, key.Index);
        }
    }

    /// <summary>View giải mã xong ảnh nền: dùng kích thước thật (đã xoay EXIF) nếu khác số Server báo.</summary>
    public void ReportImageDecoded(Guid mapId, int width, int height)
    {
        if (Current?.Id == mapId && width > 0 && height > 0 && _decodedSize != new SizeF(width, height))
        {
            _decodedSize = new SizeF(width, height);
            RebuildScene();
        }
    }

    /// <summary>View không giải mã được ảnh nền: dữ liệu hỏng, không tự thử lại (người dùng vẫn bấm "Thử lại" được).</summary>
    public void ReportImageInvalid(Guid mapId, Exception error)
    {
        if (Current is not { ImageId: { } imageId } map || map.Id != mapId)
        {
            return;
        }

        _logger.LogWarning(error, "Ảnh nền {Image} của bản đồ {Map} không giải mã được", imageId, mapId);
        ForgetImage(imageId);
        ImageData = null;
        SetImageStatus(MapImageStatus.Failed, "Map_Image_Invalid");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _localizer.PropertyChanged -= OnLocalizerChanged;
        _preferences.Changed -= OnPreferencesChanged;
        _lifetime.Cancel();
        _imageLoad?.Cancel();
        _imageLoad?.Dispose();
        _lifetime.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await RefreshAsync(cancellationToken);
                await Task.Delay(RefreshInterval, _time, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Đóng màn / đăng xuất
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Vòng cập nhật bản đồ trực ban dừng bất thường");
        }
    }

    private async Task ReloadCatalogAsync()
    {
        try
        {
            var catalog = await _api.GetCatalogAsync(_lifetime.Token);
            ApplyCatalog(catalog);
            RebuildScene();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // đóng màn
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "Không nạp lại được danh mục bản đồ sau khi lưu khung");
        }
    }

    private void ApplyCatalog(MapCatalogDto catalog)
    {
        _catalogVersion = catalog.Version;
        _tree = new MapCatalogTree(catalog.Maps);
        GeoSettings = catalog.Geo;
        RebuildNodes();
        LoadMissingIcons(catalog);
        if (Current is { } current)
        {
            if (_tree.Find(current.Id) is { } fresh)
            {
                var imageChanged = fresh.ImageId != current.ImageId;
                Current = fresh;
                if (_nodes.TryGetValue(fresh.Id, out var node))
                {
                    node.Reveal();
                }

                if (imageChanged)
                {
                    LoadImage(fresh, force: false);
                }
            }
            else
            {
                // Bản đồ đang xem đã bị xoá: lượt này mở bản đồ khác (nếu còn)
                Current = null;
                _imageLoad?.Cancel();
                ImageData = null;
                SetImageStatus(MapImageStatus.None, null);
            }
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(PathText));
        OnPropertyChanged(nameof(CanGoUp));
        OnPropertyChanged(nameof(Breadcrumb));
        OnPropertyChanged(nameof(UnplacedChildren));
        OnPropertyChanged(nameof(HasUnplacedChildren));
    }

    private void ApplyLive(MapLiveDto live)
    {
        _live = live;
        _liveAt = _time.GetUtcNow();
        var abnormal = live.Summaries.GroupBy(s => s.MapId).ToDictionary(g => g.Key, g => g.Last().Abnormal);
        foreach (var node in _nodes.Values)
        {
            node.Abnormal = Math.Max(0, abnormal.GetValueOrDefault(node.Id));
        }

        if (Current is null && OpeningMap() is { } first)
        {
            Open(first.Id, remember: false);
        }

        UpdateAlarms(live.Alarms);
        RebuildScene();
    }

    // Bản đồ nhớ lần trước, không còn thì bản đồ đầu tiên trên cây
    private MapDto? OpeningMap() =>
        _preferences.Current.LastMapId is { } last && _tree.Find(last) is { } remembered ? remembered : _tree.First();

    /// <summary>
    /// Danh sách báo động có thể đã đổi: tự chuyển nếu được. Lần đọc đầu không chuyển (báo động có sẵn lúc mở chỉ hiện số);
    /// tắt "Tự chuyển" thì báo động mới vẫn tính là đã thấy — bật lại không bị kéo đi vì báo động cũ.
    /// </summary>
    private void UpdateAlarms(IReadOnlyList<MapAlarmDto> alarms)
    {
        if (_showingMap != Current?.Id)
        {
            (_showing, _showingMap) = (null, null);
        }

        var before = _alarms;
        _alarms = alarms;
        var target = _alarmsSeen ? MapJumpRule.Choose(before, _alarms, _showing, AutoJump) : null;
        _alarmsSeen = true;
        OnPropertyChanged(nameof(AlarmCount));
        OnPropertyChanged(nameof(HasAlarms));
        OnPropertyChanged(nameof(AlarmText));
        if (target is not null && AlarmMap(target.Input) is { } map)
        {
            // Tự chuyển không ghi "bản đồ mở gần nhất" — không phải người dùng chọn
            GoToAlarm(target.Input, map.Id, remember: false);
            AutoJumped?.Invoke(this, EventArgs.Empty);
        }
    }

    // Mặt bằng và GIS như nhau: bản đồ sâu nhất có đầu vào
    private MapDto? AlarmMap(MapObjectRef input) => _tree.FindDeepest(input);

    private void GoToAlarm(MapObjectRef input, Guid mapId, bool remember)
    {
        Open(mapId, remember);
        (_showing, _showingMap) = (input, mapId);
        OnPropertyChanged(nameof(ShowingAlarm));
        CenterRequested?.Invoke(this, ClientSceneBuilder.ToKey(input));
    }

    private void Open(Guid mapId, bool remember)
    {
        if (_tree.Find(mapId) is not { } map)
        {
            return;
        }

        if (Current?.Id != map.Id)
        {
            foreach (var node in _nodes.Values.Where(n => n.Id != map.Id))
            {
                node.Unselect();
            }

            _decodedSize = SizeF.Empty;
            Notice = null;
            CloseSelection();
            Current = map;
            if (_nodes.TryGetValue(map.Id, out var selected))
            {
                selected.Reveal();
            }

            LoadImage(map, force: false);
            RebuildScene();
            OnPropertyChanged(nameof(ShowingAlarm));
        }

        if (remember && _preferences.Current.LastMapId != map.Id)
        {
            _preferences.Update(p => p with { LastMapId = map.Id });
        }
    }

    private void RebuildScene() =>
        Scene = Current is { } map ? ClientSceneBuilder.Build(map, _live, map.Kind == MapKind.Floor ? _decodedSize : SizeF.Empty) : MapScene.Empty;

    private void RebuildNodes()
    {
        var expanded = _nodes.Values.Where(n => n.IsExpanded).Select(n => n.Id).ToHashSet();
        _nodes.Clear();
        Nodes.Clear();
        foreach (var root in _tree.Roots)
        {
            Nodes.Add(Node(root, null, expanded));
        }
    }

    private MapNodeViewModel Node(MapDto map, MapNodeViewModel? parent, HashSet<Guid> expanded)
    {
        var node = new MapNodeViewModel(map, parent, n => Open(n.Id, remember: true)) { IsExpanded = expanded.Contains(map.Id) || parent is null };
        _nodes[map.Id] = node;
        foreach (var child in _tree.Children(map.Id))
        {
            node.Children.Add(Node(child, node, expanded));
        }

        return node;
    }

    // ───────────── Ảnh nền

    private void LoadImage(MapDto map, bool force)
    {
        _imageLoad?.Cancel();
        _imageLoad?.Dispose();
        _imageLoad = null;
        if (map.Kind != MapKind.Floor || map.ImageId is not { } imageId)
        {
            ImageData = null;
            SetImageStatus(MapImageStatus.None, null);
            return;
        }

        if (!force && _images.TryGetValue(imageId, out var cached))
        {
            ImageData = cached;
            SetImageStatus(MapImageStatus.Ready, null);
            return;
        }

        ImageData = null;
        SetImageStatus(MapImageStatus.Loading, null);
        if (_disposed)
        {
            return;
        }

        _imageLoad = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _ = LoadImageAsync(map.Id, imageId, _imageLoad.Token);
    }

    private async Task LoadImageAsync(Guid mapId, Guid imageId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var data = await _api.GetImageAsync(imageId, cancellationToken);
                if (cancellationToken.IsCancellationRequested || Current?.Id != mapId)
                {
                    return;   // ảnh đến muộn của bản đồ đã rời
                }

                Remember(imageId, data);
                ImageData = data;
                SetImageStatus(MapImageStatus.Ready, null);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (MapResourceNotFoundException ex)
            {
                _logger.LogWarning(ex, "Ảnh nền {Image} của bản đồ {Map} không còn trên Server", imageId, mapId);
                SetImageStatusFor(mapId, "Map_Image_Missing");
                return;
            }
            catch (Exception ex)
            {
                if (attempt >= ImageRetryDelays.Count)
                {
                    _logger.LogWarning(ex, "Không tải được ảnh nền {Image} của bản đồ {Map} sau {Attempts} lần", imageId, mapId, attempt + 1);
                    SetImageStatusFor(mapId, "Map_Image_Failed");
                    return;
                }

                _logger.LogInformation(ex, "Tải ảnh nền {Image} lỗi lần {Attempt} — thử lại", imageId, attempt + 1);
            }

            try
            {
                await Task.Delay(ImageRetryDelays[attempt], _time, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void SetImageStatusFor(Guid mapId, string errorKey)
    {
        if (Current?.Id == mapId)
        {
            SetImageStatus(MapImageStatus.Failed, errorKey);
        }
    }

    private void SetImageStatus(MapImageStatus status, string? errorKey)
    {
        _imageErrorKey = errorKey;
        if (ImageStatus == status)
        {
            OnPropertyChanged(nameof(ImageErrorText));
        }

        ImageStatus = status;
    }

    private void Remember(Guid imageId, byte[] data)
    {
        ForgetImage(imageId);
        _images[imageId] = data;
        _imageOrder.AddLast(imageId);
        while (_imageOrder.Count > ImageCacheSize && _imageOrder.First is { } oldest)
        {
            _images.Remove(oldest.Value);
            _imageOrder.RemoveFirst();
        }
    }

    private void ForgetImage(Guid imageId)
    {
        if (_images.Remove(imageId))
        {
            _imageOrder.Remove(imageId);
        }
    }

    // ───────────── Icon tự thêm

    private void LoadMissingIcons(MapCatalogDto catalog)
    {
        var missing = catalog.Maps.SelectMany(m => m.Items)
            .Select(i => ClientSceneBuilder.CustomIconId(i.IconKey ?? string.Empty))
            .OfType<Guid>()
            .Where(_iconsTried.Add)
            .ToList();
        if (missing.Count > 0)
        {
            _ = LoadIconsAsync(missing, _lifetime.Token);
        }
    }

    private async Task LoadIconsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var added = false;
        foreach (var id in ids)
        {
            try
            {
                _icons[id] = await _api.GetIconAsync(id, cancellationToken);
                added = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Không có ảnh thì bộ vẽ dùng icon mặc định theo loại
                _logger.LogWarning(ex, "Không tải được icon tự thêm {Icon}", id);
            }
        }

        if (added)
        {
            CustomIcons = _icons.ToDictionary(i => IconShapes.CustomPrefix + i.Key.ToString("N", CultureInfo.InvariantCulture), i => i.Value);
        }
    }

    // ───────────── Lỗi, ngôn ngữ

    private void SetError(string? key, Exception? error)
    {
        if (key != _errorKey && error is not null)
        {
            // Chỉ ghi khi đổi tình trạng — hỏi lại 2 s không làm đầy log
            _logger.LogWarning(error, "Bản đồ trực ban: {Problem}", key);
        }
        else if (key is null && _errorKey is not null)
        {
            _logger.LogInformation("Bản đồ trực ban cập nhật lại được");
        }

        _errorKey = key;
        OnPropertyChanged(nameof(HasLoadError));
        OnPropertyChanged(nameof(IsLiveStale));
        OnPropertyChanged(nameof(ErrorText));
    }

    private void OnLocalizerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        RefreshBasemapNames();
        OnPropertyChanged(nameof(BasemapName));
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(ImageErrorText));
        OnPropertyChanged(nameof(AlarmText));
    }

    // Hộp Cài đặt lưu kiểu nền / địa chỉ Map Server (hoặc tab khác đổi tuỳ chọn): tab Bản đồ áp ngay
    private void OnPreferencesChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(TileBaseUrl));
        OnPropertyChanged(nameof(BrightTiles));
        OnPropertyChanged(nameof(AutoJump));
        OnPropertyChanged(nameof(ShowLabels));
        OnBasemapChanged();
    }

    // Bản đồ / tuỳ chọn máy / địa chỉ Map Server đổi ⇒ nền và các nút theo nền đổi; về Map Server thì thôi offline (VMSPro: nút offline ẩn, không để kẹt)
    private void OnBasemapChanged()
    {
        if (IsOffline && !CanGoOffline)
        {
            IsOffline = false;
        }

        OnPropertyChanged(nameof(BasemapChoice));
        OnPropertyChanged(nameof(Basemap));
        OnPropertyChanged(nameof(BasemapName));
        OnPropertyChanged(nameof(IsMapServerFallback));
        OnPropertyChanged(nameof(IsBasemapPickerVisible));
        OnPropertyChanged(nameof(CanConfigureMapServer));
        OnPropertyChanged(nameof(CanGoOffline));
        OnPropertyChanged(nameof(CanPrefetch));
        OnPropertyChanged(nameof(CanSaveGeoView));
    }

    // Khoá chữ tên nền: Map_Basemap_<mã> (resx có đủ 6 mã của MapBasemaps.All)
    private static string BasemapKey(string basemap) => $"Map_Basemap_{basemap}";

    private void RefreshBasemapNames()
    {
        foreach (var option in BasemapOptions)
        {
            option.Name = _localizer[option.NameKey];
        }
    }
}

/// <summary>Kết quả tải trước vùng đang xem (VMC-2).</summary>
/// <param name="Tiles">Số ô cần tải (quá <see cref="MaxTiles"/> ⇒ <see cref="TooMany"/>, không tải).</param>
/// <param name="Failed">Số ô tải lỗi.</param>
/// <param name="Error">Lỗi làm dừng cả lần tải; null = chạy hết.</param>
public sealed record MapPrefetchResult(int Tiles, int Failed = 0, bool TooMany = false, string? Error = null)
{
    /// <summary>Tối đa số ô một lần tải trước (tránh bị chặn vì tải hàng loạt).</summary>
    public const int MaxTiles = 3000;
}
