using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Server.Database;
using CmsAlarmNext.Server.Identity;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>DB-01: chọn chế độ CSDL khi khởi động, dịch vụ cấu hình CSDL, hộp Cấu hình CSDL (không cần PostgreSQL).</summary>
public sealed class DatabaseStartupTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private string ConfigArg => DatabaseStartup.ConfigPathPrefix + _temp.File("dbconfig.json");

    [Fact]
    public void No_db_flag_runs_sample_data_without_reading_the_file()
    {
        File.WriteAllText(_temp.File("dbconfig.json"), "{ hỏng");

        var startup = DatabaseStartup.Resolve([DatabaseStartup.NoDatabaseFlag, ConfigArg], _temp.Path);

        Assert.Equal(DatabaseConfigSource.Disabled, startup.Source);
        Assert.Null(startup.Options);
        Assert.Null(startup.Error);
    }

    [Fact]
    public void Command_line_connection_string_wins_over_the_file()
    {
        DatabaseConfigFile.Save(_temp.File("dbconfig.json"), new DatabaseConnectionSettings("db01", 5432, "cmsnext", "cms", "x"));

        var startup = DatabaseStartup.Resolve(["--db=Host=localhost;Database=cmsnext_dev;Username=postgres", ConfigArg], _temp.Path);

        Assert.Equal(DatabaseConfigSource.CommandLine, startup.Source);
        Assert.Equal("cmsnext_dev", startup.Options!.Database);
    }

    [Fact]
    public void Password_on_the_command_line_is_rejected()
    {
        Assert.Throws<DatabaseConfigurationException>(() =>
            DatabaseStartup.Resolve(["--db=Host=localhost;Database=cmsnext;Username=postgres;Password=x"], _temp.Path));
    }

    [Fact]
    public void Missing_file_means_not_configured()
    {
        var startup = DatabaseStartup.Resolve([ConfigArg], _temp.Path);

        Assert.Equal(DatabaseConfigSource.NotConfigured, startup.Source);
        Assert.Null(startup.Options);
        Assert.Equal(HealthState.Off, startup.StaticStatus().State);
    }

    [Fact]
    public void Valid_file_gives_options_with_the_password()
    {
        DatabaseConfigFile.Save(_temp.File("dbconfig.json"), new DatabaseConnectionSettings("db01", 5433, "cmsnext", "cms", "Bi;mat"));

        var startup = DatabaseStartup.Resolve([ConfigArg], _temp.Path);

        Assert.Equal(DatabaseConfigSource.ConfigFile, startup.Source);
        Assert.Equal("db01:5433", startup.Options!.Endpoint);
        Assert.Equal("Bi;mat", new Npgsql.NpgsqlConnectionStringBuilder(startup.Options.ConnectionString).Password);
    }

    [Fact]
    public void Broken_file_is_an_error_not_sample_data()
    {
        File.WriteAllText(_temp.File("dbconfig.json"), "{ hỏng");

        var startup = DatabaseStartup.Resolve([ConfigArg], _temp.Path);

        Assert.Equal(DatabaseConfigSource.InvalidConfigFile, startup.Source);
        Assert.Null(startup.Options);
        Assert.NotNull(startup.Error);
        Assert.Equal(HealthState.Error, startup.StaticStatus().State);
    }

    [Fact]
    public void Relative_config_path_is_resolved_from_the_exe_folder()
    {
        var resolved = DatabaseStartup.ResolveConfigPath("../../.run/config/dbconfig.json", Path.Combine(_temp.Path, "a", "b"));

        Assert.Equal(Path.GetFullPath(Path.Combine(_temp.Path, ".run", "config", "dbconfig.json")), resolved);
        Assert.Equal(DatabaseConfigFile.DefaultPath, DatabaseStartup.ResolveConfigPath(null, _temp.Path));
    }

    [Fact]
    public async Task Broken_config_never_falls_back_to_the_sample_account()
    {
        var session = new AdminSession(new UnavailableAuthService("Tệp cấu hình CSDL không dùng được"), new RecordingErrorReporter());

        var result = await session.LoginAsync("admin", "demo-1234", CancellationToken.None);
        var change = await session.ChangePasswordAsync("admin", "demo-1234", "New-pass-2026", CancellationToken.None);

        Assert.Equal(AuthOutcome.Unavailable, result.Outcome);
        Assert.False(session.IsLoggedIn);
        Assert.Equal(PasswordChangeOutcome.Unavailable, change.Outcome);
    }
}

