using System.ComponentModel;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>Thử địa chỉ Map Server (hộp "Bản đồ Offline").</summary>
public interface IMapServerProbe
{
    /// <returns>null = Map Server trả lời; khác null = lý do lỗi (hiện cho người dùng).</returns>
    Task<string?> ProbeAsync(string baseUrl, CancellationToken cancellationToken);
}

/// <summary>Mở hộp "Bản đồ Offline" dạng modal (cài ở Desktop). true = đã lưu.</summary>
public interface IOfflineMapDialog
{
    bool Show(OfflineMapViewModel viewModel);
}

/// <summary>
/// Hộp "Bản đồ Offline" (VMC-2, như <c>OfflineMapConfigDialog</c> của VMSPro — thay tab "Bản đồ" của hộp Cài đặt, Q6): địa chỉ Map Server của máy (trống = theo Server),
/// nút Thử, kiểu nền sáng / tối, xoá bộ đệm nền. Địa chỉ / kiểu chỉ áp khi Lưu; xoá bộ đệm làm ngay.
/// </summary>
public sealed partial class OfflineMapViewModel : ObservableObject, IDisposable
{
    private readonly ILocalizer _localizer;
    private readonly IPreferences _preferences;
    private readonly IMapTileCache? _tileCache;
    private readonly IMapServerProbe? _probe;
    private readonly CancellationTokenSource _lifetime = new();
    private string _mapServerText;
    private string? _mapServerErrorKey;
    private bool _saved;

    public OfflineMapViewModel(ILocalizer localizer, IPreferences preferences, IMapTileCache? tileCache = null, IMapServerProbe? probe = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(preferences);
        _localizer = localizer;
        _preferences = preferences;
        _tileCache = tileCache;
        _probe = probe;
        MapBrightTiles = preferences.Current.MapBrightTiles;
        _mapServerText = preferences.Current.MapServerUrl ?? string.Empty;
        _localizer.PropertyChanged += OnLocalizerChanged;
    }

    /// <summary>Lưu xong — cửa sổ đóng với kết quả "đã lưu".</summary>
    public event EventHandler? Saved;

    /// <summary>Nền sáng (<c>vms-bright</c>) thay nền tối.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MapDarkTiles))]
    public partial bool MapBrightTiles { get; set; }

    /// <summary>Cặp với <see cref="MapBrightTiles"/> cho nút chọn "Tối".</summary>
    public bool MapDarkTiles
    {
        get => !MapBrightTiles;
        set => MapBrightTiles = !value;
    }

    /// <summary>Địa chỉ Map Server riêng của máy (trống = theo Server). Sai ⇒ <see cref="MapServerError"/>, không lưu / thử được.</summary>
    public string MapServerText
    {
        get => _mapServerText;
        set
        {
            if (SetProperty(ref _mapServerText, value ?? string.Empty))
            {
                _mapServerErrorKey = MapServerAddress.TryNormalize(_mapServerText, out _) ? null : "Settings_MapServer_Invalid";
                TestResult = null;
                OnPropertyChanged(nameof(MapServerError));
                OnPropertyChanged(nameof(HasMapServerError));
                SaveCommand.NotifyCanExecuteChanged();
                TestCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string? MapServerError => _mapServerErrorKey is null ? null : _localizer[_mapServerErrorKey];

    public bool HasMapServerError => _mapServerErrorKey is not null;

    /// <summary>Kết quả lần thử gần nhất; null = chưa thử (hoặc đã sửa địa chỉ).</summary>
    [ObservableProperty]
    public partial string? TestResult { get; private set; }

    [ObservableProperty]
    public partial bool TestFailed { get; private set; }

    public bool CanClearTileCache => _tileCache is not null;

    /// <summary>Kết quả lần xoá bộ đệm gần nhất; null = chưa xoá.</summary>
    [ObservableProperty]
    public partial string? CacheResult { get; private set; }

    [ObservableProperty]
    public partial bool CacheFailed { get; private set; }

    /// <summary>Thử tải một ô từ địa chỉ đang gõ (trống ⇒ không có gì để thử).</summary>
    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestAsync()
    {
        if (!MapServerAddress.TryNormalize(MapServerText, out var url) || url is null || _probe is null)
        {
            return;
        }

        TestFailed = false;
        TestResult = _localizer["OfflineMap_Testing"];
        string? error;
        try
        {
            error = await _probe.ProbeAsync(url, _lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            return;   // đã đóng hộp
        }

        if (MapServerAddress.Normalize(MapServerText) != url)
        {
            return;   // đã sửa địa chỉ trong lúc thử
        }

        TestFailed = error is not null;
        TestResult = error is null ? _localizer["OfflineMap_TestOk"] : DisplayFormat.Format(_localizer, "OfflineMap_TestFailed", error);
    }

    /// <summary>Xoá bộ đệm nền GIS của máy (RAM + tệp, mọi nguồn) — làm ngay, không chờ Lưu.</summary>
    [RelayCommand(CanExecute = nameof(CanClearTileCache))]
    private void ClearTileCache()
    {
        try
        {
            var removed = _tileCache!.Clear();
            CacheFailed = false;
            CacheResult = DisplayFormat.Format(_localizer, "Settings_MapCache_Cleared", removed);
        }
        catch (Exception ex)
        {
            // Tệp bộ đệm đang bị khoá / hỏng: báo trong hộp, không làm sập app (bộ đệm đã ghi log)
            CacheFailed = true;
            CacheResult = DisplayFormat.Format(_localizer, "Settings_MapCache_Failed", ex.Message);
        }
    }

    /// <summary>Ghi kiểu nền và địa chỉ Map Server vào tuỳ chọn máy trạm.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (_saved || !MapServerAddress.TryNormalize(MapServerText, out var mapServer))
        {
            return;
        }

        _saved = true;
        var bright = MapBrightTiles;
        _preferences.Update(p => p with { MapBrightTiles = bright, MapServerUrl = mapServer });
        Saved?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _localizer.PropertyChanged -= OnLocalizerChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private bool CanSave() => !HasMapServerError;

    private bool CanTest() => _probe is not null && !HasMapServerError && MapServerAddress.Normalize(MapServerText) is not null;

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(MapServerError));
}
