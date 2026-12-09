using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.MapView;
using GMap.NET;
using GMap.NET.CacheProviders;
using GMap.NET.MapProviders;
using GMap.NET.Projections;
using GMap.NET.WindowsPresentation;
using DPointF = System.Drawing.PointF;
using DRectangleF = System.Drawing.RectangleF;
using DSizeF = System.Drawing.SizeF;
using Viewport = CmsAlarmNext.MapView.Viewport;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>
/// Control xem bản đồ GIS của client WPF (GIS-05): lớp con <see cref="GMapControl"/> — GMap vẽ ô nền (Map Server, bộ đệm đĩa); mục vẽ đè bằng bộ vẽ dùng chung
/// (<see cref="MapPainter"/> qua <see cref="WpfMapCanvas"/>) trong <see cref="OnRender"/>. Chuột / phím do control tự xử lý (tắt kéo / lăn / chọn vùng của GMap):
/// kéo trái = dời, lăn / ± = nửa mức zoom quanh con trỏ (như VMSPro, VMC-1), nhảy tới mục = bay mượt + vòng đỏ, Ctrl + kéo = chọn vùng,
/// tâm giữ trong vùng Việt Nam nới theo tâm mặc định, gom cụm như Server UI (GIS-03).
/// <para>
/// Khung nhìn của bộ vẽ (<see cref="Viewport"/>) bám đúng điểm ảnh của GMap: GMap tải ô ở mức zoom nguyên phần dưới, làm tròn tâm về điểm ảnh nguyên ở mức đó
/// rồi phóng phần lẻ quanh giữa khung (<see cref="ScaleModes.ScaleUp"/>); bộ vẽ dùng cùng phép tính.
/// </para>
/// </summary>
internal sealed class GeoMapView : GMapControl
{
    internal const int BlinkMilliseconds = 500;
    internal const int MinZoomLevel = 2;
    internal const int DefaultMaxZoom = 18;
    internal const int MaxZoomLimit = 20;

    /// <summary>Một nấc lăn / một lần bấm ± (như VMSPro).</summary>
    internal const double ZoomStep = 0.5;

    /// <summary>Nhảy tới mục / báo động trên GIS phóng ít nhất tới mức này (như <c>FocusCamera</c> của VMSPro).</summary>
    internal const int AlarmZoom = 17;

    /// <summary>Tới địa điểm tìm được: phóng ít nhất tới mức này (như VMSPro).</summary>
    internal const int PlaceZoom = 14;

    /// <summary>"Vừa mọi mục" khi bản đồ chỉ có một mục.</summary>
    internal const int SingleItemZoom = 15;

    /// <summary>Đường kính vòng đỏ đánh dấu mục vừa nhảy tới (DIP).</summary>
    internal const double FocusRingSize = 46;

    internal const int FocusPulseCount = 3;

    /// <summary>Thời gian bay tới mục mặc định cho control mới (bộ test đặt 0 = nhảy thẳng).</summary>
    internal static TimeSpan DefaultFlyDuration { get; set; } = TimeSpan.FromMilliseconds(1200);

    internal static readonly TimeSpan FocusPulse = TimeSpan.FromMilliseconds(650);

    /// <summary>Nền đang lỗi: cứ chừng này tải lại ô hỏng một lần (Map Server bật lại thì nền tự về).</summary>
    internal static readonly TimeSpan TileRetryInterval = TimeSpan.FromSeconds(15);

    /// <summary>Khung mặc định khi bản đồ không có (Việt Nam).</summary>
    internal static readonly MapGeoViewDto Vietnam = new(16.0, 106.5, 6, DefaultMaxZoom);

    private const double DragThreshold = 4;
    private const int WheelNotch = 120;
    private const double KeyPanFraction = 0.1;
    private const int ClusterIconSize = 30;
    private const double SpreadSpacing = 36;
    private const double FitMargin = 40;

    // Vùng tâm được dời tới (kế hoạch GIS 4.3: 102–118°E, 6–24°N)
    private const double BoundsWest = 102;
    private const double BoundsEast = 118;
    private const double BoundsSouth = 6;
    private const double BoundsNorth = 24;

    private static readonly SolidColorBrush EmptyBrush = Frozen(new SolidColorBrush(Color.FromRgb(
        MapStyle.EmptyBackground.R, MapStyle.EmptyBackground.G, MapStyle.EmptyBackground.B)));

    private static readonly SolidColorBrush AttributionBack = Frozen(new SolidColorBrush(Color.FromArgb(170, 20, 24, 28)));
    private static readonly SolidColorBrush AttributionText = Frozen(new SolidColorBrush(Color.FromRgb(230, 232, 235)));
    private static readonly Lock InitGate = new();
    private static bool _initialized;

    private readonly WpfMapCache _cache = new();
    private readonly DispatcherTimer _blinkTimer;
    private readonly DispatcherTimer _retryTimer;
    private readonly TileHealth _health = new();
    private MapScene _scene = MapScene.Empty;
    private MapGeoViewDto _home = Vietnam;
    private Viewport _viewport;
    private Viewport _render;
    private MapLayout? _layout;
    private MapLayout? _baseLayout;
    private Dictionary<SceneKey, MapCluster> _clusterMarks = [];
    private HashSet<SceneKey>? _spread;
    private string _basemap = MapBasemaps.MapServer;
    private string _tileBaseUrl = string.Empty;
    private string _attribution = string.Empty;
    private bool _showLabels = true;
    private bool _blinkOn = true;
    private bool _hasBlink;
    private Point? _pressed;
    private Point _panFrom;
    private bool _panning;
    private SceneKey? _hover;
    private Fly? _fly;
    private SceneKey? _focus;
    private long _focusSince;
    private bool _animating;
    private GeoLocationState _location = GeoLocationState.Home;
    private readonly MapSelection _selection = new();

