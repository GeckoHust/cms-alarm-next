using System.ComponentModel;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation.Settings;

/// <summary>
/// Hộp Cài đặt của máy trạm (tab Giao diện: ngôn ngữ, bộ nền). Ngôn ngữ / bộ nền chọn là áp ngay để xem trước.
/// Kiểu nền / địa chỉ Map Server / bộ đệm nền ở hộp "Bản đồ Offline" của tab Bản đồ (<see cref="Operator.Maps.OfflineMapViewModel"/>, VMC-2).
/// <see cref="Save"/> ghi tuỳ chọn, <see cref="Cancel"/> trả lại ngôn ngữ và bộ nền lúc mở hộp.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly ILocalizer _localizer;
    private readonly IThemeService _theme;
    private readonly IPreferences _preferences;
    private readonly string _originalLanguage;
    private readonly BackgroundTheme _originalTheme;
    private SettingsOption<string> _selectedLanguage;
    private SettingsOption<BackgroundTheme> _selectedTheme;
    private bool _finished;

    public SettingsViewModel(ILocalizer localizer, IThemeService theme, IPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(preferences);
        _localizer = localizer;
        _theme = theme;
        _preferences = preferences;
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

    /// <summary>Ghi ngôn ngữ, bộ nền vào tuỳ chọn máy trạm (một lần ghi).</summary>
    [RelayCommand]
    private void Save()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        var language = SelectedLanguage.Value;
        var theme = SelectedTheme.Value.Key;
        _preferences.Update(p => p with { Language = language, BackgroundTheme = theme });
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

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e) => RefreshNames();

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

/// <summary>Bộ đệm ô nền GIS của máy (cài ở Desktop — GMap); hộp "Bản đồ Offline" xoá.</summary>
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
