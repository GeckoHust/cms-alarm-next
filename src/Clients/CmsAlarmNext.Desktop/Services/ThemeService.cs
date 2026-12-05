using System.Windows;
using System.Windows.Media;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>
/// Áp bộ nền bằng cách ghi đè các brush nền <b>đặc</b> của theme Dark WPF-UI ở cấp trên cùng <c>Application.Resources</c>
/// (khoá cấp trên cùng thắng khoá trong <c>MergedDictionaries</c>). Các mặt nền khác của WPF-UI là lớp trắng trong suốt
/// (<c>CardBackgroundFillColorDefaultBrush</c> #0DFFFFFF…) nên tự ăn theo nền mới. Chữ, màu nhấn, màu trạng thái giữ nguyên.
/// Control dùng <c>DynamicResource</c> đổi ngay; chỗ tham chiếu bằng <c>StaticResource</c> chỉ đổi ở cửa sổ tạo sau —
/// vì vậy App áp bộ nền trước khi tạo cửa sổ chính.
/// </summary>
public sealed class ThemeService(ILogger<ThemeService> logger) : IThemeService
{
    // Khoá theo WPF-UI 4.3.0 (Resources/Theme/Dark.xaml). Nâng WPF-UI thì đối chiếu lại danh sách này.
    private static readonly string[] PrimaryBrushes =
    [
        "ApplicationBackgroundBrush", "WindowBackground", "SolidBackgroundFillColorBaseBrush",
        "ContentDialogBackground", "MessageBoxBackground", "LoadingScreenBackground",
    ];

    private static readonly string[] PrimaryColors = ["ApplicationBackgroundColor", "SolidBackgroundFillColorBase"];

    private static readonly string[] SecondaryBrushes =
    [
        "SolidBackgroundFillColorTertiaryBrush", "SolidBackgroundFillColorQuarternaryBrush", "ComboBoxDropDownBackground",
        "ContextMenuBackground", "FlyoutBackground", "ToolTipBackground", "SnackBarBackground",
        "LayerOnMicaBaseAltFillColorTertiaryBrush", "TabViewItemHeaderBackgroundSelected", "ScrollBarTrackFillPointerOver",
    ];

    private static readonly string[] SecondaryColors =
    [
        "SolidBackgroundFillColorTertiary", "SolidBackgroundFillColorQuarternary", "AcrylicBackgroundFillColorDefault",
        "LayerOnMicaBaseAltFillColorTertiary",
    ];

    public BackgroundTheme Current { get; private set; } = BackgroundThemes.Default;

    /// <summary>
    /// <c>FluentWindow</c> (WPF-UI 4.3.0) gán cứng <c>Background</c> khi tạo handle — <c>OnSourceInitialized</c> →
    /// <c>WindowBackdrop.RestoreContentBackground</c> chỉ đọc <c>window.Resources</c>, không thấy thì dùng #202020 — đè mất
    /// <c>DynamicResource</c> trong XAML. Mọi cửa sổ của app gọi hàm này sau <c>base.OnSourceInitialized</c> để nền đi theo bộ nền đang chọn.
    /// </summary>
    public static void UseThemeBackground(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ApplicationBackgroundBrush");
    }

    public void Apply(BackgroundTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var resources = Application.Current.Resources;

        Set(resources, Parse(theme.Primary), PrimaryBrushes, PrimaryColors);
        Set(resources, Parse(theme.Secondary), SecondaryBrushes, SecondaryColors);
        Set(resources, Parse(theme.Sidebar), ["SolidBackgroundFillColorSecondaryBrush"], ["SolidBackgroundFillColorSecondary"]);
        Set(resources, Parse(theme.Deepest), ["SolidBackgroundFillColorBaseAltBrush"], ["SolidBackgroundFillColorBaseAlt"]);
        Set(resources, Parse(theme.Border), ["CardStrokeColorDefaultSolidBrush"], ["CardStrokeColorDefaultSolid"]);

        Current = theme;
        logger.LogInformation("Áp bộ nền {Theme}", theme.Key);
    }

    private static void Set(ResourceDictionary resources, Color color, string[] brushKeys, string[] colorKeys)
    {
        // Luôn tạo brush mới: brush của theme có thể đã Freeze, và thay đối tượng thì DynamicResource mới nhận ra để vẽ lại.
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        foreach (var key in brushKeys)
        {
            resources[key] = brush;
        }

        foreach (var key in colorKeys)
        {
            resources[key] = color;
        }
    }

    // Danh mục cố định, đã có test kiểm định dạng #RRGGBB ⇒ không cần bắt lỗi ở đây.
    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
