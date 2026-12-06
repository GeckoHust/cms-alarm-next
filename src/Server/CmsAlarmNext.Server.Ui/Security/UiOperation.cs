using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;

namespace CmsAlarmNext.Server.Ui.Security;

/// <summary>
/// Thao tác cần đăng nhập trên giao diện Server: khoá chữ hiển thị (<c>Op_*</c> trong resx) + quyền cần có (kế hoạch đăng nhập mục 3.2).
/// Kiểu riêng (không dùng chuỗi) để mọi chỗ gọi <see cref="AdminGate.Require"/> phải khai báo quyền — trình biên dịch bắt chỗ sót.
/// Đây chỉ là lớp ngoài: UseCase thật phải kiểm lại quyền của người thao tác.
/// </summary>
public sealed class UiOperation
{
    private UiOperation(string textKey, string? permission)
    {
        TextKey = textKey;
        Permission = permission;
    }

    /// <summary>Đăng nhập thuần (bấm ô đăng nhập) — không cần quyền.</summary>
    public static UiOperation Login { get; } = new("Op_Login", null);

    public static UiOperation Exit { get; } = new("Op_Exit", Permissions.ServerExit);

    public static UiOperation Arm { get; } = new("Op_Arm", Permissions.ArmingControl);

    public static UiOperation Disarm { get; } = new("Op_Disarm", Permissions.ArmingControl);

    public static UiOperation ExportSupport { get; } = new("Op_ExportSupport", Permissions.SupportExport);

    public static UiOperation DeviceAdd { get; } = new("Op_DeviceAdd", Permissions.DevicesManage);

    public static UiOperation DeviceEdit { get; } = new("Op_DeviceEdit", Permissions.DevicesManage);

    public static UiOperation DeviceDelete { get; } = new("Op_DeviceDelete", Permissions.DevicesManage);

    public static UiOperation DeviceRestore { get; } = new("Op_DeviceRestore", Permissions.DevicesManage);

    public static UiOperation DeviceImport { get; } = new("Op_DeviceImport", Permissions.DevicesManage);

    public static UiOperation DeviceExport { get; } = new("Op_DeviceExport", Permissions.DevicesExport);

    public static UiOperation ChannelAdd { get; } = new("Op_ChannelAdd", Permissions.DevicesManage);

    public static UiOperation ChannelEdit { get; } = new("Op_ChannelEdit", Permissions.DevicesManage);

    public static UiOperation ChannelDelete { get; } = new("Op_ChannelDelete", Permissions.DevicesManage);

    /// <summary>Thêm / sửa / xoá site (GD-02f) — cùng quyền quản lý thiết bị.</summary>
    public static UiOperation SiteManage { get; } = new("Op_SiteManage", Permissions.DevicesManage);

    public static UiOperation CameraAdd { get; } = new("Op_CameraAdd", Permissions.CamerasManage);

    public static UiOperation CameraEdit { get; } = new("Op_CameraEdit", Permissions.CamerasManage);

    public static UiOperation CameraDelete { get; } = new("Op_CameraDelete", Permissions.CamerasManage);

    public static UiOperation CameraRestore { get; } = new("Op_CameraRestore", Permissions.CamerasManage);

    /// <summary>Kiểm tra kết nối dùng mật khẩu đã lưu ⇒ cùng quyền quản lý camera.</summary>
    public static UiOperation CameraTest { get; } = new("Op_CameraTest", Permissions.CamerasManage);

    public static UiOperation CameraImport { get; } = new("Op_CameraImport", Permissions.CamerasManage);

    /// <summary>Tệp xuất có địa chỉ và tài khoản camera (không có mật khẩu) ⇒ cùng quyền quản lý camera.</summary>
    public static UiOperation CameraExport { get; } = new("Op_CameraExport", Permissions.CamerasManage);

    public static UiOperation VmsServerManage { get; } = new("Op_VmsServerManage", Permissions.CamerasManage);

    /// <summary>Đổi cổng RTSP, khởi động lại VMS Core (CAM-05).</summary>
    public static UiOperation VmsCoreManage { get; } = new("Op_VmsCoreManage", Permissions.CamerasManage);

    /// <summary>Thêm, sao chép luật, tạo cho nhiều đầu vào (LCB-05).</summary>
    public static UiOperation RuleAdd { get; } = new("Op_RuleAdd", Permissions.RulesManage);

    /// <summary>Sửa, bật / tắt, sửa hàng loạt.</summary>
    public static UiOperation RuleEdit { get; } = new("Op_RuleEdit", Permissions.RulesManage);

