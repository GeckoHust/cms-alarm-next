using System.Text.RegularExpressions;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using Npgsql;

// LocalSeed — CÔNG CỤ DEV. Chép thiết bị + kênh từ bản sao CSDL CMS cũ (mặc định cmsalarm_next, tạo bằng scripts/dev/New-CmsAlarmNextDb.ps1)
// sang một CSDL CMS Alarm Next MỚI, mọi thiết bị thuộc site Local (như một server độc lập của CMS cũ).
// - Nguồn: chỉ đọc (giao dịch READ ONLY, không đọc username / password thiết bị); không bao giờ đọc monitoringdb.
// - Đích: chỉ tạo / ghi CSDL tên bắt đầu "cmsnext_local"; không đụng CSDL đang dùng (cmsnext).
// - Không kết nối thiết bị nào. Mặc định chỉ XEM TRƯỚC; phải có --apply mới tạo CSDL và ghi.
// Mật khẩu PostgreSQL lấy từ dbconfig.json (mã hoá theo máy) — không in ra.
const string Usage = """
    Cách dùng:
      LocalSeed --db-config=<dbconfig.json> [--from-demo | --source=cmsalarm_next] [--target=cmsnext_local] [--apply] [--replace] [--skip-errors]
        --from-demo      chép DỮ LIỆU MẪU của ứng dụng (thiết bị, kênh, camera, VMS, danh bạ, luật, bản đồ) thay vì bản sao CMS cũ;
                         mọi thứ thuộc Local, địa chỉ đổi sang dải RFC 5737 (không trỏ tới thiết bị thật)
        (không --apply)  đọc nguồn, xem trước sẽ chép gì vào một danh mục trong bộ nhớ — không ghi gì
        --apply          tạo CSDL đích (chạy migration) rồi chép; CSDL đích đã có ⇒ dừng, trừ khi --replace
        --replace        xoá CSDL đích cũ (chỉ tên bắt đầu cmsnext_local) rồi tạo lại
        --skip-errors    bỏ các thiết bị có lỗi (in danh sách), chép phần còn lại; không có thì có lỗi là dừng
    """;

// Tiếng Việt trên cửa sổ console Windows
Console.OutputEncoding = System.Text.Encoding.UTF8;
var options = Options.Parse(args);
if (options is null)
{
    Console.WriteLine(Usage);
    return 2;
}

UiText.SetCulture(UiText.Vietnamese);
try
{
    return await SeedAsync(options);
}
catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or DatabaseConfigurationException or IOException)
{
    Console.Error.WriteLine("LỖI: " + ex.Message);
    return 1;
}

