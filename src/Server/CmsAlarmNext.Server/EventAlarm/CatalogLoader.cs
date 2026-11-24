using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>
/// Nạp một danh mục ở nền tới khi được: lỗi (chưa cập nhật lược đồ, mất kết nối) ⇒ báo khi lỗi đổi, thử lại giãn dần 5 s → 60 s có lệch ngẫu nhiên. Gọi
/// <see cref="Start"/> lại sau khi nạp xong = nạp lại.
/// </summary>
internal sealed class CatalogLoader(string context, Func<CancellationToken, Task> load, IUiErrorReporter errors, TimeProvider time) : IAsyncDisposable
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxRetry = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _stopping = new();
    private Task _loop = Task.CompletedTask;

    /// <summary>Không làm gì khi đang nạp dở. Đã dừng thì vòng nạp mới thoát ngay (token đã huỷ).</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_loop.IsCompleted)
            {
                _loop = Task.Run(() => RunAsync(_stopping.Token));
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Huỷ trước khi lấy vòng nạp để chờ. Không Dispose _stopping: Start đến muộn còn dùng token
        await _stopping.CancelAsync().ConfigureAwait(false);
        Task loop;
        lock (_gate)
        {
            loop = _loop;
        }

        await loop.ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var delay = FirstRetry;
        string? lastError = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await load(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Chỉ báo khi lỗi đổi — không ghi cùng một lỗi mỗi lần thử lại
                if (ex.Message != lastError)
                {
                    lastError = ex.Message;
                    errors.Report($"{context} (sẽ thử lại)", ex);
                }
            }

            try
            {
                await Task.Delay(delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1000)), time, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxRetry.TotalSeconds));
        }
    }
}