    public static UiOperation RuleDelete { get; } = new("Op_RuleDelete", Permissions.RulesManage);

    public static UiOperation ContactAdd { get; } = new("Op_ContactAdd", Permissions.NotificationsManage);

    /// <summary>Sửa, bật / tắt người nhận; cũng là quyền xem số điện thoại, email, Zalo ID không bị che (L7).</summary>
    public static UiOperation ContactEdit { get; } = new("Op_ContactEdit", Permissions.NotificationsManage);

    public static UiOperation ContactDelete { get; } = new("Op_ContactDelete", Permissions.NotificationsManage);

    public static UiOperation ContactRestore { get; } = new("Op_ContactRestore", Permissions.NotificationsManage);

    /// <summary>Thêm bản đồ (MAP-04).</summary>
    public static UiOperation MapAdd { get; } = new("Op_MapAdd", Permissions.MapEdit);

    /// <summary>Sửa tên, site, cha, ảnh nền, ghi chú; đổi thứ tự bản đồ.</summary>
    public static UiOperation MapEdit { get; } = new("Op_MapEdit", Permissions.MapEdit);

    public static UiOperation MapDelete { get; } = new("Op_MapDelete", Permissions.MapEdit);

    /// <summary>Chế độ Sửa bản đồ: đặt / dời / gỡ mục, hàng rào, lưu (MAP-05).</summary>
    public static UiOperation MapLayout { get; } = new("Op_MapLayout", Permissions.MapEdit);

    /// <summary>Thêm / xoá icon tự thêm.</summary>
    public static UiOperation MapIcons { get; } = new("Op_MapIcons", Permissions.MapEdit);

    /// <summary>Cài đặt nền GIS: địa chỉ Map Server, kiểu nền, xoá bộ đệm (GIS-03b).</summary>
    public static UiOperation MapGeoSettings { get; } = new("Op_MapGeoSettings", Permissions.MapEdit);

    /// <summary>Thêm người dùng (DN-02).</summary>
    public static UiOperation UserAdd { get; } = new("Op_UserAdd", Permissions.UsersManage);

    /// <summary>Sửa tên hiển thị / vai trò, vô hiệu hoá / kích hoạt, mở khoá; cũng là quyền xem trang Người dùng.</summary>
    public static UiOperation UserEdit { get; } = new("Op_UserEdit", Permissions.UsersManage);

    public static UiOperation UserDelete { get; } = new("Op_UserDelete", Permissions.UsersManage);

    public static UiOperation UserResetPassword { get; } = new("Op_UserResetPassword", Permissions.UsersManage);

    /// <summary>Thêm / sửa / xoá vai trò tuỳ chỉnh.</summary>
    public static UiOperation RoleManage { get; } = new("Op_RoleManage", Permissions.UsersManage);

    /// <summary>Sửa cấu hình kết nối CSDL khi CSDL đang Tốt (DB-01). CSDL chưa dùng được thì hộp mở không cần đăng nhập, như VMS.Server.</summary>
    public static UiOperation DatabaseConfig { get; } = new("Op_DatabaseConfig", Permissions.SystemManage);

    public static UiOperation SystemSettings { get; } = new("Op_SystemSettings", Permissions.SystemManage);

    public static IReadOnlyList<UiOperation> All { get; } =
    [
        Login, Exit, Arm, Disarm, ExportSupport,
        DeviceAdd, DeviceEdit, DeviceDelete, DeviceRestore, DeviceImport, DeviceExport,
        ChannelAdd, ChannelEdit, ChannelDelete, SiteManage,
        CameraAdd, CameraEdit, CameraDelete, CameraRestore, CameraTest, CameraImport, CameraExport, VmsServerManage, VmsCoreManage,
        RuleAdd, RuleEdit, RuleDelete, ContactAdd, ContactEdit, ContactDelete, ContactRestore,
        MapAdd, MapEdit, MapDelete, MapLayout, MapIcons, MapGeoSettings,
        UserAdd, UserEdit, UserDelete, UserResetPassword, RoleManage,
        DatabaseConfig, SystemSettings,
    ];

    public string TextKey { get; }

    /// <summary>Quyền cần có; null chỉ cho <see cref="Login"/>.</summary>
    public string? Permission { get; }

    public string DisplayText => UiText.Get(TextKey);

    /// <summary>Đã đăng nhập và có quyền (fail-closed: chưa đăng nhập / thiếu quyền / quyền lạ → false).</summary>
    public bool IsAllowedFor(AdminUser? user) =>
        user is not null && (Permission is null || user.HasPermission(Permission));

    public override string ToString() => TextKey;
}
