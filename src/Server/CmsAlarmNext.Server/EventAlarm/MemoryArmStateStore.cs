using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>
/// Nơi lưu trạng thái ARM trong bộ nhớ cho chế độ dữ liệu mẫu (<c>--no-db</c>, <c>--legacy-db</c>) — GD-05b. Luật ở lõi nên giống chế độ CSDL; phần CSDL làm bằng ràng buộc
/// (kiểm revision, không lưu "chưa rõ", xoá site xoá dòng ARM) thì làm ở đây.
/// </summary>
internal sealed class MemoryArmStateStore(ArmCatalogState seed) : IArmStateStore
{
    private readonly Lock _gate = new();
    private ArmCatalogState _state = seed ?? throw new ArgumentNullException(nameof(seed));

    public string Name => "dữ liệu mẫu";

    public Task<ArmCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_state);
        }
    }

    public Task<ArmProblem?> SaveAsync(
        ArmGroup group, long expectedRevision, ArmGroupState next, string actorLogin, CatalogAuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        // Như CHECK ở CSDL
        if (next.State is not (ArmState.Armed or ArmState.Disarmed))
        {
            throw new ArgumentOutOfRangeException(nameof(next), next.State, "Chỉ lưu ARM / DISARM");
        }

        lock (_gate)
        {
            // Như UPDATE … WHERE revision ra 0 dòng / INSERT trùng khoá
            if (_state.RevisionOf(group) != expectedRevision)
            {
                return Task.FromResult<ArmProblem?>(new ArmProblem(ArmIssue.ModifiedElsewhere));
            }

            _state = new ArmCatalogState(_state.Groups.SetItem(group, next));
            return Task.FromResult<ArmProblem?>(null);
        }
    }

    /// <summary>Như khoá ngoại CASCADE ở CSDL: site đã xoá ⇒ dòng ARM của site mất theo.</summary>
    public void RemoveSite(Guid siteId)
    {
        lock (_gate)
        {
            _state = new ArmCatalogState(_state.Groups.Remove(new ArmGroup(siteId)));
        }
    }
}
