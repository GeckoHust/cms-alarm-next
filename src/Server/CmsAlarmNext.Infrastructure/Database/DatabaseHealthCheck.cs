using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Database;

public enum DatabaseHealthState
{
    /// <summary>Không xác định được (hết giờ, bị huỷ, chưa kiểm) — KHÔNG được hiểu là "tốt" hay "hỏng".</summary>
    Unknown,
    Healthy,

    /// <summary>Kết nối được nhưng còn migration chưa chạy (lược đồ chưa đúng phiên bản).</summary>
    Degraded,

    /// <summary>Không kết nối / không truy vấn được.</summary>
    Unhealthy,
}

public sealed record DatabaseHealthReport(
    DatabaseHealthState State,
    string Database,
    string Endpoint,
    TimeSpan Duration,
    IReadOnlyList<string> PendingMigrations,
    string? Error,
    DateTimeOffset CheckedAt,
    string? SqlState = null,
    bool IsForeignDatabase = false)
{
    /// <summary>PostgreSQL từ chối đăng nhập: sai mật khẩu (28P01) / sai cách xác thực (28000).</summary>
    public bool IsAuthenticationFailure => SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification;

    /// <summary>Máy chủ trả lời nhưng chưa có CSDL (3D000).</summary>
    public bool IsDatabaseMissing => SqlState == PostgresErrorCodes.InvalidCatalogName;
}

/// <summary>
/// Kiểm sức khoẻ CSDL: mở kết nối, <c>SELECT 1</c>, đếm migration chưa chạy. Có giới hạn thời gian, không thử lại, không ném lỗi ra ngoài
/// (luôn trả <see cref="DatabaseHealthReport"/>). Dùng cho thẻ CSDL ở giao diện và về sau cho <c>/health/ready</c>.
/// </summary>
public sealed class DatabaseHealthCheck(DatabaseOptions options)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    public async Task<DatabaseHealthReport> CheckAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var watch = Stopwatch.StartNew();
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout ?? DefaultTimeout);

        DatabaseHealthReport Report(
            DatabaseHealthState state, IReadOnlyList<string>? pending = null, string? error = null, string? sqlState = null, bool foreign = false) =>
            new(state, options.Database, options.Endpoint, watch.Elapsed, pending ?? [], error, DateTimeOffset.UtcNow, sqlState, foreign);

        try
        {
            await using (var connection = new NpgsqlConnection(options.ConnectionString))
            {
                await connection.OpenAsync(timeoutSource.Token).ConfigureAwait(false);
                await using var command = new NpgsqlCommand("SELECT 1", connection);
                await command.ExecuteScalarAsync(timeoutSource.Token).ConfigureAwait(false);
            }

            await using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));
            var pending = (await context.Database.GetPendingMigrationsAsync(timeoutSource.Token).ConfigureAwait(false)).ToList();
            if (pending.Count > 0 && await DatabaseSchemaGuard.IsForeignAsync(context, timeoutSource.Token).ConfigureAwait(false))
            {
                // Review S1.3: CSDL của ứng dụng khác — không phải "chỉ còn thiếu migration"
                return Report(DatabaseHealthState.Unhealthy, pending, DatabaseSchemaGuard.ForeignMessage(options.Database), foreign: true);
            }

            return Report(pending.Count == 0 ? DatabaseHealthState.Healthy : DatabaseHealthState.Degraded, pending);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Report(DatabaseHealthState.Unknown, error: "Đã huỷ");
        }
        catch (OperationCanceledException)
        {
            return Report(DatabaseHealthState.Unknown, error: "Hết thời gian chờ CSDL");
        }
        catch (NpgsqlException ex) when (ex.InnerException is TimeoutException)
        {
            // Hết giờ kết nối: không biết CSDL còn sống hay không → chưa rõ
            return Report(DatabaseHealthState.Unknown, error: ex.Message);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or System.Net.Sockets.SocketException)
        {
            var sqlState = (ex as PostgresException ?? ex.InnerException as PostgresException)?.SqlState;
            return Report(DatabaseHealthState.Unhealthy, error: ex.Message, sqlState: sqlState);
        }
    }
}

/// <summary>
/// Chạy migration lên CSDL đã cấu hình (công cụ dev / test; bản cài thật chạy qua bộ cài, có sao lưu trước).
/// Ghi hàng <c>schema_created_at</c> vào <c>system_info</c> lần đầu. Chạy nhiều lần không lỗi.
/// </summary>
public sealed class DatabaseMigrator(DatabaseOptions options)
{
    /// <summary>Trả về danh sách migration vừa chạy (rỗng nếu đã đủ).</summary>
    /// <exception cref="DatabaseConfigurationException">CSDL của ứng dụng khác (có bảng nhưng chưa có lịch sử migration của CMS) — không ghi gì.</exception>
    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options));
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        if (pending.Count > 0 && await DatabaseSchemaGuard.IsForeignAsync(context, cancellationToken).ConfigureAwait(false))
        {
            throw new DatabaseConfigurationException(DatabaseSchemaGuard.ForeignMessage(options.Database));
        }

        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        // Một câu lệnh nguyên tử (review C1.1): hai migrator chạy cùng lúc không lỗi khoá chính, giữ giá trị đã có
        var now = DateTimeOffset.UtcNow;
        var value = now.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO system_info (key, value, updated_at) VALUES ({SystemInfo.SchemaCreatedAtKey}, {value}, {now}) ON CONFLICT (key) DO NOTHING",
            cancellationToken).ConfigureAwait(false);

        return pending;
    }
}
