using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Identity;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Identity;

/// <summary>
/// Đăng nhập thật của giao diện Server (DN-01): nối <see cref="IAdminAuthService"/> của giao diện với UseCase
/// <see cref="AuthenticationService"/> của Core. Mọi lời gọi chạy trên thread pool (băm mật khẩu ~0,2–0,5 s, CSDL) — giao diện không treo.
/// Lỗi CSDL / nhật ký ném ra cho <c>AdminSession</c> → "không xác thực được" (fail-closed).
/// </summary>
internal sealed class ServerConsoleAuthService : IAdminAuthService
{
    private readonly AuthenticationService _auth;
    private readonly IUiErrorReporter _errors;
    private readonly Lock _gate = new();
    private readonly List<Task> _pendingWrites = [];
    private Task? _initialization;

    public ServerConsoleAuthService(AuthenticationService auth, IUiErrorReporter errors)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
    }

    /// <summary>Dựng đủ chuỗi PostgreSQL: lưu trữ, băm PBKDF2, nhật ký <c>audit_log</c> (+ hiện ở trang Nhật ký thao tác).</summary>
    public static ServerConsoleAuthService Create(DatabaseOptions options, DemoAuditFeed uiAudit, DemoLogFeed logs)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logs);
        var audit = new MirroringAuditLog(new EfAuditLog(options), uiAudit);
        var service = new AuthenticationService(new EfIdentityStore(options), new Pbkdf2PasswordHasher(), audit, TimeProvider.System,
            warning: message => logs.Write(UiLogLevel.Warning, "Identity", message));
        return new ServerConsoleAuthService(service, logs);
    }

    /// <summary>Gọi lúc khởi động: tạo quản trị mặc định nếu CSDL chưa có người dùng. Lỗi chỉ ghi log; lần đăng nhập sau thử lại.</summary>
    public void StartInitialization() => _ = ReportInitializationAsync();

    public Task<AuthResult> AuthenticateAsync(string login, string password, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            await EnsureInitializedAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            var result = await _auth.AuthenticateAsync(login, password, AccessChannel.ServerConsole, cancellationToken).ConfigureAwait(false);
            return result.Status switch
            {
                AuthenticationStatus.Succeeded when result.User is { } user =>
                    AuthResult.Success(new AdminUser(user.Login, user.DisplayName) { Permissions = user.Permissions }),
                AuthenticationStatus.LockedOut => AuthResult.LockedOut(result.LockedUntil ?? DateTimeOffset.UtcNow),
                AuthenticationStatus.PasswordChangeRequired => AuthResult.PasswordChangeRequired(),
                AuthenticationStatus.Succeeded => AuthResult.Unavailable("Kết quả đăng nhập thiếu người dùng"),
                _ => AuthResult.Invalid(),
            };
        }, cancellationToken);

    public Task<Ui.Data.PasswordChangeResult> ChangePasswordAsync(
        string login, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            await EnsureInitializedAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            var result = await _auth.ChangePasswordAsync(login, currentPassword, newPassword, AccessChannel.ServerConsole, cancellationToken)
                .ConfigureAwait(false);
            return result.Status switch
            {
                PasswordChangeStatus.Succeeded => Ui.Data.PasswordChangeResult.Success(),
                PasswordChangeStatus.PolicyViolation => Ui.Data.PasswordChangeResult.Policy(result.Violations),
                PasswordChangeStatus.LockedOut => Ui.Data.PasswordChangeResult.LockedOut(result.LockedUntil ?? DateTimeOffset.UtcNow),
                _ => Ui.Data.PasswordChangeResult.InvalidCurrent(),
            };
        }, cancellationToken);

    /// <summary>Ghi nhật ký đăng xuất trên luồng nền (giao diện không chờ CSDL); lỗi chỉ ghi log.</summary>
    public void RecordSignOut(AdminUser user, SignOutReason reason)
    {
        ArgumentNullException.ThrowIfNull(user);
        var detail = reason switch
        {
            SignOutReason.Idle => "Tự đăng xuất do không thao tác",
            SignOutReason.Exit => "Thoát giao diện",
            _ => "Đăng xuất tay",
        };
        var write = Task.Run(() => _auth.RecordSignOutAsync(user.Login, AccessChannel.ServerConsole, detail, CancellationToken.None));
        lock (_gate)
        {
            _pendingWrites.Add(write);
        }

        _ = ObserveWriteAsync(write, $"Ghi nhật ký đăng xuất ({user.Login}, {reason})");
    }

    /// <summary>
    /// Chờ các lần ghi nhật ký còn dở (gọi sau khi vòng lặp giao diện đã dừng, trước khi thoát tiến trình). Hết giờ → bỏ, trả false.
    /// </summary>
    public bool WaitForPendingWrites(TimeSpan timeout)
    {
        Task[] pending;
        lock (_gate)
        {
            pending = [.. _pendingWrites];
        }

        try
        {
            return Task.WaitAll(pending, timeout);
        }
        catch (AggregateException)
        {
            return true;   // lỗi đã được ghi log trong ObserveWriteAsync
        }
    }

    private Task EnsureInitializedAsync()
    {
        lock (_gate)
        {
            // Lần trước lỗi (CSDL chưa sẵn sàng…) → thử lại; đã xong thì dùng lại
            if (_initialization is null || _initialization.IsFaulted || _initialization.IsCanceled)
            {
                _initialization = Task.Run(() => _auth.EnsureDefaultAdministratorAsync(AccessChannel.ServerConsole, CancellationToken.None));
            }

            return _initialization;
        }
    }

    private async Task ReportInitializationAsync()
    {
        try
        {
            await EnsureInitializedAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _errors.Report("Khởi tạo tài khoản quản trị mặc định", ex);
        }
    }

    private async Task ObserveWriteAsync(Task write, string context)
    {
        try
        {
            await write.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _errors.Report(context, ex);
        }
        finally
        {
            lock (_gate)
            {
                _pendingWrites.Remove(write);
            }
        }
    }
}

