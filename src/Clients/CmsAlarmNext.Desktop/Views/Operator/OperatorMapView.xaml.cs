using System.ComponentModel;
using System.IO;
using System.Windows;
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
/// (GIS-05) — giải mã ảnh nền / icon ở luồng nền, mở / cập nhật cảnh, đưa mục vào giữa khi nhảy / tìm, dải báo nền GIS lỗi, menu "Thử báo động",
/// thanh vĩ / kinh độ dưới con trỏ (Ctrl + bấm để chép — GIS-05b).
/// Luật (chọn bản đồ, tự chuyển, thử lại) ở ViewModel.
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
        _geo.PreviewMouseLeftButtonDown += OnGeoPreviewMouseDown;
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
        }

        _viewModel = viewModel;
        _openedMap = null;
        _background = null;
        _decoding = null;
        _pendingCenter = null;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.CenterRequested += OnCenterRequested;
            _map.ShowLabels = _viewModel.ShowLabels;
            _geo.ShowLabels = _viewModel.ShowLabels;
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
            case nameof(OperatorMapViewModel.GeoSettings):
            case nameof(OperatorMapViewModel.TileBaseUrl):
            case nameof(OperatorMapViewModel.BrightTiles):
                ApplyGeoSettings();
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
            }
            else
            {
                _geo.UpdateScene(vm.Scene);
            }
        }
        else if (mapId != _openedMap)
        {
            _openedMap = mapId;
            _background = null;
            _map.Open(vm.Scene, null);
        }
        else
        {
            _map.UpdateScene(vm.Scene);
        }

        UpdateTileBanner();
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
        _geo.SetTileSource(vm?.TileBaseUrl, vm?.BrightTiles == true ? GeoTileStyle.Bright : GeoTileStyle.Dark, vm?.GeoSettings?.Attribution);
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

    private void OnGeoPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            CopyLatLon(e.GetPosition(_geo));
            e.Handled = true;
        }
    }

    private void UpdateTileBanner()
    {
        var failing = IsGeoOpen && _geo.IsTileFailing;
        TileBanner.Visibility = failing ? Visibility.Visible : Visibility.Collapsed;
        TileBannerText.Text = failing && Localizer is { } localizer
            ? DisplayFormat.Format(localizer, "Map_GeoTilesFailed", _geo.TileBaseUrl)
            : string.Empty;
    }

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
