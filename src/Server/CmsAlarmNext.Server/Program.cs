using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.EventAlarm;
using CmsAlarmNext.Infrastructure.Maps;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Infrastructure.Notification;
using CmsAlarmNext.Infrastructure.Security;
using CmsAlarmNext.Infrastructure.Settings;
using CmsAlarmNext.Server.Database;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Identity;
using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Maps;
using CmsAlarmNext.Server.Media;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server;

/// <summary>
/// Đợt GD-01 (kế hoạch giao diện): mở giao diện Server với dữ liệu mẫu trong bộ nhớ — chưa có host / Windows Service / CSDL,
/// không mở kết nối ra ngoài. Khung hai chế độ (giao diện / service / headless) làm theo kế hoạch riêng.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        LegacyDeviceCatalog? legacy = null;
        if (LegacyConnectionString(args) is { } connectionString)
        {
            try
            {
                legacy = LegacyDeviceCatalog.Load(connectionString);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or Npgsql.NpgsqlException or TimeoutException)
            {
                // Không rơi về dữ liệu mẫu âm thầm: báo rõ rồi thoát
                MessageBox.Show("Không đọc được CSDL thiết bị (--legacy-db): " + ex.Message, "CMS Alarm Next Server",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        // CSDL (DB-01, như VMS.Server): --no-db ⇒ bản mẫu; --db="Host=…;Database=cmsnext;Username=postgres" (mật khẩu qua pgpass);
        // không thì tệp dbconfig.json (--db-config= hoặc %ProgramData%\CMSAlarmNext\config\) — mật khẩu mã hoá DPAPI
        DatabaseStartup startup;
        try
        {
            startup = DatabaseStartup.Resolve(args, AppContext.BaseDirectory);
        }
        catch (DatabaseConfigurationException ex)
        {
            MessageBox.Show("Cấu hình CSDL (--db) không hợp lệ: " + ex.Message, "CMS Alarm Next Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var databaseOptions = startup.Options;
        DatabaseStatusMonitor? monitor = null;
        Func<DatabaseStatus> databaseStatus = databaseOptions is null
            ? startup.StaticStatus
            : () => monitor?.Current ?? new DatabaseStatus(databaseOptions.Endpoint, databaseOptions.Database, HealthState.Unknown, startup.Source);

        // Có CSDL: đăng nhập thật (DN-01) + trang Người dùng (DN-02) — tài khoản, quyền, khoá tạm, nhật ký audit_log. Tệp cấu hình lỗi:
        // không xác thực được, không đọc được người dùng (không rơi về bản mẫu). Chưa cấu hình / --no-db: người dùng trong bộ nhớ (bản mẫu)
        ServerConsoleAuthService? consoleAuth = null;
        Func<DemoAuditFeed, DemoLogFeed, IdentityServices>? identityFactory = startup.Source switch
        {
            _ when databaseOptions is not null => (audit, logs) =>
            {
                consoleAuth = ServerConsoleAuthService.Create(databaseOptions, audit, logs);
                return new IdentityServices(consoleAuth, UserCatalog.Create(databaseOptions, audit, logs));
            },
            DatabaseConfigSource.InvalidConfigFile => (_, logs) =>
            {
                var reason = startup.Error ?? "Tệp cấu hình CSDL không dùng được";
                return new IdentityServices(new UnavailableAuthService(reason), UserCatalog.Unavailable(reason, logs));
            },
            _ => null,
        };

        // DB-02: có CSDL ⇒ trang Thiết bị đọc / ghi CSDL (bảng sites / devices / device_channels), nạp ở nền — CSDL chưa cập nhật lược đồ
        // hay mất kết nối thì báo lỗi, thử lại, chưa cho ghi (không rơi về dữ liệu mẫu). --legacy-db (bản sao CMS cũ, chỉ đọc) được ưu tiên.
        var deviceStore = databaseOptions is not null && legacy is null ? new EfDeviceStore(databaseOptions) : null;

        // CAM-05: cùng điều kiện với thiết bị. Không có CSDL hoặc --legacy-db ⇒ camera mẫu: không mở socket, không chạy VMS Core
        Func<ISiteDirectory, DemoAuditFeed, DemoLogFeed, CameraCatalog>? cameraFactory = databaseOptions is not null && legacy is null
            ? (sites, audit, logs) => CreateCameras(databaseOptions, MediaPaths.Resolve(args, AppContext.BaseDirectory, startup.ConfigPath), sites, audit, logs)
            : null;
        IUiErrorReporter? settingsErrors = null;
        using var demo = DemoEnvironment.Create(deviceCount: DemoDeviceCount(args), legacyDevices: legacy, databaseStatus: databaseStatus,
            identityFactory: identityFactory, databaseSetup: new DatabaseSetupService(startup.ConfigPath, startup.Source), deviceStore: deviceStore,
            cameraFactory: cameraFactory,
            // LCB-03: cùng điều kiện với thiết bị (khoá ngoại luật → kênh). Không thì luật và danh bạ nằm trong bộ nhớ
            ruleStore: deviceStore is null ? null : new EfRuleStore(databaseOptions!),
            contactStore: deviceStore is null ? null : new EfContactStore(databaseOptions!),
            // MAP-04: cùng điều kiện (khoá ngoại mục bản đồ → kênh, camera)
            mapStores: deviceStore is null ? null : new MapStores(new EfMapStore(databaseOptions!), new EfMapImageStore(databaseOptions!)),
            // DG-02: Device Gateway thật kết nối thiết bị trong CSDL (chỉ chế độ CSDL — chốt C1); --no-device-gateway tắt khi dev (C2)
            deviceGateway: !HasFlag(args, "--no-device-gateway"),
            // GD-05b: cùng điều kiện (khoá ngoại ARM → site). Không thì ARM nằm trong bộ nhớ
            armStore: deviceStore is null ? null : new EfArmStateStore(databaseOptions!),
            settingsStore: databaseOptions is null ? null : new EfSystemSettingsStore(databaseOptions,
                (context, error) => settingsErrors?.Report(context, error)));
        settingsErrors = demo.Errors;
        demo.DeviceCatalog.StartLoading();
        demo.DeviceGateway?.Start();
        demo.CameraCatalog.Start();
        demo.AlarmCatalogs.Start();
        demo.MapCatalogs.Start();
        demo.SystemSettings.Start();
        if (startup.Error is not null)
        {
            demo.Errors.Report("Cấu hình CSDL", new InvalidOperationException(startup.Error));
        }

        if (databaseOptions is not null)
        {
            monitor = new DatabaseStatusMonitor(databaseOptions, demo.Errors);
            monitor.Start();
        }

        consoleAuth?.StartInitialization();

        using var monitorScope = monitor;
        Application.ThreadException += (_, e) => ReportUnhandled(demo, e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                demo.Errors.Report("Lỗi không bắt được (luồng nền)", ex);
            }
        };

        Application.Run(new MainForm(demo.Services));

        // Vòng lặp giao diện đã dừng: chờ ngắn để dòng nhật ký "Thoát giao diện" kịp ghi vào CSDL
        if (consoleAuth is not null && !consoleAuth.WaitForPendingWrites(TimeSpan.FromSeconds(3)))
        {
            demo.Errors.Report("Thoát giao diện", new TimeoutException("Chưa ghi xong nhật ký đăng xuất sau 3 giây — bỏ qua"));
        }
    }

    /// <summary>
    /// Danh mục camera trên CSDL + VMS Pro + VMS Core (CAM-05). <c>--vmscore=</c>: thư mục hoặc exe VMS Core (mặc định <c>{app}\vmscore</c>).
    /// Chưa mở kết nối nào ở đây — bắt đầu khi gọi <see cref="CameraCatalog.Start"/>.
    /// </summary>
    private static CameraCatalog CreateCameras(DatabaseOptions options, MediaPaths paths, ISiteDirectory sites, DemoAuditFeed audit, DemoLogFeed logs)
    {
        var service = new CameraCatalogService(
            new EfCameraStore(options), new DevicePasswordCipher(), sites,
            (login, entry) => audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail),
            logs.Report);
        Action<string> log = message => logs.Write(UiLogLevel.Information, "Media", message);
        var vms = new VmsProApiClient();
        var runtime = new DirectCameraRuntime(service, paths, log, logs.Report);
        var auditLog = new EfAuditLog(options);
        return new CameraCatalog(
            service, vms, runtime, new CameraStatusMonitor(service, vms, runtime, log, logs.Report), options.Database,
            async (login, entry, cancellationToken) =>
            {
                audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail);
                await auditLog.WriteAsync(
                    new AuditRecord(DateTimeOffset.UtcNow, login, AccessChannel.ServerConsole, entry.Code, null, entry.Detail), cancellationToken).ConfigureAwait(false);
            },
            logs);
    }

    /// <summary>Tham số <c>--demo-devices=N</c> (1…20 000): số thiết bị mẫu, để thử lưới lớn (GD-02).</summary>
    private static int DemoDeviceCount(string[] args)
    {
        const string prefix = "--demo-devices=";
        var arg = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return arg is not null && int.TryParse(arg[prefix.Length..], System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var count) && count is >= 1 and <= 20_000
            ? count
            : DemoDeviceCatalog.DefaultDeviceCount;
    }

    /// <summary>
    /// Tham số <c>--legacy-db="Host=localhost;Database=cmsalarm_next;Username=postgres"</c>: trang Thiết bị đọc bản sao CSDL CMS cũ (chỉ đọc).
    /// Mật khẩu không ghi ở đây — Npgsql lấy từ PGPASSWORD hoặc pgpass.
    /// </summary>
    private static string? LegacyConnectionString(string[] args) => ArgValue(args, "--legacy-db=");

    internal static bool HasFlag(IReadOnlyList<string> args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    internal static string? ArgValue(IReadOnlyList<string> args, string prefix)
    {
        var arg = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return arg is null ? null : arg[prefix.Length..].Trim('"');
    }

    private static void ReportUnhandled(DemoEnvironment demo, Exception exception)
    {
        demo.Errors.Report("Lỗi không bắt được trên luồng giao diện", exception);
        MessageBox.Show(exception.Message, "CMS Alarm Next Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