static async Task<int> SeedAsync(Options options)
{
    var load = DatabaseConfigFile.Load(options.DbConfig);
    if (load.State != DatabaseConfigLoadState.Loaded || load.Settings is not { } settings)
    {
        Console.Error.WriteLine("LỖI: " + (load.Error ?? $"Không có tệp {options.DbConfig}"));
        return 1;
    }

    if (options.FromDemo)
    {
        var demoTarget = DatabaseOptions.FromSettings(settings with { Database = options.Target });
        if (options.Apply)
        {
            await CreateDatabaseAsync(settings, options.Target, options.Replace);
            var created = await new DatabaseMigrator(demoTarget).MigrateAsync();
            Console.WriteLine($"Đích: {settings.Host}:{settings.Port}/{options.Target} — đã chạy {created.Count} migration");
        }

        var code = await CmsAlarmNext.LocalSeed.DemoSeed.RunAsync(demoTarget, options.Apply, CancellationToken.None);
        Console.WriteLine(options.Apply
            ? "Lần đầu chạy Server với CSDL này sẽ tạo tài khoản admin (mật khẩu mặc định, buộc đổi khi đăng nhập)."
            : "XEM TRƯỚC xong — chưa ghi gì. Chạy lại với --apply để tạo CSDL " + options.Target + " và chép.");
        return code;
    }

    // 1. Đọc nguồn (chỉ đọc)
    Console.WriteLine($"Nguồn: {settings.Host}:{settings.Port}/{options.Source} (chỉ đọc)");
    var legacy = LegacyDeviceCatalog.Load(ConnectionString(settings, options.Source, "CmsAlarmNext.LocalSeed (đọc bản sao CMS cũ)"));
    var devices = legacy.GetDevices().Where(d => !d.Deleted).ToList();
    var channels = legacy.GetChannels();
    Console.WriteLine($"  {devices.Count} thiết bị, {channels.Count(c => devices.Any(d => d.Id == c.DeviceId))} kênh, {legacy.GetSites().Count} trạm (bỏ — mọi thiết bị vào Local)");

    var set = BuildImport(devices, channels);
    var admin = new AdminUser("localseed", "Công cụ chép dữ liệu") { Permissions = PermissionSet.Administrator };
    var audit = new DemoAuditFeed(TimeProvider.System);

    if (!options.Apply)
    {
        using var preview = new DemoDeviceCatalog(TimeProvider.System, audit, deviceCount: 0, simulate: false);
        var result = Report(preview.PreviewImport(set), set);
        Console.WriteLine();
        Console.WriteLine(result.CanApply
            ? "XEM TRƯỚC xong — chưa ghi gì. Chạy lại với --apply để tạo CSDL " + options.Target + " và chép."
            : "XEM TRƯỚC: có dòng lỗi. Sửa nguồn, hoặc chạy với --apply --skip-errors để bỏ các thiết bị lỗi.");
        return 0;
    }

    // 2. Tạo CSDL đích + migration
    var target = DatabaseOptions.FromSettings(settings with { Database = options.Target });
    await CreateDatabaseAsync(settings, options.Target, options.Replace);
    var migrated = await new DatabaseMigrator(target).MigrateAsync();
    Console.WriteLine($"Đích: {settings.Host}:{settings.Port}/{options.Target} — đã chạy {migrated.Count} migration");

    // 3. Chép qua đúng đường nhập Excel của trang Thiết bị (luật, nhật ký, nguyên khối)
    using var catalog = new DemoDeviceCatalog(TimeProvider.System, audit, new EfDeviceStore(target), new ConsoleErrors());
    await catalog.ReloadAsync(CancellationToken.None);
    var check = Report(catalog.PreviewImport(set), set);
    if (!check.CanApply)
    {
        if (!options.SkipErrors)
        {
            Console.Error.WriteLine("Dừng: có dòng lỗi (CSDL đích đã tạo nhưng chưa chép gì). Chạy lại với --replace --skip-errors để bỏ thiết bị lỗi.");
            return 1;
        }

        set = WithoutErrors(set, check);
        check = Report(catalog.PreviewImport(set), set);
        if (!check.CanApply)
        {
            Console.Error.WriteLine("Dừng: vẫn còn dòng lỗi sau khi bỏ thiết bị lỗi.");
            return 1;
        }
    }

    var applied = await catalog.ApplyImportAsync(set, admin, CancellationToken.None);
    if (!applied.Succeeded)
    {
        Console.Error.WriteLine("Dừng: chép không thành công — " + Problems(applied.Problems.Select(p => p.Problem)));
        return 1;
    }

    var saved = catalog.GetDevices().Count(d => !d.Deleted);
    Console.WriteLine($"ĐÃ CHÉP: {saved} thiết bị, {catalog.GetChannels().Count} kênh vào {options.Target}; mọi thiết bị thuộc site Local; {catalog.GetSites().Count} site khác.");
    Console.WriteLine("Lần đầu chạy Server với CSDL này sẽ tạo tài khoản admin (mật khẩu mặc định, buộc đổi khi đăng nhập).");
    return 0;
}

// Mã lỗi (công cụ dev: không dùng chữ hiển thị của giao diện)
static string Problems(IEnumerable<DeviceProblem> problems) =>
    string.Join("; ", problems.Select(p => p.Field is { } field ? $"{field}: {p.Issue}" : p.Issue.ToString()));

// Mọi thiết bị vào Local: ô Site trống. Kênh theo địa chỉ thiết bị như tệp Excel.
static DeviceImportSet BuildImport(IReadOnlyList<DeviceRecord> devices, IReadOnlyList<ChannelRecord> channels)
{
    var row = 1;
    var deviceRows = devices.Select(d => new DeviceImportRow(
        ++row, d.Settings.Name, d.Settings.ProfileId, d.Settings.Host, d.Settings.Port, d.Settings.UnitId, string.Empty,
        d.Settings.Enabled, d.Settings.PollIntervalMs, d.Settings.Note, [])).ToList();
    var byId = devices.ToDictionary(d => d.Id);
    row = 1;
    var channelRows = channels.Where(c => byId.ContainsKey(c.DeviceId)).Select(c =>
    {
        var s = byId[c.DeviceId].Settings;
        return new ChannelImportRow(++row, s.Host, s.Port, s.UnitId, c.Kind, c.Index, c.Name, c.Contact, []);
    }).ToList();
    return new DeviceImportSet(deviceRows, channelRows);
}

