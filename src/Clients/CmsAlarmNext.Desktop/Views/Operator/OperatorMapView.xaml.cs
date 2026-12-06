using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CmsAlarmNext.Desktop.Maps;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Desktop.Views.Operator;

/// <summary>
/// Tab Bản đồ của màn trực ban (TB-10). Code-behind chỉ nối ViewModel với control vẽ <see cref="FloorMapView"/> (TB-09): giải mã ảnh nền / icon ở luồng nền,
/// mở / cập nhật cảnh, đưa mục vào giữa khi nhảy, menu "Thử báo động". Luật (chọn bản đồ, tự chuyển, thử lại) ở ViewModel.
/// </summary>
public partial class OperatorMapView : UserControl
{
    private readonly FloorMapView _map = new() { Focusable = true };
    private OperatorMapViewModel? _viewModel;
    private Guid? _openedMap;
    private BitmapSource? _background;
    private byte[]? _decoding;
    private SceneKey? _pendingCenter;

    public OperatorMapView()
    {
        InitializeComponent();
        MapHost.Child = _map;
        _map.ItemDoubleClick += (_, e) => _viewModel?.OpenItem(e.Key);
        _map.ItemContext += OnItemContext;
        _map.HoverChanged += (_, _) => _map.ToolTip = HoverText();
        _map.SizeChanged += (_, _) => TryCenterPending();
        DataContextChanged += (_, e) => Attach(e.NewValue as OperatorMapViewModel);
        Loaded += (_, _) => Attach(DataContext as OperatorMapViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    /// <summary>Control vẽ (test kiểm cảnh / ảnh đã đưa vào).</summary>
    internal FloorMapView Canvas => _map;

    internal BitmapSource? BackgroundImage => _background;

    /// <summary>Đang chờ giải mã ảnh nền.</summary>
    internal bool IsDecoding => _decoding is not null;

    /// <summary>Còn mục chờ đưa vào giữa (chưa vẽ được).</summary>
    internal bool CenterPending => _pendingCenter is not null;

    private ILocalizer? Localizer => TryFindResource("Loc") as ILocalizer;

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
        if (mapId != _openedMap)
        {
            _openedMap = mapId;
            _background = null;
            _map.Open(vm.Scene, null);
        }
        else
        {
            _map.UpdateScene(vm.Scene);
        }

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
    }

    private void OnCenterRequested(object? sender, SceneKey key)
    {
        _pendingCenter = key;
        TryCenterPending();
    }

    // Chưa vẽ được (tab đang ẩn, ảnh nền đang tải) thì giữ lại, làm khi control có kích thước / có cảnh mới
    private void TryCenterPending()
    {
        if (_pendingCenter is { } key && _map.ActualWidth > 0 && _map.ActualHeight > 0 && !IsDecoding && _map.CenterOn(key))
        {
            _pendingCenter = null;
        }
    }

    private string? HoverText() =>
        _map.HoveredItem is { } key && _map.Scene.Items.FirstOrDefault(i => i.Key == key) is { } item && item.Label.Text.Length > 0 ? item.Label.Text : null;

    private void OnItemContext(object? sender, MapItemEventArgs e)
    {
        if (_viewModel is not { CanTestAlarm: true } vm || e.Key.Kind != SceneItemKind.Input)
        {
            return;
        }

        var key = e.Key;
        var test = new MenuItem { Header = Localizer?["Map_TestAlarm"] ?? "Map_TestAlarm" };
        test.Click += async (_, _) => await vm.TestAlarmAsync(key);
        var menu = new ContextMenu { PlacementTarget = _map };
        menu.Items.Add(test);
        menu.IsOpen = true;
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => _map.ZoomIn();

    private void OnZoomOut(object sender, RoutedEventArgs e) => _map.ZoomOut();

    private void OnFit(object sender, RoutedEventArgs e) => _map.FitToView();
}