public sealed class DatabaseSetupServiceTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private DatabaseSetupService CreateService() => new(_temp.File("dbconfig.json"), DatabaseConfigSource.NotConfigured);

    [Fact]
    public void Saved_settings_are_shown_without_the_password()
    {
        var service = CreateService();

        Assert.Null(service.Save(new DatabaseSettingsInput("localhost", 5432, "cmsnext", "postgres", "Bi-mat-2026")));
        var saved = service.LoadSaved();

        Assert.Equal(new DatabaseSettingsView("localhost", 5432, "cmsnext", "postgres", HasPassword: true), saved.Settings);
        Assert.Null(saved.Error);
    }

    [Theory]
    [InlineData("localhost", "cmsnext_khac")]
    [InlineData("LOCALHOST", "cmsnext")]
    public void Empty_password_keeps_the_saved_one_on_the_same_server_and_user(string host, string database)
    {
        var service = CreateService();
        service.Save(new DatabaseSettingsInput("localhost", 5432, "cmsnext", "postgres", "Bi-mat-2026"));

        Assert.Null(service.Save(new DatabaseSettingsInput(host, 5432, database, "postgres", NewPassword: null)));

        var settings = DatabaseConfigFile.Load(_temp.File("dbconfig.json")).Settings!;
        Assert.Equal(database, settings.Database);
        Assert.Equal("Bi-mat-2026", settings.Password);
    }

    [Theory]
    [InlineData("10.0.0.99", 5432, "postgres")]
    [InlineData("localhost", 5433, "postgres")]
    [InlineData("localhost", 5432, "cms")]
    public async Task Saved_password_is_never_sent_to_another_server_or_user(string host, int port, string user)
    {
        // Review S1.1: đổi máy chủ / cổng / tài khoản mà để trống mật khẩu ⇒ không kết nối, không lưu
        var service = CreateService();
        service.Save(new DatabaseSettingsInput("localhost", 5432, "cmsnext", "postgres", "Bi-mat-2026"));
        var changed = new DatabaseSettingsInput(host, port, "cmsnext", user, NewPassword: null);

        var probe = await service.TestAsync(changed, CancellationToken.None);
        var migrate = await service.MigrateAsync(changed, CancellationToken.None);
        var saveError = service.Save(changed);

        Assert.Equal(DatabaseProbeOutcome.InvalidSettings, probe.Outcome);
        Assert.False(migrate.Succeeded);
        Assert.NotNull(saveError);
        var settings = DatabaseConfigFile.Load(_temp.File("dbconfig.json")).Settings!;
        Assert.Equal(("localhost", 5432, "postgres"), (settings.Host, settings.Port, settings.Username));
    }

    [Fact]
    public void New_password_can_be_entered_for_another_server()
    {
        var service = CreateService();
        service.Save(new DatabaseSettingsInput("localhost", 5432, "cmsnext", "postgres", "Bi-mat-2026"));

        Assert.Null(service.Save(new DatabaseSettingsInput("10.0.0.99", 5432, "cmsnext", "postgres", "Mat-khau-moi-1")));

        Assert.Equal("Mat-khau-moi-1", DatabaseConfigFile.Load(_temp.File("dbconfig.json")).Settings!.Password);
    }

    [Fact]
    public void Without_a_saved_password_another_server_is_allowed_with_pgpass()
    {
        var service = CreateService();
        service.Save(new DatabaseSettingsInput("localhost", 5432, "cmsnext", "postgres", null));

        Assert.Null(service.Save(new DatabaseSettingsInput("10.0.0.99", 5432, "cmsnext", "postgres", null)));
        Assert.Null(DatabaseConfigFile.Load(_temp.File("dbconfig.json")).Settings!.Password);
    }

    [Theory]
    [InlineData("localhost", 5432, "postgres", null, false)]
    [InlineData("LOCALHOST", 5432, "postgres", null, false)]
    [InlineData("10.0.0.99", 5432, "postgres", null, true)]
    [InlineData("localhost", 5433, "postgres", null, true)]
    [InlineData("localhost", 5432, "cms", null, true)]
    [InlineData("10.0.0.99", 5432, "postgres", "Mat-khau-moi-1", false)]
    public void Dialog_asks_for_the_password_when_the_server_changes(string host, int port, string user, string? password, bool expected)
    {
        var saved = new DatabaseSettingsView("localhost", 5432, "cmsnext", "postgres", HasPassword: true);

        Assert.Equal(expected, saved.RequiresNewPassword(new DatabaseSettingsInput(host, port, "cmsnext", user, password)));
        Assert.False((saved with { HasPassword = false }).RequiresNewPassword(new DatabaseSettingsInput(host, port, "cmsnext", user, password)));
    }

    [Fact]
    public void Foreign_database_maps_to_its_own_outcome()
    {
        var report = new DatabaseHealthReport(DatabaseHealthState.Unhealthy, "vms", "localhost:5432", TimeSpan.Zero, ["20261121115758_Initial"],
            "CSDL của ứng dụng khác", DateTimeOffset.UtcNow, null, IsForeignDatabase: true);

        Assert.Equal(DatabaseProbeOutcome.ForeignDatabase, DatabaseSetupService.ToProbeResult(report).Outcome);
    }

    [Fact]
    public void Invalid_settings_are_reported_not_thrown()
    {
        var error = CreateService().Save(new DatabaseSettingsInput("localhost", 5432, "monitoringdb", "postgres", "x"));

        Assert.NotNull(error);
        Assert.False(File.Exists(_temp.File("dbconfig.json")));
    }

    [Fact]
    public void Broken_file_is_reported_by_load_saved()
    {
        File.WriteAllText(_temp.File("dbconfig.json"), "{ hỏng");

        var saved = CreateService().LoadSaved();

        Assert.Null(saved.Settings);
        Assert.NotNull(saved.Error);
    }

    [Fact]
    public async Task Test_with_invalid_settings_does_not_connect()
    {
        var probe = await CreateService().TestAsync(new DatabaseSettingsInput("", 5432, "cmsnext", "postgres", "x"), CancellationToken.None);

        Assert.Equal(DatabaseProbeOutcome.InvalidSettings, probe.Outcome);
    }

    [Fact]
    public async Task Test_against_a_closed_port_is_unreachable_or_unknown_never_ready()
    {
        var probe = await CreateService().TestAsync(new DatabaseSettingsInput("127.0.0.1", 1, "cmsnext", "postgres", "x"), CancellationToken.None);

        Assert.Contains(probe.Outcome, new[] { DatabaseProbeOutcome.Unreachable, DatabaseProbeOutcome.Unknown });
    }

    [Theory]
    [InlineData(DatabaseHealthState.Healthy, null, DatabaseProbeOutcome.Ready)]
    [InlineData(DatabaseHealthState.Degraded, null, DatabaseProbeOutcome.NeedsMigration)]
    [InlineData(DatabaseHealthState.Unhealthy, "28P01", DatabaseProbeOutcome.AuthenticationFailed)]
    [InlineData(DatabaseHealthState.Unhealthy, "3D000", DatabaseProbeOutcome.DatabaseMissing)]
    [InlineData(DatabaseHealthState.Unhealthy, null, DatabaseProbeOutcome.Unreachable)]
    [InlineData(DatabaseHealthState.Unknown, null, DatabaseProbeOutcome.Unknown)]
    public void Health_report_maps_to_probe_outcome(DatabaseHealthState state, string? sqlState, DatabaseProbeOutcome expected)
    {
        var report = new DatabaseHealthReport(state, "cmsnext", "localhost:5432", TimeSpan.Zero,
            state == DatabaseHealthState.Degraded ? ["20261122094728_Identity"] : [], null, DateTimeOffset.UtcNow, sqlState);

        var probe = DatabaseSetupService.ToProbeResult(report);

        Assert.Equal(expected, probe.Outcome);
        Assert.Equal(state == DatabaseHealthState.Degraded ? 1 : 0, probe.PendingMigrations);
    }
}

