namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>Người dùng đã đăng nhập.</summary>
public sealed record UserSession(string UserName, string DisplayName);

/// <summary>Lý do đăng nhập không thành công.</summary>
public enum LoginError
{
    None,
    InvalidCredentials,

    /// <summary>Không liên lạc được Server.</summary>
    ServerUnavailable,

    /// <summary>Server chưa có API đăng nhập (trước G1-A6, khi không bật dịch vụ giả).</summary>
    NotSupported,
}

public sealed record LoginResult(UserSession? Session, LoginError Error)
{
    public bool Succeeded => Session is not null && Error == LoginError.None;

    public static LoginResult Success(UserSession session) => new(session, LoginError.None);

    public static LoginResult Failure(LoginError error) => new(null, error);
}

/// <summary>Đăng nhập / đăng xuất. Cài đặt thật đi qua Client.Sdk khi Server có API (G1-A6).</summary>
public interface IAuthenticationService
{
    Task<LoginResult> LoginAsync(string userName, string password, CancellationToken cancellationToken);

    Task LogoutAsync(CancellationToken cancellationToken);
}

/// <summary>Kiểm Server còn sống (bọc <c>Client.Sdk.ServerHealthClient</c> để ViewModel test được).</summary>
public interface IServerHealthProbe
{
    /// <summary>True khi Server trả lời; false khi không liên lạc được. Huỷ do người gọi thì ném.</summary>
    Task<bool> IsLiveAsync(CancellationToken cancellationToken);
}
