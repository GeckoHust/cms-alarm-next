using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;

namespace CmsAlarmNext.Core.EventAlarm.UseCases;

/// <summary>
/// ARM / DISARM theo site (GD-05b, kế hoạch quản lý site mục 2.3), dùng chung cho CSDL và chế độ mẫu. Giữ bản trong bộ nhớ, đọc trả ngay.
/// <list type="bullet">
/// <item>Chưa nạp, đọc lỗi, hoặc ghi lỗi hạ tầng (không biết đã lưu chưa) ⇒ mọi nhóm <see cref="ArmState.Unknown"/> — không bao giờ coi là DISARM.</item>
/// <item>Chỉ ghi <see cref="ArmState.Armed"/> / <see cref="ArmState.Disarmed"/>; revision cũ ⇒ <see cref="ArmIssue.ModifiedElsewhere"/>; mọi lệnh đổi có nhật ký.</item>
/// </list>
/// </summary>
public sealed class ArmControlService
{
    private const string UnassignedName = "(Chưa có site)";

    private readonly IArmStateStore _store;
    private readonly IArmSiteDirectory _sites;
    private readonly TimeProvider _time;
    private readonly Action<string, CatalogAuditEntry>? _audited;
    private readonly Action<string, Exception>? _warning;
    private readonly Action? _reloadNeeded;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    // null = chưa rõ (chưa nạp / đọc lỗi / ghi không rõ kết quả)
    private ArmCatalogState? _state;
    private long _version = 1;

    /// <param name="audited">Gọi sau khi đã lưu (tên đăng nhập, dòng nhật ký) — để hiện lên trang Nhật ký thao tác.</param>
    /// <param name="warning">Lỗi không chặn (đọc lại sau xung đột không được) — nơi cài đặt ghi log.</param>
    /// <param name="reloadNeeded">Trạng thái vừa thành chưa rõ — nơi cài đặt nạp lại ở nền.</param>
    public ArmControlService(
        IArmStateStore store,
        IArmSiteDirectory sites,
        TimeProvider? time = null,
        Action<string, CatalogAuditEntry>? audited = null,
        Action<string, Exception>? warning = null,
        Action? reloadNeeded = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _time = time ?? TimeProvider.System;
        _audited = audited;
        _warning = warning;
        _reloadNeeded = reloadNeeded;
    }

    public string StoreName => _store.Name;

    public bool IsLoaded => Volatile.Read(ref _state) is not null;

    /// <summary>Tăng mỗi lần <see cref="Snapshot"/> đổi (kể cả khi về chưa rõ).</summary>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>Trạng thái đã lưu kèm revision. Chưa rõ ⇒ trống (mọi nhóm <see cref="ArmState.Unknown"/>, revision 0).</summary>
    public ArmCatalogState Snapshot => Volatile.Read(ref _state) ?? ArmCatalogState.Empty;

    /// <summary>Dạng luật dùng. Chưa rõ ⇒ mọi nhóm <see cref="ArmState.Unknown"/>.</summary>
    public ArmStates States => Snapshot.ToArmStates();

    /// <summary>Đọc lại toàn bộ (chờ lệnh đang ghi). Lỗi ⇒ mọi nhóm về chưa rõ rồi ném ra cho nơi gọi.</summary>
    public async Task ReloadAsync(CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>
    /// Đặt ARM / DISARM cho một nhóm. <paramref name="expectedRevision"/> = <see cref="ArmCatalogState.RevisionOf"/> lúc người dùng bấm (0 = nhóm chưa có dòng).
    /// Đã đúng trạng thái ⇒ thành công, không đổi revision, không ghi nhật ký. Trả null = thành công.
    /// </summary>
    /// <exception cref="Exception">Lỗi hạ tầng khi lưu: không biết đã lưu chưa — trạng thái về chưa rõ và được nạp lại ở nền.</exception>
    public async Task<ArmProblem?> SetAsync(
        ArmGroup group, ArmState target, long expectedRevision, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        // Fail-closed: kiểm quyền ở nơi ghi, không chỉ dựa vào giao diện
        if (!actor.Permissions.Has(Permissions.ArmingControl))
        {
            return new ArmProblem(ArmIssue.PermissionDenied);
        }

        if (target is not (ArmState.Armed or ArmState.Disarmed))
        {
            return new ArmProblem(ArmIssue.InvalidTarget);
        }

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _state) is not { } state)
            {
                // Không ghi dựa trên trạng thái chưa rõ (không biết "từ" là gì, revision nào)
                _reloadNeeded?.Invoke();
                return new ArmProblem(ArmIssue.SourceUnavailable);
            }

            var site = group.SiteId is { } siteId ? _sites.FindSite(siteId) : Lookup<string>.Unknown;
            if (site.State == LookupState.Missing)
            {
                return new ArmProblem(ArmIssue.SiteNotFound);
            }

            var current = state.Find(group);
            if ((current?.Revision ?? 0) != expectedRevision)
            {
                return new ArmProblem(ArmIssue.ModifiedElsewhere);
            }

            if (current?.State == target)
            {
                return null;
            }

            var next = new ArmGroupState(target, expectedRevision + 1, _time.GetUtcNow(), actor.Login);
            var audit = Audit(group, site, current?.State ?? ArmState.Unknown, target);
            ArmProblem? problem;
            try
            {
                problem = await _store.SaveAsync(group, expectedRevision, next, actor.Login, audit, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Mất kết nối / hết giờ lúc commit: không biết đã lưu hay chưa ⇒ chưa rõ tới khi đọc lại được
                Publish(null);
                _reloadNeeded?.Invoke();
                throw;
            }

            if (problem is not null)
            {
                await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);
                return problem;
            }

            Publish(state with { Groups = state.Groups.SetItem(group, next) });
            _audited?.Invoke(actor.Login, audit);
            return null;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Chữ nhật ký: "Kho A: DISARM → ARM". Chưa biết tên site thì ghi mã site.</summary>
    private static CatalogAuditEntry Audit(ArmGroup group, Lookup<string> site, ArmState from, ArmState to)
    {
        var name = group.SiteId is { } id ? site.Value ?? id.ToString() : UnassignedName;
        return to == ArmState.Armed
            ? new CatalogAuditEntry("site_armed", "ARM site", $"{name}: {Text(from)} → {Text(to)}")
            : new CatalogAuditEntry("site_disarmed", "DISARM site", $"{name}: {Text(from)} → {Text(to)}");
    }

    private static string Text(ArmState state) => state switch
    {
        ArmState.Armed => "ARM",
        ArmState.Disarmed => "DISARM",
        _ => "chưa rõ",
    };

    private async Task ReloadUnlockedAsync(CancellationToken cancellationToken)
    {
        ArmCatalogState loaded;
        try
        {
            loaded = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Đọc lỗi ⇒ chưa rõ, không giữ bản cũ có thể đã sai
            Publish(null);
            throw;
        }

        Publish(loaded);
    }

    private async Task ReloadAfterConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _warning?.Invoke("Đọc lại trạng thái ARM sau xung đột", ex);
            _reloadNeeded?.Invoke();
        }
    }

    private void Publish(ArmCatalogState? state)
    {
        Volatile.Write(ref _state, state);
        Interlocked.Increment(ref _version);
    }
}
