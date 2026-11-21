using System.Text.Json;

namespace CmsAlarmNext.Server.Ui.Preferences;

/// <summary>Sở thích giao diện theo người dùng Windows (không phải cấu hình máy / nghiệp vụ).</summary>
public sealed record UiPreferences(string Language)
{
    public static UiPreferences Default { get; } = new("vi");
}

public interface IUiPreferencesStore
{
    /// <summary>Đọc sở thích; tệp chưa có hoặc hỏng → <see cref="UiPreferences.Default"/>.</summary>
    UiPreferences Load();

    /// <summary>Ghi sở thích; lỗi ghi đĩa ném ra để nơi gọi báo lại.</summary>
    void Save(UiPreferences preferences);
}

/// <summary>
/// Lưu sở thích vào tệp JSON. Mặc định <c>%LocalAppData%\CMSAlarmNext\server-ui.json</c> — theo người dùng, không dùng
/// <c>%ProgramData%</c> (dữ liệu máy) để bản mẫu / dev không chạm thư mục dùng chung của máy.
/// </summary>
public sealed class JsonUiPreferencesStore(string filePath) : IUiPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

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
