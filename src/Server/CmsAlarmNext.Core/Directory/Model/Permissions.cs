using System.Collections.Frozen;

namespace CmsAlarmNext.Core.Directory.Model;

/// <summary>
/// Danh mục quyền (khoá chuỗi cố định, lưu vào bảng <c>role_permissions</c> theo khoá). Kế hoạch đăng nhập mục 3.2.
/// Đổi tên khoá = phải chuyển dữ liệu; bỏ khoá thì dữ liệu cũ bị bỏ qua (không cấp quyền).
/// </summary>
public static class Permissions
{
    public const string DevicesManage = "devices.manage";
    public const string DevicesExport = "devices.export";
    public const string ArmingControl = "arming.control";
    public const string MapEdit = "map.edit";
    public const string RulesManage = "rules.manage";
    public const string CamerasManage = "cameras.manage";
    public const string NotificationsManage = "notifications.manage";
    public const string UsersManage = "users.manage";
    public const string SystemManage = "system.manage";
    public const string LicenseManage = "license.manage";
    public const string SupportExport = "support.export";
    public const string ServerExit = "server.exit";

    public static IReadOnlyList<string> All { get; } =
    [
        DevicesManage,
        DevicesExport,
        ArmingControl,
        MapEdit,
        RulesManage,
        CamerasManage,
        NotificationsManage,
        UsersManage,
        SystemManage,
        LicenseManage,
        SupportExport,
        ServerExit,
    ];

    private static readonly FrozenSet<string> Known = All.ToFrozenSet(StringComparer.Ordinal);

    public static bool IsKnown(string? permission) => permission is not null && Known.Contains(permission);
}
