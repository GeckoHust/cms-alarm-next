using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Database;

/// <summary>
/// Cài đặt <see cref="IDatabaseSetup"/> cho hộp "Cấu hình CSDL" (DB-01). Kiểm / cập nhật lược đồ dùng kết nối không pool; mật khẩu để trống
/// ⇒ dùng mật khẩu đã lưu trong tệp (giải mã trong tiến trình, không trả lên giao diện). Không tạo CSDL.
/// </summary>
internal sealed class DatabaseSetupService(string configPath, DatabaseConfigSource activeSource) : IDatabaseSetup
{
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    public string ConfigPath { get; } = configPath;

    public DatabaseConfigSource ActiveSource { get; } = activeSource;

    public SavedDatabaseSettings LoadSaved()
    {
        var load = DatabaseConfigFile.Load(ConfigPath);
        return load switch
        {
            { State: DatabaseConfigLoadState.Loaded, Settings: { } s } =>
                new SavedDatabaseSettings(new DatabaseSettingsView(s.Host, s.Port, s.Database, s.Username, !string.IsNullOrEmpty(s.Password)), null),
            { State: DatabaseConfigLoadState.Invalid } => new SavedDatabaseSettings(null, load.Error),
            _ => new SavedDatabaseSettings(null, null),
        };
    }

    public Task<DatabaseProbeResult> TestAsync(DatabaseSettingsInput input, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            if (!TryBuildOptions(input, out var options, out var error))
            {
                return new DatabaseProbeResult(DatabaseProbeOutcome.InvalidSettings, 0, error);
            }

            var report = await new DatabaseHealthCheck(options).CheckAsync(ProbeTimeout, cancellationToken).ConfigureAwait(false);
            return ToProbeResult(report);
        }, cancellationToken);

    public Task<DatabaseMigrationResult> MigrateAsync(DatabaseSettingsInput input, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            if (!TryBuildOptions(input, out var options, out var error))
            {
                return new DatabaseMigrationResult(false, 0, error);
            }

            try
            {
                var applied = await new DatabaseMigrator(options).MigrateAsync(cancellationToken).ConfigureAwait(false);
                return new DatabaseMigrationResult(true, applied.Count, null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                return new DatabaseMigrationResult(false, 0, ex.Message);
            }
        }, cancellationToken);

    public string? Save(DatabaseSettingsInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        try
        {
            DatabaseConfigFile.Save(ConfigPath, ToSettings(input));
            return null;
        }
        catch (Exception ex) when (ex is DatabaseConfigurationException or IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }
    }

    internal static DatabaseProbeResult ToProbeResult(DatabaseHealthReport report) => report.State switch
    {
        DatabaseHealthState.Healthy => new DatabaseProbeResult(DatabaseProbeOutcome.Ready, 0, null),
        DatabaseHealthState.Degraded => new DatabaseProbeResult(DatabaseProbeOutcome.NeedsMigration, report.PendingMigrations.Count, null),
        DatabaseHealthState.Unhealthy when report.IsForeignDatabase =>
            new DatabaseProbeResult(DatabaseProbeOutcome.ForeignDatabase, report.PendingMigrations.Count, report.Error),
        DatabaseHealthState.Unhealthy when report.IsAuthenticationFailure =>
            new DatabaseProbeResult(DatabaseProbeOutcome.AuthenticationFailed, 0, report.Error),
        DatabaseHealthState.Unhealthy when report.IsDatabaseMissing => new DatabaseProbeResult(DatabaseProbeOutcome.DatabaseMissing, 0, report.Error),
        DatabaseHealthState.Unhealthy => new DatabaseProbeResult(DatabaseProbeOutcome.Unreachable, 0, report.Error),
        _ => new DatabaseProbeResult(DatabaseProbeOutcome.Unknown, 0, report.Error),
    };

    private bool TryBuildOptions(DatabaseSettingsInput input, out DatabaseOptions options, out string? error)
    {
        try
        {
            options = DatabaseOptions.FromSettings(ToSettings(input)).WithoutPooling();
            error = null;
            return true;
        }
        catch (DatabaseConfigurationException ex)
        {
            options = null!;
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Mật khẩu để trống ⇒ dùng mật khẩu đã lưu, CHỈ khi máy chủ, cổng, tài khoản không đổi (review S1.1: không gửi mật khẩu đã lưu tới máy chủ khác —
    /// Npgsql trả mật khẩu thô nếu máy chủ yêu cầu). Đổi tên CSDL vẫn giữ được. Chưa lưu mật khẩu ⇒ không mật khẩu (pgpass / PGPASSWORD).
    /// </summary>
    /// <exception cref="DatabaseConfigurationException">Đổi máy chủ / cổng / tài khoản mà không nhập mật khẩu.</exception>
    private DatabaseConnectionSettings ToSettings(DatabaseSettingsInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!string.IsNullOrEmpty(input.NewPassword))
        {
            return new DatabaseConnectionSettings(input.Host, input.Port, input.Database, input.Username, input.NewPassword);
        }

        var saved = DatabaseConfigFile.Load(ConfigPath).Settings;
        if (saved is null || string.IsNullOrEmpty(saved.Password))
        {
            return new DatabaseConnectionSettings(input.Host, input.Port, input.Database, input.Username, null);
        }

        if (!SameServerAndUser(saved, input))
        {
            throw new DatabaseConfigurationException("Đổi máy chủ, cổng hoặc tài khoản thì phải nhập lại mật khẩu (mật khẩu đã lưu chỉ dùng cho máy chủ cũ)");
        }

        return new DatabaseConnectionSettings(input.Host, input.Port, input.Database, input.Username, saved.Password);
    }

    internal static bool SameServerAndUser(DatabaseConnectionSettings saved, DatabaseSettingsInput input) =>
        string.Equals(saved.Host.Trim(), input.Host.Trim(), StringComparison.OrdinalIgnoreCase)
        && saved.Port == input.Port
        && string.Equals(saved.Username.Trim(), input.Username.Trim(), StringComparison.Ordinal);
}
