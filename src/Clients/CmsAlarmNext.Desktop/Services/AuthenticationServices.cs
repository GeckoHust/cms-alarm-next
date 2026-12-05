using CmsAlarmNext.Desktop.Presentation;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>
/// Đăng nhập GIẢ khi Server chưa có API (trước G1-A6). Chỉ đăng ký khi <c>Client:UseFakeApi=true</c>.
/// Nhận mọi tên / mật khẩu khác rỗng; tên <c>fail</c> → sai thông tin, <c>offline</c> → không liên lạc được Server (để thử giao diện).
/// </summary>
public sealed class FakeAuthenticationService(ILogger<FakeAuthenticationService> logger) : IAuthenticationService
{
    public async Task<LoginResult> LoginAsync(string userName, string password, CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        logger.LogWarning("Đăng nhập GIẢ (Client:UseFakeApi=true) cho người dùng {UserName}", userName);
        return userName switch
        {
            "fail" => LoginResult.Failure(LoginError.InvalidCredentials),
            "offline" => LoginResult.Failure(LoginError.ServerUnavailable),
            _ => LoginResult.Success(new UserSession(userName, userName)),
        };
    }

    public Task LogoutAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Mặc định khi chưa có API đăng nhập: luôn từ chối (không có đường vào ngầm).</summary>
public sealed class UnavailableAuthenticationService : IAuthenticationService
{
    public Task<LoginResult> LoginAsync(string userName, string password, CancellationToken cancellationToken) =>
        Task.FromResult(LoginResult.Failure(LoginError.NotSupported));

    public Task LogoutAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
