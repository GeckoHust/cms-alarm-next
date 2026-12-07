using System.Text.Json;
using System.Text.Json.Serialization;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;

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

    /// <summary>Bản đồ GIS: nền sáng (<c>vms-bright</c>) thay nền tối mặc định (GIS-05b).</summary>
    public bool MapBrightTiles { get; init; }

    /// <summary>Địa chỉ Map Server riêng của máy này; null = địa chỉ Server trả (GIS-05b).</summary>
    public string? MapServerUrl { get; init; }

    /// <summary>
    /// Nền GIS máy này chọn cho từng bản đồ (VMC-2, khoá <c>MapBasemaps</c>); bản đồ không có ở đây ⇒ nền của bản đồ (Server). Client chưa ghi được bản đồ nên
    /// lựa chọn trên ô "Nền bản đồ" lưu theo máy.
    /// </summary>
    public IReadOnlyDictionary<Guid, string>? MapBasemaps { get; init; }

    /// <summary>Mặt bằng: kéo giãn ảnh đầy khung (VMC-1); mặc định vừa khung giữ tỉ lệ.</summary>
    public bool MapFloorStretch { get; init; }

    /// <summary>Vị trí / cỡ cửa sổ Tổng quan lần đóng trước (TQ-01); null = giữa cửa sổ chính.</summary>
    public WindowBounds? DashboardWindow { get; init; }
}

/// <summary>Đọc / ghi tuỳ chọn máy trạm. Lỗi ghi không làm hỏng app (chỉ báo qua callback).</summary>
public interface IPreferences
{
    /// <summary>Tuỳ chọn vừa đổi (sau <see cref="Update"/> có thay đổi).</summary>
    event EventHandler? Changed;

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

    public event EventHandler? Changed;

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

        Changed?.Invoke(this, EventArgs.Empty);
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

        if (value.MapServerUrl is { } url && MapServerAddress.Normalize(url) is var normal && normal != url)
        {
            if (normal is null)
            {
                _onError?.Invoke($"Địa chỉ Map Server '{url}' trong {_path} không hợp lệ — dùng địa chỉ Server trả", null);
            }

            value = value with { MapServerUrl = normal };
        }

        // Đưa về đúng khoá chuẩn (vd "NAVY" → "navy") để so sánh / ghi lại nhất quán.
        return value.BackgroundTheme == theme.Key ? value : value with { BackgroundTheme = theme.Key };
    }
}
