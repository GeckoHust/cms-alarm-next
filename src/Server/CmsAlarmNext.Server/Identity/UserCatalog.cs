using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Identity;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Identity;

/// <summary>Đăng nhập + trang Người dùng dùng chung một nguồn (CSDL, bộ nhớ của bản mẫu, hoặc "không dùng được").</summary>
internal sealed record IdentityServices(IAdminAuthService Auth, IUserCatalog Users);

/// <summary>
/// Nối <see cref="IUserCatalog"/> của giao diện với UseCase <see cref="UserAdministrationService"/> (DN-02). Không chứa luật.
/// Mọi lời gọi lõi chạy trên thread pool (băm mật khẩu ~0,2–0,5 s, CSDL). Sau mỗi lần ghi — kể cả khi lỗi — đọc lại danh sách rồi mới trả về.
/// Lỗi ghi ném ra cho giao diện (giao diện báo một lần, kèm ngữ cảnh thao tác); lỗi đọc báo ở đây.
/// </summary>
internal sealed class UserCatalog : IUserCatalog
{
    private readonly UserAdministrationService? _service;
    private readonly string? _unavailableReason;
    private readonly Action<AuditRecord> _audited;
    private readonly IUiErrorReporter _errors;
    private readonly Lock _gate = new();
    private UserDirectory _directory = UserDirectory.Empty;
    private string? _loadError;
    private int _loaded;
    private long _version = 1;
    private bool _loading;
    private TaskCompletionSource? _next;

    /// <param name="audited">Gọi sau khi đã lưu (dòng nhật ký đã ghi cùng giao dịch) — để hiện lên trang Nhật ký thao tác.</param>
    public UserCatalog(UserAdministrationService service, Action<AuditRecord> audited, IUiErrorReporter errors)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _audited = audited ?? throw new ArgumentNullException(nameof(audited));
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
    }

    private UserCatalog(string reason, IUiErrorReporter errors)
    {
        _unavailableReason = reason;
        _loadError = reason;
        _audited = _ => { };
        _errors = errors;
    }

    /// <summary>Có CSDL: kho PostgreSQL, băm PBKDF2, nhật ký <c>audit_log</c> (+ hiện ở trang Nhật ký thao tác).</summary>
    public static UserCatalog Create(DatabaseOptions options, DemoAuditFeed uiAudit, DemoLogFeed logs)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(uiAudit);
        var service = new UserAdministrationService(new EfUserAdminStore(options), new Pbkdf2PasswordHasher(), TimeProvider.System);
        return new UserCatalog(service, record => MirroringAuditLog.Mirror(uiAudit, record), logs);
    }

    /// <summary>Tệp cấu hình CSDL hỏng (DB-01): không đọc, không ghi được — không rơi về dữ liệu mẫu.</summary>
    public static UserCatalog Unavailable(string reason, IUiErrorReporter errors) => new(reason, errors);

    public bool IsLoaded => Volatile.Read(ref _loaded) == 1;

    public long Version => Interlocked.Read(ref _version);

    public string? LoadError => Volatile.Read(ref _loadError);

    public UserDirectory Directory => Volatile.Read(ref _directory);

    public Task RefreshAsync()
    {
        lock (_gate)
        {
            if (_loading)
            {
                // Đang đọc: lần đọc đó có thể bắt đầu trước thay đổi vừa ghi ⇒ hẹn thêm một lần
                _next ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                return _next.Task;
            }

            _loading = true;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(() => LoadLoopAsync(done));
        return done.Task;
    }

    public Task<UserAdminResult> CreateUserAsync(UserDraft draft, string password, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.CreateUserAsync(me, draft, password, cancellationToken));

    public Task<UserAdminResult> UpdateUserAsync(long userId, UserDraft draft, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.UpdateUserAsync(me, userId, draft, cancellationToken));

    public Task<UserAdminResult> SetDisabledAsync(long userId, bool disabled, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.SetUserDisabledAsync(me, userId, disabled, cancellationToken));

    public Task<UserAdminResult> ResetPasswordAsync(long userId, string password, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.ResetPasswordAsync(me, userId, password, cancellationToken));

    public Task<UserAdminResult> UnlockAsync(long userId, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.UnlockUserAsync(me, userId, cancellationToken));

    public Task<UserAdminResult> DeleteUserAsync(long userId, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.DeleteUserAsync(me, userId, cancellationToken));

    public Task<UserAdminResult> SaveRoleAsync(long? roleId, RoleDraft draft, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.SaveRoleAsync(me, roleId, draft, cancellationToken));

    public Task<UserAdminResult> DeleteRoleAsync(long roleId, AdminUser actor, CancellationToken cancellationToken) =>
        WriteAsync(actor, (service, me) => service.DeleteRoleAsync(me, roleId, cancellationToken));

    private async Task<UserAdminResult> WriteAsync(AdminUser actor, Func<UserAdministrationService, UserAdminActor, Task<UserAdminResult>> action)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_service is not { } service)
        {
            throw new InvalidOperationException(_unavailableReason);
        }

        try
        {
            var result = await Task.Run(() => action(service, new UserAdminActor(actor.Login, AccessChannel.ServerConsole))).ConfigureAwait(false);
            if (result.Audit is { } audit)
            {
                _audited(audit);
            }

            return result;
        }
        finally
        {
            await RefreshAsync().ConfigureAwait(false);
        }
    }

    private async Task LoadLoopAsync(TaskCompletionSource done)
    {
        while (true)
        {
            await LoadOnceAsync().ConfigureAwait(false);
            done.TrySetResult();
            lock (_gate)
            {
                if (_next is null)
                {
                    _loading = false;
                    return;
                }

                (done, _next) = (_next, null);
            }
        }
    }

    private async Task LoadOnceAsync()
    {
        try
        {
            if (_service is null)
            {
                return;
            }

            var directory = await _service.LoadAsync(CancellationToken.None).ConfigureAwait(false);
            Volatile.Write(ref _directory, directory);
            Volatile.Write(ref _loadError, null);
            Volatile.Write(ref _loaded, 1);
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _loadError, ex.Message);
            _errors.Report("Đọc danh sách người dùng", ex);
        }
        finally
        {
            Interlocked.Increment(ref _version);
        }
    }
}
