using CmsAlarmNext.Core.Directory.Model;

namespace CmsAlarmNext.Core.Directory.Ports;

/// <summary>Một thay đổi của trang Người dùng (DN-02). Nơi lưu áp đúng một thay đổi mỗi lần, trong giao dịch.</summary>
public abstract record UserAdminChange;

/// <summary>Tạo người dùng: buộc đổi mật khẩu ở lần đăng nhập đầu.</summary>
public sealed record CreateUserChange(string Login, string LoginNormalized, string DisplayName, string PasswordHash, IReadOnlyList<long> RoleIds)
    : UserAdminChange;

/// <summary>Đổi tên hiển thị và thay toàn bộ vai trò.</summary>
public sealed record UpdateUserChange(long UserId, string DisplayName, IReadOnlyList<long> RoleIds) : UserAdminChange;

public sealed record SetUserDisabledChange(long UserId, bool IsDisabled) : UserAdminChange;

/// <summary>Đặt mật khẩu tạm: buộc đổi ở lần đăng nhập sau, đặt lại bộ đếm sai và khoá tạm.</summary>
public sealed record ResetPasswordChange(long UserId, string PasswordHash) : UserAdminChange;

/// <summary>Mở khoá tạm: đặt lại bộ đếm sai và thời điểm hết khoá.</summary>
public sealed record UnlockUserChange(long UserId) : UserAdminChange;

/// <summary>Xoá hẳn người dùng (gán vai trò xoá theo). Nhật ký vẫn giữ tên đăng nhập.</summary>
public sealed record DeleteUserChange(long UserId) : UserAdminChange;

public sealed record CreateRoleChange(string Name, string NameNormalized, string? Description, IReadOnlyList<string> Permissions) : UserAdminChange;

/// <summary>Sửa vai trò tuỳ chỉnh, thay toàn bộ tập quyền. Không bao giờ áp cho vai trò hệ thống.</summary>
public sealed record UpdateRoleChange(long RoleId, string Name, string NameNormalized, string? Description, IReadOnlyList<string> Permissions)
    : UserAdminChange;

/// <summary>Xoá vai trò tuỳ chỉnh không còn ai dùng. Không bao giờ áp cho vai trò hệ thống.</summary>
public sealed record DeleteRoleChange(long RoleId) : UserAdminChange;

/// <summary>
/// Kết quả xét luật trên trạng thái mới nhất. <see cref="Problem"/> khác null ⇒ từ chối, không ghi gì. <see cref="Change"/> null và không có lỗi ⇒ không có gì để đổi.
/// </summary>
public sealed record UserAdminDecision(UserAdminProblem? Problem, UserAdminChange? Change, AuditRecord? Audit, int UsersInRole = 0)
{
    public static UserAdminDecision Reject(UserAdminProblem problem, int usersInRole = 0) => new(problem, null, null, usersInRole);

    public static UserAdminDecision NoChange { get; } = new(null, null, null);

    public static UserAdminDecision Apply(UserAdminChange change, AuditRecord audit) => new(null, change, audit);
}

/// <summary>
/// Lưu trữ cho trang Người dùng (bảng <c>users</c>, <c>roles</c>, <c>role_permissions</c>, <c>user_roles</c>, <c>audit_log</c>). Thời gian truyền vào là UTC.
/// </summary>
public interface IUserAdminStore
{
    /// <summary>Đọc toàn bộ người dùng + vai trò (không khoá). Lỗi ném ra.</summary>
    Task<UserDirectory> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Trong một giao dịch, loại trừ mọi thao tác quản trị người dùng khác và việc tạo quản trị mặc định: đọc trạng thái mới nhất, gọi
    /// <paramref name="decide"/>; được chấp nhận thì ghi thay đổi + dòng nhật ký rồi commit (cùng giao dịch). Trả đúng quyết định đã áp.
    /// Lỗi hạ tầng ném ra — khi đó <b>không biết</b> đã lưu hay chưa (mất kết nối lúc commit).
    /// </summary>
    Task<UserAdminDecision> ExecuteAsync(Func<UserDirectory, UserAdminDecision> decide, DateTimeOffset now, CancellationToken cancellationToken);
}
