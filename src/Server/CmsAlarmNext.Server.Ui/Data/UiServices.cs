using CmsAlarmNext.Server.Ui.Preferences;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// Mọi thứ giao diện Server cần từ bên ngoài. Bản mẫu (GD-01): exe cài bằng dữ liệu mẫu trong bộ nhớ (<see cref="IsDemo"/> = true →
/// hiện nhãn "Dữ liệu mẫu"). Bản thật: cài bằng UseCase trong tiến trình.
/// Trang Camera đọc CSDL khi <see cref="ICameraCatalog.SourceName"/> khác null (CAM-05). <paramref name="Arms"/>: ARM / DISARM theo site (GD-05b).
/// <paramref name="Users"/>: người dùng, vai trò (DN-02) — cùng nguồn với <paramref name="Auth"/>.
/// <paramref name="DeviceSourceName"/>: trang Thiết bị không dùng dữ liệu mẫu mà đọc CSDL tên này; <paramref name="DeviceSourceWritable"/> = true
/// khi đó là CSDL của CMS Alarm Next (DB-02, ghi được), false khi là bản sao CMS cũ (chỉ đọc).
/// </summary>
public sealed record UiServices(
    IServerStatusSource Status,
    ILogFeed Logs,
    IAuditFeed Audit,
    IDeviceCatalog Devices,
    ICameraCatalog Cameras,
    IContactCatalog Contacts,
    IRuleCatalog Rules,
    IMapCatalog Maps,
    IArmControl Arms,
    IAdminAuthService Auth,
    IUserCatalog Users,
    ISystemSettingsCatalog Settings,
    IUiPreferencesStore Preferences,
    IUiErrorReporter Errors,
    bool IsDemo,
    string Version,
    string? DeviceSourceName = null,
    IDatabaseSetup? DatabaseSetup = null,
    bool DeviceSourceWritable = false);
