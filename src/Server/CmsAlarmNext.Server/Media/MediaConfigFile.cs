using System.Text;
using System.Text.Json;

namespace CmsAlarmNext.Server.Media;

/// <param name="RtspPort">Cổng RTSP của VMS Core; 0 = tự chọn.</param>
/// <param name="Error">Tệp có nhưng hỏng — không dùng giá trị mặc định thay (máy trạm đang trỏ vào cổng đã cấu hình).</param>
internal sealed record MediaConfig(int RtspPort, string? Error = null);

/// <summary>
/// Cấu hình máy của vai trò Media (<c>mediaconfig.json</c> cạnh <c>dbconfig.json</c>). Cổng là cấu hình của máy, không phải nghiệp vụ, nên nằm ở tệp.
/// </summary>
internal static class MediaConfigFile
{
    public const string FileName = "mediaconfig.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static MediaConfig Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!File.Exists(path))
        {
            return new MediaConfig(0);
        }

        try
        {
            var document = JsonSerializer.Deserialize<Document>(File.ReadAllText(path, Encoding.UTF8), Json);
            return document is null || document.RtspPort is < 0 or > 65_535
                ? new MediaConfig(0, $"Tệp {path}: cổng RTSP không hợp lệ")
                : new MediaConfig(document.RtspPort);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new MediaConfig(0, $"Tệp {path} không đọc được: {ex.Message}");
        }
    }

    /// <summary>Ghi tệp tạm cùng thư mục rồi thay — lỗi giữa chừng không làm hỏng tệp cũ.</summary>
    /// <exception cref="IOException">Không ghi được.</exception>
    /// <exception cref="UnauthorizedAccessException">Không có quyền ghi.</exception>
    public static void Save(string path, int rtspPort)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegative(rtspPort);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rtspPort, 65_535);
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Document { RtspPort = rtspPort }, Json), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, full, overwrite: true);
    }

    internal sealed class Document
    {
        public int RtspPort { get; set; }
    }
}
