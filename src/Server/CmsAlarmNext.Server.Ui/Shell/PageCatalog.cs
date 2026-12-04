using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Shell;

/// <summary>Thứ trang cần để làm việc: dữ liệu, phiên quản trị, cửa kiểm đăng nhập, chuyển trang.</summary>
public sealed record PageContext(UiServices Services, AdminSession Session, AdminGate Gate, Action<string> Navigate)
{
    /// <summary>Site đang làm việc (GD-05a). Cửa sổ chính truyền phạm vi dùng chung; test không đặt thì mỗi ngữ cảnh có phạm vi riêng (Tất cả).</summary>
    public SiteScope Scope { get; init; } = new();
}

/// <summary>Nhóm menu trái (GD-05a, như web admin VMS Pro): mục đứng riêng trên cùng / cấu hình theo site / cấu hình chung.</summary>
public enum PageGroup
{
    System,
    Site,
    General,
}

public sealed record PageDefinition(string Key, string TitleKey, IconChar Icon, Func<PageContext, PageForm> Create, PageGroup Group = PageGroup.General);

/// <summary>
/// Menu 12 mục của giao diện Server (kế hoạch mục 4.2) — nguồn duy nhất cho thứ tự, nhóm, chữ, icon và cách tạo trang.
/// Thứ tự trong danh sách = thứ tự trên menu; trang cùng nhóm phải liền nhau (GD-05a).
/// Trang chưa làm dùng <see cref="PlannedPage"/> (ghi rõ đợt sẽ làm).
/// </summary>
public static class PageCatalog
{
    public const string Overview = "overview";
    public const string SiteDashboard = "site-dashboard";
    public const string Sites = "sites";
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
        new(Overview, "Page_Overview", IconChar.Globe, c => new OverviewPage(c), PageGroup.System),
        new(SiteDashboard, "Page_SiteDashboard", IconChar.Gauge, c => new SiteDashboardPage(c), PageGroup.Site),
        new(Map, "Page_Map", IconChar.Map, c => new MapPage(c), PageGroup.Site),
        new(Devices, "Page_Devices", IconChar.Microchip, c => new DevicesPage(c), PageGroup.Site),
        new(Cameras, "Page_Cameras", IconChar.Video, c => new CamerasPage(c), PageGroup.Site),
        new(Rules, "Page_Rules", IconChar.Bell, c => new RulesPage(c), PageGroup.Site),
        new(Sites, "Page_Sites", IconChar.LocationDot, c => new SitesPage(c)),
        new(Notifications, "Page_Notifications", IconChar.Envelope, c => new NotificationsPage(c)),
        new(Users, "Page_Users", IconChar.Users, _ => new PlannedPage("Page_Users", "Planned_Users", "GD-03", "4.2")),
        new(System, "Page_System", IconChar.Gears, _ => new PlannedPage("Page_System", "Planned_System", "GD-03, GD-04", "4.2, 6")),
        new(License, "Page_License", IconChar.Certificate, _ => new PlannedPage("Page_License", "Planned_License", "GD-04", "4.2")),
        new(Log, "Page_Log", IconChar.FileLines, c => new LogPage(c)),
    ];
}
