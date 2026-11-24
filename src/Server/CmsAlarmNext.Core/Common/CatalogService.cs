using CmsAlarmNext.Core.Directory.Model;

namespace CmsAlarmNext.Core.Common;

/// <summary>Người thao tác. Quyền kiểm lại ở nơi ghi, không chỉ dựa vào giao diện / API.</summary>
public sealed record CatalogActor(string Login, PermissionSet Permissions);

/// <summary>Một dòng nhật ký thao tác: mã ổn định lưu CSDL, chữ hiện trên trang Nhật ký thao tác, chi tiết. Không chứa mật khẩu, số điện thoại, email.</summary>
public sealed record CatalogAuditEntry(string Code, string Text, string Detail);

/// <summary>Kết quả ghi: thành công hoặc lỗi theo vị trí trong danh sách gửi lên. Lỗi ⇒ không lưu gì (nguyên khối).</summary>
public sealed record CatalogWriteResult<TProblem>(bool Succeeded, IReadOnlyList<Guid> Ids, IReadOnlyList<(int Position, TProblem Problem)> Problems)
    where TProblem : class;

/// <summary>Nơi lưu một danh mục (PostgreSQL, hoặc bộ nhớ ở chế độ mẫu). Ghi nguyên khối: mọi thay đổi + nhật ký trong một giao dịch.</summary>
public interface ICatalogStore<TState, in TChanges, TProblem>
    where TState : class
    where TChanges : class
    where TProblem : class
{
    /// <summary>Tên hiện trên giao diện (tên CSDL).</summary>
    string Name { get; }

    Task<TState> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Trả null = đã lưu; trả lỗi nghiệp vụ = không lưu gì (bản ghi đã đổi ở nơi khác, trùng, tham chiếu không còn…). Lỗi hạ tầng ném ngoại lệ — khi đó
    /// <b>không biết</b> đã lưu hay chưa (mất kết nối lúc commit), nơi gọi phải đọc lại trước lần ghi sau.
    /// </summary>
    Task<TProblem?> SaveAsync(TChanges changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken);
}

