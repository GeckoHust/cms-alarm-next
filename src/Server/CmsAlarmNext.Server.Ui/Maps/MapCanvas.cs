using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CmsAlarmNext.MapView;
using GeoView = CmsAlarmNext.Core.Maps.Model.GeoView;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <param name="Location">Vị trí con trỏ trong control.</param>
internal sealed class MapItemEventArgs(SceneKey key, Point location) : EventArgs
{
    public SceneKey Key { get; } = key;

    public Point Location { get; } = location;
}

/// <summary>
/// Khung vẽ bản đồ (MAP-03): kéo nền để dời, lăn chuột để phóng, báo rê / bấm / đúp / chuột phải lên mục. Tự vẽ toàn bộ, không dựa vào <c>BackColor</c> (ReaLTaiizor tô lại màu control).
/// Không có báo động thì không có bộ hẹn giờ nào chạy; có thì mỗi 500 ms chỉ vẽ lại vùng đang nháy. Ảnh nền thuộc nơi gọi, control không giải phóng.
/// </summary>
internal sealed class MapCanvas : Control
{
    private const int WmPaint = 0x000F;
    private const int NullRegion = 1;
    private const int BlinkMilliseconds = 500;
    private const int SettleMilliseconds = 150;
    private const int DragThreshold = 4;
    private const int WheelNotch = 120;
    private const double WheelFactor = 1.2;
    private const double KeyPanFraction = 0.1;

    // GIS: một nấc lăn / nút ± = một mức zoom (ô nền nét ở mức nguyên)
    private const double GeoZoomStep = 2;

    /// <summary>Nhảy báo động trên GIS phóng ít nhất tới mức này (kế hoạch GIS 4.4).</summary>
    internal const double AlarmZoom = 16;

    // Vùng tâm được dời tới (kế hoạch GIS 4.3: 102–118°E, 6–24°N)
    private const double BoundsWest = 102;
    private const double BoundsEast = 118;
    private const double BoundsSouth = 6;
    private const double BoundsNorth = 24;
    private const int ClusterIconSize = 30;
    private const double SpreadSpacing = 36;

    private readonly System.Windows.Forms.Timer _blinkTimer = new() { Interval = BlinkMilliseconds };
    private readonly System.Windows.Forms.Timer _settleTimer = new() { Interval = SettleMilliseconds };
    private readonly GdiMapCache _cache;
    private MapScene _scene = MapScene.Empty;
    private MapBackground? _background;
    private Viewport _viewport;
    private MapLayout? _layout;
    private Bitmap? _settled;
    private Viewport? _settledViewport;
    private bool _moving;
    private bool _showLabels = true;
    private bool _blinkOn = true;
    private Point? _pressed;
    private Point _panFrom;
    private bool _panning;
    private SceneKey? _hover;
    private RectangleF[]? _dirty;
    private MapEditInput? _edit;
    private GeoTiles? _tiles;
    private GeoView? _geoView;
    private MapLayout? _baseLayout;
    private Dictionary<SceneKey, MapCluster> _clusterMarks = [];
    private HashSet<SceneKey>? _spread;
    private Font? _attributionFont;
    private int _tileRepaintQueued;

