using ReaLTaiizor.Colors;
using ReaLTaiizor.Forms;
using ReaLTaiizor.Manager;
using ReaLTaiizor.Util;

namespace CmsAlarmNext.Server.Ui.Theme;

/// <summary>
/// Màu và chữ của giao diện Server — cùng bảng màu tối của VMS.Server (BlueGrey + LightBlue200).
/// Màu trạng thái dùng thống nhất mọi trang: xanh bình thường, đỏ báo động, vàng sự cố, xám tắt / bỏ qua.
/// </summary>
internal static class NativeMethods
{
    internal const int DwmwaUseImmersiveDarkMode = 20;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}

internal static class UiTheme
{
    public static readonly Color PageBackground = Color.FromArgb(50, 50, 50);
    public static readonly Color CardBackground = Color.FromArgb(62, 62, 62);
    public static readonly Color InputBackground = Color.FromArgb(72, 72, 72);
    public static readonly Color HeaderBackground = Color.FromArgb(38, 50, 56);   // BlueGrey900
    public static readonly Color ChipBackground = Color.FromArgb(55, 71, 79);     // BlueGrey800
    public static readonly Color GridLine = Color.FromArgb(80, 80, 80);
    public static readonly Color Selection = Color.FromArgb(55, 71, 79);

    public static readonly Color TextPrimary = Color.FromArgb(236, 239, 241);
    public static readonly Color TextSecondary = Color.FromArgb(176, 190, 197);
    public static readonly Color Accent = Color.FromArgb(129, 212, 250);          // LightBlue200

    public static readonly Color StatusOk = Color.FromArgb(102, 187, 106);
    public static readonly Color StatusAlarm = Color.FromArgb(239, 83, 80);
    public static readonly Color StatusTrouble = Color.FromArgb(255, 167, 38);
    public static readonly Color StatusOff = Color.FromArgb(120, 144, 156);

    // Màu số trên ô số (GD-05k, như VMS Pro): tươi hơn màu trạng thái để số nổi bật; chỉ ô số dùng, màu trạng thái các trang khác giữ nguyên
    public static readonly Color MetricOk = Color.FromArgb(74, 222, 128);
    public static readonly Color MetricInfo = Color.FromArgb(34, 211, 238);
    public static readonly Color MetricAlarm = Color.FromArgb(248, 113, 113);
    public static readonly Color MetricTrouble = Color.FromArgb(251, 191, 36);

    public static readonly Color DemoBadgeBackground = StatusTrouble;
    public static readonly Color DemoBadgeText = Color.FromArgb(62, 39, 35);

    public static readonly Font BodyFont = new("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font TitleFont = new("Segoe UI Semibold", 10.5F, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font PageTitleFont = new("Segoe UI Semibold", 14F, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font NumberFont = new("Segoe UI Semibold", 13F, FontStyle.Regular, GraphicsUnit.Point);

    private static bool _skinConfigured;

    /// <summary>Đặt theme tối cho form ReaLTaiizor (một lần cho cả ứng dụng, sau đó chỉ thêm form).</summary>
    public static void ApplySkin(MaterialForm form)
    {
        var manager = MaterialSkinManager.Instance;
        manager.AddFormToManage(form);
        if (_skinConfigured)
        {
            return;
        }

        manager.Theme = MaterialSkinManager.Themes.DARK;
        manager.ColorScheme = new MaterialColorScheme(
            MaterialPrimary.BlueGrey800,
            MaterialPrimary.BlueGrey900,
            MaterialPrimary.BlueGrey500,
            MaterialAccent.LightBlue200,
            MaterialTextShade.WHITE);
        _skinConfigured = true;
    }

    /// <summary>Gỡ form khỏi bộ quản lý skin (singleton giữ tham chiếu form → phải gỡ khi đóng).</summary>
    public static void RemoveSkin(MaterialForm form) => MaterialSkinManager.Instance.RemoveFormToManage(form);

    public static Color ForHealth(Data.HealthState state) => state switch
    {
        Data.HealthState.Ok => StatusOk,
        Data.HealthState.Warning => StatusTrouble,
        Data.HealthState.Error => StatusAlarm,
        Data.HealthState.Off => StatusOff,
        _ => TextSecondary,
    };

    /// <summary>Kiểu nút phẳng trên nền tối (nút WinForms mặc định nền trắng).</summary>
    public static void StyleButton(Button button, Color? back = null)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = Color.FromArgb(96, 125, 139);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(69, 90, 100);
        button.BackColor = back ?? ChipBackground;
        button.ForeColor = TextPrimary;
        button.UseVisualStyleBackColor = false;
        button.Cursor = Cursors.Hand;
    }

    /// <summary>Nút chính (một nút mỗi màn hình): nền nhấn LightBlue200, chữ tối.</summary>
    public static void StylePrimary(Button button)
    {
        StyleButton(button, Accent);
        button.ForeColor = HeaderBackground;
        button.FlatAppearance.BorderColor = Accent;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(179, 229, 252);
    }

    /// <summary>Nút nguy hiểm: viền + chữ đỏ (<paramref name="filled"/> = nền đỏ, dùng cho nút xác nhận xoá).</summary>
    public static void StyleDanger(Button button, bool filled = false)
    {
        StyleButton(button, filled ? StatusAlarm : PageBackground);
        button.ForeColor = filled ? Color.White : StatusAlarm;
        button.FlatAppearance.BorderColor = StatusAlarm;
        button.FlatAppearance.MouseOverBackColor = filled ? Color.FromArgb(229, 57, 53) : Color.FromArgb(74, 45, 45);
    }

    /// <summary>Nút phụ: nền trang, viền mảnh.</summary>
    public static void StyleSecondary(Button button)
    {
        StyleButton(button, PageBackground);
        button.FlatAppearance.BorderColor = GridLine;
    }

    /// <summary>Thanh tiêu đề tối cho hộp thoại (Windows 10 20H1+ / 11); hệ điều hành cũ bỏ qua, không lỗi.</summary>
    public static void UseDarkTitleBar(Form form)
    {
        if (!form.IsHandleCreated || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985))
        {
            return;
        }

        var enabled = 1;
        _ = NativeMethods.DwmSetWindowAttribute(form.Handle, NativeMethods.DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
    }

    public static void StyleInput(TextBox box)
    {
        box.BackColor = InputBackground;
        box.ForeColor = TextPrimary;
        box.BorderStyle = BorderStyle.FixedSingle;
    }
}
