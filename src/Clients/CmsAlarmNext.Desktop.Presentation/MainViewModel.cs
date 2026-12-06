using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>
/// ViewModel cửa sổ chính (shell): trang hiện tại, người dùng, trạng thái Server, mở Cài đặt, đăng xuất.
/// Bắt đầu ở trang Đăng nhập; đăng nhập xong sang trang do <c>createHomePage</c> tạo (màn trực ban).
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IAuthenticationService _authentication;
    private readonly ILocalizer _localizer;
    private readonly ServerEndpoint _endpoint;
    private readonly IPreferences _preferences;
    private readonly IThemeService _theme;
    private readonly ISettingsDialog _settingsDialog;
    private readonly IMapTileCache? _tileCache;
    private readonly Func<UserSession, ObservableObject> _createHomePage;

    public MainViewModel(
        IAuthenticationService authentication,
        ILocalizer localizer,
        ServerStatusViewModel serverStatus,
        ClientOptions options,
        ServerEndpoint endpoint,
        IPreferences preferences,
        IThemeService theme,
        ISettingsDialog settingsDialog,
        Func<UserSession, ObservableObject> createHomePage,
        IMapTileCache? tileCache = null)
    {
        ArgumentNullException.ThrowIfNull(authentication);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(serverStatus);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(settingsDialog);
        ArgumentNullException.ThrowIfNull(createHomePage);
        _authentication = authentication;
        _localizer = localizer;
        _endpoint = endpoint;
        _preferences = preferences;
        _theme = theme;
        _settingsDialog = settingsDialog;
        _createHomePage = createHomePage;
        _tileCache = tileCache;
        IsFakeApi = options.UseFakeApi;
        ServerStatus = serverStatus;
        CurrentPage = CreateLoginPage();
    }

    public ILocalizer Localizer => _localizer;

    public ServerStatusViewModel ServerStatus { get; }

    /// <summary>Đang chạy với dữ liệu / dịch vụ giả — giao diện luôn hiện banner cảnh báo.</summary>
    public bool IsFakeApi { get; }

    /// <summary>Trang đang hiện: <see cref="LoginViewModel"/> hoặc trang chính sau đăng nhập.</summary>
    [ObservableProperty]
    public partial ObservableObject CurrentPage { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoggedIn))]
    [NotifyCanExecuteChangedFor(nameof(LogoutCommand))]
    public partial UserSession? CurrentUser { get; private set; }

    public bool IsLoggedIn => CurrentUser is not null;

    /// <summary>Mở hộp Cài đặt (ngôn ngữ, bộ nền). Mở được cả ở màn Đăng nhập.</summary>
    [RelayCommand]
    private void OpenSettings()
    {
        using var settings = new SettingsViewModel(_localizer, _theme, _preferences, _tileCache);
        if (!_settingsDialog.Show(settings))
        {
            // Đóng không qua Lưu (X / Esc / Hủy) — luôn trả lại giá trị lúc mở; gọi lại sau khi cửa sổ đã tự trả thì không làm gì.
            settings.Cancel();
        }
    }

    [RelayCommand(CanExecute = nameof(IsLoggedIn))]
    private async Task LogoutAsync(CancellationToken cancellationToken)
    {
        // Về trang đăng nhập trước, kể cả khi báo Server đăng xuất lỗi — phiên phía client không còn dùng.
        CurrentUser = null;
        Navigate(CreateLoginPage());
        await _authentication.LogoutAsync(cancellationToken);
    }

    public void Dispose()
    {
        (CurrentPage as IDisposable)?.Dispose();
        ServerStatus.Dispose();
    }

    private LoginViewModel CreateLoginPage()
    {
        var page = new LoginViewModel(_authentication, _localizer, IsFakeApi, _endpoint, _preferences);
        page.LoggedIn += OnLoggedIn;
        return page;
    }

    private void OnLoggedIn(object? sender, UserSession session)
    {
        CurrentUser = session;
        var page = _createHomePage(session);
        Navigate(page);
        if (page is IPageLoad loadable)
        {
            // LoadAsync tự bắt lỗi và hiện trên trang — không ném ra đây.
            _ = loadable.LoadAsync(CancellationToken.None);
        }
    }

    private void Navigate(ObservableObject page)
    {
        var previous = CurrentPage;
        if (previous is LoginViewModel login)
        {
            login.LoggedIn -= OnLoggedIn;
        }

        CurrentPage = page;
        (previous as IDisposable)?.Dispose();
    }
}

/// <summary>Trang cần nạp dữ liệu sau khi hiện. <see cref="LoadAsync"/> không ném lỗi (trừ huỷ) — lỗi hiện trên trang.</summary>
public interface IPageLoad
{
    Task LoadAsync(CancellationToken cancellationToken);
}

/// <summary>Cấu hình client (đọc từ <c>appsettings.json</c> mục <c>Client</c>, đã qua chặn hai lớp ở Desktop).</summary>
public sealed class ClientOptions
{
    /// <summary>Dùng dịch vụ / dữ liệu giả thay API Server chưa có. Chỉ true khi môi trường Development và cấu hình bật.</summary>
    public bool UseFakeApi { get; init; }
}
