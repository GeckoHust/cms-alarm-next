namespace CmsAlarmNext.Core.Directory.Model;

/// <summary>Một người dùng trên trang Người dùng (DN-02). Không mang chuỗi băm mật khẩu. Thời gian UTC.</summary>
public sealed record UserSummary(
    long Id,
    string Login,
    string DisplayName,
    bool IsDisabled,
    bool MustChangePassword,
    DateTimeOffset? LockoutEnd,
    DateTimeOffset? LastLoginAt,
    IReadOnlyList<long> RoleIds);

/// <summary>Một vai trò. <see cref="IsSystem"/> = vai trò Quản trị (mọi quyền, không sửa / xoá).</summary>
public sealed record RoleSummary(long Id, string Name, string? Description, bool IsSystem, IReadOnlyList<string> Permissions);

/// <summary>Toàn bộ người dùng + vai trò (số lượng nhỏ — đọc một lần, xét luật trên cả tập).</summary>
public sealed record UserDirectory(IReadOnlyList<UserSummary> Users, IReadOnlyList<RoleSummary> Roles)
{
    public static UserDirectory Empty { get; } = new([], []);

    public UserSummary? FindUser(long id) => Users.FirstOrDefault(u => u.Id == id);

    /// <param name="normalizedLogin">Tên đã chuẩn hoá bằng <see cref="LoginName.Normalize"/>.</param>
    public UserSummary? FindByLogin(string? normalizedLogin) =>
        normalizedLogin is null ? null : Users.FirstOrDefault(u => LoginName.Normalize(u.Login) == normalizedLogin);

    public RoleSummary? FindRole(long id) => Roles.FirstOrDefault(r => r.Id == id);

    public int CountUsers(long roleId) => Users.Count(u => u.RoleIds.Contains(roleId));

    /// <summary>Có vai trò Quản trị (vai trò không còn thì bỏ qua).</summary>
    public bool IsAdministrator(UserSummary user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.RoleIds.Any(id => FindRole(id)?.IsSystem == true);
    }

    /// <summary>Quyền thực tế theo các vai trò đang có (fail-closed như lúc đăng nhập).</summary>
    public PermissionSet PermissionsOf(UserSummary user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return PermissionSet.FromRoles(user.RoleIds
            .Select(FindRole)
            .OfType<RoleSummary>()
            .Select(r => new RoleGrant(r.Name, r.IsSystem, r.Permissions)));
    }

    public IEnumerable<AccountAdminState> AdminStates() =>
        Users.Select(u => new AccountAdminState(u.Id, u.IsDisabled, IsAdministrator(u)));
}

/// <summary>Thêm / sửa người dùng. Khi sửa, <see cref="Login"/> bị bỏ qua (tên đăng nhập không đổi sau khi tạo).</summary>
public sealed record UserDraft(string Login, string DisplayName, IReadOnlyList<long> RoleIds);

/// <summary>Thêm / sửa vai trò tuỳ chỉnh. <see cref="Permissions"/> là khoá trong <see cref="Model.Permissions"/>.</summary>
public sealed record RoleDraft(string Name, string? Description, IReadOnlyList<string> Permissions);

/// <summary>Lý do lõi từ chối một thao tác quản trị người dùng (không ghi gì).</summary>
public enum UserAdminProblem
{
    /// <summary>Người thao tác không còn tài khoản hoạt động có quyền <c>users.manage</c>.</summary>
    AccessDenied,

    /// <summary>Chỉ Quản trị được sửa / khoá / xoá / đặt lại mật khẩu tài khoản Quản trị, gán hoặc bỏ vai trò Quản trị.</summary>
    AdministratorOnly,

    LoginInvalid,
    LoginTaken,
    DisplayNameTooLong,
    PasswordPolicy,
    UserNotFound,
    RoleNotFound,
    RoleNameRequired,
    RoleNameTooLong,
    RoleNameTaken,
    DescriptionTooLong,
    UnknownPermission,
    SystemRoleReadOnly,
    RoleInUse,
    LastAdministrator,
    CannotDisableSelf,
    CannotDeleteSelf,

    /// <summary>Thay đổi làm chính người thao tác mất quyền <c>users.manage</c> (tự khoá mình khỏi trang).</summary>
    CannotRemoveOwnAccess,
}

/// <summary>Luật dữ liệu của trang Người dùng (DN-02) — kiểm thuần, không chạm lưu trữ.</summary>
public static class UserAdminRules
{
    public const int LoginMinLength = 3;
    public const int LoginMaxLength = 50;
    public const int DisplayNameMaxLength = 200;
    public const int RoleNameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    /// <summary>3–50 ký tự: chữ Latin không dấu, số, <c>. _ - @</c> (tránh ký tự trông giống nhau). Bỏ khoảng trắng hai đầu trước khi kiểm.</summary>
    public static bool IsValidLogin(string? login)
    {
        var trimmed = login?.Trim();
        return trimmed is { Length: >= LoginMinLength and <= LoginMaxLength } && trimmed.All(IsLoginChar);
    }

    /// <summary>Tên hiển thị: bỏ khoảng trắng hai đầu; trống ⇒ dùng tên đăng nhập.</summary>
    public static string DisplayNameOrLogin(string? displayName, string login)
    {
        var trimmed = displayName?.Trim();
        return string.IsNullOrEmpty(trimmed) ? login : trimmed;
    }

    /// <summary>Dạng so trùng tên vai trò (cột <c>name_normalized</c>): bỏ khoảng trắng hai đầu, chữ thường invariant.</summary>
    public static string NormalizeRoleName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant();
    }

    private static bool IsLoginChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '@';
}
