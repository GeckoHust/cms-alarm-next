using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CmsAlarmNext.MapView;
using DPointF = System.Drawing.PointF;
using DSizeF = System.Drawing.SizeF;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>Mục được bấm trên bản đồ.</summary>
internal sealed class MapItemEventArgs(SceneKey key, Point location) : EventArgs
{
    public SceneKey Key { get; } = key;

    /// <summary>Vị trí con trỏ trong control (DIP).</summary>
    public Point Location { get; } = location;
}

/// <summary>
/// Control xem mặt bằng của client WPF (TB-09): ảnh nền + cảnh vẽ bằng bộ vẽ dùng chung (<see cref="MapPainter"/> qua <see cref="WpfMapCanvas"/>), lăn để phóng
/// (15 % một nấc, như VMSPro — VMC-1), kéo để dời, bấm / bấm đúp / chuột phải trên mục, Ctrl + kéo chọn vùng, nhảy tới mục = trượt mượt + vòng đỏ,
/// kéo giãn ảnh đầy khung (<see cref="Stretch"/>). Chỉ xem — không sửa.
/// <para>
/// Nhấp nháy hai lớp: cảnh được ghi sẵn hai bản (pha sáng, pha tối) vào hai lớp; mỗi nhịp chỉ đổi lớp hiện, không ghi lại. Đang kéo / lăn thì biến đổi bản ghi cũ,
/// dừng tay một lúc mới ghi lại theo khung nhìn mới (như "settle" của Server UI). Vòng đỏ và khung chọn vẽ ở lớp trên cùng, vẽ lại mỗi khung hình khi đang nháy.
/// </para>
/// </summary>
internal sealed class FloorMapView : FrameworkElement
{
    internal const int BlinkMilliseconds = 500;
    internal const int SettleMilliseconds = 150;

    /// <summary>Một nấc lăn / một lần bấm ± (như <c>ZoomFactor</c> của VMSPro).</summary>
    internal const double WheelFactor = 1.15;

    private const double DragThreshold = 4;
    private const int WheelNotch = 120;
    private const double KeyPanFraction = 0.1;

    /// <summary>Thời gian trượt tới mục mặc định cho control mới (bộ test đặt 0 = nhảy thẳng).</summary>
    internal static TimeSpan DefaultFlyDuration { get; set; } = TimeSpan.FromMilliseconds(1000);

    private static readonly SolidColorBrush EmptyBrush = Frozen(new SolidColorBrush(Color.FromRgb(
        MapStyle.EmptyBackground.R, MapStyle.EmptyBackground.G, MapStyle.EmptyBackground.B)));

    private readonly VisualCollection _layers;
    private readonly DrawingVisual _backgroundLayer = new();
    private readonly DrawingVisual _onLayer = new();
    private readonly DrawingVisual _offLayer = new();
    private readonly DrawingVisual _overlayLayer = new();
    private readonly MapSelection _selection = new();
    private readonly DispatcherTimer _blinkTimer;
    private readonly DispatcherTimer _settleTimer;
    private readonly WpfMapCache _cache = new();
    private MapScene _scene = MapScene.Empty;
    private BitmapSource? _background;
    private Viewport _viewport;
    private Viewport? _recorded;
    private MapLayout? _layout;
    private bool _showLabels = true;
    private bool _blinkOn = true;
    private bool _hasBlink;
    private Point? _pressed;
    private Point _panFrom;
    private bool _panning;
    private SceneKey? _hover;
    private bool _stretch;
    private Fly? _fly;
    private SceneKey? _focus;
    private long _focusSince;
    private bool _animating;

