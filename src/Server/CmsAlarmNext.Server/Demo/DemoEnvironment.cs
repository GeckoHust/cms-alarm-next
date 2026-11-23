using System.Reflection;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Preferences;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Dựng dữ liệu mẫu cho giao diện (GD-01, GD-02). Chỉ chạy trong bộ nhớ: không mở socket, không đọc / ghi CSDL, không ghi
/// <c>%ProgramData%</c>. Giao diện hiện nhãn "Dữ liệu mẫu" vì <see cref="UiServices.IsDemo"/> = true.
/// Bộ xác thực mẫu chỉ nằm trong thư mục này — phải gỡ / thay trước khi phát hành (xem README.md cùng thư mục).
/// </summary>
internal sealed class DemoEnvironment : IDisposable
{
    private readonly DemoLogFeed _logs;
    private readonly DemoDeviceCatalog _devices;

    private DemoEnvironment(DemoLogFeed logs, DemoDeviceCatalog devices, UiServices services)
    {
        _logs = logs;
        _devices = devices;
        Services = services;
    }

    public UiServices Services { get; }

    public IUiErrorReporter Errors => _logs;

    internal DemoDeviceCatalog DeviceCatalog => _devices;

    /// <param name="deviceCount">Số thiết bị mẫu (thử lưới lớn: tham số dòng lệnh <c>--demo-devices=5000</c>).</param>
    /// <param name="startBackgroundLog">false = không chạy bộ hẹn giờ nền (log mẫu, giả lập thiết bị) — dùng cho test.</param>
    /// <param name="legacyDevices">Có ⇒ trang Thiết bị đọc bản sao CSDL CMS cũ (chỉ đọc) thay danh mục mẫu; các trang khác vẫn dữ liệu mẫu.</param>
    /// <param name="deviceStore">Có ⇒ trang Thiết bị đọc / ghi CSDL CMS Alarm Next (DB-02) thay dữ liệu mẫu; nạp ở nền (<see cref="DemoDeviceCatalog.StartLoading"/>).</param>
    /// <param name="databaseSetup">Có ⇒ bấm thẻ CSDL ở Tổng quan mở hộp Cấu hình CSDL (DB-01).</param>
    /// <param name="authFactory">
    /// Có ⇒ đăng nhập thật thay tài khoản mẫu (DN-01, chạy với <c>--db</c>); nhận feed nhật ký thao tác + log để hiện lên giao diện.
    /// </param>
    public static DemoEnvironment Create(
        TimeProvider? time = null,
        string? preferencesPath = null,
        bool startBackgroundLog = true,
        int deviceCount = DemoDeviceCatalog.DefaultDeviceCount,
        Legacy.LegacyDeviceCatalog? legacyDevices = null,
        Func<DatabaseStatus>? databaseStatus = null,
        Func<DemoAuditFeed, DemoLogFeed, IAdminAuthService>? authFactory = null,
        IDatabaseSetup? databaseSetup = null,
        Devices.IDeviceStore? deviceStore = null)
    {
        time ??= TimeProvider.System;
        var logs = new DemoLogFeed(time, startBackgroundLog);
        var audit = new DemoAuditFeed(time);
        var devices = deviceStore is not null
            ? new DemoDeviceCatalog(time, audit, deviceStore, logs)
            : new DemoDeviceCatalog(time, audit, deviceCount, simulate: startBackgroundLog && legacyDevices is null);
        var services = new UiServices(
            Status: new DemoServerStatusSource(time, legacyDevices is null ? devices.GetSummary : legacyDevices.GetSummary, databaseStatus),
            Logs: logs,
            Audit: audit,
            Devices: (IDeviceCatalog?)legacyDevices ?? devices,
            Auth: authFactory?.Invoke(audit, logs) ?? new DemoAdminAuthService(audit),
            Preferences: new JsonUiPreferencesStore(preferencesPath ?? JsonUiPreferencesStore.DefaultFilePath),
            Errors: logs,
            IsDemo: true,
            Version: ProductVersion(),
            DeviceSourceName: legacyDevices?.DatabaseName ?? devices.StoreName,
            DatabaseSetup: databaseSetup,
            DeviceSourceWritable: legacyDevices is null && devices.StoreName is not null);
        return new DemoEnvironment(logs, devices, services);
    }

    public void Dispose()
    {
        _devices.Dispose();
        _logs.Dispose();
    }

    private static string ProductVersion()
    {
        var info = typeof(DemoEnvironment).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        // Bỏ phần "+<hash commit>" SDK tự thêm
        return info?.Split('+')[0] ?? "0.0.0";
    }
}