    public GeoMapView()
    {
        EnsureInitialized();
        CacheLocation = CacheFolder;
        // GMap chỉ vẽ ô: không kéo / lăn / chọn vùng / chạm của GMap (control tự xử lý, zoom nguyên)
        CanDragMap = false;
        MouseWheelZoomEnabled = false;
        DragButton = MouseButton.Left;
        MultiTouchEnabled = false;
        ShowTileGridLines = false;
        ShowCenter = false;
        DisableAltForSelection = true;
        EmptyMapBackground = EmptyBrush;
        EmptyTileBrush = EmptyBrush;
        EmptyTileBorders = Frozen(new Pen(Brushes.Transparent, 0));
        // Ô thiếu / lỗi: không ghi câu "We are sorry…" của GMap — dải báo của tab nói thay
        EmptyTileText = new FormattedText(string.Empty, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 1, Brushes.Transparent, 1);
        MinZoom = MinZoomLevel;
        MaxZoom = DefaultMaxZoom;
        // Zoom lẻ: GMap tải ô ở mức nguyên phần dưới rồi phóng to phần lẻ (luôn đủ ô phủ khung; PixelAligned tính cùng cách)
        ScaleMode = ScaleModes.ScaleUp;
        MapProvider = EmptyProvider.Instance;
        Focusable = true;
        ClipToBounds = true;
        _viewport = _render = Viewport.Geo(Vietnam.Latitude, Vietnam.Longitude, Vietnam.Zoom, new DSizeF(1, 1));
        _blinkTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(BlinkMilliseconds) };
        _blinkTimer.Tick += (_, _) => Blink();
        _retryTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TileRetryInterval };
        _retryTimer.Tick += (_, _) => RetryTiles();
        _health.Changed += OnHealthChanged;
        IsVisibleChanged += (_, _) => UpdateBlink();
    }

    /// <summary>Mức phóng hoặc vị trí vừa đổi (bởi người dùng hoặc mã).</summary>
    public event EventHandler? ViewportChanged;

    /// <summary>Người dùng tự dời / phóng (không phải nhảy theo báo động).</summary>
    public event EventHandler? UserMoved;

    public event EventHandler<MapItemEventArgs>? ItemClick;

    public event EventHandler<MapItemEventArgs>? ItemDoubleClick;

    public event EventHandler<MapItemEventArgs>? ItemContext;

    /// <summary>Mục dưới con trỏ đổi; <see cref="HoveredItem"/> null = không có.</summary>
    public event EventHandler? HoverChanged;

    /// <summary>Nền đổi tình trạng (lỗi / hết lỗi) — luồng giao diện.</summary>
    public event EventHandler? TileHealthChanged;

    /// <summary>Ctrl + kéo xong một vùng: các mục trong vùng (kể cả mục đang gom cụm).</summary>
    public event EventHandler<MapSelectionEventArgs>? AreaSelected;

    /// <summary>Ctrl + bấm (kéo dưới ngưỡng) tại một điểm — chép vĩ / kinh độ.</summary>
    public event EventHandler<MapPointEventArgs>? CtrlClick;

    /// <summary>Nút vị trí đổi trạng thái (đổi biểu tượng / gợi ý).</summary>
    public event EventHandler? LocationStateChanged;

    /// <summary>Thư mục bộ đệm ô trên đĩa (test đặt thư mục tạm trước khi tạo control).</summary>
    internal static string CacheFolder { get; set; } = VmsTileProvider.DefaultCacheFolder;

    public SceneKey? HoveredItem => _hover;

    /// <summary>Khung nhìn bộ vẽ đang dùng (đã bám điểm ảnh của GMap).</summary>
    public Viewport Viewport => _render;

    public MapScene Scene => _scene;

    public int MaxGeoZoom => Math.Clamp(_home.MaxZoom, MinZoomLevel, MaxZoomLimit);

    /// <summary>Địa chỉ Map Server đang dùng; rỗng = chưa cấu hình hoặc đang dùng nền Internet.</summary>
    public string TileBaseUrl => _tileBaseUrl;

    /// <summary>Nền đang vẽ (<see cref="MapBasemaps"/>, VMC-2).</summary>
    public string Basemap => _basemap;

    /// <summary>Có tải nền: Google / OSM luôn có; Map Server cần địa chỉ.</summary>
    public bool HasTileSource => _basemap != MapBasemaps.MapServer || _tileBaseUrl.Length > 0;

    /// <summary>Nền đang lỗi (5 ô lỗi liên tiếp) — tab hiện dải báo, điểm và báo động vẫn hiện.</summary>
    public bool IsTileFailing => HasTileSource && _health.IsFailing;

    internal TileHealth Health => _health;

    public bool ShowLabels
    {
        get => _showLabels;
        set
        {
            if (_showLabels != value)
            {
                _showLabels = value;
                ResetLayout();
            }
        }
    }

    /// <summary>Bố cục đang vẽ (đã gom cụm) — bấm chọn luôn đúng chỗ.</summary>
    internal MapLayout SceneLayout => _layout ??= CreateLayout();

    /// <summary>Bố cục chưa gom cụm (vị trí thật của mọi mục — chọn vùng, test).</summary>
    internal MapLayout BaseLayout
    {
        get
        {
            _ = SceneLayout;
            return _baseLayout!;
        }
    }

    /// <summary>Mục đang xoè ra khỏi cụm (test).</summary>
    internal IReadOnlySet<SceneKey>? SpreadItems => _spread;

    /// <summary>Dấu cụm đang vẽ (test).</summary>
    internal IReadOnlyDictionary<SceneKey, MapCluster> ClusterMarks
    {
        get
        {
            _ = SceneLayout;
            return _clusterMarks;
        }
    }

    /// <summary>Nút vị trí: đang ở khung mặc định / đang vừa mọi mục / người dùng tự dời.</summary>
    public GeoLocationState LocationState => _location;

    /// <summary>Mục đang có vòng đỏ (vừa nhảy tới); null = không có.</summary>
    public SceneKey? FocusedItem => _focus;

    /// <summary>Thời gian bay tới mục (≤ 0 = nhảy thẳng).</summary>
    internal TimeSpan FlyDuration { get; set; } = DefaultFlyDuration;

    /// <summary>Đang bay tới một mục.</summary>
    public bool IsFlying => _fly is not null;

    /// <summary>Vòng đỏ còn đang nháy (3 nhịp đầu).</summary>
    internal bool IsFocusPulsing => _focus is not null && Stopwatch.GetElapsedTime(_focusSince) < FocusPulse * FocusPulseCount;

    internal bool IsBlinking => _blinkTimer.IsEnabled;

    internal bool BlinkOn => _blinkOn;

    internal WpfMapCache Cache => _cache;

    /// <summary>Mở một bản đồ GIS: thay cảnh, đặt khung mặc định của bản đồ.</summary>
    public void Open(MapScene scene, MapGeoViewDto? home)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _scene = scene;
        _home = home ?? Vietnam;
        MaxZoom = MaxGeoZoom;
        _spread = null;
        StopFly();
        ClearFocus();
        CancelSelection();
        SetHover(null);
        SetViewport(DefaultViewport(), force: true);
        SetLocation(GeoLocationState.Home);
    }

    /// <summary>
    /// Khung mặc định mới của bản đồ đang mở (nạp lại danh mục / vừa lưu — VMC-3), không dời khung đang xem. <paramref name="atHome"/> ⇒ khung đang xem
    /// chính là khung mặc định (nút vị trí chuyển sang "vừa mọi mục").
    /// </summary>
    public void SetHome(MapGeoViewDto? home, bool atHome)
    {
        _home = home ?? Vietnam;
        MaxZoom = MaxGeoZoom;
        if (atHome)
        {
            SetLocation(GeoLocationState.Home);
        }
    }

    /// <summary>Tâm (độ) và mức phóng của khung đang xem — để lưu làm khung mặc định (VMC-3).</summary>
    public (double Latitude, double Longitude, double Zoom) CurrentView()
    {
        var (latitude, longitude) = WebMercator.ToLatLon(_viewport.Center);
        return (latitude, longitude, _viewport.Zoom);
    }

    /// <summary>Thay cảnh (trạng thái, mục) của bản đồ đang mở, giữ khung nhìn.</summary>
    public void UpdateScene(MapScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _scene = scene;
        ResetLayout();
        if (_hover is { } hovered && SceneLayout.Find(hovered) is null)
        {
            SetHover(null);
        }
    }

    /// <summary>Ảnh icon tự thêm (đã <c>Freeze</c>).</summary>
    public void SetCustomIcons(IReadOnlyDictionary<string, ImageSource> icons)
    {
        _cache.SetCustomIcons(icons);
        ResetLayout();
    }

    /// <summary>Đổi nguồn sang Map Server. Địa chỉ trống ⇒ không tải gì (bản đồ vẫn hiện điểm trên nền trơn).</summary>
    public void SetTileSource(string? baseUrl, GeoTileStyle style, string? attribution) => SetTileSource(MapBasemaps.MapServer, baseUrl, style, attribution);

    /// <summary>
    /// Đổi nguồn nền (VMC-2): Google / OSM (bỏ qua địa chỉ, kiểu) hoặc Map Server (địa chỉ trống ⇒ không tải gì). Đổi nguồn thì đếm lỗi lại từ đầu.
    /// </summary>
    /// <param name="attribution">Ghi công Map Server (Server trả); nền Internet dùng ghi công của nguồn.</param>
    public void SetTileSource(string? basemap, string? baseUrl, GeoTileStyle style, string? attribution)
    {
        var key = MapBasemaps.Normalize(basemap);
        var mapServer = key == MapBasemaps.MapServer;
        var url = mapServer ? (baseUrl ?? string.Empty).Trim().TrimEnd('/') : string.Empty;
        _attribution = mapServer ? attribution ?? string.Empty : InternetTileProvider.AttributionOf(key);
        var source = VmsTileProvider.Source;
        if (key == _basemap && url == _tileBaseUrl && (!HasTileSource || (source?.Style == style && ReferenceEquals(source.Health, _health))))
        {
            Redraw();
            return;
        }

        _basemap = key;
        _tileBaseUrl = url;
        _health.Reset();
        VmsTileProvider.Source = HasTileSource ? new GeoTileSource(url, style, _health) : null;
        MapProvider = !mapServer ? InternetTileProvider.Of(key) : url.Length == 0 ? EmptyProvider.Instance : VmsTileProvider.Of(style);
        UpdateRetry();
        TileHealthChanged?.Invoke(this, EventArgs.Empty);
        Redraw();
    }

    public void ZoomIn() => ZoomByUser(ZoomStep, null);

    public void ZoomOut() => ZoomByUser(-ZoomStep, null);

    /// <summary>"Vừa khung" của GIS = khung mặc định của bản đồ.</summary>
    public void FitToView()
    {
        StopFly();
        _spread = null;
        SetViewport(DefaultViewport());
        SetLocation(GeoLocationState.Home);
    }

    /// <summary>
    /// Nút vị trí hai trạng thái (như VMSPro): đang ở khung mặc định ⇒ vừa mọi mục; còn lại (đã vừa mục / tự dời) ⇒ về khung mặc định.
    /// Bản đồ không có mục thì luôn về khung mặc định.
    /// </summary>
    public void ToggleLocation()
    {
        if (_location == GeoLocationState.Home && _scene.Items.Length > 0)
        {
            FitItems();
        }
        else
        {
            FitToView();
        }
    }

    /// <summary>Vừa mọi mục: lề <see cref="FitMargin"/> DIP; một mục ⇒ zoom <see cref="SingleItemZoom"/>; không mục ⇒ Việt Nam.</summary>
    public void FitItems()
    {
        StopFly();
        _spread = null;
        var points = _scene.Items.Select(i => i.Position).ToList();
        if (points.Count == 0)
        {
            SetViewport(Viewport.Geo(Vietnam.Latitude, Vietnam.Longitude, Vietnam.Zoom, ViewSize));
            SetLocation(GeoLocationState.Manual);
            return;
        }

        var (minX, maxX) = (points.Min(p => p.X), points.Max(p => p.X));
        var (minY, maxY) = (points.Min(p => p.Y), points.Max(p => p.Y));
        var center = new MapVec((minX + maxX) / 2, (minY + maxY) / 2);
        double zoom = SingleItemZoom;
        if (maxX - minX > 1e-12 || maxY - minY > 1e-12)
        {
            // Toạ độ thế giới 0…1 = TileSize·2^zoom điểm ảnh
            var width = Math.Max(1, ActualWidth - (2 * FitMargin));
            var height = Math.Max(1, ActualHeight - (2 * FitMargin));
            var scale = Math.Min(maxX - minX > 1e-12 ? width / (maxX - minX) : double.MaxValue, maxY - minY > 1e-12 ? height / (maxY - minY) : double.MaxValue);
            zoom = Math.Min(Math.Floor(Math.Log2(scale / Viewport.TileSize) / ZoomStep) * ZoomStep, SingleItemZoom);
        }

        SetViewport(Viewport.Geo(center, zoom, ViewSize));
        SetLocation(GeoLocationState.FitItems);
    }

    /// <summary>
    /// Bay mượt tới một mục rồi đánh dấu vòng đỏ (nhảy theo báo động, tìm mục, chọn vùng — như <c>FocusCamera</c> của VMSPro). false = mục không có trên bản đồ.
    /// Phóng ít nhất tới zoom <see cref="AlarmZoom"/> hoặc tới mức mục tách khỏi cụm (không quá zoom tối đa); tới nơi mà vẫn chung cụm (zoom tối đa) thì xoè cụm đó —
    /// như <c>MapCanvas.CenterOnGeo</c> của Server UI. Bay lần mới thì thôi lần cũ.
    /// </summary>
    public bool CenterOn(SceneKey key)
    {
        _ = SceneLayout;
        if (_baseLayout?.Find(key) is not { } item)
        {
            return false;
        }

        var target = item.HasFence ? _render.ToMap(item.Center) : item.Item.Position;
        var zoom = Math.Max(_viewport.Zoom, AlarmZoom);
        if (!item.HasFence)
        {
            var others = _baseLayout.Items.Where(i => !i.HasFence && i.Item.Key != key).Select(i => i.Item.Position);
            var separation = MapClusters.SeparationZoom(target, others, MapClusters.CellPixels(_baseLayout));
            zoom = Math.Max(zoom, double.IsFinite(separation) ? Math.Ceiling(separation) : MaxGeoZoom);
        }

        StopFly();
        ClearFocus();
        _spread = null;
        _fly = new Fly(_viewport.Center, _viewport.Zoom, target, Math.Min(zoom, MaxGeoZoom), key, Stopwatch.GetTimestamp());
        if (FlyDuration <= TimeSpan.Zero)
        {
            AdvanceFly(1);
        }
        else
        {
            UpdateAnimation();
        }

        return true;
    }

    /// <summary>Bay mượt tới một địa điểm (tìm Nominatim — VMC-2), phóng ít nhất tới zoom <see cref="PlaceZoom"/>; không có vòng đỏ (không phải mục).</summary>
    public void FlyTo(double latitude, double longitude)
    {
        StopFly();
        ClearFocus();
        _spread = null;
        var target = WebMercator.ToVec(latitude, longitude);
        _fly = new Fly(_viewport.Center, _viewport.Zoom, target, Math.Min(Math.Max(_viewport.Zoom, PlaceZoom), MaxGeoZoom), null, Stopwatch.GetTimestamp());
        if (FlyDuration <= TimeSpan.Zero)
        {
            AdvanceFly(1);
        }
        else
        {
            UpdateAnimation();
        }
    }

    /// <summary>
    /// Chế độ offline (VMC-2): chỉ dùng ô đã có trong bộ đệm (<c>CacheOnly</c>) ⇄ tải mạng + bộ đệm. <c>GMaps.Instance</c> dùng chung cả tiến trình —
    /// client chỉ có một control GIS nên đặt ở đây.
    /// </summary>
    public void SetOffline(bool offline)
    {
        var mode = offline ? AccessMode.CacheOnly : AccessMode.ServerAndCache;
        if (GMaps.Instance.Mode == mode)
        {
            return;
        }

        GMaps.Instance.Mode = mode;
        _health.Reset();
        if (IsLoaded)
        {
            ReloadMap();
        }
    }

    /// <summary>Số ô cần cho vùng đang xem, từ zoom hiện tại tới +<paramref name="levels"/> (không quá zoom tối đa).</summary>
    public IReadOnlyList<(GPoint Tile, int Zoom)> PrefetchTiles(int levels)
    {
        var tiles = new List<(GPoint, int)>();
        if (!HasTileSource || MapProvider is EmptyProvider)
        {
            return tiles;
        }

        var area = ViewArea;
        var from = Math.Clamp((int)Math.Floor(_viewport.Zoom), MinZoomLevel, MaxGeoZoom);
        var to = Math.Min(from + levels, MaxGeoZoom);
        for (var zoom = from; zoom <= to; zoom++)
        {
            tiles.AddRange(MapProvider.Projection.GetAreaTileList(area, zoom, 0).Select(t => (t, zoom)));
        }

        return tiles;
    }

    /// <summary>
    /// Tải trước các ô vào bộ đệm đĩa (luồng nền, như VMSPro): trả số ô lỗi. Hủy được; provider chụp lúc gọi (đổi nền giữa chừng không lẫn).
    /// </summary>
    public Task<int> PrefetchAsync(IReadOnlyList<(GPoint Tile, int Zoom)> tiles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var provider = MapProvider;
        return Task.Run(() =>
        {
            var failed = 0;
            foreach (var (tile, zoom) in tiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var image = GMaps.Instance.GetImageFrom(provider, tile, zoom, out var error);
                if (image is null || error is not null)
                {
                    failed++;
                }
            }

            return failed;
        }, cancellationToken);
    }

    /// <summary>Thôi vòng đỏ (bấm chỗ trống, đổi bản đồ).</summary>
    public void ClearFocus()
    {
        if (_focus is not null)
        {
            _focus = null;
            Redraw();
        }
    }

    /// <summary>
    /// Đưa chuyến bay tới tiến độ <paramref name="progress"/> (0…1, đã qua ease-in-out cubic như VMSPro): tâm (toạ độ thế giới) và zoom nội suy cùng nhịp.
    /// Tới 1 thì hạ cánh: xoè cụm nếu cần, bật vòng đỏ. Bộ hẹn giờ khung hình gọi; test gọi trực tiếp.
    /// </summary>
    internal void AdvanceFly(double progress)
    {
        if (_fly is not { } fly)
        {
            return;
        }

        var t = Math.Clamp(progress, 0, 1);
        var eased = MapEasing.InOutCubic(t);
        var center = new MapVec(fly.FromCenter.X + ((fly.ToCenter.X - fly.FromCenter.X) * eased), fly.FromCenter.Y + ((fly.ToCenter.Y - fly.FromCenter.Y) * eased));
        var zoom = fly.FromZoom + ((fly.ToZoom - fly.FromZoom) * eased);
        if (t < 1)
        {
            SetViewport(Viewport.Geo(center, zoom, ViewSize));
            return;
        }

        _fly = null;
        SetViewport(Viewport.Geo(fly.ToCenter, fly.ToZoom, ViewSize));
        if (fly.Key is { } landed && _clusterMarks.Values.FirstOrDefault(c => c.Contains(landed)) is { } cluster)
        {
            // Tới nơi (zoom tối đa) vẫn chung cụm: xoè cụm đó để thấy mục
            _spread = [.. cluster.Members.Select(m => m.Item.Key)];
            ResetLayout();
        }

        _focus = fly.Key;   // tới địa điểm (không phải mục): không có vòng đỏ
        _focusSince = Stopwatch.GetTimestamp();
        SetLocation(GeoLocationState.Manual);
        UpdateAnimation();
        Redraw();
    }

    /// <summary>Vĩ / kinh độ tại một điểm trong control.</summary>
    public (double Latitude, double Longitude) GeoAt(Point at) => WebMercator.ToLatLon(_render.ToMap(new DPointF((float)at.X, (float)at.Y)));

    /// <summary>Một nhịp nháy (bộ hẹn giờ gọi; test gọi trực tiếp).</summary>
    internal void Blink()
    {
        _blinkOn = !_blinkOn;
        Redraw();
    }

    /// <summary>Mục tại một điểm trong control (DIP); null = không có. Có thể là dấu cụm.</summary>
    internal SceneKey? ItemAt(Point at) => HitTester.Test(SceneLayout, new DPointF((float)at.X, (float)at.Y)) is { IsHit: true } hit ? hit.Key : null;

    /// <summary>Bấm một dấu cụm: phóng tới mức tách, hoặc xoè (zoom tối đa / các mục quá sát).</summary>
    internal void ExpandCluster(MapCluster cluster)
    {
        var expansion = MapClusters.Expand(cluster, _viewport.Zoom, MaxGeoZoom, MapClusters.CellPixels(SceneLayout));
        if (expansion.Spread)
        {
            _spread = [.. cluster.Members.Select(m => m.Item.Key)];
            ResetLayout();
            return;
        }

        var center = new MapVec(cluster.Members.Average(m => m.Item.Position.X), cluster.Members.Average(m => m.Item.Position.Y));
        StopFly();
        SetViewport(Viewport.Geo(center, Math.Ceiling(expansion.Zoom), ViewSize));
        MovedByUser();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var bounds = new Rect(RenderSize);
        // Nền trong suốt: bấm vào chỗ trống vẫn tới control (dời, bỏ chọn) kể cả khi GMap chưa chạy
        drawingContext.DrawRectangle(Brushes.Transparent, null, bounds);
        var layout = SceneLayout;
        MapPainter.Paint(new WpfMapCanvas(drawingContext, _cache), layout, [new DRectangleF(0, 0, (float)bounds.Width, (float)bounds.Height)], new PaintOptions(_blinkOn));
        DrawFocus(drawingContext);
        _selection.Draw(drawingContext);
        DrawAttribution(drawingContext, bounds);
    }

    /// <summary>Tâm vòng đỏ: mục đang hiện, hoặc dấu cụm đang chứa mục (người dùng thu nhỏ lại sau khi nhảy tới).</summary>
    internal Point? FocusCenter
    {
        get
        {
            if (_focus is not { } focus)
            {
                return null;
            }

            var layout = SceneLayout;
            var placed = layout.Find(focus) ?? (_clusterMarks.FirstOrDefault(c => c.Value.Contains(focus)) is { Value: not null } mark ? layout.Find(mark.Key) : null);
            return placed is null ? null : new Point(placed.Center.X, placed.Center.Y);
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (sizeInfo.NewSize is { Width: > 0, Height: > 0 })
        {
            SetViewport(Viewport.Geo(_viewport.Center, _viewport.Zoom, ViewSize), force: true);
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _cache.SetPixelsPerDip(newDpi.PixelsPerDip);
        ResetLayout();
    }

    // Không gọi base: tắt kéo / chọn vùng / phím của GMap
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        Focus();
        var at = e.GetPosition(this);
        if (e.ClickCount == 2)
        {
            _pressed = null;
            if (ItemAt(at) is { } key && !_clusterMarks.ContainsKey(key))
            {
                ItemDoubleClick?.Invoke(this, new MapItemEventArgs(key, at));
            }

            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Ctrl + kéo = chọn vùng (Ctrl + bấm = chép toạ độ, báo lúc nhả)
            _pressed = null;
            _selection.Begin(at);
            CaptureMouse();
            e.Handled = true;
            return;
        }

        (_pressed, _panFrom, _panning) = (at, at, false);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        if (_selection.IsActive)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                _selection.Move(at);
                Redraw();
            }

            return;
        }

        if (_pressed is { } pressed && e.LeftButton == MouseButtonState.Pressed)
        {
            if (!_panning && (Math.Abs(at.X - pressed.X) > DragThreshold || Math.Abs(at.Y - pressed.Y) > DragThreshold))
            {
                _panning = true;
                SetHover(null);
            }

            if (_panning)
            {
                StopFly();
                SetViewport(_viewport.Pan(at.X - _panFrom.X, at.Y - _panFrom.Y));
                _panFrom = at;
                MovedByUser();
            }

            return;
        }

        SetHover(ItemAt(at));
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        var at = e.GetPosition(this);
        if (e.ChangedButton == MouseButton.Left && _selection.IsActive)
        {
            var area = _selection.End(at);
            ReleaseMouseCapture();
            Redraw();
            if (area is { } rect)
            {
                AreaSelected?.Invoke(this, new MapSelectionEventArgs(ItemsIn(rect)));
            }
            else
            {
                CtrlClick?.Invoke(this, new MapPointEventArgs(at));
            }

            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            var clicked = _pressed is not null && !_panning;
            (_pressed, _panning) = (null, false);
            ReleaseMouseCapture();
            if (clicked)
            {
                Click(at);
            }

            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Right && ItemAt(at) is { } key && !_clusterMarks.ContainsKey(key))
        {
            ItemContext?.Invoke(this, new MapItemEventArgs(key, at));
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // Mất chuột giữa chừng (hộp thoại bật lên): thôi kéo / chọn vùng, không coi lần nhả sau là một cú bấm
        _pressed = null;
        _panning = false;
        CancelSelection();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(null);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var steps = e.Delta / WheelNotch;
        ZoomByUser((steps != 0 ? steps : Math.Sign(e.Delta)) * ZoomStep, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left:
                PanByKey(1, 0);
                break;
            case Key.Right:
                PanByKey(-1, 0);
                break;
            case Key.Up:
                PanByKey(0, 1);
                break;
            case Key.Down:
                PanByKey(0, -1);
                break;
            case Key.Add or Key.OemPlus:
                ZoomIn();
                break;
            case Key.Subtract or Key.OemMinus:
                ZoomOut();
                break;
            case Key.Home:
                FitToView();
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Không gọi base: phím của GMap (chọn vùng…) không dùng
    }

    private DSizeF ViewSize => new((float)Math.Max(1, ActualWidth), (float)Math.Max(1, ActualHeight));

    private void Click(Point at)
    {
        var hit = ItemAt(at);
        if (hit is { } mark && _clusterMarks.TryGetValue(mark, out var cluster))
        {
            ExpandCluster(cluster);
        }
        else if (hit is { } key)
        {
            ItemClick?.Invoke(this, new MapItemEventArgs(key, at));
        }
        else
        {
            // Bấm chỗ trống: thôi vòng đỏ, thu cụm đang xoè lại
            ClearFocus();
            if (_spread is not null)
            {
                _spread = null;
                ResetLayout();
            }
        }
    }

    /// <summary>Phóng theo lưới nửa mức (<see cref="ZoomStep"/>) quanh <paramref name="anchor"/> (null = giữa khung).</summary>
    private void ZoomByUser(double delta, Point? anchor)
    {
        StopFly();
        var zoom = Math.Round(_viewport.Zoom / ZoomStep) * ZoomStep;
        var target = Math.Clamp(zoom + delta, MinZoomLevel, MaxGeoZoom);
        if (Math.Abs(target - _viewport.Zoom) < 1e-9)
        {
            return;
        }

        var at = anchor ?? new Point(ActualWidth / 2, ActualHeight / 2);
        var zoomed = _viewport.ZoomAt(new DPointF((float)at.X, (float)at.Y), Math.Pow(2, target - _viewport.Zoom));
        _spread = null;
        SetViewport(Viewport.Geo(zoomed.Center, target, ViewSize));
        MovedByUser();
    }

    private void PanByKey(int x, int y)
    {
        StopFly();
        SetViewport(_viewport.Pan(x * ActualWidth * KeyPanFraction, y * ActualHeight * KeyPanFraction));
        MovedByUser();
    }

    private void MovedByUser()
    {
        SetLocation(GeoLocationState.Manual);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    private void SetLocation(GeoLocationState state)
    {
        if (_location != state)
        {
            _location = state;
            LocationStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private Viewport DefaultViewport() => Viewport.Geo(_home.Latitude, _home.Longitude, _home.Zoom, ViewSize);

    /// <summary>Mục (của bố cục chưa gom cụm) có tâm trong vùng chọn — mục trong cụm vẫn được tính.</summary>
    private IReadOnlyList<SceneKey> ItemsIn(Rect area)
    {
        return MapSelection.ItemsIn(BaseLayout, area);
    }

    private void CancelSelection()
    {
        if (_selection.IsActive)
        {
            _selection.Cancel();
            Redraw();
        }
    }

    private void StopFly() => _fly = null;

    private void DrawFocus(DrawingContext context)
    {
        if (FocusCenter is { } center)
        {
            FocusRing.Draw(context, center, FocusRingSize, Stopwatch.GetElapsedTime(_focusSince));
        }
    }

    // Một bộ hẹn giờ khung hình (CompositionTarget.Rendering, như AnimateTo của VMSPro) cho cả chuyến bay lẫn nhịp nháy vòng đỏ
    private void UpdateAnimation()
    {
        var needed = _fly is not null || IsFocusPulsing;
        if (needed == _animating)
        {
            return;
        }

        _animating = needed;
        if (needed)
        {
            CompositionTarget.Rendering += OnAnimationFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnAnimationFrame;
        }
    }

    private void OnAnimationFrame(object? sender, EventArgs e)
    {
        if (_fly is { } fly)
        {
            AdvanceFly(FlyDuration <= TimeSpan.Zero ? 1 : Stopwatch.GetElapsedTime(fly.Started) / FlyDuration);
        }
        else if (_focus is not null)
        {
            Redraw();
        }

        UpdateAnimation();
    }

    /// <summary>Zoom 2 … zoom tối đa (lẻ được); tâm trong vùng Việt Nam nới thêm tâm mặc định của bản đồ (bản đồ đặt ở nơi khác vẫn xem được).</summary>
    internal Viewport Constrain(Viewport viewport)
    {
        var zoom = Math.Clamp(viewport.Zoom, MinZoomLevel, MaxGeoZoom);
        var center = viewport.Center;
        var home = WebMercator.ToVec(_home.Latitude, _home.Longitude);
        var northWest = WebMercator.ToVec(BoundsNorth, BoundsWest);
        var southEast = WebMercator.ToVec(BoundsSouth, BoundsEast);
        var x = Math.Clamp(center.X, Math.Min(northWest.X, home.X), Math.Max(southEast.X, home.X));
        var y = Math.Clamp(center.Y, Math.Min(northWest.Y, home.Y), Math.Max(southEast.Y, home.Y));
        return Math.Abs(zoom - viewport.Zoom) < 1e-12 && x == center.X && y == center.Y
            ? viewport
            : Viewport.Geo(new MapVec(x, y), zoom, viewport.View);
    }

    /// <summary>
    /// Khung nhìn bộ vẽ trùng điểm ảnh với GMap: GMap lấy tâm theo điểm ảnh nguyên ở mức zoom nguyên phần dưới (<c>FromLatLngToPixel</c>), lệch nửa khung theo
    /// số nguyên (<c>RenderOffset = Width / 2 − tâm</c>); zoom lẻ thì phóng thêm 2^lẻ quanh giữa khung (<c>MapScaleTransform</c>, <see cref="ScaleModes.ScaleUp"/>).
    /// </summary>
    internal static Viewport PixelAligned(Viewport viewport)
    {
        var fraction = viewport.Zoom % 1;
        var whole = PixelAligned(viewport, (int)(viewport.Zoom - fraction));
        // Phóng quanh giữa khung giữ nguyên điểm ở giữa ⇒ cùng tâm, zoom lẻ
        return fraction == 0 ? whole : Viewport.Geo(whole.Center, viewport.Zoom, viewport.View);
    }

    private static Viewport PixelAligned(Viewport viewport, int zoom)
    {
        var (latitude, longitude) = WebMercator.ToLatLon(viewport.Center);
        var pixel = MercatorProjection.Instance.FromLatLngToPixel(latitude, longitude, zoom);
        var size = Viewport.TileSize * Math.Pow(2, zoom);
        // Tính bằng double: số điểm ảnh ở zoom cao (~10⁷) vượt độ chính xác của float
        double offsetX = ((int)viewport.View.Width / 2) - pixel.X;
        double offsetY = ((int)viewport.View.Height / 2) - pixel.Y;
        var center = new MapVec((((double)viewport.View.Width / 2) - offsetX) / size, (((double)viewport.View.Height / 2) - offsetY) / size);
        return Viewport.Geo(center, zoom, viewport.View);
    }

    private void SetViewport(Viewport viewport, bool force = false)
    {
        viewport = Constrain(viewport);
        if (viewport == _viewport && !force)
        {
            return;
        }

        _viewport = viewport;
        _render = PixelAligned(viewport);
        var (latitude, longitude) = WebMercator.ToLatLon(viewport.Center);
        // Cùng một số double với bộ vẽ ⇒ GMap tách phần nguyên / lẻ y như PixelAligned
        if (Zoom != viewport.Zoom)
        {
            Zoom = viewport.Zoom;
        }

        Position = new PointLatLng(latitude, longitude);
        ResetLayout();
        ViewportChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetLayout()
    {
        _layout = null;
        _baseLayout = null;
        _cache.SetPixelsPerDip(VisualTreeHelper.GetDpi(this).PixelsPerDip);
        _hasBlink = SceneLayout.Items.Any(i => MapStyle.Of(i.Item.State).Blink);
        UpdateBlink();
        Redraw();
    }

    private MapLayout CreateLayout()
    {
        var options = new LayoutOptions(1, _showLabels, Editing: false);
        var layout = _baseLayout = MapLayout.Create(_scene, _render, _cache, options);
        _clusterMarks = [];
        var clusters = MapClusters.Create(layout);
        if (clusters.Clusters.Count == 0)
        {
            _spread = null;
            return layout;
        }

        // Mục trong cụm ẩn đi, thay bằng một dấu cụm (vẽ sau cùng: nằm trên); cụm đang xoè thì mục xếp vòng quanh tâm cụm
        var clustered = new HashSet<SceneKey>();
        var moved = new Dictionary<SceneKey, MapVec>();
        var marks = new List<SceneItem>();
        foreach (var cluster in clusters.Clusters)
        {
            if (_spread is { } spread && cluster.Members.Any(m => spread.Contains(m.Item.Key)))
            {
                var places = MapClusters.SpreadPositions(cluster.Center, cluster.Members.Length, (float)SpreadSpacing);
                for (var i = 0; i < places.Length; i++)
                {
                    moved[cluster.Members[i].Item.Key] = _render.ToMap(places[i]);
                }

                continue;
            }

            var key = new SceneKey(SceneItemKind.Link, Guid.Empty, -(marks.Count + 1));
            foreach (var member in cluster.Members)
            {
                clustered.Add(member.Item.Key);
            }

            _clusterMarks[key] = cluster;
            marks.Add(new SceneItem(key, _render.ToMap(cluster.Center), new SceneLabel(string.Empty, true, MapLimits.DefaultFontSize, null), cluster.State,
                IconShapes.ClusterIcon, ClusterIconSize, Badge: cluster.Members.Length));
        }

        var items = _scene.Items
            .Where(i => !clustered.Contains(i.Key))
            .Select(i => moved.TryGetValue(i.Key, out var at) ? i with { Position = at } : i)
            .Concat(marks.OrderBy(m => m.State == SceneState.Alarm));
        return MapLayout.Create(new MapScene(_scene.ImageSize, [.. items]), _render, _cache, options);
    }

    private void DrawAttribution(DrawingContext context, Rect bounds)
    {
        if (!HasTileSource || _attribution.Length == 0)
        {
            return;
        }

        var text = new FormattedText(_attribution, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10, AttributionText,
            _cache.PixelsPerDip);
        var box = new Rect(bounds.Width - text.Width - 8, bounds.Height - text.Height - 3, text.Width + 8, text.Height + 3);
        context.DrawRectangle(AttributionBack, null, box);
        context.DrawText(text, new Point(box.X + 4, box.Y + 1.5));
    }

    // GMapControl che InvalidateVisual() bằng bản chỉ báo luồng vẽ lại của nó (chưa chạy khi control chưa nạp, có trễ) ⇒ ép vẽ lại ngay
    private void Redraw() => InvalidateVisual(true);

    private void UpdateBlink()
    {
        var needed = IsVisible && _hasBlink;
        if (needed != _blinkTimer.IsEnabled)
        {
            _blinkOn = true;
            _blinkTimer.IsEnabled = needed;
        }
    }

    // Luồng tải ô của GMap báo ⇒ chuyển về luồng giao diện
    private void OnHealthChanged()
    {
        if (Dispatcher.CheckAccess())
        {
            UpdateRetry();
            TileHealthChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Background, OnHealthChanged);
    }

    private void UpdateRetry() => _retryTimer.IsEnabled = IsTileFailing;

    // GMap nhớ ô lỗi, không tự hỏi lại: nền đang lỗi thì định kỳ tải lại (Map Server bật lại là nền về, không cần mở lại bản đồ)
    private void RetryTiles()
    {
        if (!IsTileFailing)
        {
            _retryTimer.Stop();
            return;
        }

        if (IsLoaded)
        {
            ReloadMap();
        }
    }

    private void SetHover(SceneKey? key)
    {
        if (_hover != key)
        {
            _hover = key;
            HoverChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void EnsureInitialized()
    {
        lock (InitGate)
        {
            if (_initialized)
            {
                return;
            }

            Directory.CreateDirectory(CacheFolder);
            // GMaps.Instance dùng chung cả tiến trình: đặt một lần. Bộ đệm đĩa đặt rõ thư mục của client — không để GMap tạo bộ đệm ở thư mục
            // GMap.NET mặc định (chung với VMSPro), kể cả khi "Xoá bộ đệm nền" chạy trước khi mở bản đồ GIS nào
            GMaps.Instance.PrimaryCache = new SQLitePureImageCache { CacheLocation = CacheFolder };
            GMaps.Instance.Mode = AccessMode.ServerAndCache;
            _initialized = true;
        }
    }

    /// <summary>
    /// Xoá bộ đệm ô (RAM + tệp SQLite của client — hộp Cài đặt, GIS-05b); trả số ô đã xoá trên đĩa. Chỉ xoá khi bộ đệm chính đúng là bộ đệm của client
    /// (<see cref="CacheFolder"/>) — không bao giờ xoá bộ đệm <c>GMap.NET</c> chung với VMSPro.
    /// </summary>
    internal static int ClearTileCache()
    {
        EnsureInitialized();
        if (GMaps.Instance.PrimaryCache is not SQLitePureImageCache { } disk
            || !string.Equals(Path.GetFullPath(disk.CacheLocation), Path.GetFullPath(CacheFolder), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Bộ đệm nền không phải thư mục của client ({CacheFolder}) — không xoá");
        }

        GMaps.Instance.MemoryCache.Clear();
        return ((PureImageCache)disk).DeleteOlderThan(DateTime.Now.AddDays(1), null);
    }

    /// <summary>Chuyến bay tới mục: từ khung hiện tại tới tâm / zoom đích, bắt đầu lúc <paramref name="Started"/> (Stopwatch).</summary>
    private sealed record Fly(MapVec FromCenter, double FromZoom, MapVec ToCenter, double ToZoom, SceneKey? Key, long Started);

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
