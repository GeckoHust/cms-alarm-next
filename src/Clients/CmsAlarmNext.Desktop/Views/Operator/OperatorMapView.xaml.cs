using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Maps;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Desktop.Views.Operator;

/// <summary>
/// Tab Bản đồ của màn trực ban (TB-10). Code-behind chỉ nối ViewModel với control vẽ: mặt bằng <see cref="FloorMapView"/> (TB-09), GIS <see cref="GeoMapView"/>
/// (GIS-05) — giải mã ảnh nền / icon ở luồng nền, mở / cập nhật cảnh, bay tới mục khi nhảy / tìm / chọn dòng, dải báo nền GIS lỗi, menu "Thử báo động",
/// thanh vĩ / kinh độ dưới con trỏ (Ctrl + bấm để chép — GIS-05b), cột nút nổi, mức phóng, gợi ý thao tác (bố cục theo VMSPro.Client — VMC-1).
/// Luật (chọn bản đồ, tự chuyển, thử lại, kết quả chọn vùng) ở ViewModel.
/// </summary>
public partial class OperatorMapView : UserControl
{
    private readonly FloorMapView _map = new() { Focusable = true };
    private readonly GeoMapView _geo = new();
    private OperatorMapViewModel? _viewModel;
    private Guid? _openedMap;
    private BitmapSource? _background;
    private byte[]? _decoding;
    private SceneKey? _pendingCenter;
    private CancellationTokenSource? _prefetch;

    /// <summary>Gợi ý thao tác hiện chừng này rồi mờ dần (mỗi lần mở bản đồ GIS).</summary>
    internal static readonly TimeSpan NavHintDuration = TimeSpan.FromSeconds(5);