/// <summary>
/// Ghi nhật ký bền rồi đẩy bản sao vào feed "Nhật ký thao tác" đang hiển thị (feed hiện là bộ nhớ — sau này đọc thẳng <c>audit_log</c>).
/// <paramref name="inner"/> null: bản mẫu (DN-02) — chỉ hiện lên feed.
/// </summary>
internal sealed class MirroringAuditLog(IAuditLog? inner, DemoAuditFeed feed) : IAuditLog
{
    public async Task WriteAsync(AuditRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (inner is not null)
        {
            await inner.WriteAsync(record, cancellationToken).ConfigureAwait(false);
        }

        Mirror(feed, record);
    }

    /// <summary>Đẩy một dòng nhật ký (đã ghi bền ở nơi khác) lên trang Nhật ký thao tác.</summary>
    internal static void Mirror(DemoAuditFeed feed, AuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentNullException.ThrowIfNull(record);
        var detail = record.Target is { } target && record.Detail is { } text && !text.Contains(target, StringComparison.Ordinal)
            ? $"{target}: {text}"
            : record.Detail ?? record.Target ?? string.Empty;
        feed.Record(record.ActorLogin ?? "Hệ thống", record.Channel == AccessChannel.Api ? AuditSource.Api : AuditSource.ServerConsole,
            ActionLabel(record.Action), detail);
    }

    internal static string ActionLabel(string action) => action switch
    {
        IdentityAuditActions.LoginSucceeded => "Đăng nhập",
        IdentityAuditActions.LoginFailed => "Đăng nhập sai",
        IdentityAuditActions.LockedOut => "Khoá tạm tài khoản",
        IdentityAuditActions.RejectedLocked => "Đăng nhập khi đang khoá",
        IdentityAuditActions.PasswordChangeRequired => "Đăng nhập — phải đổi mật khẩu",
        IdentityAuditActions.PasswordChanged => "Đổi mật khẩu",
        IdentityAuditActions.PasswordChangeFailed => "Đổi mật khẩu thất bại",
        IdentityAuditActions.LoggedOut => "Đăng xuất",
        IdentityAuditActions.DefaultAdministratorCreated => "Tạo quản trị mặc định",
        IdentityAuditActions.UserCreated => "Thêm người dùng",
        IdentityAuditActions.UserUpdated => "Sửa người dùng",
        IdentityAuditActions.UserDisabled => "Vô hiệu hoá người dùng",
        IdentityAuditActions.UserEnabled => "Kích hoạt người dùng",
        IdentityAuditActions.UserPasswordReset => "Đặt lại mật khẩu",
        IdentityAuditActions.UserUnlocked => "Mở khoá người dùng",
        IdentityAuditActions.UserDeleted => "Xoá người dùng",
        IdentityAuditActions.RoleCreated => "Thêm vai trò",
        IdentityAuditActions.RoleUpdated => "Sửa vai trò",
        IdentityAuditActions.RoleDeleted => "Xoá vai trò",
        _ => action,
    };
}