/// <summary>
/// Khung ghi một danh mục giữ trong bộ nhớ (cùng cách với danh mục camera): một thao tác một lúc → áp luật trên trạng thái bất biến → lưu phần khác biệt kèm nhật ký →
/// lưu xong mới công bố. Lỗi nghiệp vụ khi lưu ⇒ đọc lại rồi trả lỗi. Lỗi hạ tầng ⇒ ném ra, bộ nhớ giữ nguyên, lần ghi sau đọc lại trước.
/// Đọc trả ngay từ bộ nhớ.
/// </summary>
public abstract class CatalogService<TState, TChanges, TProblem>
    where TState : class
    where TChanges : class
    where TProblem : class
{
    private readonly ICatalogStore<TState, TChanges, TProblem> _store;
    private readonly string _permission;
    private readonly string _displayName;
    private readonly Action<string, CatalogAuditEntry>? _audited;
    private readonly Action<string, Exception>? _warning;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private TState _state;
    private int _loaded;
    private bool _needsReload;
    private long _version = 1;

    /// <param name="permission">Quyền bắt buộc cho mọi thao tác ghi.</param>
    /// <param name="displayName">Tên danh mục cho log ("danh mục luật cảnh báo").</param>
    /// <param name="audited">Gọi sau khi đã lưu (tên đăng nhập, dòng nhật ký) — để hiện lên trang Nhật ký thao tác.</param>
    /// <param name="warning">Lỗi không chặn (đọc lại sau xung đột không được) — nơi cài đặt ghi log.</param>
    protected CatalogService(
        ICatalogStore<TState, TChanges, TProblem> store,
        TState empty,
        string permission,
        string displayName,
        Action<string, CatalogAuditEntry>? audited,
        Action<string, Exception>? warning)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _state = empty ?? throw new ArgumentNullException(nameof(empty));
        _permission = permission;
        _displayName = displayName;
        _audited = audited;
        _warning = warning;
    }

    public string StoreName => _store.Name;

    /// <summary>Trạng thái đã công bố (bất biến).</summary>
    public TState State => Volatile.Read(ref _state);

    /// <summary>Tăng mỗi lần <see cref="State"/> đổi.</summary>
    public long Version => Interlocked.Read(ref _version);

    public bool IsLoaded => Volatile.Read(ref _loaded) == 1;

    protected abstract TProblem PermissionDenied { get; }

    protected abstract TProblem SourceUnavailable { get; }

    /// <summary>Đọc lại toàn bộ từ nơi lưu (chờ thao tác ghi đang chạy). Lỗi ném ra cho nơi gọi.</summary>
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

    /// <summary>Phần khác biệt cần lưu; null = không đổi gì.</summary>
    protected abstract TChanges? Diff(TState before, TState after);

    protected async Task<CatalogWriteResult<TProblem>> RunAsync(CatalogActor actor, Func<TState, Applied> apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(apply);
        // Fail-closed: kiểm lại quyền ở nơi ghi, không chỉ dựa vào giao diện
        if (!actor.Permissions.Has(_permission))
        {
            return Failure([(0, PermissionDenied)]);
        }

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsLoaded)
            {
                // Không ghi dựa trên danh mục rỗng (bỏ sót trùng tên, trùng đầu vào…)
                return Failure([(0, SourceUnavailable)]);
            }

            if (_needsReload)
            {
                await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
            }

            var before = State;
            var applied = apply(before);
            if (applied.Next is not { } next)
            {
                return Failure(applied.Problems);
            }

            if (Diff(before, next) is not { } changes)
            {
                return Success(applied.Ids);
            }

            TProblem? problem;
            try
            {
                problem = await _store.SaveAsync(changes, actor.Login, applied.Audit, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Mất kết nối / hết giờ lúc commit: không biết đã lưu hay chưa ⇒ đọc lại trước lần ghi sau
                _needsReload = true;
                throw;
            }

            if (problem is not null)
            {
                await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);
                return Failure([(0, problem)]);
            }

            Publish(next);
            foreach (var entry in applied.Audit)
            {
                _audited?.Invoke(actor.Login, entry);
            }

            return Success(applied.Ids);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    protected static Applied Failed(IReadOnlyList<(int Position, TProblem Problem)> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        return problems.Count > 0 ? new Applied(null, [], [], problems) : throw new ArgumentException("Thất bại phải có lỗi", nameof(problems));
    }

    protected static Applied Failed(TProblem problem) => Failed([(0, problem)]);

    private static CatalogWriteResult<TProblem> Success(IReadOnlyList<Guid> ids) => new(true, ids, []);

    private static CatalogWriteResult<TProblem> Failure(IReadOnlyList<(int Position, TProblem Problem)> problems) => new(false, [], problems);

    private async Task ReloadUnlockedAsync(CancellationToken cancellationToken)
    {
        // Đọc lại mà lỗi thì lần ghi sau đọc lại trước: có người báo dữ liệu đã đổi ở nơi khác
        _needsReload = true;
        var state = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        _needsReload = false;
        Publish(state);
        Volatile.Write(ref _loaded, 1);
    }

    private async Task ReloadAfterConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ReloadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Giữ bộ nhớ cũ; _needsReload còn bật nên lần ghi sau đọc lại trước
            _warning?.Invoke($"Đọc lại {_displayName} sau xung đột", ex);
        }
    }

    private void Publish(TState state)
    {
        Volatile.Write(ref _state, state);
        Interlocked.Increment(ref _version);
    }

    /// <summary>Kết quả áp luật trong bộ nhớ. <paramref name="Next"/> null = bị từ chối (xem <paramref name="Problems"/>).</summary>
    protected sealed record Applied(
        TState? Next,
        IReadOnlyList<Guid> Ids,
        IReadOnlyList<CatalogAuditEntry> Audit,
        IReadOnlyList<(int Position, TProblem Problem)> Problems);
}
