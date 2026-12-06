using System.ComponentModel;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation.Settings;

/// <summary>
/// Hộp Cài đặt của máy trạm (tab Giao diện: ngôn ngữ, bộ nền; tab Bản đồ: kiểu nền GIS, địa chỉ Map Server của máy, xoá bộ đệm nền — GIS-05b).
/// Ngôn ngữ / bộ nền chọn là áp ngay để xem trước; kiểu nền GIS / địa chỉ Map Server chỉ áp khi lưu; xoá bộ đệm làm ngay.
/// <see cref="Save"/> ghi tuỳ chọn, <see cref="Cancel"/> trả lại ngôn ngữ và bộ nền lúc mở hộp.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly ILocalizer _localizer;
    private readonly IThemeService _theme;
    private readonly IPreferences _preferences;
    private readonly IMapTileCache? _tileCache;
    private readonly string _originalLanguage;
    private readonly BackgroundTheme _originalTheme;
    private SettingsOption<string> _selectedLanguage;
    private SettingsOption<BackgroundTheme> _selectedTheme;
    private bool _finished;
    private string _mapServerText;
    private string? _mapServerErrorKey;
    private string? _cacheResult;
    private bool _cacheFailed;

    /// <param name="tileCache">Bộ đệm nền GIS của máy; null = không có nút xoá (vd test không cần).</param>
    public SettingsViewModel(ILocalizer localizer, IThemeService theme, IPreferences preferences, IMapTileCache? tileCache = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(preferences);
        _localizer = localizer;
        _theme = theme;
        _preferences = preferences;
        _tileCache = tileCache;
        _originalLanguage = localizer.Language;
        _originalTheme = theme.Current;

        // Tên ngôn ngữ viết theo chính ngôn ngữ đó (Tiếng Việt / English), lấy qua resx như mọi chữ hiển thị khác.
        LanguageOptions =
        [
            new SettingsOption<string>(Languages.Vietnamese, "Language_Vietnamese"),
            new SettingsOption<string>(Languages.English, "Language_English"),
        ];
        ThemeOptions = BackgroundThemes.All.Select(t => new SettingsOption<BackgroundTheme>(t, t.NameKey)).ToList();
        RefreshNames();

        _selectedLanguage = LanguageOptions.FirstOrDefault(o => o.Value == _originalLanguage) ?? LanguageOptions[0];
        _selectedTheme = ThemeOptions.FirstOrDefault(o => o.Value == _originalTheme) ?? ThemeOptions[0];
        MapBrightTiles = preferences.Current.MapBrightTiles;
        _mapServerText = preferences.Current.MapServerUrl ?? string.Empty;
        _localizer.PropertyChanged += OnLocalizerChanged;
    }

    /// <summary>Lưu xong — cửa sổ đóng với kết quả "đã lưu".</summary>
    public event EventHandler? Saved;

    public IReadOnlyList<SettingsOption<string>> LanguageOptions { get; }

    public IReadOnlyList<SettingsOption<BackgroundTheme>> ThemeOptions { get; }

    public SettingsOption<string> SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value is not null && SetProperty(ref _selectedLanguage, value))
            {
                // Đổi ngôn ngữ phát lại chữ cho mọi màn — kể cả tên trong hộp này (OnLocalizerChanged).
                _localizer.SetLanguage(value.Value);
            }
        }
    }

    public SettingsOption<BackgroundTheme> SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (value is not null && SetProperty(ref _selectedTheme, value))
            {
                _theme.Apply(value.Value);
            }
        }
    }

    /// <summary>Bản đồ GIS: nền sáng (<c>vms-bright</c>) thay nền tối.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MapDarkTiles))]
    public partial bool MapBrightTiles { get; set; }

    /// <summary>Cặp với <see cref="MapBrightTiles"/> cho nút chọn "Tối".</summary>
    public bool MapDarkTiles
    {
        get => !MapBrightTiles;
        set => MapBrightTiles = !value;
    }

    /// <summary>Địa chỉ Map Server riêng của máy (trống = theo Server). Sai ⇒ <see cref="MapServerError"/>, không lưu được.</summary>
    public string MapServerText
    {
        get => _mapServerText;
        set
        {
            if (SetProperty(ref _mapServerText, value ?? string.Empty))
            {
                _mapServerErrorKey = MapServerAddress.TryNormalize(_mapServerText, out _) ? null : "Settings_MapServer_Invalid";
                OnPropertyChanged(nameof(MapServerError));
                OnPropertyChanged(nameof(HasMapServerError));
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string? MapServerError => _mapServerErrorKey is null ? null : _localizer[_mapServerErrorKey];

    public bool HasMapServerError => _mapServerErrorKey is not null;

    public bool CanClearTileCache => _tileCache is not null;

    /// <summary>Kết quả lần xoá bộ đệm gần nhất (số ô đã xoá hoặc lỗi); null = chưa xoá.</summary>
    public string? CacheResult => _cacheResult;

    public bool CacheFailed => _cacheFailed;

    /// <summary>Xoá bộ đệm nền GIS của máy (RAM + tệp) — làm ngay, không chờ Lưu.</summary>
    [RelayCommand(CanExecute = nameof(CanClearTileCache))]
    private void ClearTileCache()
    {
        try
        {
            var removed = _tileCache!.Clear();
            SetCacheResult(DisplayFormat.Format(_localizer, "Settings_MapCache_Cleared", removed), failed: false);
        }
        catch (Exception ex)
        {
            // Tệp bộ đệm đang bị khoá / hỏng: báo trong hộp, không làm sập app (bộ đệm đã ghi log)
            SetCacheResult(DisplayFormat.Format(_localizer, "Settings_MapCache_Failed", ex.Message), failed: true);
        }
    }

    /// <summary>Ghi ngôn ngữ, bộ nền, kiểu nền GIS, địa chỉ Map Server vào tuỳ chọn máy trạm (một lần ghi).</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (_finished || !MapServerAddress.TryNormalize(MapServerText, out var mapServer))
        {
            return;
        }

        _finished = true;
        var language = SelectedLanguage.Value;
        var theme = SelectedTheme.Value.Key;
        var bright = MapBrightTiles;
        _preferences.Update(p => p with { Language = language, BackgroundTheme = theme, MapBrightTiles = bright, MapServerUrl = mapServer });
        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Đóng không lưu (Hủy, nút X, Esc): trả lại ngôn ngữ và bộ nền lúc mở. Sau <see cref="Save"/> thì không làm gì.</summary>
    public void Cancel()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        if (_theme.Current != _originalTheme)
        {
            _theme.Apply(_originalTheme);
        }

        if (_localizer.Language != _originalLanguage)
        {
            _localizer.SetLanguage(_originalLanguage);
        }
    }

    public void Dispose() => _localizer.PropertyChanged -= OnLocalizerChanged;

    private bool CanSave() => !HasMapServerError;

    private void SetCacheResult(string text, bool failed)
    {
        _cacheResult = text;
        _cacheFailed = failed;
        OnPropertyChanged(nameof(CacheResult));
        OnPropertyChanged(nameof(CacheFailed));
    }

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshNames();
        OnPropertyChanged(nameof(MapServerError));
    }

    private void RefreshNames()
    {
        foreach (var option in LanguageOptions)
        {
            option.Name = _localizer[option.NameKey];
        }

        foreach (var option in ThemeOptions)
        {
            option.Name = _localizer[option.NameKey];
        }
    }
}

/// <summary>Một lựa chọn trong hộp Cài đặt: giá trị + tên hiển thị theo ngôn ngữ hiện tại.</summary>
public sealed class SettingsOption<T>(T value, string nameKey) : ObservableObject
{
    private string _name = string.Empty;

    public T Value { get; } = value;

    public string NameKey { get; } = nameKey;

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>Tên hiển thị — WPF dùng làm tên UI Automation của ô chọn (trình đọc màn hình, kiểm thử giao diện).</summary>
    public override string ToString() => Name;
}

/// <summary>Bộ đệm ô nền GIS của máy (cài ở Desktop — GMap).</summary>
public interface IMapTileCache
{
    /// <summary>Xoá bộ đệm (RAM + tệp) của client; trả số ô đã xoá trên đĩa.</summary>
    int Clear();
}

/// <summary>Mở hộp Cài đặt dạng modal (cài đặt ở Desktop). Trả true khi người dùng bấm Lưu.</summary>
public interface ISettingsDialog
{
    bool Show(SettingsViewModel settings);
}
