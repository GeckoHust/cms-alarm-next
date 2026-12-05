namespace CmsAlarmNext.Desktop.Presentation.Appearance;

/// <summary>
/// Một bộ màu nền tối (mã màu <c>#RRGGBB</c>). Chỉ đổi các mặt nền đặc; chữ, màu nhấn và màu trạng thái
/// (Bình thường / Báo động / Sự cố / Tắt) giữ nguyên để đọc rõ trên mọi bộ nền.
/// </summary>
/// <param name="Key">Khoá lưu trong tuỳ chọn máy trạm (<c>navy</c>, <c>charcoal</c>…).</param>
/// <param name="NameKey">Khoá resx của tên hiển thị.</param>
/// <param name="Primary">Nền chính: cửa sổ, hộp thoại.</param>
/// <param name="Secondary">Nền phụ: danh sách thả xuống, menu, tooltip, tab đang chọn.</param>
/// <param name="Sidebar">Nền thanh bên (tối hơn nền chính).</param>
/// <param name="Deepest">Nền tối nhất.</param>
/// <param name="Border">Viền đặc của thẻ.</param>
public sealed record BackgroundTheme(
    string Key,
    string NameKey,
    string Primary,
    string Secondary,
    string Sidebar,
    string Deepest,
    string Border);

/// <summary>Danh mục bộ nền cố định — cùng mã màu với VMS Pro Client để các sản phẩm SilverSea trông thống nhất. Navy là mặc định.</summary>
public static class BackgroundThemes
{
    public static BackgroundTheme Navy { get; } =
        new("navy", "Theme_Navy", Primary: "#1A1A2E", Secondary: "#16213E", Sidebar: "#12122B", Deepest: "#0D0D1A", Border: "#2A2A4A");

    public static BackgroundTheme Charcoal { get; } =
        new("charcoal", "Theme_Charcoal", Primary: "#1C1C1C", Secondary: "#242424", Sidebar: "#161616", Deepest: "#0E0E0E", Border: "#3A3A3A");

    public static BackgroundTheme Amoled { get; } =
        new("amoled", "Theme_Amoled", Primary: "#000000", Secondary: "#0A0A0A", Sidebar: "#050505", Deepest: "#000000", Border: "#222222");

    public static BackgroundTheme Slate { get; } =
        new("slate", "Theme_Slate", Primary: "#1B2130", Secondary: "#222A3A", Sidebar: "#151C28", Deepest: "#0E1420", Border: "#3A4258");

    public static BackgroundTheme Plum { get; } =
        new("plum", "Theme_Plum", Primary: "#1C1424", Secondary: "#261C36", Sidebar: "#14101C", Deepest: "#0E0A16", Border: "#3A2A54");

    /// <summary>Thứ tự hiển thị trong hộp Cài đặt; mặc định đứng đầu.</summary>
    public static IReadOnlyList<BackgroundTheme> All { get; } = [Navy, Charcoal, Amoled, Slate, Plum];

    public static BackgroundTheme Default => Navy;

    /// <summary>Tìm theo khoá (không phân biệt hoa / thường); khoá rỗng hoặc lạ ⇒ null.</summary>
    public static BackgroundTheme? Find(string? key) =>
        All.FirstOrDefault(theme => string.Equals(theme.Key, key, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Áp bộ nền cho giao diện (cài đặt ở Desktop bằng tài nguyên WPF). Gọi trên luồng UI.</summary>
public interface IThemeService
{
    /// <summary>Bộ nền đang áp.</summary>
    BackgroundTheme Current { get; }

    /// <summary>Áp ngay cho mọi cửa sổ đang mở và cửa sổ mở sau.</summary>
    void Apply(BackgroundTheme theme);
}
