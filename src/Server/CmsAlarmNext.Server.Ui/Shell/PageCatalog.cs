using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Shell;

/// <summary>Thứ trang cần để làm việc: dữ liệu, phiên quản trị, cửa kiểm đăng nhập, chuyển trang.</summary>
public sealed record PageContext(UiServices Services, AdminSession Session, AdminGate Gate, Action<string> Navigate);

public sealed record PageDefinition(string Key, string TitleKey, IconChar Icon, Func<PageContext, PageForm> Create);

/// <summary>
/// Menu 10 mục của giao diện Server (kế hoạch mục 4.2) — nguồn duy nhất cho thứ tự, chữ, icon và cách tạo trang.
/// Trang chưa làm dùng <see cref="PlannedPage"/> (ghi rõ đợt sẽ làm).
/// </summary>
public static class PageCatalog
{
    public const string Overview = "overview";
    public const string Map = "map";
    public const string Devices = "devices";
    public const string Rules = "rules";
    public const string Cameras = "cameras";
    public const string Notifications = "notifications";
    public const string Users = "users";
    public const string System = "system";
    public const string License = "license";
    public const string Log = "log";

    public static IReadOnlyList<PageDefinition> All { get; } =
    [
        new(Overview, "Page_Overview", IconChar.Gauge, c => new OverviewPage(c)),
        new(Map, "Page_Map", IconChar.Map, _ => new PlannedPage("Page_Map", "Planned_Map", "GD-05", "6, 7")),
        new(Devices, "Page_Devices", IconChar.Microchip, c => new DevicesPage(c)),
        new(Rules, "Page_Rules", IconChar.Bell, _ => new PlannedPage("Page_Rules", "Planned_Rules", "GD-04", "4.2")),
        new(Cameras, "Page_Cameras", IconChar.Video, _ => new PlannedPage("Page_Cameras", "Planned_Cameras", "GD-04", "4.2")),
        new(Notifications, "Page_Notifications", IconChar.Envelope, _ => new PlannedPage("Page_Notifications", "Planned_Notifications", "GD-04", "4.2")),
        new(Users, "Page_Users", IconChar.Users, _ => new PlannedPage("Page_Users", "Planned_Users", "GD-03", "4.2")),
        new(System, "Page_System", IconChar.Gears, _ => new PlannedPage("Page_System", "Planned_System", "GD-03, GD-04", "4.2, 6")),
        new(License, "Page_License", IconChar.Certificate, _ => new PlannedPage("Page_License", "Planned_License", "GD-04", "4.2")),
        new(Log, "Page_Log", IconChar.FileLines, c => new LogPage(c)),
    ];
}
