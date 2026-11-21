using System.Text.Json;

namespace CmsAlarmNext.Server.Ui.Preferences;

/// <summary>
/// Sở thích giao diện theo người dùng Windows (không phải cấu hình máy / nghiệp vụ).
/// <paramref name="Devices"/>: lựa chọn của trang Thiết bị; null = chưa có / giữ nguyên khi ghi (xem <see cref="IUiPreferencesStore.Save"/>).
/// </summary>
public sealed record UiPreferences(string Language, DevicesPagePreferences? Devices = null)
{
    public static UiPreferences Default { get; } = new("vi");
}

/// <summary>
/// Lựa chọn của người dùng trên trang Thiết bị (GD-02b): hiện / ẩn từng cột, cột + chiều sắp xếp, ẩn / hiện khung kênh.
/// <paramref name="Columns"/> lưu theo từng cột (tên → hiện): cột thêm ở bản sau (vd Số DI / Số DO) chưa có trong tệp thì lấy mặc định,
/// không bị ẩn chỉ vì tệp cũ không nhắc tới. Trang tự bỏ qua tên cột lạ.
/// </summary>
public sealed record DevicesPagePreferences(
    IReadOnlyDictionary<string, bool>? Columns = null,
    string? SortColumn = null,
    bool SortAscending = true,
    bool ChannelsPanelCollapsed = false);

public interface IUiPreferencesStore
{
    /// <summary>Đọc sở thích; tệp chưa có hoặc hỏng → <see cref="UiPreferences.Default"/>.</summary>
    UiPreferences Load();

    /// <summary>
    /// Ghi sở thích; lỗi ghi đĩa ném ra để nơi gọi báo lại. Phần trang null (vd <see cref="UiPreferences.Devices"/>) = giữ phần đang lưu —
    /// cửa sổ chính chỉ ghi ngôn ngữ không xoá lựa chọn của trang.
    /// </summary>
    void Save(UiPreferences preferences);
}

/// <summary>
/// Lưu sở thích vào tệp JSON. Mặc định <c>%LocalAppData%\CMSAlarmNext\server-ui.json</c> — theo người dùng, không dùng
/// <c>%ProgramData%</c> (dữ liệu máy) để bản mẫu / dev không chạm thư mục dùng chung của máy.
/// </summary>
public sealed class JsonUiPreferencesStore(string filePath) : IUiPreferencesStore
{
    // Bỏ phần trang chưa có (null) khi ghi — tệp gọn, giống bản trước GD-02b khi chưa chọn gì
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string DefaultFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMSAlarmNext", "server-ui.json");

    public string FilePath { get; } = filePath;

    public UiPreferences Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return UiPreferences.Default;
            }

            var loaded = JsonSerializer.Deserialize<UiPreferences>(File.ReadAllText(FilePath), JsonOptions);
            return loaded is null || string.IsNullOrWhiteSpace(loaded.Language) ? UiPreferences.Default : loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Sở thích hỏng / không đọc được không được chặn mở giao diện → dùng mặc định
            return UiPreferences.Default;
        }
    }

    public void Save(UiPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (preferences.Devices is null)
        {
            preferences = preferences with { Devices = Load().Devices };
        }

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Ghi tệp tạm rồi thay — tắt máy giữa chừng không để lại tệp dở
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(preferences, JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}
