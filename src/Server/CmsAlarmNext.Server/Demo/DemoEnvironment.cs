using System.Reflection;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Notification.Ports;
using CmsAlarmNext.Core.Settings.Ports;
using CmsAlarmNext.Server.DeviceGateway;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Maps;
using CmsAlarmNext.Server.Media;
using CmsAlarmNext.Server.Notification;
using CmsAlarmNext.Server.Settings;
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
    private static readonly TimeSpan CameraShutdownTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AlarmShutdownTimeout = TimeSpan.FromSeconds(5);
    private readonly DemoDeviceCatalog _devices;
    private readonly CameraCatalog _cameras;
    private readonly AlarmCatalogs _alarms;
    private readonly MapCatalogs _maps;

    private DemoEnvironment(
        DemoLogFeed logs, DemoDeviceCatalog devices, CameraCatalog cameras, AlarmCatalogs alarms, MapCatalogs maps, UiServices services,
        DeviceGatewayRuntime? deviceGateway, SystemSettingsCatalog settings)
    {
        _logs = logs;
        SystemSettings = settings;
        DeviceGateway = deviceGateway;
        _devices = devices;
        _cameras = cameras;
        _alarms = alarms;
        _maps = maps;
        Services = services;
    }

    public UiServices Services { get; }

    internal SystemSettingsCatalog SystemSettings { get; }

    public IUiErrorReporter Errors => _logs;

    internal DemoDeviceCatalog DeviceCatalog => _devices;

    internal CameraCatalog CameraCatalog => _cameras;

    internal AlarmCatalogs AlarmCatalogs => _alarms;

    internal MapCatalogs MapCatalogs => _maps;

    /// <summary>Device Gateway thật (DG-02) — chỉ có ở chế độ CSDL khi không tắt bằng <c>--no-device-gateway</c>. Bắt đầu khi gọi <see cref="DeviceGatewayRuntime.Start"/>.</summary>
    internal DeviceGatewayRuntime? DeviceGateway { get; }

    /// <param name="deviceCount">Số thiết bị mẫu (thử lưới lớn: tham số dòng lệnh <c>--demo-devices=5000</c>).</param>
    /// <param name="startBackgroundLog">false = không chạy bộ hẹn giờ nền (log mẫu, giả lập thiết bị) — dùng cho test.</param>
    /// <param name="legacyDevices">Có ⇒ trang Thiết bị đọc bản sao CSDL CMS cũ (chỉ đọc) thay danh mục mẫu; các trang khác vẫn dữ liệu mẫu.</param>
    /// <param name="deviceStore">Có ⇒ trang Thiết bị đọc / ghi CSDL CMS Alarm Next (DB-02) thay dữ liệu mẫu; nạp ở nền (<see cref="DemoDeviceCatalog.StartLoading"/>).</param>
    /// <param name="databaseSetup">Có ⇒ bấm thẻ CSDL ở Tổng quan mở hộp Cấu hình CSDL (DB-01).</param>
    /// <param name="identityFactory">
    /// Có ⇒ đăng nhập + trang Người dùng thật thay bản mẫu trong bộ nhớ (DN-01 / DN-02, chạy với <c>--db</c>); nhận feed nhật ký thao tác + log để hiện lên giao diện.
    /// </param>
    /// <param name="cameraFactory">Có ⇒ trang Camera đọc / ghi CSDL và chạy VMS Core (CAM-05) thay camera mẫu.</param>
    /// <param name="ruleStore">Có ⇒ luật cảnh báo lưu CSDL (LCB-03); null ⇒ bộ nhớ, có luật mẫu (trừ <paramref name="legacyDevices"/>).</param>
    /// <param name="contactStore">Có ⇒ danh bạ lưu CSDL (LCB-03); null ⇒ bộ nhớ, có người nhận mẫu (trừ <paramref name="legacyDevices"/>).</param>
    /// <param name="mapStores">Có ⇒ bản đồ lưu CSDL (MAP-04); null ⇒ bộ nhớ, có bản đồ mẫu khi thiết bị cũng là mẫu.</param>
    /// <param name="armStore">Có ⇒ trạng thái ARM lưu CSDL (GD-05b); null ⇒ bộ nhớ, có trạng thái mẫu khi thiết bị cũng là mẫu (còn lại: mọi site chưa rõ).</param>
    /// <param name="settingsStore">Có ⇒ cấu hình hệ thống lưu CSDL (HT-01); null ⇒ kho bộ nhớ.</param>
    /// <param name="deviceGateway">
    /// true + có <paramref name="deviceStore"/> ⇒ dựng Device Gateway thật (DG-02): kết nối thiết bị trong CSDL, trạng thái sống lên trang Thiết bị / Bản đồ.
    /// Không bao giờ chạy với dữ liệu mẫu hay <paramref name="legacyDevices"/> (thiết bị mẫu có IP thật; thiết bị CMS cũ đang được CMS cũ kết nối — chốt C1).
    /// </param>
    public static DemoEnvironment Create(
        TimeProvider? time = null,
        string? preferencesPath = null,
        bool startBackgroundLog = true,
        int deviceCount = DemoDeviceCatalog.DefaultDeviceCount,
        Legacy.LegacyDeviceCatalog? legacyDevices = null,
        Func<DatabaseStatus>? databaseStatus = null,
        Func<DemoAuditFeed, DemoLogFeed, Identity.IdentityServices>? identityFactory = null,
        IDatabaseSetup? databaseSetup = null,
        Devices.IDeviceStore? deviceStore = null,
        Func<ISiteDirectory, DemoAuditFeed, DemoLogFeed, CameraCatalog>? cameraFactory = null,
        IRuleStore? ruleStore = null,
        IContactStore? contactStore = null,
        MapStores? mapStores = null,
        bool deviceGateway = false,
        IArmStateStore? armStore = null,
        ISystemSettingsStore? settingsStore = null)
    {
        time ??= TimeProvider.System;
        var runGateway = deviceGateway && deviceStore is not null && legacyDevices is null;

        // Device Gateway thật chạy ⇒ không phát dòng log mẫu nhóm DeviceGateway (tránh lẫn log giả với log thật)
        var logs = new DemoLogFeed(time, startBackgroundLog, runGateway ? UiLogLoggerFactory.Category : null);
        var audit = new DemoAuditFeed(time);
        var devices = deviceStore is not null
            ? new DemoDeviceCatalog(time, audit, deviceStore, logs)
            : new DemoDeviceCatalog(time, audit, deviceCount, simulate: startBackgroundLog && legacyDevices is null);
        var deviceCatalog = (IDeviceCatalog?)legacyDevices ?? devices;
        bool DevicesLoaded() => legacyDevices is not null || devices.IsLoaded;
        var sites = new DeviceSiteDirectory(deviceCatalog, DevicesLoaded);
        var cameras = cameraFactory?.Invoke(sites, audit, logs) ?? DemoCameras.Create(sites, audit, logs, time);
        if (legacyDevices is null)
        {
            contactStore ??= DemoContacts.CreateStore();

            // Luật mẫu chỉ dựng trên thiết bị mẫu: danh mục lấy từ CSDL thì không trộn luật giả vào
            if (deviceStore is null && contactStore is MemoryContactStore sampleContacts)
            {
                ruleStore ??= DemoRules.CreateStore(devices, cameras, sampleContacts);
            }

            // Bản đồ mẫu, ARM mẫu cũng vậy
            if (deviceStore is null)
            {
                mapStores ??= DemoMaps.CreateStores(devices, cameras);
                armStore ??= DemoArms.CreateStore(devices, time);
            }
        }

        var alarms = new AlarmCatalogs(
            ruleStore, contactStore, new DevicePointDirectory(deviceCatalog, DevicesLoaded), new RuleCameraDirectory(cameras),
            (login, entry) => audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail), logs, time,
            armStore, new DeviceArmSiteDirectory(deviceCatalog, DevicesLoaded));
        devices.RuleUsage = alarms;
        devices.SiteDeleted = alarms.OnSiteDeletedAsync;
        var maps = new MapCatalogs(mapStores, deviceCatalog, DevicesLoaded, cameras, sites, alarms.Rules,
            (login, entry) => audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail), logs, time);
        devices.SiteInUseElsewhere = site => cameras.IsSiteInUse(site) || maps.IsSiteInUse(site);
        maps.Live.Arms = alarms.Arms;
        devices.MapUsage = maps;

        DeviceGatewayRuntime? gateway = null;
        if (runGateway)
        {
            var live = new DeviceLiveStore();
            devices.LiveStore = live;
            gateway = new DeviceGatewayRuntime(devices, () => devices.IsLoaded, live, new UiLogLoggerFactory(logs.Write), logs, time: time);
        }

        // Vai trò Device Gateway: thật khi chạy; CSDL / bản sao CMS cũ mà không chạy ⇒ Tắt; dữ liệu mẫu ⇒ số mẫu
        Func<HealthState>? gatewayHealth = gateway is not null ? gateway.GetHealth
            : deviceStore is not null || legacyDevices is not null ? () => HealthState.Off
            : null;
        var identity = identityFactory?.Invoke(audit, logs) ?? DemoIdentity.Create(audit, logs, time);
        var settings = new SystemSettingsCatalog(settingsStore,
            (login, entry) => audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail), logs, time);
        var services = new UiServices(
            Status: new DemoServerStatusSource(
                time, legacyDevices is null ? devices.GetSummary : legacyDevices.GetSummary, databaseStatus, cameras.GetHealth, gatewayHealth,
                // Chạy với CSDL: không hiện số mẫu như số thật (sự cố, máy trạm, host, dịch vụ chưa có nguồn ⇒ "—" / chưa rõ)
                sample: deviceStore is null),
            Logs: logs,
            Audit: audit,
            Devices: deviceCatalog,
            Cameras: cameras,
            Contacts: new ContactCatalog(alarms),
            Rules: new RuleCatalog(alarms, deviceCatalog, DevicesLoaded, cameras),
            Maps: new MapCatalog(maps, alarms, deviceCatalog, DevicesLoaded, cameras),
            Arms: new ArmControl(alarms.Arms, maps.Alarms.Disarm),
            Auth: identity.Auth,
            Users: identity.Users,
            Settings: settings,
            Preferences: new JsonUiPreferencesStore(preferencesPath ?? JsonUiPreferencesStore.DefaultFilePath),
            Errors: logs,
            IsDemo: true,
            Version: ProductVersion(),
            DeviceSourceName: legacyDevices?.DatabaseName ?? devices.StoreName,
            DatabaseSetup: databaseSetup,
            DeviceSourceWritable: legacyDevices is null && devices.StoreName is not null);
        return new DemoEnvironment(logs, devices, cameras, alarms, maps, services, gateway, settings);
    }

    public void Dispose()
    {
        // Gọi sau khi vòng lặp giao diện đã dừng; chạy trên thread pool để không kẹt vào luồng giao diện. Hết giờ thì thoát luôn — VMS Core có Job Object dừng theo
        // Device Gateway trước: dừng kết nối thiết bị rồi mới dừng các danh mục nó đọc (tự giới hạn 5 s, chờ thêm 1 s dự phòng)
        if (DeviceGateway is { } gateway
            && !Task.Run(async () => await gateway.DisposeAsync().ConfigureAwait(false)).Wait(DeviceGatewayRuntime.ShutdownTimeout + TimeSpan.FromSeconds(1)))
        {
            _logs.Report("Dừng Device Gateway", new TimeoutException("Chưa dừng xong — bỏ qua"));
        }

        if (!Task.Run(async () => await _cameras.DisposeAsync().ConfigureAwait(false)).Wait(CameraShutdownTimeout))
        {
            _logs.Report("Dừng vai trò Media", new TimeoutException("Chưa dừng xong sau 15 giây — bỏ qua"));
        }

        if (!Task.Run(async () => await _alarms.DisposeAsync().ConfigureAwait(false)).Wait(AlarmShutdownTimeout))
        {
            _logs.Report("Dừng nạp danh mục luật", new TimeoutException("Chưa dừng xong sau 5 giây — bỏ qua"));
        }

        if (!Task.Run(async () => await _maps.DisposeAsync().ConfigureAwait(false)).Wait(AlarmShutdownTimeout))
        {
            _logs.Report("Dừng nạp danh mục bản đồ", new TimeoutException("Chưa dừng xong sau 5 giây — bỏ qua"));
        }

        if (!Task.Run(async () => await SystemSettings.DisposeAsync().ConfigureAwait(false)).Wait(AlarmShutdownTimeout))
        {
            _logs.Report("Dừng nạp cấu hình hệ thống", new TimeoutException("Chưa dừng xong sau 5 giây — bỏ qua"));
        }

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
