using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>Nội dung tệp <c>dbconfig.json</c> — cùng tên trường với <c>config\dbconfig.json</c> của VMS.Server.</summary>
public sealed class DatabaseConfigDocument
{
    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 5432;

    public string Database { get; set; } = "cmsnext";

    public string Username { get; set; } = "postgres";

    /// <summary>Mật khẩu đã mã hoá (<see cref="MachinePasswordProtector"/>); rỗng = không mật khẩu (pgpass / PGPASSWORD).</summary>
    public string EncryptedPassword { get; set; } = string.Empty;
}

public enum DatabaseConfigLoadState
{
    /// <summary>Chưa có tệp — chưa cấu hình CSDL.</summary>
    NotFound,
    Loaded,

    /// <summary>Có tệp nhưng hỏng / thiếu trường / không giải mã được — KHÔNG dùng giá trị mặc định thay (fail-closed).</summary>
    Invalid,
}

public sealed record DatabaseConfigLoadResult(DatabaseConfigLoadState State, DatabaseConnectionSettings? Settings, string? Error);

/// <summary>
/// Đọc / ghi tệp cấu hình CSDL (DB-01, cách làm của VMS.Server <c>DbConfigFile</c>). Khác VMS: mặc định ở
/// <c>%ProgramData%\CMSAlarmNext\config\</c> (không nằm trong thư mục build — bài học bộ cài VMS S1), mật khẩu mã hoá DPAPI phạm vi máy,
/// chưa có tệp thì KHÔNG có cấu hình / mật khẩu mặc định.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DatabaseConfigFile
{
    public const string FileName = "dbconfig.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary><c>%ProgramData%\CMSAlarmNext\config\dbconfig.json</c> (dữ liệu dùng chung cả máy: service LocalSystem và giao diện cùng đọc).</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CMSAlarmNext", "config", FileName);

    public static DatabaseConfigLoadResult Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return new DatabaseConfigLoadResult(DatabaseConfigLoadState.NotFound, null, null);
        }

        try
        {
            var document = JsonSerializer.Deserialize<DatabaseConfigDocument>(File.ReadAllText(path, Encoding.UTF8), Json)
                ?? throw new DatabaseConfigurationException("Tệp cấu hình CSDL rỗng");
            var password = string.IsNullOrEmpty(document.EncryptedPassword) ? null : MachinePasswordProtector.Unprotect(document.EncryptedPassword);
            var settings = new DatabaseConnectionSettings(document.Host, document.Port, document.Database, document.Username, password);

            // Kiểm luôn các luật của DatabaseOptions (CSDL bị cấm, thiếu trường…) để lỗi hiện ngay khi nạp
            DatabaseOptions.FromSettings(settings);
            return new DatabaseConfigLoadResult(DatabaseConfigLoadState.Loaded, settings, null);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or DatabaseConfigurationException)
        {
            return new DatabaseConfigLoadResult(DatabaseConfigLoadState.Invalid, null, $"Tệp cấu hình CSDL {path} không dùng được: {ex.Message}");
        }
    }

    /// <summary>
    /// Ghi cấu hình: kiểm hợp lệ, mã hoá mật khẩu, tạo thư mục, ghi tệp tạm cùng thư mục rồi thay — lỗi giữa chừng không làm hỏng tệp cũ
    /// (như VMS <c>DbConfigFile.TryWrite</c>).
    /// </summary>
    /// <exception cref="DatabaseConfigurationException">Cấu hình không hợp lệ.</exception>
    /// <exception cref="IOException">Không ghi được tệp.</exception>
    /// <exception cref="UnauthorizedAccessException">Không có quyền ghi thư mục cấu hình.</exception>
    public static void Save(string path, DatabaseConnectionSettings settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(settings);
        DatabaseOptions.FromSettings(settings);

        var document = new DatabaseConfigDocument
        {
            Host = settings.Host.Trim(),
            Port = settings.Port,
            Database = settings.Database.Trim(),
            Username = settings.Username.Trim(),
            EncryptedPassword = string.IsNullOrEmpty(settings.Password) ? string.Empty : MachinePasswordProtector.Protect(settings.Password),
        };

        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = full + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(document, Json), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, full, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Tệp tạm còn sót không ảnh hưởng tệp cấu hình đang dùng; lần ghi sau ghi đè
        }
    }
}
