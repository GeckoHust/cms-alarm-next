using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Infrastructure.Database;

namespace CmsAlarmNext.Infrastructure.Audit;

/// <summary>Thêm dòng nhật ký thao tác của một lần ghi danh mục vào cùng giao dịch với dữ liệu.</summary>
internal static class AuditLogRows
{
    public static void AddConsoleAudit(this CmsDbContext db, IEnumerable<CatalogAuditEntry> entries, string actorLogin, DateTimeOffset now)
    {
        var source = EfAuditLog.SourceName(AccessChannel.ServerConsole);
        db.AuditLog.AddRange(entries.Select(a => new AuditLogEntity
        {
            OccurredAt = now,
            ActorLogin = Truncate(actorLogin, 100),
            Source = source,
            Action = a.Code,
            Target = Truncate(a.Text, 200),
            Detail = Truncate(a.Detail, 1000),
        }));
    }

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}
