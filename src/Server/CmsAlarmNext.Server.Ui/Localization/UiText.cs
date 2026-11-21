using System.Collections.Concurrent;
using System.Globalization;
using System.Resources;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>
/// Chữ hiển thị của giao diện Server (VI / EN), đổi được lúc chạy — như <c>ServerTranslationSource</c> của VMS.Server.
/// WinForms không có binding chữ: mỗi form tự gọi lại <c>ApplyLocalization()</c> khi <see cref="CultureChanged"/> phát.
/// Chỉ đổi ngôn ngữ trên luồng giao diện. Sự kiện tĩnh giữ form sống → form phải huỷ đăng ký khi đóng.
/// </summary>
public static class UiText
{
    private static readonly ResourceManager Resources =
        new("CmsAlarmNext.Server.Ui.Resources.Strings", typeof(UiText).Assembly);

    // Khoá bị thiếu (hiện chính khoá ra màn hình để dễ thấy) — test dùng để bắt chữ chưa dịch
    private static readonly ConcurrentDictionary<string, byte> Missing = new(StringComparer.Ordinal);

    private static CultureInfo _culture = Vietnamese;

    public static CultureInfo Vietnamese => CultureInfo.GetCultureInfo("vi-VN");

    public static CultureInfo English => CultureInfo.GetCultureInfo("en-US");

    public static CultureInfo Culture => _culture;

    public static bool IsVietnamese => _culture.Name == Vietnamese.Name;

    /// <summary>Phát trên luồng gọi <see cref="SetCulture"/> (luồng giao diện).</summary>
    public static event EventHandler? CultureChanged;

    public static void SetCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (culture.Name == _culture.Name)
        {
            return;
        }

        _culture = culture;
        CultureChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Mã ngôn ngữ lưu trong tệp sở thích: "vi" / "en".</summary>
    public static string LanguageCode => IsVietnamese ? "vi" : "en";

    public static CultureInfo FromLanguageCode(string? code) =>
        string.Equals(code, "en", StringComparison.OrdinalIgnoreCase) ? English : Vietnamese;

    public static string Get(string key)
    {
        var value = Resources.GetString(key, _culture);
        if (value is null)
        {
            Missing.TryAdd(key, 0);
            return key;
        }

        return value;
    }

    /// <summary>Chữ theo một ngôn ngữ cố định (vd tiêu đề cột Excel phải nhận cả VI lẫn EN, bất kể ngôn ngữ đang chọn).</summary>
    public static string GetFor(string key, CultureInfo culture) =>
        Resources.GetString(key, culture) ?? throw new InvalidOperationException($"Thiếu khoá chữ {key}");

    public static string Format(string key, params object?[] args) =>
        string.Format(_culture, Get(key), args);

    internal static IReadOnlyCollection<string> MissingKeys => Missing.Keys.ToArray();

    internal static void ResetMissingKeys() => Missing.Clear();

    /// <summary>Mọi khoá có trong tệp chữ gốc (tiếng Việt) — dùng cho test.</summary>
    internal static IReadOnlySet<string> AllKeys()
    {
        var set = Resources.GetResourceSet(Vietnamese, createIfNotExists: true, tryParents: true)
            ?? throw new InvalidOperationException("Không đọc được tệp chữ gốc Strings.resx");
        return set.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).ToHashSet(StringComparer.Ordinal);
    }
}