    public MapCanvas()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable
            | ControlStyles.Opaque, true);
        TabStop = true;
        _cache = new GdiMapCache(DeviceDpi);
        _viewport = Viewport.Fit(_scene.ImageSize, ClientSize);
        _blinkTimer.Tick += (_, _) => Blink();
        _settleTimer.Tick += (_, _) => Settle();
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

    public SceneKey? HoveredItem => _hover;

    public Viewport Viewport => _viewport;

    public MapScene Scene => _scene;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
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

    internal bool IsBlinking => _blinkTimer.Enabled;

    internal bool IsSettled => _settled is not null && _settledViewport == _viewport;

    /// <summary>Bố cục đang vẽ / bấm chọn. Bản đồ GIS khi xem: mục gần nhau thay bằng dấu cụm (<see cref="ClusterOf"/>), cụm đang xoè thì mục xếp vòng quanh tâm cụm.</summary>
    internal MapLayout SceneLayout => _layout ??= CreateLayout();

    /// <summary>Đang xem bản đồ GIS (<see cref="OpenGeo"/>).</summary>
    public bool IsGeo => _viewport.IsGeo;

    /// <summary>Nền ô của bản đồ GIS đang mở; null = mặt bằng.</summary>
    internal GeoTiles? Tiles => _tiles;

    /// <summary>Mục đang xoè (bấm vào cụm ở zoom tối đa / mục quá sát nhau); null = không xoè.</summary>
    internal IReadOnlySet<SceneKey>? SpreadItems => _spread;

    /// <summary>Cụm ứng với một dấu cụm trên khung; null = không phải dấu cụm.</summary>
    internal MapCluster? ClusterOf(SceneKey key)
    {
        _ = SceneLayout;
        return _clusterMarks.GetValueOrDefault(key);
    }

    /// <summary>Chuột / phím khi sửa; null = đang xem.</summary>
    internal MapEditInput? EditInput => _edit;

    /// <summary>Vào (<paramref name="editor"/> khác null) hoặc thoát chế độ sửa (MAP-05): hiện mục đã xoá, nhãn ẩn mờ, chuột / phím đi vào lõi sửa.</summary>
    public void SetEditor(MapView.Editing.MapEditor? editor)
    {
        _edit = editor is null ? null : new MapEditInput(this, editor);
        AllowDrop = editor is not null;
        (_pressed, _panning) = (null, false);
        ResetLayout();
    }

    /// <summary>Dời khung nhìn (kéo nền khi sửa).</summary>
    internal void PanBy(int dx, int dy)
    {
        SetViewport(_viewport.Pan(dx, dy), moving: true);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Mở một bản đồ: thay cảnh và ảnh nền, đặt khung nhìn vừa khung.</summary>
    public void Open(MapScene scene, MapBackground? background)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SetTiles(null);
        _geoView = null;
        _spread = null;
        _background = background;
        _scene = scene;
        DropSettled();
        SetViewport(Viewport.Fit(scene.ImageSize, ClientSize), moving: false);
        ResetLayout();
        UpdateBlink();
        SetHover(null);
    }

    /// <summary>
    /// Mở một bản đồ GIS (GIS-03): vị trí mục chuẩn hoá Web Mercator, nền là ô của <paramref name="tiles"/> (thuộc nơi gọi), khung nhìn theo <paramref name="view"/>.
    /// Zoom trong 2 … <see cref="GeoView.MaxZoom"/>, tâm giữ trong vùng Việt Nam (cộng tâm mặc định của bản đồ).
    /// </summary>
    public void OpenGeo(MapScene scene, GeoTiles tiles, GeoView view)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(view);
        SetTiles(tiles);
        _geoView = view;
        _spread = null;
        _background = null;
        _scene = scene;
        DropSettled();
        SetViewport(DefaultGeoViewport(), moving: false);
        ResetLayout();
        UpdateBlink();
        SetHover(null);
    }

    /// <summary>Thay cảnh (trạng thái, mục) của bản đồ đang mở, giữ khung nhìn. Ảnh đổi kích thước thì về vừa khung.</summary>
    public void UpdateScene(MapScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (!IsGeo && scene.ImageSize != _scene.ImageSize)
        {
            Open(scene, _background);
            return;
        }

        _scene = scene;
        ResetLayout();
        UpdateBlink();
        if (_hover is { } hovered && SceneLayout.Find(hovered) is null)
        {
            SetHover(null);
        }
    }

    /// <summary>Ảnh icon tự thêm; ảnh thuộc control từ đây.</summary>
    public void SetCustomIcons(IReadOnlyDictionary<string, Bitmap> icons)
    {
        _cache.SetCustomIcons(icons);
        Invalidate();
    }

    public void ZoomIn() => ZoomByUser(IsGeo ? GeoZoomStep : WheelFactor);

    public void ZoomOut() => ZoomByUser(1 / (IsGeo ? GeoZoomStep : WheelFactor));

    /// <summary>Vừa khung; bản đồ GIS: về khung mặc định của bản đồ.</summary>
    public void FitToView()
    {
        _spread = null;
        SetViewport(IsGeo ? DefaultGeoViewport() : _viewport.FitToView(), moving: false);
    }

    /// <summary>
    /// Đưa một mục vào giữa khung (nhảy theo báo động). false = mục không có trên bản đồ đang mở. Bản đồ GIS: phóng ít nhất tới zoom <see cref="AlarmZoom"/> hoặc tới mức mục tách
    /// khỏi cụm (không quá zoom tối đa); ở zoom tối đa vẫn chung cụm thì xoè cụm đó.
    /// </summary>
    public bool CenterOn(SceneKey key)
    {
        if (IsGeo)
        {
            return CenterOnGeo(key);
        }

        if (SceneLayout.Find(key) is not { } item)
        {
            return false;
        }

        var target = item.HasFence ? _viewport.ToMap(item.Center) : item.Item.Position;
        SetViewport(_viewport.CenterOn(target, _viewport.FitScale), moving: false);
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmPaint)
        {
            // WinForms chỉ cho biết hình chữ nhật bao quanh: vài báo động rải rác là gần hết khung. Hỏi vùng thật trước khi BeginPaint xoá nó
            _dirty = UpdateRegion();
            try
            {
                base.WndProc(ref m);
            }
            finally
            {
                _dirty = null;
            }

            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintMap(e.Graphics, _dirty ?? [e.ClipRectangle]);
        base.OnPaint(e);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize is { Width: > 0, Height: > 0 })
        {
            SetViewport(_viewport.Resize(ClientSize), moving: true);
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        _cache.SetDpi(DeviceDpi);
        ResetLayout();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateBlink();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (_edit is not null)
        {
            _edit.MouseDown(e);
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (e.Clicks == 1)
        {
            _pressed = _panFrom = e.Location;
            _panning = false;
        }
        else if (HitKey(e.Location) is { } key && !_clusterMarks.ContainsKey(key))
        {
            // Lần nhấn thứ hai của nhấp đúp không đặt _pressed: khi nhả không tính thêm một cú bấm
            ItemDoubleClick?.Invoke(this, new MapItemEventArgs(key, e.Location));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_edit is not null)
        {
            _edit.MouseMove(e);
            SetHover(HitKey(e.Location));
            return;
        }

        if (_pressed is { } start)
        {
            _panning |= Math.Abs(e.X - start.X) >= DragThreshold || Math.Abs(e.Y - start.Y) >= DragThreshold;
            if (_panning)
            {
                SetViewport(_viewport.Pan(e.X - _panFrom.X, e.Y - _panFrom.Y), moving: true);
                _panFrom = e.Location;
                UserMoved?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        SetHover(HitKey(e.Location));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_edit is not null)
        {
            _edit.MouseUp(e);
            return;
        }

        if (e.Button == MouseButtons.Left && _pressed is not null)
        {
            _pressed = null;
            if (!_panning)
            {
                var hit = HitKey(e.Location);
                if (hit is { } mark && _clusterMarks.TryGetValue(mark, out var cluster))
                {
                    ExpandCluster(cluster);
                }
                else if (hit is { } key)
                {
                    ItemClick?.Invoke(this, new MapItemEventArgs(key, e.Location));
                }
                else if (_spread is not null)
                {
                    // Bấm ra ngoài: thu cụm đang xoè lại
                    _spread = null;
                    ResetLayout();
                }
            }

            _panning = false;
        }
        else if (e.Button == MouseButtons.Right && HitKey(e.Location) is { } key && !_clusterMarks.ContainsKey(key))
        {
            ItemContext?.Invoke(this, new MapItemEventArgs(key, e.Location));
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Mất chuột giữa chừng (hộp thoại bật lên): thôi kéo, không coi lần nhả sau là một cú bấm
        _pressed = null;
        _panning = false;
        _edit?.CaptureLost();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(null);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomByUser(Math.Pow(IsGeo ? GeoZoomStep : WheelFactor, (double)e.Delta / WheelNotch), e.Location);
        if (e is HandledMouseEventArgs handled)
        {
            handled.Handled = true;
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down
        || (_edit is not null && (keyData & Keys.KeyCode) is Keys.Escape or Keys.Enter or Keys.Delete or Keys.Space)
        || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_edit?.KeyDown(e.KeyData) == true)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }

        if (e.Modifiers is not (Keys.None or Keys.Shift))
        {
            return;
        }

        e.Handled = true;
        switch (e.KeyCode)
        {
            case Keys.Add or Keys.Oemplus:
                ZoomIn();
                break;
            case Keys.Subtract or Keys.OemMinus:
                ZoomOut();
                break;
            case Keys.Home or Keys.D0 or Keys.NumPad0:
                FitToView();
                UserMoved?.Invoke(this, EventArgs.Empty);
                break;
            case Keys.Left:
                PanByKey(1, 0);
                break;
            case Keys.Right:
                PanByKey(-1, 0);
                break;
            case Keys.Up:
                PanByKey(0, 1);
                break;
            case Keys.Down:
                PanByKey(0, -1);
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        _edit?.KeyUp(e.KeyData);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effect = _edit is not null && e.Data?.GetData(typeof(SceneKey[])) is SceneKey[] { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (_edit is not null && e.Data?.GetData(typeof(SceneKey[])) is SceneKey[] { Length: > 0 } keys)
        {
            _edit.Drop(keys, PointToClient(new Point(e.X, e.Y)));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _blinkTimer.Dispose();
            _settleTimer.Dispose();
            DropSettled();
            SetTiles(null);
            _attributionFont?.Dispose();
            _cache.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Vẽ lại các vùng trong <paramref name="dirty"/>; ngoài vùng không lên màn hình (HDC của BeginPaint đã cắt theo vùng) nên khỏi vẽ.</summary>
    internal void PaintMap(Graphics graphics, RectangleF[] dirty)
    {
        if (dirty.Length > 1)
        {
            using var region = new Region(dirty[0]);
            foreach (var rectangle in dirty.AsSpan(1))
            {
                region.Union(rectangle);
            }

            graphics.SetClip(region, CombineMode.Intersect);
        }

        using (var empty = new SolidBrush(MapStyle.EmptyBackground))
        {
            graphics.FillRectangles(empty, dirty);
        }

        if (IsGeo)
        {
            _tiles?.Draw(graphics, _viewport, dirty, _geoView?.MaxZoom ?? GeoView.DefaultMaxZoom);
        }
        else
        {
            PaintBackground(graphics);
        }

        _cache.SetDpi(DeviceDpi);
        MapPainter.Paint(new GdiMapCanvas(graphics, _cache), SceneLayout, dirty, _edit?.Paint(_blinkOn) ?? new PaintOptions(_blinkOn));
        if (IsGeo)
        {
            PaintAttribution(graphics);
        }
    }

    /// <summary>Một nhịp nháy (bộ hẹn giờ gọi; test gọi trực tiếp).</summary>
    internal void Blink()
    {
        if (!Visible)
        {
            // WinForms không báo VisibleChanged cho control con khi cha bị ẩn (chuyển trang) — chỉ báo khi cha hiện lại, lúc đó bộ hẹn giờ chạy tiếp
            UpdateBlink();
            return;
        }

        _blinkOn = !_blinkOn;
        foreach (var item in SceneLayout.Items.Where(i => MapStyle.Of(i.Item.State).Blink))
        {
            Invalidate(Rectangle.Ceiling(item.Bounds));
        }
    }

    /// <summary>Dừng tay: vẽ mịn ảnh nền một lần rồi giữ lại (bộ hẹn giờ gọi; test gọi trực tiếp).</summary>
    internal void Settle()
    {
        _settleTimer.Stop();
        _moving = false;
        if (_background is null || ClientSize is not { Width: > 0, Height: > 0 })
        {
            return;
        }

        if (_settled?.Size != ClientSize)
        {
            DropSettled();
            _settled = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb);
            _settled.SetResolution(DeviceDpi, DeviceDpi);
        }

        using (var graphics = Graphics.FromImage(_settled))
        {
            graphics.Clear(MapStyle.EmptyBackground);
            _background.Draw(graphics, _viewport, fast: false);
        }

        _settledViewport = _viewport;
        Invalidate();
    }

    private void PaintBackground(Graphics graphics)
    {
        if (_background is null)
        {
            return;
        }

        if (IsSettled)
        {
            var mode = graphics.CompositingMode;
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.DrawImageUnscaled(_settled!, 0, 0);
            graphics.CompositingMode = mode;
            return;
        }

        _background.Draw(graphics, _viewport, fast: true);
        if (!_moving)
        {
            // Lần đầu mở, hoặc khung nhìn đổi bằng mã: vẽ mịn ở nhịp sau, không chặn lần vẽ này
            _moving = true;
            _settleTimer.Start();
        }
    }

    private void ZoomByUser(double factor, Point? anchor = null)
    {
        var at = anchor ?? new Point(ClientSize.Width / 2, ClientSize.Height / 2);
        if (IsGeo)
        {
            // Giới hạn zoom trước khi phóng để điểm dưới con trỏ vẫn đứng yên khi chạm giới hạn
            var zoom = Math.Clamp(_viewport.Zoom + Math.Log2(factor), GeoView.MinZoom, MaxGeoZoom);
            factor = Math.Pow(2, zoom - _viewport.Zoom);
            if (Math.Abs(factor - 1) < 1e-9)
            {
                return;
            }
        }

        SetViewport(_viewport.ZoomAt(at, factor), moving: true);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    private void PanByKey(int x, int y)
    {
        SetViewport(_viewport.Pan(x * ClientSize.Width * KeyPanFraction, y * ClientSize.Height * KeyPanFraction), moving: true);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    private void SetViewport(Viewport viewport, bool moving)
    {
        if (viewport.IsGeo)
        {
            viewport = ConstrainGeo(viewport);
        }

        if (viewport == _viewport)
        {
            return;
        }

        if (_spread is not null && (!viewport.IsGeo || Math.Abs(viewport.Zoom - _viewport.Zoom) > 1e-9))
        {
            // Đổi zoom thì cụm tính lại: thôi xoè
            _spread = null;
        }

        _viewport = viewport;
        _moving = moving;
        _settleTimer.Stop();
        if (moving)
        {
            _settleTimer.Start();
        }

        ResetLayout();
        ViewportChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetLayout()
    {
        _layout = null;
        _baseLayout = null;
        Invalidate();
    }

    // ───────────── Bản đồ GIS (GIS-03)

    private int MaxGeoZoom => _geoView?.MaxZoom ?? GeoView.DefaultMaxZoom;

    /// <summary>Khung đang xem của bản đồ GIS (tâm, zoom, zoom tối đa của bản đồ) — nút "Lấy khung đang xem" (GIS-03b); null = không phải bản đồ GIS.</summary>
    public GeoView? CurrentGeoView
    {
        get
        {
            if (!IsGeo)
            {
                return null;
            }

            var (latitude, longitude) = WebMercator.ToLatLon(_viewport.Center);
            return new GeoView(latitude, longitude, _viewport.Zoom, MaxGeoZoom);
        }
    }

    /// <summary>Vĩ / kinh độ tại một điểm trong control (bản đồ GIS); null = không phải bản đồ GIS.</summary>
    public (double Latitude, double Longitude)? GeoAt(Point location) =>
        IsGeo ? WebMercator.ToLatLon(_viewport.ToMap(location)) : null;

    private Viewport DefaultGeoViewport()
    {
        var view = _geoView ?? GeoView.Vietnam;
        return Viewport.Geo(view.Latitude, view.Longitude, view.Zoom, ClientSize);
    }

    // Zoom 2 … zoom tối đa; tâm trong vùng Việt Nam nới thêm tâm mặc định của bản đồ (bản đồ đặt ở nơi khác vẫn xem được)
    private Viewport ConstrainGeo(Viewport viewport)
    {
        var zoom = Math.Clamp(viewport.Zoom, GeoView.MinZoom, MaxGeoZoom);
        var center = viewport.Center;
        var home = _geoView is { } view ? WebMercator.ToVec(view.Latitude, view.Longitude) : center;
        var northWest = WebMercator.ToVec(BoundsNorth, BoundsWest);
        var southEast = WebMercator.ToVec(BoundsSouth, BoundsEast);
        var x = Math.Clamp(center.X, Math.Min(northWest.X, home.X), Math.Max(southEast.X, home.X));
        var y = Math.Clamp(center.Y, Math.Min(northWest.Y, home.Y), Math.Max(southEast.Y, home.Y));
        return Math.Abs(zoom - viewport.Zoom) < 1e-12 && x == center.X && y == center.Y
            ? viewport
            : Viewport.Geo(new MapVec(x, y), zoom, viewport.View);
    }

    private void SetTiles(GeoTiles? tiles)
    {
        if (ReferenceEquals(_tiles, tiles))
        {
            return;
        }

        if (_tiles is not null)
        {
            _tiles.TileArrived -= Tiles_TileArrived;
        }

        _tiles = tiles;
        if (tiles is not null)
        {
            tiles.TileArrived += Tiles_TileArrived;
        }
    }

    // Luồng nền: gộp nhiều ô về liền nhau thành một lần vẽ lại trên luồng giao diện
    private void Tiles_TileArrived(object? sender, EventArgs e)
    {
        if (!IsHandleCreated || Interlocked.Exchange(ref _tileRepaintQueued, 1) == 1)
        {
            return;
        }

        try
        {
            BeginInvoke(() =>
            {
                Volatile.Write(ref _tileRepaintQueued, 0);
                Invalidate();
            });
        }
        catch (InvalidOperationException)
        {
            // Control vừa huỷ handle (đóng trang): không còn gì để vẽ
            Volatile.Write(ref _tileRepaintQueued, 0);
        }
    }

    private MapLayout CreateLayout()
    {
        var measure = new MeasureOnly(_cache);
        var options = new LayoutOptions(DeviceDpi / 96.0, _showLabels, Editing: _edit is not null);
        var layout = _baseLayout = MapLayout.Create(_scene, _viewport, measure, options);
        _clusterMarks = [];
        if (!IsGeo || _edit is not null)
        {
            return layout;
        }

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
        var spacing = (float)(SpreadSpacing * options.DpiScale);
        foreach (var cluster in clusters.Clusters)
        {
            if (_spread is { } spread && cluster.Members.Any(m => spread.Contains(m.Item.Key)))
            {
                var places = MapClusters.SpreadPositions(cluster.Center, cluster.Members.Length, spacing);
                for (var i = 0; i < places.Length; i++)
                {
                    moved[cluster.Members[i].Item.Key] = _viewport.ToMap(places[i]);
                }

                continue;
            }

            var key = new SceneKey(SceneItemKind.Link, Guid.Empty, -(marks.Count + 1));
            foreach (var member in cluster.Members)
            {
                clustered.Add(member.Item.Key);
            }

            _clusterMarks[key] = cluster;
            marks.Add(new SceneItem(key, _viewport.ToMap(cluster.Center), new SceneLabel(string.Empty, true, MapLimits.DefaultFontSize, null), cluster.State,
                IconShapes.ClusterIcon, ClusterIconSize, Badge: cluster.Members.Length));
        }

        var items = _scene.Items
            .Where(i => !clustered.Contains(i.Key))
            .Select(i => moved.TryGetValue(i.Key, out var at) ? i with { Position = at } : i)
            .Concat(marks.OrderBy(m => m.State == SceneState.Alarm));
        return MapLayout.Create(new MapScene(_scene.ImageSize, [.. items]), _viewport, measure, options);
    }

    private void ExpandCluster(MapCluster cluster)
    {
        var expansion = MapClusters.Expand(cluster, _viewport.Zoom, MaxGeoZoom, MapClusters.CellPixels(SceneLayout));
        if (expansion.Spread)
        {
            _spread = [.. cluster.Members.Select(m => m.Item.Key)];
            ResetLayout();
            return;
        }

        var center = new MapVec(cluster.Members.Average(m => m.Item.Position.X), cluster.Members.Average(m => m.Item.Position.Y));
        SetViewport(Viewport.Geo(center, expansion.Zoom, ClientSize), moving: true);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    private bool CenterOnGeo(SceneKey key)
    {
        _ = SceneLayout;
        if (_baseLayout?.Find(key) is not { } item)
        {
            return false;
        }

        var target = item.HasFence ? _viewport.ToMap(item.Center) : item.Item.Position;
        var zoom = Math.Max(_viewport.Zoom, AlarmZoom);
        if (!item.HasFence)
        {
            var others = _baseLayout.Items.Where(i => !i.HasFence && i.Item.Key != key).Select(i => i.Item.Position);
            var separation = MapClusters.SeparationZoom(target, others, MapClusters.CellPixels(_baseLayout));
            zoom = Math.Max(zoom, double.IsFinite(separation) ? separation : MaxGeoZoom);
        }

        _spread = null;
        SetViewport(Viewport.Geo(target, Math.Min(zoom, MaxGeoZoom), ClientSize), moving: false);
        _ = SceneLayout;
        if (_clusterMarks.Values.FirstOrDefault(c => c.Contains(key)) is { } cluster)
        {
            // Ở zoom tối đa vẫn chung cụm: xoè cụm đó để thấy mục
            _spread = [.. cluster.Members.Select(m => m.Item.Key)];
            ResetLayout();
        }

        return true;
    }

    private void PaintAttribution(Graphics graphics)
    {
        _attributionFont ??= new Font(Font.FontFamily, 7.5f, FontStyle.Regular, GraphicsUnit.Point);
        // Ghi công theo nguồn đang vẽ (VMC-2): Google / OpenStreetMap
        var attribution = InternetTileProvider.AttributionOf(_tiles?.Basemap ?? CmsAlarmNext.Core.Maps.Model.GeoBasemap.MapServer);
        var size = graphics.MeasureString(attribution, _attributionFont);
        var box = new RectangleF(ClientSize.Width - size.Width - 6, ClientSize.Height - size.Height - 2, size.Width + 6, size.Height + 2);
        using var back = new SolidBrush(Color.FromArgb(170, 20, 24, 28));
        using var text = new SolidBrush(Color.FromArgb(225, 230, 232));
        graphics.FillRectangle(back, box);
        graphics.DrawString(attribution, _attributionFont, text, box.X + 3, box.Y + 1);
    }

    private void DropSettled()
    {
        _settled?.Dispose();
        _settled = null;
        _settledViewport = null;
    }

    private void UpdateBlink()
    {
        var needed = Visible && _scene.Items.Any(i => MapStyle.Of(i.State).Blink);
        if (needed != _blinkTimer.Enabled)
        {
            _blinkOn = true;
            _blinkTimer.Enabled = needed;
            Invalidate();
        }
    }

    private SceneKey? HitKey(Point location) => HitTester.Test(SceneLayout, location) is { IsHit: true } hit ? hit.Key : null;

    private void SetHover(SceneKey? key)
    {
        if (_hover != key)
        {
            _hover = key;
            Cursor = key is null ? Cursors.Default : Cursors.Hand;
            HoverChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // null = không biết ⇒ vẽ cả hình chữ nhật bao quanh
    private RectangleF[]? UpdateRegion()
    {
        var handle = CreateRectRgn(0, 0, 0, 0);
        if (handle == 0)
        {
            return null;
        }

        try
        {
            if (GetUpdateRgn(Handle, handle, erase: false) <= NullRegion)
            {
                return null;
            }

            using var region = Region.FromHrgn(handle);
            using var identity = new Matrix();
            return region.GetRegionScans(identity) is { Length: > 0 } scans ? scans : null;
        }
        finally
        {
            DeleteObject(handle);
        }
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);

    [DllImport("user32.dll")]
    private static extern int GetUpdateRgn(nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool erase);

    private sealed class MeasureOnly(GdiMapCache cache) : ITextMeasurer
    {
        public SizeF Measure(string text, double fontSize, bool bold) => cache.Measure(text, fontSize, bold);
    }
}
