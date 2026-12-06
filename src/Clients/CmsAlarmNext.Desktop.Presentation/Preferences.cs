using System.Text.Json;
using System.Text.Json.Serialization;
using CmsAlarmNext.Desktop.Presentation.Appearance;

namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>Tuỳ chọn riêng của máy trạm (không phải dữ liệu nghiệp vụ). Không chứa mật khẩu / token.</summary>
public sealed record ClientPreferences
{
    public static readonly ClientPreferences Default = new();

    /// <summary>Mã ngôn ngữ <c>vi</c> / <c>en</c>.</summary>
    public string Language { get; init; } = Languages.Vietnamese;

    /// <summary>Địa chỉ Server người dùng đã nhập; null = dùng mặc định trong cấu hình.</summary>
    public string? ServerAddress { get; init; }

    /// <summary>Khoá bộ nền (<see cref="BackgroundThemes"/>); tệp cũ chưa có trường này ⇒ Navy.</summary>
    public string BackgroundTheme { get; init; } = BackgroundThemes.Default.Key;

    /// <summary>Tab Bản đồ: tự chuyển tới bản đồ có báo động mới (TB-10).</summary>
    public bool MapAutoJump { get; init; } = true;

    /// <summary>Tab Bản đồ: hiện nhãn tên.</summary>
    public bool MapShowLabels { get; init; } = true;

    /// <summary>Bản đồ người dùng mở gần nhất; null = bản đồ đầu tiên trên cây.</summary>
    public Guid? LastMapId { get; init; }
}

/// <summary>Đọc / ghi tuỳ chọn máy trạm. Lỗi ghi không làm hỏng app (chỉ báo qua callback).</summary>
public interface IPreferences
{
    ClientPreferences Current { get; }

    void Update(Func<ClientPreferences, ClientPreferences> change);
}

/// <summary>
/// Tuỳ chọn lưu tệp JSON (mặc định <c>%LocalAppData%\CMSAlarmNext\desktop.json</c>). Ghi tệp tạm rồi thay → mất điện giữa chừng không để tệp dở.
/// Tệp hỏng / không đọc được → dùng mặc định, báo qua <paramref name="onError"/>; không ném ra ngoài.
/// Giá trị lạ (ngôn ngữ, bộ nền) → giá trị mặc định của trường đó, báo qua <paramref name="onError"/> (không kèm exception).
/// </summary>
public sealed class JsonPreferencesStore : IPreferences
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;
    private readonly Action<string, Exception?>? _onError;
    private readonly Lock _lock = new();

    public JsonPreferencesStore(string path, Action<string, Exception?>? onError = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _onError = onError;
        Current = Load();
    }

    public ClientPreferences Current { get; private set; }

    public void Update(Func<ClientPreferences, ClientPreferences> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            var next = change(Current);
            if (next == Current)
            {
                return;
            }

            Current = next;
            Save(next);
        }
    }

    private ClientPreferences Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return ClientPreferences.Default;
            }

            var loaded = JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(_path), Json);
            return Normalize(loaded ?? ClientPreferences.Default);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _onError?.Invoke($"Không đọc được tuỳ chọn máy trạm {_path} — dùng mặc định", ex);
            return ClientPreferences.Default;
        }
    }

    private void Save(ClientPreferences preferences)
    {
        var temp = _path + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(temp, JsonSerializer.Serialize(preferences, Json));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _onError?.Invoke($"Không ghi được tuỳ chọn máy trạm {_path}", ex);
        }
    }

    private ClientPreferences Normalize(ClientPreferences value)
    {
        if (value.Language is not Languages.Vietnamese and not Languages.English)
        {
            _onError?.Invoke($"Ngôn ngữ '{value.Language}' trong {_path} không hỗ trợ — dùng tiếng Việt", null);
            value = value with { Language = Languages.Vietnamese };
        }

        var theme = BackgroundThemes.Find(value.BackgroundTheme);
        if (theme is null)
        {
            _onError?.Invoke($"Bộ nền '{value.BackgroundTheme}' trong {_path} không có — dùng {BackgroundThemes.Default.Key}", null);
            theme = BackgroundThemes.Default;
        }

        // Đưa về đúng khoá chuẩn (vd "NAVY" → "navy") để so sánh / ghi lại nhất quán.
        return value.BackgroundTheme == theme.Key ? value : value with { BackgroundTheme = theme.Key };
    }
}
