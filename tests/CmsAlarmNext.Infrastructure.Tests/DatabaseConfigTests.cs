using System.Runtime.Versioning;
using System.Text.Json;
using CmsAlarmNext.Infrastructure.Database;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>DB-01: dựng chuỗi kết nối từ cấu hình tách trường, mật khẩu DPAPI, tệp dbconfig.json.</summary>
public sealed class DatabaseOptionsFromSettingsTests
{
    [Theory]
    [InlineData("pa;ss=word")]
    [InlineData("\"quoted\"")]
    [InlineData("có dấu tiếng Việt 2026")]
    [InlineData("  spaces around  ")]
    public void Password_with_special_characters_round_trips_through_the_builder(string password)
    {
        var options = DatabaseOptions.FromSettings(new DatabaseConnectionSettings("localhost", 5432, "cmsnext", "postgres", password));

        var parsed = new NpgsqlConnectionStringBuilder(options.ConnectionString);
        Assert.Equal(password, parsed.Password);
        Assert.Equal("cmsnext", parsed.Database);
        Assert.Equal("localhost:5432", options.Endpoint);
        Assert.DoesNotContain(password, options.Endpoint, StringComparison.Ordinal);
    }

    [Fact]
    public void Defaults_of_the_server_are_kept()
    {
        var parsed = new NpgsqlConnectionStringBuilder(
            DatabaseOptions.FromSettings(new DatabaseConnectionSettings("db01", 5433, "cmsnext", "cms", "x")).ConnectionString);

        Assert.Equal(DatabaseOptions.DefaultConnectTimeoutSeconds, parsed.Timeout);
        Assert.Equal(DatabaseOptions.DefaultCommandTimeoutSeconds, parsed.CommandTimeout);
        Assert.Equal(DatabaseOptions.DefaultMaxPoolSize, parsed.MaxPoolSize);
        Assert.Equal("CmsAlarmNext.Server", parsed.ApplicationName);
    }

    [Fact]
    public void Empty_password_leaves_it_to_pgpass()
    {
        var parsed = new NpgsqlConnectionStringBuilder(
            DatabaseOptions.FromSettings(new DatabaseConnectionSettings("localhost", 5432, "cmsnext", "postgres", null)).ConnectionString);

        Assert.True(string.IsNullOrEmpty(parsed.Password));
    }

    [Theory]
    [InlineData("", 5432, "cmsnext", "postgres")]
    [InlineData("localhost", 0, "cmsnext", "postgres")]
    [InlineData("localhost", 70000, "cmsnext", "postgres")]
    [InlineData("localhost", 5432, "", "postgres")]
    [InlineData("localhost", 5432, "cmsnext", " ")]
    [InlineData("localhost", 5432, "monitoringdb", "postgres")]
    [InlineData("localhost", 5432, "postgres", "postgres")]
    public void Invalid_settings_are_rejected(string host, int port, string database, string user)
    {
        Assert.Throws<DatabaseConfigurationException>(() =>
            DatabaseOptions.FromSettings(new DatabaseConnectionSettings(host, port, database, user, "x")));
    }

    [Fact]
    public void Connection_string_with_password_is_still_rejected_on_the_command_line_path()
    {
        Assert.Throws<DatabaseConfigurationException>(() => DatabaseOptions.Create("Host=localhost;Database=cmsnext;Username=postgres;Password=x"));
    }

    [Fact]
    public void Without_pooling_keeps_everything_else()
    {
        var options = DatabaseOptions.FromSettings(new DatabaseConnectionSettings("localhost", 5432, "cmsnext", "postgres", "x"));

        var unpooled = options.WithoutPooling();

        Assert.False(new NpgsqlConnectionStringBuilder(unpooled.ConnectionString).Pooling);
        Assert.Equal("x", new NpgsqlConnectionStringBuilder(unpooled.ConnectionString).Password);
        Assert.Equal(options.Endpoint, unpooled.Endpoint);
        Assert.Equal(options.Database, unpooled.Database);
    }

    [Fact]
    public void Settings_to_string_never_shows_the_password()
    {
        Assert.DoesNotContain("bi-mat", new DatabaseConnectionSettings("localhost", 5432, "cmsnext", "postgres", "bi-mat").ToString(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.InvalidPassword, true, false)]
    [InlineData(PostgresErrorCodes.InvalidAuthorizationSpecification, true, false)]
    [InlineData(PostgresErrorCodes.InvalidCatalogName, false, true)]
    [InlineData(null, false, false)]
    public void Health_report_classifies_postgres_errors(string? sqlState, bool authentication, bool missing)
    {
        var report = new DatabaseHealthReport(DatabaseHealthState.Unhealthy, "cmsnext", "localhost:5432", TimeSpan.Zero, [], "x",
            DateTimeOffset.UtcNow, sqlState);

        Assert.Equal(authentication, report.IsAuthenticationFailure);
        Assert.Equal(missing, report.IsDatabaseMissing);
    }
}

[SupportedOSPlatform("windows")]
public sealed class MachinePasswordProtectorTests
{
    [Fact]
    public void Protect_then_unprotect_round_trips_and_hides_the_password()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var stored = MachinePasswordProtector.Protect("Mật-khẩu;PG=2026");

