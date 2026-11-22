using Npgsql;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>Thông số kết nối tách trường (tệp <c>dbconfig.json</c> sau khi giải mã, hộp Cấu hình CSDL). Mật khẩu dạng thô — không log.</summary>
public sealed record DatabaseConnectionSettings(string Host, int Port, string Database, string Username, string? Password)
{
    /// <summary>Không in mật khẩu khi record bị ghi log / hiện trong trình gỡ lỗi.</summary>
    public override string ToString() => $"{Username}@{Host}:{Port}/{Database}";
}

/// <summary>
/// Cấu hình kết nối CSDL của Server (lược đồ mới, vd <c>cmsnext</c>). Hai đường vào:
/// <list type="bullet">
/// <item><see cref="Create"/>: chuỗi kết nối (tham số <c>--db=</c>, test) — KHÔNG được chứa mật khẩu; Npgsql lấy từ pgpass / <c>PGPASSWORD</c>.</item>
/// <item><see cref="FromSettings"/>: tệp cấu hình CSDL có mật khẩu mã hoá (DB-01, như VMS.Server).</item>
/// </list>
/// Kiểm hợp lệ fail-closed: thiếu CSDL, trỏ vào CSDL không được phép, mật khẩu trên chuỗi kết nối ⇒ từ chối.
/// </summary>
public sealed class DatabaseOptions
{
    /// <summary>CSDL không bao giờ được dùng làm CSDL của Server mới: CSDL hệ thống, CSDL CMS cũ và bản sao chỉ đọc của nó.</summary>
    public static readonly IReadOnlySet<string> ForbiddenDatabases =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "monitoringdb", "cmsalarm_next", "postgres", "template0", "template1" };

    public const int DefaultConnectTimeoutSeconds = 5;
    public const int DefaultCommandTimeoutSeconds = 30;

    /// <summary>Máy nhỏ (D7): giữ ít kết nối.</summary>
    public const int DefaultMaxPoolSize = 20;

    private DatabaseOptions(string connectionString, string database, string endpoint)
    {
        ConnectionString = connectionString;
        Database = database;
        Endpoint = endpoint;
    }

    /// <summary>Chuỗi kết nối đã chuẩn hoá (đã đặt timeout, pool, tên ứng dụng).</summary>
    public string ConnectionString { get; }

    public string Database { get; }

    /// <summary>"máy:cổng" để hiển thị (không chứa thông tin đăng nhập).</summary>
    public string Endpoint { get; }

    /// <summary>
    /// Bản không dùng pool — cho thao tác thưa như kiểm thử thông số trong hộp Cấu hình CSDL: mỗi chuỗi kết nối khác nhau là một pool toàn cục
    /// riêng của Npgsql, giữ kết nối rỗi ngoài ngân sách <see cref="DefaultMaxPoolSize"/> (bài học VMS <c>BuildAdminConnectionString</c>).
    /// </summary>
    public DatabaseOptions WithoutPooling()
    {
        var builder = new NpgsqlConnectionStringBuilder(ConnectionString) { Pooling = false };
        return new DatabaseOptions(builder.ConnectionString, Database, Endpoint);
    }

    public static DatabaseOptions Create(
        string connectionString,
        int connectTimeoutSeconds = DefaultConnectTimeoutSeconds,
        int commandTimeoutSeconds = DefaultCommandTimeoutSeconds,
        int maxPoolSize = DefaultMaxPoolSize)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new DatabaseConfigurationException("Chưa cấu hình chuỗi kết nối CSDL");
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException ex)
        {
            throw new DatabaseConfigurationException("Chuỗi kết nối CSDL sai cú pháp: " + ex.Message, ex);
        }

        var database = builder.Database?.Trim();
        if (string.IsNullOrEmpty(database))
        {
            throw new DatabaseConfigurationException("Chuỗi kết nối thiếu Database");
        }

        if (!string.IsNullOrEmpty(builder.Password))
        {
            // Dòng lệnh / chuỗi cấu hình ai cũng đọc được: mật khẩu chỉ qua tệp cấu hình mã hoá (FromSettings), pgpass hoặc PGPASSWORD
            throw new DatabaseConfigurationException("Không ghi mật khẩu trong chuỗi kết nối — dùng tệp cấu hình CSDL, pgpass hoặc biến môi trường PGPASSWORD");
        }

        return Finish(builder, database, connectTimeoutSeconds, commandTimeoutSeconds, maxPoolSize);
    }

    /// <summary>
    /// Dựng từ cấu hình tách trường (tệp <c>dbconfig.json</c>, hộp Cấu hình CSDL) — DB-01. Dựng bằng <see cref="NpgsqlConnectionStringBuilder"/>,
    /// không ghép chuỗi: mật khẩu có <c>;</c> <c>=</c> <c>"</c> vẫn đúng (bài học VMS C1.2). Mật khẩu rỗng ⇒ Npgsql lấy từ pgpass / PGPASSWORD.
    /// <see cref="ConnectionString"/> khi đó CHỨA mật khẩu — không hiển thị / ghi log, chỉ dùng <see cref="Endpoint"/>.
    /// </summary>
    public static DatabaseOptions FromSettings(
        DatabaseConnectionSettings settings,
        int connectTimeoutSeconds = DefaultConnectTimeoutSeconds,
        int commandTimeoutSeconds = DefaultCommandTimeoutSeconds,
        int maxPoolSize = DefaultMaxPoolSize)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var host = settings.Host?.Trim();
        if (string.IsNullOrEmpty(host))
        {
            throw new DatabaseConfigurationException("Thiếu máy chủ CSDL (Host)");
        }

        if (settings.Port is < 1 or > 65535)
        {
            throw new DatabaseConfigurationException($"Cổng CSDL không hợp lệ: {settings.Port}");
        }

        var username = settings.Username?.Trim();
        if (string.IsNullOrEmpty(username))
        {
            throw new DatabaseConfigurationException("Thiếu tên đăng nhập CSDL (Username)");
        }

        var database = settings.Database?.Trim();
        if (string.IsNullOrEmpty(database))
        {
            throw new DatabaseConfigurationException("Thiếu tên CSDL (Database)");
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = settings.Port,
            Username = username,
        };
        if (!string.IsNullOrEmpty(settings.Password))
        {
            builder.Password = settings.Password;
        }

        return Finish(builder, database, connectTimeoutSeconds, commandTimeoutSeconds, maxPoolSize);
    }

    private static DatabaseOptions Finish(
        NpgsqlConnectionStringBuilder builder, string database, int connectTimeoutSeconds, int commandTimeoutSeconds, int maxPoolSize)
    {
        if (ForbiddenDatabases.Contains(database))
        {
            throw new DatabaseConfigurationException($"Không dùng CSDL '{database}' cho Server mới (CSDL hệ thống / CMS cũ / bản sao chỉ đọc)");
        }

        builder.Database = database;
        builder.Timeout = Math.Clamp(connectTimeoutSeconds, 1, 60);
        builder.CommandTimeout = Math.Clamp(commandTimeoutSeconds, 1, 600);
        builder.MaxPoolSize = Math.Clamp(maxPoolSize, 1, 200);
        if (builder.MinPoolSize > builder.MaxPoolSize)
        {
            // Npgsql chỉ báo lỗi lúc mở kết nối → bắt sớm ở đây (review Q1)
            throw new DatabaseConfigurationException($"MinPoolSize ({builder.MinPoolSize}) lớn hơn MaxPoolSize ({builder.MaxPoolSize})");
        }
        if (string.IsNullOrEmpty(builder.ApplicationName))
        {
            builder.ApplicationName = "CmsAlarmNext.Server";
        }

        var host = string.IsNullOrEmpty(builder.Host) ? "localhost" : builder.Host;
        return new DatabaseOptions(builder.ConnectionString, database, $"{host}:{builder.Port}");
    }
}

/// <summary>Cấu hình CSDL không hợp lệ (lỗi cấu hình, không phải lỗi CSDL).</summary>
public sealed class DatabaseConfigurationException : Exception
{
    public DatabaseConfigurationException()
    {
    }

    public DatabaseConfigurationException(string message)
        : base(message)
    {
    }

    public DatabaseConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
