using System.Net.Http;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;

namespace CmsAlarmNext.Desktop.Maps;

/// <summary>Nút "Thử" của hộp "Bản đồ Offline" (VMC-2): tải ô 0/0/0 của Map Server (kiểu sáng), hết giờ <see cref="Timeout"/>. Không ném lỗi mạng ra ngoài.</summary>
internal sealed class MapServerProbe(HttpClient http) : IMapServerProbe
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<string?> ProbeAsync(string baseUrl, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await http.GetAsync(VmsTileProvider.TileUrl(baseUrl.TrimEnd('/'), GeoTileStyle.Bright, 0, 0, 0),
                HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return $"timeout {Timeout.TotalSeconds:0} s";
        }
        catch (HttpRequestException ex)
        {
            return ex.Message;
        }
    }
}
