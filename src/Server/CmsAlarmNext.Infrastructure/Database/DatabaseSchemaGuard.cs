using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>
/// Chặn ghi lược đồ CMS vào CSDL của ứng dụng khác (review S1.3): PostgreSQL dùng chung với VMS, gõ nhầm tên CSDL (vd <c>vms</c>) thì
/// migration sẽ tạo bảng CMS ngay trong CSDL đang chạy của VMS. Nhận ra theo NỘI DUNG (không theo tên — tên CSDL VMS ở khách có thể khác):
/// chưa có lịch sử migration của CMS mà đã có bảng ⇒ CSDL của ứng dụng khác. CSDL trống hoặc đã là của CMS: bình thường.
/// </summary>
internal static class DatabaseSchemaGuard
{
    // Mọi bảng / view người dùng (trừ schema hệ thống), không tính bảng lịch sử migration của CMS
    private const string UserTableCountSql = """
        SELECT count(*)::int AS "Value"
        FROM information_schema.tables
        WHERE table_schema NOT IN ('pg_catalog', 'information_schema') AND table_name <> '__ef_migrations_history'
        """;

    public static async Task<bool> IsForeignAsync(CmsDbContext context, CancellationToken cancellationToken)
    {
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken).ConfigureAwait(false);
        if (applied.Any())
        {
            return false;
        }

        var tables = await context.Database.SqlQueryRaw<int>(UserTableCountSql).SingleAsync(cancellationToken).ConfigureAwait(false);
        return tables > 0;
    }

    public static string ForeignMessage(string database) =>
        $"CSDL '{database}' đã có bảng của ứng dụng khác (chưa có lịch sử migration của CMS Alarm Next) — không cập nhật lược đồ, chọn CSDL riêng";
}