static ImportPreview Report(ImportPreview preview, DeviceImportSet set)
{
    Console.WriteLine($"  Xem trước: tạo {preview.Count(ImportAction.Create)}, cập nhật {preview.Count(ImportAction.Update)}, " +
        $"không đổi {preview.Count(ImportAction.Unchanged)}, lỗi {preview.Count(ImportAction.Error)}; site sẽ tạo: {preview.SitesToCreate.Count}");
    foreach (var error in preview.Rows.Where(r => r.Action == ImportAction.Error).Take(50))
    {
        var name = error.Sheet == ImportSheet.Devices ? set.Devices.FirstOrDefault(d => d.Row == error.Row)?.Name : null;
        Console.WriteLine($"    lỗi {error.Sheet} dòng {error.Row} {name} [{error.Key}]: {Problems(error.Problems)}");
    }

    return preview;
}

// Bỏ thiết bị có dòng lỗi (và kênh của nó); bỏ kênh lỗi riêng lẻ
static DeviceImportSet WithoutErrors(DeviceImportSet set, ImportPreview preview)
{
    var badDevices = preview.Rows.Where(r => r.Sheet == ImportSheet.Devices && r.Action == ImportAction.Error).Select(r => r.Row).ToHashSet();
    var badChannels = preview.Rows.Where(r => r.Sheet == ImportSheet.Channels && r.Action == ImportAction.Error).Select(r => r.Row).ToHashSet();
    var devices = set.Devices.Where(d => !badDevices.Contains(d.Row)).ToList();
    var kept = devices.Select(d => (d.Host, d.Port, d.UnitId)).ToHashSet();
    var channels = set.Channels.Where(c => !badChannels.Contains(c.Row) && kept.Contains((c.DeviceHost, c.DevicePort, c.DeviceUnitId))).ToList();
    Console.WriteLine($"  Bỏ {set.Devices.Count - devices.Count} thiết bị lỗi, {set.Channels.Count - channels.Count} kênh.");
    return new DeviceImportSet(devices, channels);
}

static async Task CreateDatabaseAsync(DatabaseConnectionSettings settings, string name, bool replace)
{
    // Tên đã kiểm ^cmsnext_local[a-z0-9_]*$ nên ghép vào lệnh được (định danh không truyền tham số được)
    await using var connection = new NpgsqlConnection(ConnectionString(settings, "postgres", "CmsAlarmNext.LocalSeed (tạo CSDL)"));
    await connection.OpenAsync();
    await using (var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name", connection))
    {
        exists.Parameters.AddWithValue("name", name);
        if (await exists.ExecuteScalarAsync() is not null)
        {
            if (!replace)
            {
                throw new InvalidOperationException($"CSDL {name} đã có. Thêm --replace để xoá và tạo lại.");
            }

            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", connection);
            await drop.ExecuteNonQueryAsync();
            Console.WriteLine($"  Đã xoá CSDL cũ {name}");
        }
    }

    await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\" ENCODING 'UTF8' TEMPLATE template0", connection);
    await create.ExecuteNonQueryAsync();
    Console.WriteLine($"  Đã tạo CSDL {name}");
}

static string ConnectionString(DatabaseConnectionSettings settings, string database, string application) => new NpgsqlConnectionStringBuilder
{
    Host = settings.Host,
    Port = settings.Port,
    Database = database,
    Username = settings.Username,
    Password = settings.Password,
    ApplicationName = application,
    Timeout = 10,
    CommandTimeout = 60,
}.ConnectionString;

internal sealed record Options(string DbConfig, string Source, string Target, bool Apply, bool Replace, bool SkipErrors, bool FromDemo)
{
    private static readonly Regex TargetName = new("^cmsnext_local[a-z0-9_]*$", RegexOptions.CultureInvariant);

    public static Options? Parse(string[] args)
    {
        string? Value(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
        bool Flag(string name) => args.Contains(name, StringComparer.Ordinal);

        if (Value("--db-config") is not { Length: > 0 } config)
        {
            return null;
        }

        var options = new Options(config, Value("--source") ?? "cmsalarm_next", Value("--target") ?? "cmsnext_local",
            Flag("--apply"), Flag("--replace"), Flag("--skip-errors"), Flag("--from-demo"));
        if (!TargetName.IsMatch(options.Target))
        {
            Console.Error.WriteLine($"LỖI: CSDL đích phải bắt đầu bằng cmsnext_local (chữ thường, số, _): '{options.Target}'");
            return null;
        }

        if (string.Equals(options.Source, LegacyDeviceCatalog.ProtectedDatabase, StringComparison.OrdinalIgnoreCase)
            || string.Equals(options.Source, options.Target, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"LỖI: nguồn '{options.Source}' không hợp lệ (không đọc CSDL gốc của CMS cũ, không trùng đích)");
            return null;
        }

        return options;
    }
}

internal sealed class ConsoleErrors : IUiErrorReporter
{
    public void Report(string context, Exception exception) => Console.Error.WriteLine($"  [lỗi] {context}: {exception.Message}");
}
