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
// Cộng một khoảng (ConverterParameter, px) vào số đo; dùng để giới hạn bề rộng dòng theo vùng nhìn của danh sách.
public sealed class OffsetConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double d && double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var offset) && d > 0
            ? Math.Max(0, d + offset) : double.PositiveInfinity;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
public sealed class TranslateConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length > 1 && values[0] is IText text && values[1] is string key ? text[key] : "";
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
// Hiện / ẩn cửa sổ popup báo động theo AlarmPopupManager của phiên. Một cửa sổ cho cả phiên; đóng cùng cửa sổ chính.
public sealed class AlarmPopupHost : IDisposable
{
    private readonly CMSAlarmNext.Client.Presentation.Modules.Home.ClientViewModel _client;
    private readonly Window _owner;
    private CMSAlarmNext.Client.Presentation.Modules.Alarms.AlarmPopupManager? _manager;
    private CMSAlarmNext.Client.Modules.Alarms.AlarmPopupWindow? _window;
    // Chỉ hiện popup khi cửa sổ chính đã hiện (Loaded); không đặt Owner để popup vẫn hiện khi cửa sổ chính thu nhỏ.
    public AlarmPopupHost(CMSAlarmNext.Client.Presentation.Modules.Home.ClientViewModel client, Window owner)
    {
        _client = client; _owner = owner;
        _owner.Loaded += OwnerLoaded;
        _client.PropertyChanged += ClientChanged;
        Attach(_client.Popup);
    }
    private void OwnerLoaded(object? sender, RoutedEventArgs e) => Update();
    private void ClientChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_client.Popup)) Attach(_client.Popup);
    }
    private void Attach(CMSAlarmNext.Client.Presentation.Modules.Alarms.AlarmPopupManager? manager)
    {
        if (_manager is not null) _manager.PropertyChanged -= ManagerChanged;
        _manager = manager;
        if (_manager is not null) _manager.PropertyChanged += ManagerChanged;
        Update();
    }
    private void ManagerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(_manager.IsVisible)) Update();
    }
    private void Update()
    {
        if (_manager is { IsVisible: true } && _owner.IsLoaded)
        {
            _window ??= new CMSAlarmNext.Client.Modules.Alarms.AlarmPopupWindow();
            _window.DataContext = _manager;
            if (!_window.IsVisible) { _window.Show(); _window.PlaceBottomRight(); } // ShowActivated = false: không lấy focus nhập liệu
        }
        else _window?.Hide();
    }
    public void Dispose()
    {
        _client.PropertyChanged -= ClientChanged; _owner.Loaded -= OwnerLoaded;
        if (_manager is not null) _manager.PropertyChanged -= ManagerChanged;
        _window?.Close(); _window = null;
    }
}

public sealed class ArmConfirmationService(IText text) : IArmConfirmation
{
    public Task<bool> ConfirmAsync(CMSAlarmNext.Client.Presentation.Models.ArmConfirmation request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var window = new Window { Title = text["MonConfirmTitle"], Width = 540, Height = 310, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        window.SetResourceReference(Window.BackgroundProperty, "BackgroundBrush");
        if (Application.Current.MainWindow is { IsVisible: true } owner) window.Owner = owner;
        window.Content = CreateContent(text, request, accepted => window.DialogResult = accepted);
        using var registration = cancellationToken.Register(() => window.Dispatcher.BeginInvoke(() => window.Close()));
        return Task.FromResult(window.ShowDialog() == true);
    }
    public static System.Windows.Controls.Border CreateContent(IText text, CMSAlarmNext.Client.Presentation.Models.ArmConfirmation request, Action<bool>? accept = null)
    {
        var panel = new System.Windows.Controls.StackPanel();
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = text["MonConfirmTitle"], FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 20) });
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = string.Format(text["MonConfirmBody"], request.StationName, text["Mon" + request.Current], text["Mon" + request.Target]), TextWrapping = TextWrapping.Wrap, FontSize = 16 });
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = text["MonConfirmDemo"], Margin = new Thickness(0, 18, 0, 18), TextWrapping = TextWrapping.Wrap });
        var buttons = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new System.Windows.Controls.Button { Content = text["Cancel"], IsCancel = true }; cancel.Click += (_, _) => accept?.Invoke(false);
        var confirm = new System.Windows.Controls.Button { Content = text["MonConfirmAction"], IsDefault = true }; confirm.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton"); confirm.Click += (_, _) => accept?.Invoke(true);
        buttons.Children.Add(cancel); buttons.Children.Add(confirm); panel.Children.Add(buttons);
        var border = new System.Windows.Controls.Border { Child = panel, Padding = new Thickness(24) }; border.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "SurfaceBrush");
        return border;
    }
}