    public FloorMapView()
    {
        _layers = new VisualCollection(this) { _backgroundLayer, _offLayer, _onLayer, _overlayLayer };
        RenderOptions.SetBitmapScalingMode(_backgroundLayer, BitmapScalingMode.HighQuality);
        _viewport = Viewport.Fit(_scene.ImageSize, new DSizeF(1, 1));
        _blinkTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(BlinkMilliseconds) };
        _blinkTimer.Tick += (_, _) => Blink();
        _settleTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(SettleMilliseconds) };
        _settleTimer.Tick += (_, _) => Settle();
        Focusable = true;
        ClipToBounds = true;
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

    /// <summary>Ctrl + kéo xong một vùng: các mục có tâm trong vùng.</summary>
    public event EventHandler<MapSelectionEventArgs>? AreaSelected;

    public SceneKey? HoveredItem => _hover;

    /// <summary>Kéo giãn ảnh nền đầy khung (không giữ tỉ lệ ảnh; mục vẫn đúng chỗ trên ảnh). false = vừa khung giữ tỉ lệ.</summary>
    public bool Stretch
    {
        get => _stretch;
        set
        {
            if (_stretch != value)
            {
                _stretch = value;
                StopFly();
                SetViewport(Viewport.Fit(ImageFor(ViewSize), ViewSize), moving: false, force: true);
            }
        }
    }

    /// <summary>Thời gian trượt tới mục (≤ 0 = nhảy thẳng).</summary>
    internal TimeSpan FlyDuration { get; set; } = DefaultFlyDuration;

    /// <summary>Mục đang có vòng đỏ (vừa nhảy tới); null = không có.</summary>
    public SceneKey? FocusedItem => _focus;

    public bool IsFlying => _fly is not null;

    /// <summary>Tâm vòng đỏ (DIP); null = không có hoặc mục không còn trên bản đồ.</summary>
    internal Point? FocusCenter => _focus is { } focus && SceneLayout.Find(focus) is { } item ? new Point(item.Center.X, item.Center.Y) : null;

    internal bool IsFocusPulsing => _focus is not null && Stopwatch.GetElapsedTime(_focusSince) < GeoMapView.FocusPulse * GeoMapView.FocusPulseCount;

    public Viewport Viewport => _viewport;

    public MapScene Scene => _scene;

    public bool ShowLabels
    {
        get => _showLabels;
        set
        {
            if (_showLabels != value)
            {
                _showLabels = value;
                Record();
            }
        }
    }

    /// <summary>Bố cục theo khung nhìn hiện tại — bấm chọn luôn đúng chỗ, kể cả khi bản ghi đang chờ ghi lại sau khi kéo.</summary>
    internal MapLayout SceneLayout => _layout ??= MapLayout.Create(_scene, _viewport, _cache, new LayoutOptions(1, _showLabels, Editing: false));

    internal bool IsBlinking => _blinkTimer.IsEnabled;

    internal bool BlinkOn => _blinkOn;

    /// <summary>Bản ghi khớp khung nhìn (không còn biến đổi tạm sau khi kéo).</summary>
    internal bool IsSettled => _recorded == _viewport;

    /// <summary>Số lần ghi cảnh (test: nháy không ghi lại).</summary>
    internal int Recordings { get; private set; }

    internal WpfMapCache Cache => _cache;

    protected override int VisualChildrenCount => _layers.Count;

    /// <summary>Mở một bản đồ: thay cảnh và ảnh nền (đã <c>Freeze</c>), đặt khung nhìn vừa khung.</summary>
    public void Open(MapScene scene, BitmapSource? background)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _scene = scene;
        _background = background;
        StopFly();
        _focus = null;
        _selection.Cancel();
        SetHover(null);
        SetViewport(Viewport.Fit(ImageFor(ViewSize), ViewSize), moving: false, force: true);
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
        Record();
        if (_hover is { } hovered && SceneLayout.Find(hovered) is null)
        {
            SetHover(null);
        }
    }

    /// <summary>Ảnh icon tự thêm (đã <c>Freeze</c>).</summary>
    public void SetCustomIcons(IReadOnlyDictionary<string, ImageSource> icons)
    {
        _cache.SetCustomIcons(icons);
        Record();
    }

    public void ZoomIn() => ZoomByUser(WheelFactor, null);

    public void ZoomOut() => ZoomByUser(1 / WheelFactor, null);

    public void FitToView()
    {
        StopFly();
        SetViewport(_viewport.FitToView(), moving: false);
    }

    /// <summary>
    /// Trượt mượt tới một mục (ít nhất vừa khung) rồi đánh dấu vòng đỏ — nhảy theo báo động, tìm mục, chọn vùng (như VMSPro: 1 s). false = mục không có trên bản đồ đang mở.
    /// </summary>
    public bool CenterOn(SceneKey key)
    {
        if (SceneLayout.Find(key) is not { } item)
        {
            return false;
        }

        var target = item.HasFence ? _viewport.ToMap(item.Center) : item.Item.Position;
        var to = _viewport.CenterOn(target, _viewport.FitScale);
        StopFly();
        ClearFocus();
        _fly = new Fly(_viewport.Center, _viewport.Scale, to.Center, to.Scale, key, Stopwatch.GetTimestamp());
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

    /// <summary>Thôi vòng đỏ (bấm chỗ trống).</summary>
    public void ClearFocus()
    {
        if (_focus is not null)
        {
            _focus = null;
            DrawOverlay();
        }
    }

    /// <summary>Đưa chuyến trượt tới tiến độ <paramref name="progress"/> (0…1, ease-in-out cubic). Tới 1 thì bật vòng đỏ. Bộ hẹn giờ khung hình gọi; test gọi trực tiếp.</summary>
    internal void AdvanceFly(double progress)
    {
        if (_fly is not { } fly)
        {
            return;
        }

        var eased = MapEasing.InOutCubic(progress);
        var center = new MapVec(fly.FromCenter.X + ((fly.ToCenter.X - fly.FromCenter.X) * eased), fly.FromCenter.Y + ((fly.ToCenter.Y - fly.FromCenter.Y) * eased));
        var scale = fly.FromScale + ((fly.ToScale - fly.FromScale) * eased);
        if (progress < 1)
        {
            SetViewport(_viewport.ZoomTo(scale).CenterOn(center), moving: true);
            return;
        }

        _fly = null;
        SetViewport(_viewport.ZoomTo(fly.ToScale).CenterOn(fly.ToCenter), moving: false);
        _focus = fly.Key;
        _focusSince = Stopwatch.GetTimestamp();
        UpdateAnimation();
        DrawOverlay();
    }

    /// <summary>Một nhịp nháy (bộ hẹn giờ gọi; test gọi trực tiếp): chỉ đổi lớp hiện.</summary>
    internal void Blink()
    {
        _blinkOn = !_blinkOn;
        ShowPhase();
    }

    /// <summary>Dừng tay: ghi lại cảnh theo khung nhìn mới (bộ hẹn giờ gọi; test gọi trực tiếp).</summary>
    internal void Settle()
    {
        _settleTimer.Stop();
        if (!IsSettled)
        {
            Record();
        }
    }

    protected override Visual GetVisualChild(int index) => _layers[index];

    protected override void OnRender(DrawingContext drawingContext)
    {
        // Nền trong suốt: bấm vào chỗ trống vẫn tới control (dời, bỏ chọn)
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (sizeInfo.NewSize is { Width: > 0, Height: > 0 })
        {
            // Kéo giãn: tỉ lệ ảnh theo khung ⇒ đổi cỡ thì vừa khung lại
            var refit = _recorded is null || _stretch;
            SetViewport(refit ? Viewport.Fit(ImageFor(ViewSize), ViewSize) : _viewport.Resize(ViewSize), moving: !refit, force: refit);
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _cache.SetPixelsPerDip(newDpi.PixelsPerDip);
        Record();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var at = e.GetPosition(this);
        if (e.ClickCount == 2)
        {
            _pressed = null;
            if (ItemAt(at) is { } key)
            {
                ItemDoubleClick?.Invoke(this, new MapItemEventArgs(key, at));
            }

            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            // Ctrl + kéo = chọn vùng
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
        base.OnMouseMove(e);
        var at = e.GetPosition(this);
        if (_selection.IsActive)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                _selection.Move(at);
                DrawOverlay();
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
                SetViewport(_viewport.Pan(at.X - _panFrom.X, at.Y - _panFrom.Y), moving: true);
                _panFrom = at;
                UserMoved?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        SetHover(ItemAt(at));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        var at = e.GetPosition(this);
        if (_selection.IsActive)
        {
            var area = _selection.End(at);
            ReleaseMouseCapture();
            DrawOverlay();
            if (area is { } rect)
            {
                AreaSelected?.Invoke(this, new MapSelectionEventArgs(MapSelection.ItemsIn(SceneLayout, rect)));
            }

            e.Handled = true;
            return;
        }

        var clicked = _pressed is not null && !_panning;
        (_pressed, _panning) = (null, false);
        ReleaseMouseCapture();
        if (clicked && ItemAt(at) is { } key)
        {
            ItemClick?.Invoke(this, new MapItemEventArgs(key, at));
        }
        else if (clicked)
        {
            // Bấm chỗ trống: thôi vòng đỏ
            ClearFocus();
        }

        e.Handled = true;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        var at = e.GetPosition(this);
        if (ItemAt(at) is { } key)
        {
            ItemContext?.Invoke(this, new MapItemEventArgs(key, at));
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // Mất chuột giữa chừng (hộp thoại bật lên): thôi kéo / chọn vùng
        _pressed = null;
        _panning = false;
        if (_selection.IsActive)
        {
            _selection.Cancel();
            DrawOverlay();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(null);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomByUser(Math.Pow(WheelFactor, (double)e.Delta / WheelNotch), e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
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

    private DSizeF ViewSize => new((float)Math.Max(1, ActualWidth), (float)Math.Max(1, ActualHeight));

    /// <summary>Mục tại một điểm trong control (DIP); null = không có.</summary>
    internal SceneKey? ItemAt(Point at) => HitTester.Test(SceneLayout, new DPointF((float)at.X, (float)at.Y)) is { IsHit: true } hit ? hit.Key : null;

    private void ZoomByUser(double factor, Point? anchor)
    {
        StopFly();
        var at = anchor ?? new Point(ActualWidth / 2, ActualHeight / 2);
        SetViewport(_viewport.ZoomAt(new DPointF((float)at.X, (float)at.Y), factor), moving: true);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    private void PanByKey(int x, int y)
    {
        StopFly();
        SetViewport(_viewport.Pan(x * ActualWidth * KeyPanFraction, y * ActualHeight * KeyPanFraction), moving: true);
        UserMoved?.Invoke(this, EventArgs.Empty);
    }

    private void SetViewport(Viewport viewport, bool moving, bool force = false)
    {
        if (viewport == _viewport && !force)
        {
            return;
        }

        _viewport = viewport;
        _layout = null;
        DrawBackground();
        if (moving && _recorded is not null)
        {
            // Dời / phóng bản ghi cũ ngay, ghi lại khi dừng tay
            TransformRecorded();
            _settleTimer.Stop();
            _settleTimer.Start();
        }
        else
        {
            _settleTimer.Stop();
            Record();
        }

        DrawOverlay();
        ViewportChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Kích thước ảnh cho khung nhìn: ảnh thật, hoặc (kéo giãn) cùng chiều rộng với tỉ lệ của khung.</summary>
    private System.Drawing.SizeF ImageFor(DSizeF view) =>
        _stretch ? new System.Drawing.SizeF(_scene.ImageSize.Width, _scene.ImageSize.Width * view.Height / view.Width) : _scene.ImageSize;

    /// <summary>Lớp trên cùng: vòng đỏ + khung chọn vùng (nhẹ — vẽ lại mỗi lần khung nhìn đổi / mỗi khung hình khi nháy).</summary>
    private void DrawOverlay()
    {
        using var context = _overlayLayer.RenderOpen();
        if (FocusCenter is { } center)
        {
            FocusRing.Draw(context, center, GeoMapView.FocusRingSize, Stopwatch.GetElapsedTime(_focusSince));
        }

        _selection.Draw(context);
    }

    private void StopFly() => _fly = null;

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
            AdvanceFly(FlyDuration <= TimeSpan.Zero ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(fly.Started) / FlyDuration));
        }
        else
        {
            DrawOverlay();
        }

        UpdateAnimation();
    }

    private void DrawBackground()
    {
        using var context = _backgroundLayer.RenderOpen();
        context.DrawRectangle(EmptyBrush, null, new Rect(0, 0, ViewSize.Width, ViewSize.Height));
        if (_background is not null)
        {
            var bounds = _viewport.ImageBounds;
            context.DrawImage(_background, new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
        }
    }

    /// <summary>Ghi cảnh theo khung nhìn hiện tại: pha sáng luôn; pha tối chỉ khi có mục nháy.</summary>
    private void Record()
    {
        _layout = null;
        _cache.SetPixelsPerDip(VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var layout = SceneLayout;
        // Ghi cả một khung quanh vùng nhìn: kéo ngắn không lộ chỗ trống trước khi ghi lại
        var view = ViewSize;
        var all = new[] { new System.Drawing.RectangleF(-view.Width, -view.Height, view.Width * 3, view.Height * 3) };
        _hasBlink = layout.Items.Any(i => MapStyle.Of(i.Item.State).Blink);
        Paint(_onLayer, layout, all, blinkOn: true);
        if (_hasBlink)
        {
            Paint(_offLayer, layout, all, blinkOn: false);
        }
        else
        {
            _offLayer.RenderOpen().Close();
        }

        _onLayer.Transform = null;
        _offLayer.Transform = null;
        _recorded = _viewport;
        Recordings++;
        UpdateBlink();
        ShowPhase();
    }

    private void Paint(DrawingVisual layer, MapLayout layout, System.Drawing.RectangleF[] clip, bool blinkOn)
    {
        using var context = layer.RenderOpen();
        MapPainter.Paint(new WpfMapCanvas(context, _cache), layout, clip, new PaintOptions(blinkOn));
    }

    private void TransformRecorded()
    {
        var recorded = _recorded!;
        var k = _viewport.Scale / recorded.Scale;
        var transform = new MatrixTransform(k, 0, 0, k, _viewport.OffsetX - (recorded.OffsetX * k), _viewport.OffsetY - (recorded.OffsetY * k));
        transform.Freeze();
        _onLayer.Transform = transform;
        _offLayer.Transform = transform;
    }

    private void ShowPhase()
    {
        var off = _hasBlink && !_blinkOn;
        _onLayer.Opacity = off ? 0 : 1;
        _offLayer.Opacity = off ? 1 : 0;
    }

    private void UpdateBlink()
    {
        var needed = IsVisible && _hasBlink;
        if (needed != _blinkTimer.IsEnabled)
        {
            _blinkOn = true;
            _blinkTimer.IsEnabled = needed;
            ShowPhase();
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

    private sealed record Fly(MapVec FromCenter, double FromScale, MapVec ToCenter, double ToScale, SceneKey Key, long Started);

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
