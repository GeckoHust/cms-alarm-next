using System.Globalization;
using System.Resources;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
namespace CMSAlarmNext.Client.Services;

public sealed class TextService : ObservableObject, IText
{
    private readonly ResourceManager _resources = new("CMSAlarmNext.Client.Resources.Strings", typeof(TextService).Assembly);
    public string Language { get; private set; } = "vi";
    public string this[string key] => _resources.GetString(key, CultureInfo.GetCultureInfo(Language)) ?? key;
    public void SetLanguage(string language)
    {
        Language = language == "en-US" ? "en-US" : "vi";
        OnPropertyChanged("Item[]"); OnPropertyChanged(nameof(Language));
    }
}
public sealed class ThemeService : ITheme
{
    public bool IsDark { get; private set; } = true;
    public void SetDark(bool dark)
    {
        IsDark = dark;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var theme = new ResourceDictionary { Source = new Uri("pack://application:,,,/CMSAlarmNext.Client;component/Shared/Themes/" + (dark ? "Dark" : "Light") + ".xaml") };
        if (dictionaries.Count == 0) dictionaries.Add(theme); else dictionaries[0] = theme;
    }
}
public sealed class BooleanVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var visible = value is true;
        if (parameter is string s && s == "Inverse") visible = !visible;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
public sealed class TranslateConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length > 1 && values[0] is IText text && values[1] is string key ? text[key] : "";
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