    public OperatorMapView()
    {
        InitializeComponent();
        MapHost.Child = _map;
        GeoHost.Child = _geo;
        _map.ItemDoubleClick += (_, e) => _viewModel?.OpenItem(e.Key);
        _map.ItemContext += OnItemContext;
        _map.HoverChanged += (_, _) => _map.ToolTip = HoverText(_map.HoveredItem, _map.Scene);
        _map.SizeChanged += (_, _) => TryCenterPending();
        _geo.ItemDoubleClick += (_, e) => _viewModel?.OpenItem(e.Key);
        _geo.ItemContext += OnItemContext;
        _geo.HoverChanged += (_, _) => _geo.ToolTip = HoverText(_geo.HoveredItem, _geo.Scene);
        _geo.SizeChanged += (_, _) => TryCenterPending();
        _geo.TileHealthChanged += (_, _) => UpdateTileBanner();
        _geo.MouseMove += (_, e) => ShowCursor(e.GetPosition(_geo));
        _geo.CtrlClick += (_, e) => CopyLatLon(e.Location);
        _geo.AreaSelected += (_, e) => _viewModel?.ShowSelection(e.Items);
        _geo.LocationStateChanged += (_, _) => UpdateLocationButton();
        _geo.ViewportChanged += (_, _) => UpdateZoomText();
        _map.AreaSelected += (_, e) => _viewModel?.ShowSelection(e.Items);
        _map.ViewportChanged += (_, _) => UpdateZoomText();
        DataContextChanged += (_, e) => Attach(e.NewValue as OperatorMapViewModel);
        Loaded += (_, _) => Attach(DataContext as OperatorMapViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    /// <summary>Control vẽ (test kiểm cảnh / ảnh đã đưa vào).</summary>
    internal FloorMapView Canvas => _map;

    /// <summary>Control vẽ bản đồ GIS (test).</summary>
    internal GeoMapView Geo => _geo;

    internal BitmapSource? BackgroundImage => _background;

    /// <summary>Chép chữ vào clipboard (test thay bằng hàm giả).</summary>
    internal Action<string> CopyText { get; set; } = Clipboard.SetText;

    /// <summary>Đang chờ giải mã ảnh nền.</summary>
    internal bool IsDecoding => _decoding is not null;

    /// <summary>Còn mục chờ đưa vào giữa (chưa vẽ được).</summary>
    internal bool CenterPending => _pendingCenter is not null;

    private ILocalizer? Localizer => TryFindResource("Loc") as ILocalizer;

    private bool IsGeoOpen => _viewModel?.Current?.Kind == MapKind.Geo;

    private void Attach(OperatorMapViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.CenterRequested -= OnCenterRequested;
            _viewModel.PlaceRequested -= OnPlaceRequested;
            _viewModel.GeoViewSaved -= OnGeoViewSaved;
        }

        // Rời view (đổi tab, đóng cửa sổ): dừng tải trước đang chạy
        _prefetch?.Cancel();
        _prefetch = null;

        _viewModel = viewModel;
        _openedMap = null;
        _background = null;
        _decoding = null;
        _pendingCenter = null;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.CenterRequested += OnCenterRequested;
            _viewModel.PlaceRequested += OnPlaceRequested;
            _viewModel.GeoViewSaved += OnGeoViewSaved;
            _map.ShowLabels = _viewModel.ShowLabels;
            _geo.ShowLabels = _viewModel.ShowLabels;
            _map.Stretch = _viewModel.FloorStretch;
            ApplyGeoSettings();
            ApplyIcons();
            ApplyImage();
            ApplyScene();
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(OperatorMapViewModel.Scene):
                ApplyScene();
                break;
            case nameof(OperatorMapViewModel.ImageData):
                ApplyImage();
                break;
            case nameof(OperatorMapViewModel.CustomIcons):
                ApplyIcons();
                break;
            case nameof(OperatorMapViewModel.ShowLabels):
                _map.ShowLabels = _viewModel?.ShowLabels ?? true;
                _geo.ShowLabels = _viewModel?.ShowLabels ?? true;
                break;
            case nameof(OperatorMapViewModel.FloorStretch):
                _map.Stretch = _viewModel?.FloorStretch ?? false;
                break;
            case nameof(OperatorMapViewModel.GeoSettings):
            case nameof(OperatorMapViewModel.TileBaseUrl):
            case nameof(OperatorMapViewModel.BrightTiles):
            case nameof(OperatorMapViewModel.Basemap):
                ApplyGeoSettings();
                break;
            case nameof(OperatorMapViewModel.IsOffline):
                _geo.SetOffline(_viewModel?.IsOffline == true);
                break;
        }
    }

    /// <summary>Bản đồ khác ⇒ mở (vừa khung, ảnh nền của bản đồ cũ bỏ); cùng bản đồ ⇒ thay cảnh, giữ khung nhìn.</summary>
    private void ApplyScene()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var mapId = vm.Current?.Id;
        if (vm.Current is { Kind: MapKind.Geo } geo)
        {
            if (mapId != _openedMap)
            {
                _openedMap = mapId;
                _background = null;
                _geo.Open(vm.Scene, geo.Geo);
                ShowNavHint();
            }
            else
            {
                _geo.SetHome(geo.Geo, atHome: false);   // khung mặc định có thể vừa đổi (lưu ở máy khác) — không dời khung đang xem
                _geo.UpdateScene(vm.Scene);
            }
        }
        else if (mapId != _openedMap)
        {
            _openedMap = mapId;
            _background = null;
            HideNavHint();
            _map.Open(vm.Scene, null);
        }
        else
        {
            _map.UpdateScene(vm.Scene);
        }

