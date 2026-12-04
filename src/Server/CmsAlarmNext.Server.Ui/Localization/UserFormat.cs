using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Chữ và màu của trang Người dùng (DN-02). Không chứa luật — lõi quyết định.</summary>
internal static class UserFormat
{
    /// <summary>Nhóm quyền trên hộp sửa vai trò (khoá chữ <c>PermGroup_*</c>). Phải phủ đủ <see cref="Permissions.All"/> (test kiểm).</summary>
    public static IReadOnlyList<(string GroupKey, IReadOnlyList<string> Permissions)> PermissionGroups { get; } =
    [
        ("PermGroup_Devices", [Permissions.DevicesManage, Permissions.DevicesExport]),
        ("PermGroup_Monitoring", [Permissions.ArmingControl]),
        ("PermGroup_Map", [Permissions.MapEdit]),
        ("PermGroup_Rules", [Permissions.RulesManage]),
        ("PermGroup_Cameras", [Permissions.CamerasManage]),
        ("PermGroup_Notifications", [Permissions.NotificationsManage]),
        ("PermGroup_Users", [Permissions.UsersManage]),
        ("PermGroup_System", [Permissions.SystemManage, Permissions.LicenseManage, Permissions.SupportExport, Permissions.ServerExit]),
    ];

    public static string PermissionName(string permission) => UiText.Get(PermissionKey(permission));

    public static string PermissionKey(string permission) => "Perm_" + permission.Replace('.', '_');

    /// <summary>Trạng thái theo thứ tự ưu tiên: vô hiệu → tạm khoá → phải đổi mật khẩu → hoạt động.</summary>
    public static string State(UserSummary user, DateTimeOffset now) =>
        user.IsDisabled ? UiText.Get("UserState_Disabled")
        : IsLocked(user, now) ? UiText.Format("UserState_Locked", user.LockoutEnd!.Value.ToLocalTime().ToString("HH:mm", UiText.Culture))
        : user.MustChangePassword ? UiText.Get("UserState_MustChange")
        : UiText.Get("UserState_Active");

    public static Color StateColor(UserSummary user, DateTimeOffset now) =>
        user.IsDisabled ? UiTheme.StatusOff
        : IsLocked(user, now) ? UiTheme.StatusAlarm
        : user.MustChangePassword ? UiTheme.StatusTrouble
        : UiTheme.StatusOk;

    public static bool IsLocked(UserSummary user, DateTimeOffset now) => user.LockoutEnd is { } end && end > now;

    /// <summary>Tên các vai trò, vai trò Quản trị đứng đầu; không có ⇒ "(không có vai trò)".</summary>
    public static string Roles(UserSummary user, UserDirectory directory)
    {
        var names = user.RoleIds
            .Select(directory.FindRole)
            .OfType<RoleSummary>()
            .OrderBy(r => r.IsSystem ? 0 : 1)
            .ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => r.Name)
            .ToList();
        return names.Count == 0 ? UiText.Get("Users_NoRoles") : string.Join(", ", names);
    }

    public static string LastLogin(UserSummary user) => user.LastLoginAt is { } at ? UiFormat.Time(at) : UiText.Get("Users_Never");

    /// <summary>Số quyền của vai trò: Quản trị ⇒ "Tất cả"; còn lại "n / 12".</summary>
    public static string PermissionCount(RoleSummary role) =>
        role.IsSystem ? UiText.Get("Roles_All") : $"{UiFormat.Number(role.Permissions.Count)} / {UiFormat.Number(Permissions.All.Count)}";

    /// <summary>Lý do lõi từ chối, mỗi lý do một dòng (vi phạm chính sách mật khẩu: từng luật một dòng).</summary>
    public static IReadOnlyList<string> ProblemLines(UserAdminResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Problem switch
        {
            null => [],
            UserAdminProblem.PasswordPolicy when result.Violations.Count > 0 => [.. result.Violations.Select(ChangePasswordDialog.ViolationText)],
            UserAdminProblem.RoleInUse => [UiText.Format("UserProblem_RoleInUse", UiFormat.Number(result.UsersInRole))],
            UserAdminProblem.LoginInvalid => [UiText.Format("UserProblem_LoginInvalid", UserAdminRules.LoginMinLength, UserAdminRules.LoginMaxLength)],
            { } problem => [UiText.Get("UserProblem_" + problem)],
        };
    }

    public static string Problem(UserAdminResult result) => string.Join(" · ", ProblemLines(result));
}
