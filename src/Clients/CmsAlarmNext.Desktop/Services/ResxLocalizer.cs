using System.ComponentModel;
using System.Globalization;
using System.Resources;
using CmsAlarmNext.Desktop.Presentation;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>
/// Đọc chữ từ Resources/Strings.resx (VI) và Strings.en-US.resx (EN). Đổi ngôn ngữ lúc chạy: phát <c>Item[]</c> để binding
/// <c>{Binding [Khoa], Source={StaticResource Loc}}</c> cập nhật ngay.
/// </summary>
public sealed class ResxLocalizer : ILocalizer
{
    private static readonly ResourceManager Resources =
        new("CmsAlarmNext.Desktop.Resources.Strings", typeof(ResxLocalizer).Assembly);

    private CultureInfo _culture = CultureInfo.GetCultureInfo("vi-VN");

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language { get; private set; } = Languages.Vietnamese;

    public string this[string key] => Resources.GetString(key, _culture) ?? key;

    public void SetLanguage(string language)
    {
        var culture = language switch
        {
            Languages.Vietnamese => CultureInfo.GetCultureInfo("vi-VN"),
            Languages.English => CultureInfo.GetCultureInfo("en-US"),
            _ => null,
        };
        if (culture is null || language == Language)
        {
            return;
        }

        _culture = culture;
        Language = language;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }
}