        Assert.StartsWith(MachinePasswordProtector.Prefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain("PG=2026", stored, StringComparison.Ordinal);
        Assert.Equal("Mật-khẩu;PG=2026", MachinePasswordProtector.Unprotect(stored));
        Assert.NotEqual(stored, MachinePasswordProtector.Protect("Mật-khẩu;PG=2026"));   // DPAPI có salt riêng mỗi lần
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain-text")]
    [InlineData("dpapi-machine:not-base64!")]
    [InlineData("dpapi-machine:AAAAAAAAAAAAAAAAAAAAAA==")]
    public void Malformed_or_foreign_value_is_a_configuration_error(string stored)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<DatabaseConfigurationException>(() => MachinePasswordProtector.Unprotect(stored));
    }

    [Fact]
    public void Tampered_cipher_text_is_rejected()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var stored = MachinePasswordProtector.Protect("Abcdef12");
        var bytes = Convert.FromBase64String(stored[MachinePasswordProtector.Prefix.Length..]);
        bytes[^1] ^= 0xFF;

        Assert.Throws<DatabaseConfigurationException>(() =>
            MachinePasswordProtector.Unprotect(MachinePasswordProtector.Prefix + Convert.ToBase64String(bytes)));
    }
}

[SupportedOSPlatform("windows")]
public sealed class DatabaseConfigFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cmsnext-dbconfig-tests", Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_directory, "config", DatabaseConfigFile.FileName);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Test không tạo tệp
        }
    }

    [Fact]
    public void Missing_file_means_not_configured()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var load = DatabaseConfigFile.Load(ConfigPath);

        Assert.Equal(DatabaseConfigLoadState.NotFound, load.State);
        Assert.Null(load.Settings);
    }

    [Fact]
    public void Save_then_load_round_trips_with_encrypted_password_only()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        DatabaseConfigFile.Save(ConfigPath, new DatabaseConnectionSettings(" db01 ", 5433, "cmsnext", "cms", "Bi-mat;2026"));

        var load = DatabaseConfigFile.Load(ConfigPath);
        var text = File.ReadAllText(ConfigPath);
        Assert.Equal(DatabaseConfigLoadState.Loaded, load.State);
        Assert.Equal(new DatabaseConnectionSettings("db01", 5433, "cmsnext", "cms", "Bi-mat;2026"), load.Settings);
        Assert.DoesNotContain("Bi-mat", text, StringComparison.Ordinal);
        Assert.Contains("\"EncryptedPassword\": \"dpapi-machine:", text, StringComparison.Ordinal);
        Assert.False(File.Exists(ConfigPath + ".tmp"));
        Assert.NotEqual(0xEF, File.ReadAllBytes(ConfigPath)[0]);   // UTF-8 không BOM
    }

    [Fact]
    public void Empty_password_is_saved_as_empty_and_loaded_as_none()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        DatabaseConfigFile.Save(ConfigPath, new DatabaseConnectionSettings("localhost", 5432, "cmsnext", "postgres", null));

        Assert.Null(DatabaseConfigFile.Load(ConfigPath).Settings!.Password);
    }

    [Fact]
    public void Same_field_names_as_vms_server()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        DatabaseConfigFile.Save(ConfigPath, new DatabaseConnectionSettings("localhost", 5432, "cmsnext", "postgres", "x"));

        using var json = JsonDocument.Parse(File.ReadAllText(ConfigPath));
        Assert.Equal(["Host", "Port", "Database", "Username", "EncryptedPassword"], json.RootElement.EnumerateObject().Select(p => p.Name));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"Host\":\"localhost\",\"Port\":5432,\"Database\":\"monitoringdb\",\"Username\":\"postgres\",\"EncryptedPassword\":\"\"}")]
    [InlineData("{\"Host\":\"localhost\",\"Port\":5432,\"Database\":\"cmsnext\",\"Username\":\"postgres\",\"EncryptedPassword\":\"plain-text\"}")]
    [InlineData("{\"Host\":\"\",\"Port\":5432,\"Database\":\"cmsnext\",\"Username\":\"postgres\",\"EncryptedPassword\":\"\"}")]
    public void Broken_file_is_invalid_not_a_silent_default(string content)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, content);

        var load = DatabaseConfigFile.Load(ConfigPath);

        Assert.Equal(DatabaseConfigLoadState.Invalid, load.State);
        Assert.Null(load.Settings);
        Assert.Contains(ConfigPath, load.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_settings_are_not_written()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Throws<DatabaseConfigurationException>(() =>
            DatabaseConfigFile.Save(ConfigPath, new DatabaseConnectionSettings("localhost", 5432, "cmsalarm_next", "postgres", "x")));
        Assert.False(File.Exists(ConfigPath));
    }

    [Fact]
    public void Default_path_is_under_program_data()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CMSAlarmNext", "config", "dbconfig.json"),
            DatabaseConfigFile.DefaultPath);
    }
}
