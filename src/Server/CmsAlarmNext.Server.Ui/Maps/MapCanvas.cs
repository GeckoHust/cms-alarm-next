using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CmsAlarmNext.MapView;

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

    internal MapLayout SceneLayout => _layout ??= MapLayout.Create(_scene, _viewport, new MeasureOnly(_cache), new LayoutOptions(DeviceDpi / 96.0, _showLabels, Editing: _edit is not null));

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
        _background = background;
        _scene = scene;
        DropSettled();
        SetViewport(Viewport.Fit(scene.ImageSize, ClientSize), moving: false);
        ResetLayout();
        UpdateBlink();
        SetHover(null);
    }

    /// <summary>Thay cảnh (trạng thái, mục) của bản đồ đang mở, giữ khung nhìn. Ảnh đổi kích thước thì về vừa khung.</summary>
    public void UpdateScene(MapScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.ImageSize != _scene.ImageSize)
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

    public void ZoomIn() => ZoomByUser(WheelFactor);

    public void ZoomOut() => ZoomByUser(1 / WheelFactor);

    public void FitToView() => SetViewport(_viewport.FitToView(), moving: false);

    /// <summary>Đưa một mục vào giữa khung (nhảy theo báo động). false = mục không có trên bản đồ đang mở.</summary>
    public bool CenterOn(SceneKey key)
    {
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
        else if (HitKey(e.Location) is { } key)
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
            if (!_panning && HitKey(e.Location) is { } key)
            {
                ItemClick?.Invoke(this, new MapItemEventArgs(key, e.Location));
            }

            _panning = false;
        }
        else if (e.Button == MouseButtons.Right && HitKey(e.Location) is { } key)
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
        ZoomByUser(Math.Pow(WheelFactor, (double)e.Delta / WheelNotch), e.Location);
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

        PaintBackground(graphics);
        _cache.SetDpi(DeviceDpi);
        MapPainter.Paint(new GdiMapCanvas(graphics, _cache), SceneLayout, dirty, _edit?.Paint(_blinkOn) ?? new PaintOptions(_blinkOn));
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
        if (viewport == _viewport)
        {
            return;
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
        Invalidate();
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
