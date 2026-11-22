using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Database;

/// <summary>
/// Chọn cấu hình CSDL lúc khởi động (DB-01): <c>--no-db</c> ⇒ bản mẫu; <c>--db=</c> ⇒ chuỗi kết nối (mật khẩu qua pgpass);
/// không thì đọc tệp cấu hình (<c>--db-config=</c> hoặc <see cref="DatabaseConfigFile.DefaultPath"/>). Chưa có tệp ⇒ bản mẫu;
/// tệp hỏng ⇒ <see cref="DatabaseConfigSource.InvalidConfigFile"/> (không rơi về tài khoản mẫu).
/// </summary>
internal sealed record DatabaseStartup(DatabaseConfigSource Source, DatabaseOptions? Options, string ConfigPath, string? Error)
{
    public const string NoDatabaseFlag = "--no-db";
    public const string ConnectionStringPrefix = "--db=";
    public const string ConfigPathPrefix = "--db-config=";

    /// <exception cref="DatabaseConfigurationException"><c>--db=</c> không hợp lệ (nơi gọi báo rồi thoát, như trước).</exception>
    public static DatabaseStartup Resolve(IReadOnlyList<string> args, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        var configPath = ResolveConfigPath(Program.ArgValue(args, ConfigPathPrefix), baseDirectory);
        if (args.Any(a => string.Equals(a, NoDatabaseFlag, StringComparison.OrdinalIgnoreCase)))
        {
            return new DatabaseStartup(DatabaseConfigSource.Disabled, null, configPath, null);
        }

        if (Program.ArgValue(args, ConnectionStringPrefix) is { } connectionString)
        {
            return new DatabaseStartup(DatabaseConfigSource.CommandLine, DatabaseOptions.Create(connectionString), configPath, null);
        }

        var load = DatabaseConfigFile.Load(configPath);
        if (load is { State: DatabaseConfigLoadState.Loaded, Settings: { } settings })
        {
            return new DatabaseStartup(DatabaseConfigSource.ConfigFile, DatabaseOptions.FromSettings(settings), configPath, null);
        }

        return load.State == DatabaseConfigLoadState.NotFound
            ? new DatabaseStartup(DatabaseConfigSource.NotConfigured, null, configPath, null)
            : new DatabaseStartup(DatabaseConfigSource.InvalidConfigFile, null, configPath, load.Error);
    }

    /// <summary>Rỗng ⇒ đường mặc định; tương đối ⇒ tính từ thư mục exe (profile dev trỏ về <c>&lt;repo&gt;\.run\config\</c>).</summary>
    internal static string ResolveConfigPath(string? value, string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DatabaseConfigFile.DefaultPath;
        }

        return Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(baseDirectory, value));
    }

    /// <summary>Trạng thái cho thẻ CSDL khi KHÔNG có bộ kiểm định kỳ (chưa cấu hình / tắt / cấu hình lỗi).</summary>
    public DatabaseStatus StaticStatus() => Source switch
    {
        DatabaseConfigSource.InvalidConfigFile => new DatabaseStatus("—", string.Empty, HealthState.Error, Source),
        _ => new DatabaseStatus("—", string.Empty, HealthState.Off, Source),
    };
}
