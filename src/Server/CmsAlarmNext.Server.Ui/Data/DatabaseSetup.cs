namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>Cấu hình CSDL Server đang dùng (chọn lúc khởi động — DB-01).</summary>
public enum DatabaseConfigSource
{
    /// <summary>Chưa có tệp cấu hình — chạy dữ liệu mẫu, đăng nhập bằng tài khoản mẫu.</summary>
    NotConfigured,

    /// <summary>Tệp <c>dbconfig.json</c>.</summary>
    ConfigFile,

    /// <summary>Có tệp nhưng hỏng / không giải mã được — không đăng nhập được (fail-closed), phải sửa trong hộp Cấu hình CSDL.</summary>
    InvalidConfigFile,

    /// <summary>Tham số <c>--db=</c> (dev / test, mật khẩu qua pgpass).</summary>
    CommandLine,

    /// <summary>Tham số <c>--no-db</c> — chủ ý chạy bản mẫu, không đọc tệp cấu hình.</summary>
    Disabled,
}

/// <summary>Cấu hình đã lưu, KHÔNG kèm mật khẩu (chỉ biết có hay không).</summary>
public sealed record DatabaseSettingsView(string Host, int Port, string Database, string Username, bool HasPassword)
{
    /// <summary>
    /// Mật khẩu đã lưu chỉ dùng lại được khi máy chủ, cổng, tài khoản không đổi (review S1.1) — đổi thì phải nhập lại.
    /// Nơi cài đặt <see cref="IDatabaseSetup"/> vẫn kiểm lại; hộp thoại dùng hàm này để báo sớm bằng chữ VI / EN.
    /// </summary>
    public bool RequiresNewPassword(DatabaseSettingsInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return HasPassword
            && string.IsNullOrEmpty(input.NewPassword)
            && !(string.Equals(Host.Trim(), input.Host.Trim(), StringComparison.OrdinalIgnoreCase)
                && Port == input.Port
                && string.Equals(Username.Trim(), input.Username.Trim(), StringComparison.Ordinal));
    }
}

public sealed record SavedDatabaseSettings(DatabaseSettingsView? Settings, string? Error);

/// <summary>Thông số người dùng nhập. <see cref="NewPassword"/> rỗng = giữ mật khẩu đã lưu.</summary>
public sealed record DatabaseSettingsInput(string Host, int Port, string Database, string Username, string? NewPassword)
{
    public override string ToString() => $"{Username}@{Host}:{Port}/{Database}";
}

public enum DatabaseProbeOutcome
{
    /// <summary>Kết nối được, lược đồ đủ.</summary>
    Ready,

    /// <summary>Kết nối được, còn migration chưa chạy.</summary>
    NeedsMigration,

    /// <summary>Máy chủ trả lời nhưng chưa có CSDL.</summary>
    DatabaseMissing,

    /// <summary>CSDL đã có bảng của ứng dụng khác (vd VMS) — không dùng, không cập nhật lược đồ vào đó (review S1.3).</summary>
    ForeignDatabase,

    /// <summary>Sai tên đăng nhập / mật khẩu PostgreSQL.</summary>
    AuthenticationFailed,

    /// <summary>Không kết nối được (sai máy / cổng, máy chủ tắt, thiếu mật khẩu…).</summary>
    Unreachable,

    /// <summary>Thông số không hợp lệ (thiếu trường, CSDL bị cấm…) — chưa kết nối.</summary>
    InvalidSettings,

    /// <summary>Hết giờ / bị huỷ — không biết được (không coi là hỏng hay tốt).</summary>
    Unknown,
}

public sealed record DatabaseProbeResult(DatabaseProbeOutcome Outcome, int PendingMigrations, string? Detail);

public sealed record DatabaseMigrationResult(bool Succeeded, int Applied, string? Error);

/// <summary>
/// Cấu hình kết nối CSDL từ giao diện Server (hộp "Cấu hình CSDL", như <c>frmDatabaseConfig</c> của VMS.Server). Mọi thao tác chạy ngoài luồng
/// giao diện, không ném lỗi CSDL ra ngoài; mật khẩu không bao giờ đi ngược lên giao diện.
/// </summary>
public interface IDatabaseSetup
{
    /// <summary>Đường dẫn tệp cấu hình đang dùng (hiển thị cho người dùng).</summary>
    string ConfigPath { get; }

    DatabaseConfigSource ActiveSource { get; }

    /// <summary>Đọc lại tệp cấu hình (không trả mật khẩu).</summary>
    SavedDatabaseSettings LoadSaved();

    Task<DatabaseProbeResult> TestAsync(DatabaseSettingsInput input, CancellationToken cancellationToken);

    /// <summary>Chạy migration còn thiếu lên CSDL theo thông số nhập (ghi lược đồ — nơi gọi phải hỏi xác nhận trước).</summary>
    Task<DatabaseMigrationResult> MigrateAsync(DatabaseSettingsInput input, CancellationToken cancellationToken);

    /// <summary>Ghi tệp cấu hình (mật khẩu mã hoá). Trả null khi thành công, ngược lại là lý do lỗi.</summary>
    string? Save(DatabaseSettingsInput input);
}
