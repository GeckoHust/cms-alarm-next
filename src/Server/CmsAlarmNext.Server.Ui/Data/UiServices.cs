using CmsAlarmNext.Server.Ui.Preferences;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// Mọi thứ giao diện Server cần từ bên ngoài. Bản mẫu (GD-01): exe cài bằng dữ liệu mẫu trong bộ nhớ (<see cref="IsDemo"/> = true →
/// hiện nhãn "Dữ liệu mẫu"). Bản thật: cài bằng UseCase trong tiến trình.
/// </summary>
public sealed record UiServices(
    IServerStatusSource Status,
    ILogFeed Logs,
    IAuditFeed Audit,
    IDeviceCatalog Devices,
    IAdminAuthService Auth,
    IUiPreferencesStore Preferences,
    IUiErrorReporter Errors,
    bool IsDemo,
    string Version,
    string? DeviceSourceName = null,
    IDatabaseSetup? DatabaseSetup = null);
