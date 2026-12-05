using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Desktop.Presentation;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>Bọc <see cref="ServerHealthClient"/> của Client.Sdk; hỏi đúng địa chỉ Server đang dùng (đổi được ở màn Đăng nhập).</summary>
public sealed class ServerHealthProbe(ServerHealthClient client, ServerEndpoint endpoint) : IServerHealthProbe
{
    public Task<bool> IsLiveAsync(CancellationToken cancellationToken) => client.IsLiveAsync(endpoint.Address, cancellationToken);
}

/// <summary>Chế độ dữ liệu giả: không có Server để hỏi — luôn báo "đã kết nối" (banner DỮ LIỆU GIẢ luôn hiện để không nhầm).</summary>
public sealed class FakeServerHealthProbe : IServerHealthProbe
{
    public Task<bool> IsLiveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(true);
    }
}
