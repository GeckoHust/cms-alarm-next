using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>Một địa điểm tìm được (tên đầy đủ do dịch vụ trả).</summary>
public sealed record GeoPlace(double Latitude, double Longitude, string Name);

/// <summary>Tìm địa điểm theo tên (ô tìm của bản đồ GIS khi không có mục khớp — VMC-2, như VMSPro).</summary>
public interface IPlaceSearch
{
    /// <returns>Địa điểm khớp nhất; null = không thấy.</returns>
    /// <exception cref="HttpRequestException">Không tới được dịch vụ / trả lỗi.</exception>
    /// <exception cref="TimeoutException">Hết giờ.</exception>
    Task<GeoPlace?> SearchAsync(string text, CancellationToken cancellationToken);
}

/// <summary>
/// Tìm địa điểm qua OpenStreetMap Nominatim (chủ dự án chấp nhận gửi chữ tìm ra Internet — kế hoạch VMC, C2). Theo chính sách Nominatim:
/// tối đa 1 yêu cầu / giây (các lần tìm xếp hàng), User-Agent riêng của sản phẩm (không thông tin người dùng / máy), hết giờ <see cref="Timeout"/>.
/// </summary>
public sealed class NominatimPlaceSearch : IPlaceSearch
{
    public const string Endpoint = "https://nominatim.openstreetmap.org/search";

    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly string _userAgent;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long? _lastAt;

    /// <param name="productVersion">Phiên bản sản phẩm ghi trong User-Agent.</param>
    public NominatimPlaceSearch(HttpClient http, TimeProvider time, string productVersion)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(time);
        _http = http;
        _time = time;
        _userAgent = "CMSAlarmNext/" + (string.IsNullOrWhiteSpace(productVersion) ? "1.0" : productVersion.Trim()) + " (WPF Desktop)";
    }

    /// <summary>Địa chỉ một lần tìm (một kết quả, ưu tiên tên tiếng Việt).</summary>
    public static Uri BuildUri(string text) =>
        new($"{Endpoint}?q={Uri.EscapeDataString(text)}&format=json&limit=1&accept-language=vi", UriKind.Absolute);

    public async Task<GeoPlace?> SearchAsync(string text, CancellationToken cancellationToken)
    {
        var query = text?.Trim() ?? string.Empty;
        if (query.Length == 0)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_lastAt is { } last && _time.GetElapsedTime(last) is var elapsed && elapsed < MinInterval)
            {
                await Task.Delay(MinInterval - elapsed, _time, cancellationToken).ConfigureAwait(false);
            }

            _lastAt = _time.GetTimestamp();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(query));
            request.Headers.UserAgent.ParseAdd(_userAgent);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                using var json = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
                return Parse(json.RootElement);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"Nominatim không trả lời sau {Timeout.TotalSeconds:0} giây");
            }
            catch (JsonException ex)
            {
                throw new HttpRequestException("Nominatim trả dữ liệu không đọc được", ex);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Kết quả đầu tiên có toạ độ hợp lệ; mảng rỗng / sai dạng ⇒ null.</summary>
    internal static GeoPlace? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in root.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && Number(item, "lat") is { } latitude && Math.Abs(latitude) <= 90
                && Number(item, "lon") is { } longitude && Math.Abs(longitude) <= 180)
            {
                var name = item.TryGetProperty("display_name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? string.Empty : string.Empty;
                return new GeoPlace(latitude, longitude, name);
            }
        }

        return null;
    }

    // Nominatim trả số dạng chuỗi ("21.0285")
    private static double? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : null;
}