public sealed class DatabaseConfigDialogTests
{
    [Fact]
    public void Dialog_and_every_probe_text_are_translated_in_both_languages()
    {
        Sta.Run(() =>
        {
            UiText.ResetMissingKeys();
            foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
            {
                UiText.SetCulture(culture);
                foreach (var source in Enum.GetValues<DatabaseConfigSource>())
                {
                    using var dialog = new DatabaseConfigDialog(new FakeDatabaseSetup(source));
                    Assert.False(string.IsNullOrWhiteSpace(dialog.Text));
                }

                foreach (var outcome in Enum.GetValues<DatabaseProbeOutcome>())
                {
                    var text = DatabaseConfigDialog.ProbeText(new DatabaseProbeResult(outcome, 2, "chi tiết"), "cmsnext");
                    Assert.False(text.StartsWith("DbConfig_", StringComparison.Ordinal), $"{outcome} ({culture.Name})");
                }
            }

            UiText.SetCulture(UiText.Vietnamese);
            Assert.Empty(UiText.MissingKeys);
        });
    }

    [Fact]
    public void Configuring_a_healthy_database_needs_system_permission()
    {
        Assert.Equal(CmsAlarmNext.Core.Directory.Model.Permissions.SystemManage, UiOperation.DatabaseConfig.Permission);
    }

    private sealed class FakeDatabaseSetup(DatabaseConfigSource source) : IDatabaseSetup
    {
        public string ConfigPath => @"C:\ProgramData\CMSAlarmNext\config\dbconfig.json";

        public DatabaseConfigSource ActiveSource => source;

        public SavedDatabaseSettings LoadSaved() => source == DatabaseConfigSource.InvalidConfigFile
            ? new SavedDatabaseSettings(null, "tệp hỏng")
            : new SavedDatabaseSettings(new DatabaseSettingsView("localhost", 5432, "cmsnext", "postgres", true), null);

        public Task<DatabaseProbeResult> TestAsync(DatabaseSettingsInput input, CancellationToken cancellationToken) =>
            Task.FromResult(new DatabaseProbeResult(DatabaseProbeOutcome.Ready, 0, null));

        public Task<DatabaseMigrationResult> MigrateAsync(DatabaseSettingsInput input, CancellationToken cancellationToken) =>
            Task.FromResult(new DatabaseMigrationResult(true, 0, null));

        public string? Save(DatabaseSettingsInput input) => null;
    }
}