        UpdateTileBanner();
        UpdateLocationButton();
        UpdateZoomText();
        TryCenterPending();
    }

    private async void ApplyImage()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var data = vm.ImageData;
        var mapId = vm.Current?.Id;
        _decoding = data;
        if (data is null || mapId is not { } id)
        {
            return;
        }

        try
        {
            var image = await MapImageDecoder.DecodeAsync(data, CancellationToken.None);
            if (!ReferenceEquals(_decoding, data) || _viewModel?.Current?.Id != id)
            {
                return;   // đã đổi bản đồ / ảnh trong lúc giải mã
            }

            _decoding = null;
            _background = image;
            _openedMap = id;
            _map.Open(vm.Scene, image);
            vm.ReportImageDecoded(id, image.PixelWidth, image.PixelHeight);
            TryCenterPending();
        }
        catch (InvalidDataException ex)
        {
            if (ReferenceEquals(_decoding, data))
            {
                _decoding = null;
                _viewModel?.ReportImageInvalid(id, ex);
            }
        }
    }

    private void ApplyIcons()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var icons = new Dictionary<string, ImageSource>(StringComparer.Ordinal);
        foreach (var (key, data) in vm.CustomIcons)
        {
            try
            {
                icons[key] = MapImageDecoder.Decode(data);
            }
            catch (InvalidDataException)
            {
                // Icon hỏng: bộ vẽ dùng icon mặc định theo loại
            }
        }

        _map.SetCustomIcons(icons);
        _geo.SetCustomIcons(icons);
    }

    // Nền GIS: địa chỉ ghi đè của máy → địa chỉ Server trả; không có ⇒ không tải (vẫn hiện điểm). Kiểu tối / sáng theo máy (GIS-05b)
    private void ApplyGeoSettings()
    {
        var vm = _viewModel;
        _geo.SetTileSource(vm?.Basemap ?? MapBasemaps.MapServer, vm?.TileBaseUrl, vm?.BrightTiles == true ? GeoTileStyle.Bright : GeoTileStyle.Dark,
            vm?.GeoSettings?.Attribution);
        _geo.SetOffline(vm?.IsOffline == true);
        UpdateTileBanner();
    }

    /// <summary>Thanh toạ độ: "vĩ độ, kinh độ" tại điểm con trỏ trên bản đồ GIS (test gọi thẳng).</summary>
    internal void ShowCursor(Point at)
    {
        var (latitude, longitude) = _geo.GeoAt(at);
        CursorText.Text = GeoText.Format(latitude, longitude);
    }

    /// <summary>Ctrl + bấm trên bản đồ GIS (test gọi thẳng): chép "vĩ độ, kinh độ" tại điểm đó — như Server UI. Không dời / chọn mục.</summary>
    internal void CopyLatLon(Point at)
    {
        var (latitude, longitude) = _geo.GeoAt(at);
        var text = GeoText.Format(latitude, longitude);
        try
        {
            CopyText(text);
            CursorText.Text = Localizer is { } localizer ? DisplayFormat.Format(localizer, "Map_Copied", text) : text;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Clipboard đang bị ứng dụng khác giữ: báo trên thanh, bấm lại là được
            CursorText.Text = Localizer?["Map_CopyFailed"] ?? "Map_CopyFailed";
        }
    }

    /// <summary>Mức phóng ở cột nút: GIS "Zoom: 12.5", mặt bằng phần trăm so với vừa khung.</summary>
    private void UpdateZoomText()
    {
        if (IsGeoOpen)
        {
            var zoom = _geo.Viewport.Zoom.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            ZoomText.Text = Localizer is { } localizer ? DisplayFormat.Format(localizer, "Map_ZoomLevel", zoom) : zoom;
        }
        else
        {
            var viewport = _map.Viewport;
            ZoomText.Text = $"{Math.Round(viewport.Scale / viewport.FitScale * 100):0}%";
        }
    }

    /// <summary>Nút vị trí GIS: biểu tượng / gợi ý theo việc lần bấm tới sẽ làm (như VMSPro).</summary>
    private void UpdateLocationButton()
    {
        var fitNext = _geo.LocationState == GeoLocationState.Home && _geo.Scene.Items.Length > 0;
        LocationButton.Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = fitNext ? Wpf.Ui.Controls.SymbolRegular.ZoomFit24 : Wpf.Ui.Controls.SymbolRegular.MyLocation24 };
        var tip = Localizer?[fitNext ? "Map_LocationFit" : "Map_LocationHome"];
        LocationButton.ToolTip = tip;
        AutomationProperties.SetName(LocationButton, tip ?? string.Empty);
    }

    /// <summary>Gợi ý thao tác ở đáy bản đồ: hiện ngay, mờ dần sau <see cref="NavHintDuration"/>.</summary>
    private void ShowNavHint()
    {
        NavHint.Visibility = Visibility.Visible;
        // Hiện ngay, giữ nguyên NavHintDuration rồi mờ dần 0,8 s (giá trị gốc Opacity = 0 ⇒ không dùng BeginTime, phải có khung hình giữ)
        var fade = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(NavHintDuration)));
        fade.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(NavHintDuration + TimeSpan.FromMilliseconds(800))));
        fade.Completed += (_, _) =>
        {
            if (NavHint.Opacity == 0)
            {
                NavHint.Visibility = Visibility.Collapsed;
            }
        };
        NavHint.BeginAnimation(OpacityProperty, fade);
    }

    // Gợi ý chỉ cho GIS (có chép toạ độ): mở mặt bằng thì tắt ngay
    private void HideNavHint()
    {
        NavHint.BeginAnimation(OpacityProperty, null);
        NavHint.Opacity = 0;
        NavHint.Visibility = Visibility.Collapsed;
    }

    private void OnLocation(object sender, RoutedEventArgs e) => _geo.ToggleLocation();

    // Dòng kết quả chọn vùng: bấm / Enter ⇒ bay tới mục
    private void OnSelectionRowClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: MapItemRow row })
        {
            _viewModel?.GoToItemCommand.Execute(row);
        }
    }

    private void OnSelectionRowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is ListBoxItem { DataContext: MapItemRow row })
        {
            _viewModel?.GoToItemCommand.Execute(row);
            e.Handled = true;
        }
    }

    // Bản đồ con chưa đặt: bấm đúp để mở
    private void OnUnplacedMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement { DataContext: MapDto map })
        {
            _viewModel?.OpenMapCommand.Execute(map.Id);
            e.Handled = true;
        }
    }

    private void UpdateTileBanner()
    {
        var failing = IsGeoOpen && _geo.IsTileFailing;
        TileBanner.Visibility = failing ? Visibility.Visible : Visibility.Collapsed;
        TileBannerText.Text = failing && Localizer is { } localizer
            ? DisplayFormat.Format(localizer, "Map_GeoTilesFailed",
                _geo.Basemap == MapBasemaps.MapServer ? _geo.TileBaseUrl : _viewModel?.BasemapName ?? _geo.Basemap)
            : string.Empty;
    }

    /// <summary>Nút ghim (VMC-3): lưu tâm + zoom đang xem làm khung mặc định của bản đồ GIS (ViewModel hỏi xác nhận, ghi, báo kết quả).</summary>
    private async void OnSaveView(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not { CanSaveGeoView: true, IsSavingGeoView: false } vm || !IsGeoOpen)
        {
            return;
        }

        var (latitude, longitude, zoom) = _geo.CurrentView();
        await vm.SaveGeoViewAsync(latitude, longitude, zoom);
    }

    /// <summary>Đã lưu: khung đang xem chính là khung mặc định mới.</summary>
    private void OnGeoViewSaved(object? sender, MapGeoViewDto home)
    {
        if (IsGeoOpen)
        {
            _geo.SetHome(home, atHome: true);
        }
    }

    /// <summary>Tìm được địa điểm (Nominatim): bay tới trên bản đồ GIS đang mở.</summary>
    private void OnPlaceRequested(object? sender, GeoPlace place)
    {
        if (IsGeoOpen)
        {
            _geo.FlyTo(place.Latitude, place.Longitude);
        }
    }

    /// <summary>
    /// Tải trước nền Google của vùng đang xem và 3 mức phóng sâu hơn vào bộ đệm (VMC-2, như VMSPro). Quá
    /// <see cref="MapPrefetchResult.MaxTiles"/> ô ⇒ báo thu hẹp vùng, không tải.
    /// </summary>
    private async void OnPrefetch(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not { CanPrefetch: true } vm || !IsGeoOpen)
        {
            return;
        }

        IReadOnlyList<(GMap.NET.GPoint Tile, int Zoom)> tiles;
        try
        {
            tiles = _geo.PrefetchTiles(PrefetchLevels);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            vm.ReportPrefetch(new MapPrefetchResult(0, Error: ex.Message));
            return;
        }

        if (tiles.Count > MapPrefetchResult.MaxTiles)
        {
            vm.ReportPrefetch(new MapPrefetchResult(tiles.Count, TooMany: true));
            return;
        }

        var cts = new CancellationTokenSource();
        _prefetch = cts;
        vm.BeginPrefetch(tiles.Count);
        try
        {
            var failed = await _geo.PrefetchAsync(tiles, cts.Token);
            vm.ReportPrefetch(new MapPrefetchResult(tiles.Count, failed));
        }
        catch (OperationCanceledException)
        {
            vm.ReportPrefetch(new MapPrefetchResult(tiles.Count, Error: Localizer?["Map_PrefetchCancelled"] ?? "cancelled"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            vm.ReportPrefetch(new MapPrefetchResult(tiles.Count, Error: ex.Message));
        }
        finally
        {
            if (ReferenceEquals(_prefetch, cts))
            {
                _prefetch = null;
            }

            cts.Dispose();
        }
    }

    /// <summary>Số mức phóng sâu hơn mức đang xem được tải trước (cộng thêm chính mức đang xem).</summary>
    internal const int PrefetchLevels = 3;

    private void OnCenterRequested(object? sender, SceneKey key)
    {
        _pendingCenter = key;
        TryCenterPending();
    }

    // Chưa vẽ được (tab đang ẩn, ảnh nền đang tải) thì giữ lại, làm khi control có kích thước / có cảnh mới
    private void TryCenterPending()
    {
        if (_pendingCenter is not { } key)
        {
            return;
        }

        var centered = IsGeoOpen
            ? _geo.ActualWidth > 0 && _geo.ActualHeight > 0 && _geo.CenterOn(key)
            : _map.ActualWidth > 0 && _map.ActualHeight > 0 && !IsDecoding && _map.CenterOn(key);
        if (centered)
        {
            _pendingCenter = null;
        }
    }

    private static string? HoverText(SceneKey? hovered, MapScene scene) =>
        hovered is { } key && scene.Items.FirstOrDefault(i => i.Key == key) is { } item && item.Label.Text.Length > 0 ? item.Label.Text : null;

    private void OnItemContext(object? sender, MapItemEventArgs e)
    {
        if (_viewModel is not { CanTestAlarm: true } vm || e.Key.Kind != SceneItemKind.Input)
        {
            return;
        }

        var key = e.Key;
        var test = new MenuItem { Header = Localizer?["Map_TestAlarm"] ?? "Map_TestAlarm" };
        test.Click += async (_, _) => await vm.TestAlarmAsync(key);
        var menu = new ContextMenu { PlacementTarget = sender as UIElement ?? _map };
        menu.Items.Add(test);
        menu.IsOpen = true;
    }

    private void OnZoomIn(object sender, RoutedEventArgs e)
    {
        if (IsGeoOpen)
        {
            _geo.ZoomIn();
        }
        else
        {
            _map.ZoomIn();
        }
    }

    private void OnZoomOut(object sender, RoutedEventArgs e)
    {
        if (IsGeoOpen)
        {
            _geo.ZoomOut();
        }
        else
        {
            _map.ZoomOut();
        }
    }

    private void OnFit(object sender, RoutedEventArgs e)
    {
        if (IsGeoOpen)
        {
            _geo.FitToView();
        }
        else
        {
            _map.FitToView();
        }
    }
}
