using Npgsql;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>
/// Cấu hình kết nối CSDL của Server (lược đồ mới, vd <c>cmsnext</c>). Chuỗi kết nối KHÔNG chứa mật khẩu: Npgsql lấy từ pgpass
/// (<c>%APPDATA%\postgresql\pgpass.conf</c>) hoặc biến môi trường <c>PGPASSWORD</c>; bộ cài sẽ lo cấp mật khẩu (mã hoá) về sau.
/// Kiểm hợp lệ fail-closed: thiếu CSDL, trỏ vào CSDL không được phép, có mật khẩu trong chuỗi ⇒ từ chối.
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

        if (ForbiddenDatabases.Contains(database))
        {
            throw new DatabaseConfigurationException($"Không dùng CSDL '{database}' cho Server mới (CSDL hệ thống / CMS cũ / bản sao chỉ đọc)");
        }

        if (!string.IsNullOrEmpty(builder.Password))
        {
            throw new DatabaseConfigurationException("Không ghi mật khẩu trong chuỗi kết nối — dùng pgpass hoặc biến môi trường PGPASSWORD");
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
