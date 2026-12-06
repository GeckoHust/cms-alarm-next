using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>Cách vẽ một trạng thái. Không chỉ dựa vào màu: nét đứt, dấu, gạch chéo, rỗng ruột.</summary>
/// <param name="Fill">Màu đĩa biểu tượng và đường hàng rào.</param>
/// <param name="Dashed">Viền / đường nét đứt (mất kết nối, không còn).</param>
/// <param name="Mark">Dấu cạnh biểu tượng; trống = không có.</param>
/// <param name="Slash">Gạch chéo (đã tắt).</param>
/// <param name="Hollow">Rỗng ruột (đầu ra đang tắt, bản đồ con trống).</param>
/// <param name="Blink">Nháy hai pha.</param>
public sealed record StateStyle(Color Fill, bool Dashed, string Mark, bool Slash, bool Hollow, bool Blink);

public static class MapStyle
{
    public static readonly Color Outline = Color.FromArgb(170, 0, 0, 0);
    public static readonly Color Selection = Color.FromArgb(0xFA, 0xCC, 0x15);
    public static readonly Color LabelBackground = Color.FromArgb(190, 12, 18, 35);
    public static readonly Color LabelText = Color.White;
    public static readonly Color Glyph = Color.White;
    public static readonly Color MarkBackground = Color.FromArgb(0x1F, 0x29, 0x37);
    public static readonly Color EmptyBackground = Color.FromArgb(0x37, 0x41, 0x4B);

    private static readonly Color Green = Color.FromArgb(0x22, 0xC5, 0x5E);
    private static readonly Color Red = Color.FromArgb(0xEF, 0x44, 0x44);
    private static readonly Color Gray = Color.FromArgb(0x9C, 0xA3, 0xAF);
    private static readonly Color DarkGray = Color.FromArgb(0x6B, 0x72, 0x80);
    private static readonly Color Slate = Color.FromArgb(0x47, 0x6A, 0x8E);
    private static readonly Color Orange = Color.FromArgb(0xF9, 0x73, 0x16);

    public static StateStyle Of(SceneState state) => state switch
    {
        SceneState.Normal => new StateStyle(Green, false, string.Empty, false, false, false),
        SceneState.Active => new StateStyle(Red, false, "!", false, false, false),
        SceneState.Alarm => new StateStyle(Red, false, "!", false, false, true),
        SceneState.Disconnected => new StateStyle(Gray, true, string.Empty, false, false, false),
        SceneState.Disabled => new StateStyle(DarkGray, false, string.Empty, true, false, false),
        SceneState.Bypassed => new StateStyle(DarkGray, false, "‖", false, false, false),
        SceneState.On => new StateStyle(Orange, false, string.Empty, false, false, false),
        SceneState.Off => new StateStyle(Gray, false, string.Empty, false, true, false),
        SceneState.Empty => new StateStyle(Slate, false, string.Empty, false, true, false),
        SceneState.Deleted => new StateStyle(DarkGray, true, "×", false, false, false),
        _ => new StateStyle(Slate, false, "?", false, false, false),
    };

    /// <summary>Chữ và màu nền huy hiệu ARM (như thẻ site: ARM xanh, DISARM xám); null = không vẽ.</summary>
    public static (string Text, Color Back)? Arm(SceneArm arm) => arm switch
    {
        SceneArm.Armed => ("A", Green),
        SceneArm.Disarmed => ("D", DarkGray),
        SceneArm.Unknown => ("?", Slate),
        _ => null,
    };

    /// <summary>Màu theo pha nháy: pha tắt rất mờ nhưng viền tối vẫn cho thấy vị trí.</summary>
    public static Color Phase(StateStyle style, bool blinkOn)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style.Blink && !blinkOn ? Color.FromArgb(60, style.Fill) : style.Fill;
    }
}
