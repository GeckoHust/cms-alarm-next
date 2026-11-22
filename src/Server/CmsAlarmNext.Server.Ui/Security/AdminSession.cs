using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Security;

/// <summary>
/// Phiên quản trị của giao diện Server (như VMS: xem tự do, thao tác ghi cần đăng nhập + quyền). Luật thuần, không phụ thuộc WinForms.
/// Fail-closed: chỉ <see cref="AuthOutcome.Succeeded"/> kèm người dùng mới đăng nhập; lỗi / không rõ / bị khoá / phải đổi mật khẩu → chưa có phiên.
/// Đây chỉ là lớp ngoài — quyền thật phải kiểm lại trong UseCase khi có lõi.
/// </summary>
public sealed class AdminSession
{
    public static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromMinutes(30);

    private readonly IAdminAuthService _auth;
    private readonly IUiErrorReporter _errors;

    public AdminSession(IAdminAuthService auth, IUiErrorReporter errors)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
    }

    public AdminUser? CurrentUser { get; private set; }

    public bool IsLoggedIn => CurrentUser is not null;

    /// <summary>Tự đăng xuất sau khoảng không thao tác này; ≤ 0 = tắt.</summary>
    public TimeSpan IdleTimeout { get; set; } = DefaultIdleTimeout;

    /// <summary>Phát trên luồng gọi (luồng giao diện) khi đăng nhập / đăng xuất.</summary>
    public event EventHandler? Changed;

    public async Task<AuthResult> LoginAsync(string login, string password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            return AuthResult.Invalid();
        }

        AuthResult result;
        try
        {
            result = await _auth.AuthenticateAsync(login.Trim(), password, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _errors.Report("Đăng nhập quản trị", ex);
            return AuthResult.Unavailable(ex.Message);
        }

        if (result.Outcome != AuthOutcome.Succeeded)
        {
            return result;
        }

        if (result.User is null)
        {
            // Báo thành công nhưng không có người dùng → không rõ ai → từ chối
            return AuthResult.Unavailable("Kết quả xác thực thiếu người dùng");
        }

        CurrentUser = result.User;
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <summary>Người dùng hiện tại được làm thao tác này không (chưa đăng nhập / thiếu quyền → false).</summary>
    public bool Can(UiOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return operation.IsAllowedFor(CurrentUser);
    }

    /// <summary>
    /// Đổi mật khẩu qua lõi. Không đổi phiên hiện tại: sau đổi bắt buộc, nơi gọi tự đăng nhập lại bằng mật khẩu mới.
    /// Lỗi / không rõ → <see cref="PasswordChangeOutcome.Unavailable"/> (fail-closed), báo lỗi.
    /// </summary>
    public async Task<PasswordChangeResult> ChangePasswordAsync(
        string login, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(currentPassword))
        {
            return PasswordChangeResult.InvalidCurrent();
        }

        try
        {
            return await _auth.ChangePasswordAsync(login.Trim(), currentPassword, newPassword ?? string.Empty, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _errors.Report($"Đổi mật khẩu ({login.Trim()})", ex);
            return PasswordChangeResult.Unavailable(ex.Message);
        }
    }

    public void Logout(SignOutReason reason)
    {
        var user = CurrentUser;
        if (user is null)
        {
            return;
        }

        CurrentUser = null;
        try
        {
            _auth.RecordSignOut(user, reason);
        }
        catch (Exception ex)
        {
            _errors.Report($"Ghi đăng xuất ({user.Login}, {reason})", ex);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool ShouldLogoutForIdle(TimeSpan idle) =>
        IsLoggedIn && IdleTimeout > TimeSpan.Zero && idle >= IdleTimeout;
}
