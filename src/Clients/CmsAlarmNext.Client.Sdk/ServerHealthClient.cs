namespace CmsAlarmNext.Client.Sdk;

/// <summary>Kiểm tra Server còn sống. Địa chỉ Server truyền theo từng lần gọi (người dùng đổi được ở màn Đăng nhập).</summary>
public sealed class ServerHealthClient(HttpClient httpClient)
{
    /// <summary>
    /// True khi Server trả 2xx cho <c>health/live</c>. Lỗi mạng / hết thời gian trả false (Server không liên lạc được),
    /// còn huỷ do người gọi thì ném <see cref="OperationCanceledException"/>.
    /// </summary>
    public async Task<bool> IsLiveAsync(Uri serverAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serverAddress);
        try
        {
            using var response = await httpClient.GetAsync(new Uri(serverAddress, "health/live"), cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Hết thời gian chờ của HttpClient, không phải người gọi huỷ.
            return false;
        }
    }
}
