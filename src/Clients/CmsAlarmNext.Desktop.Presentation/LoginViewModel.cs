using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>Trang đăng nhập: địa chỉ Server, tên, mật khẩu.</summary>
public sealed partial class LoginViewModel : ObservableObject, IDisposable
{
    private readonly IAuthenticationService _authentication;
    private readonly ILocalizer _localizer;
    private readonly ServerEndpoint _endpoint;
    private readonly IPreferences _preferences;
    private string? _errorKey;

    public LoginViewModel(
        IAuthenticationService authentication,
        ILocalizer localizer,
        bool isFakeApi,
        ServerEndpoint endpoint,
        IPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(authentication);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(preferences);
        _authentication = authentication;
        _localizer = localizer;
        _endpoint = endpoint;
        _preferences = preferences;
        IsFakeApi = isFakeApi;
        ServerAddress = endpoint.Address.AbsoluteUri;

        // Đổi ngôn ngữ → thông báo lỗi đang hiện cũng đổi theo. Huỷ đăng ký trong Dispose (localizer sống suốt app).
        _localizer.PropertyChanged += OnLocalizerChanged;
    }

    public void Dispose() => _localizer.PropertyChanged -= OnLocalizerChanged;

    /// <summary>Đăng nhập thành công.</summary>
    public event EventHandler<UserSession>? LoggedIn;

    /// <summary>Đang dùng dịch vụ giả (hiện cảnh báo trên màn hình).</summary>
    public bool IsFakeApi { get; }

    /// <summary>Ngôn ngữ chọn ở hộp đăng nhập áp dụng và lưu ngay, không lưu thông tin xác thực.</summary>
    public string Language
    {
        get => _localizer.Language;
        set
        {
            if (value is not (Languages.Vietnamese or Languages.English) || value == _localizer.Language)
            {
                return;
            }

            _localizer.SetLanguage(value);
            _preferences.Update(p => p with { Language = value });
        }
    }

    [ObservableProperty]
    public partial string ServerAddress { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UserName { get; set; } = string.Empty;

    /// <summary>Mật khẩu — View gán từ PasswordBox (không binding được); xoá khi đăng nhập thành công. Không ghi log, không lưu tệp.</summary>
    public string Password { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginCommand))]
    public partial bool IsBusy { get; set; }

    public string? ErrorText => _errorKey is null ? null : _localizer[_errorKey];

    public bool HasError => _errorKey is not null;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync(CancellationToken cancellationToken)
    {
        if (!ServerEndpoint.TryParse(ServerAddress, out var address))
        {
            SetError("Login_Error_ServerAddress");
            return;
        }

        if (string.IsNullOrWhiteSpace(UserName) || string.IsNullOrEmpty(Password))
        {
            SetError("Login_Error_Required");
            return;
        }

        IsBusy = true;
        SetError(null);
        try
        {
            _endpoint.Set(address);
            ServerAddress = address.AbsoluteUri;
            var result = await _authentication.LoginAsync(UserName.Trim(), Password, cancellationToken);
            if (result.Succeeded)
            {
                // Chỉ lưu địa chỉ đã đăng nhập được (gõ nhầm không bị nhớ). Không giữ mật khẩu lâu hơn cần thiết.
                _preferences.Update(p => p with { ServerAddress = address.AbsoluteUri });
                Password = string.Empty;
                LoggedIn?.Invoke(this, result.Session!);
                return;
            }

            SetError(result.Error switch
            {
                LoginError.InvalidCredentials => "Login_Error_InvalidCredentials",
                LoginError.ServerUnavailable => "Login_Error_ServerUnavailable",
                _ => "Login_Error_NotSupported",
            });
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanLogin() => !IsBusy;

    private void OnLocalizerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(Language));
    }

    private void SetError(string? key)
    {
        _errorKey = key;
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(HasError));
    }
}
