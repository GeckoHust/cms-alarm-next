using System.Collections.Immutable;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.EventAlarm;

/// <summary>
/// Lưu trạng thái ARM vào PostgreSQL (GD-05b): một dòng <c>arm_states</c> + dòng <c>audit_log</c> trong cùng giao dịch. Sửa chỉ khi dòng còn đúng revision lúc đọc
/// (0 dòng ⇒ nơi khác đã đổi); thêm khi chưa có dòng (trùng khoá ⇒ nơi khác vừa thêm). Site không còn ⇒ khoá ngoại chặn.
/// </summary>
public sealed class EfArmStateStore : IArmStateStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions;

    public EfArmStateStore(DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Giao dịch do code mở ⇒ không dùng chiến lược tự thử lại của EF
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<ArmCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        var rows = await db.ArmStates.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ArmCatalogState(rows.ToImmutableDictionary(r => new ArmGroup(r.SiteId), ToState));
    }

    public async Task<ArmProblem?> SaveAsync(
        ArmGroup group, long expectedRevision, ArmGroupState next, string actorLogin, CatalogAuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(audit);
        var entity = ToEntity(group, next);
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (expectedRevision == 0)
            {
                db.ArmStates.Add(entity);
            }
            else
            {
                var rows = await db.ArmStates.Where(e => e.GroupId == entity.GroupId && e.Revision == expectedRevision)
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(e => e.State, entity.State)
                        .SetProperty(e => e.Revision, entity.Revision)
                        .SetProperty(e => e.ChangedAt, entity.ChangedAt)
                        .SetProperty(e => e.ChangedBy, entity.ChangedBy), cancellationToken).ConfigureAwait(false);
                if (rows == 0)
                {
                    return new ArmProblem(ArmIssue.ModifiedElsewhere);
                }
            }

            db.AddConsoleAudit([audit], actorLogin, next.ChangedAt);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (PostgresViolation.Find(ex) is { } violation)
        {
            return ToProblem(violation);
        }

        // Thoát sớm bằng return (lỗi nghiệp vụ) ⇒ giao dịch chưa commit bị huỷ khi dispose
    }

    internal static ArmProblem ToProblem(PostgresViolation violation) => violation switch
    {
        { IsForeignKey: true, Constraint: ArmStateEntity.SiteForeignKey } => new ArmProblem(ArmIssue.SiteNotFound),
        // Trùng khoá chính (nơi khác vừa thêm dòng của nhóm)…: dữ liệu đã đổi ở nơi khác
        _ => new ArmProblem(ArmIssue.ModifiedElsewhere),
    };

    internal static ArmGroupState ToState(ArmStateEntity e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new ArmGroupState(ArmStateCodes.Parse(e.State), e.Revision, e.ChangedAt, e.ChangedBy);
    }

    internal static ArmStateEntity ToEntity(ArmGroup group, ArmGroupState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new ArmStateEntity
        {
            GroupId = ArmStateEntity.KeyOf(group),
            SiteId = group.SiteId,
            State = ArmStateCodes.Code(state.State),
            Revision = state.Revision,
            ChangedAt = state.ChangedAt,
            ChangedBy = state.ChangedBy.Length <= 100 ? state.ChangedBy : state.ChangedBy[..100],
        };
    }
}
