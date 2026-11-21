using System.ComponentModel;
using System.Runtime.CompilerServices;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Controls;

/// <summary>
/// Gắn icon Font Awesome vào nút / mục menu có sẵn (GD-02d). Icon cùng màu chữ, cỡ theo phông (DPI);
/// đổi màu chữ / phông ⇒ vẽ lại, ảnh cũ được giải phóng. Nút bị tắt: WinForms tự vẽ ảnh mờ.
/// Bẫy: nút ảnh + chữ trong ô AutoSize của TableLayoutPanel bị đo lại theo độ rộng ô và trả cỡ nhỏ hơn ⇒ chữ cụt
/// (đã gặp 2026-11-21: "Ẩn kênh" thành "Ẩn kên"). Nút như vậy tắt AutoSize, đặt Size = GetPreferredSize(Size.Empty) sau khi đổi chữ.
/// </summary>
internal static class UiIcons
{
    // Không dùng Tag (đã dùng chỗ khác); bảng yếu: control bị thu hồi thì mục tự mất
    private static readonly ConditionalWeakTable<Component, StrongBox<IconChar>> Icons = new();

    /// <summary>Icon đang gắn (test dùng); null nếu chưa gắn.</summary>
    public static IconChar? IconOf(Component component) =>
        Icons.TryGetValue(component, out var box) ? box.Value : null;

    public static void Set(Button button, IconChar icon)
    {
        if (Icons.TryGetValue(button, out var box))
        {
            // Gắn lại icon khác: không đăng ký sự kiện lần nữa
            box.Value = icon;
        }
        else
        {
            Icons.Add(button, new StrongBox<IconChar>(icon));
            button.ForeColorChanged += (_, _) => Render(button);
            button.FontChanged += (_, _) => Render(button);
            button.Disposed += (_, _) => button.Image?.Dispose();
            button.TextImageRelation = TextImageRelation.ImageBeforeText;
            button.ImageAlign = ContentAlignment.MiddleLeft;
            button.TextAlign = ContentAlignment.MiddleCenter;
        }

        Render(button);
    }

    public static void Set(ToolStripMenuItem item, IconChar icon)
    {
        if (Icons.TryGetValue(item, out var box))
        {
            box.Value = icon;
        }
        else
        {
            Icons.Add(item, new StrongBox<IconChar>(icon));
            item.ForeColorChanged += (_, _) => Render(item);
            // Mục được thêm vào menu sau khi gắn icon ⇒ vẽ lại theo cỡ ảnh của menu (đã nhân DPI)
            item.OwnerChanged += (_, _) => Render(item);
            item.Disposed += (_, _) => item.Image?.Dispose();
        }

        Render(item);
    }

    /// <summary>Cỡ icon nút: ~0,85 chiều cao chữ (Segoe UI 9,75 pt ở 100 % ⇒ 14 px).</summary>
    internal static int ButtonIconSize(Button button) => Math.Max(10, (int)Math.Round(button.Font.Height * 0.85));

    private static void Render(Button button)
    {
        if (IconOf(button) is not { } icon || button.IsDisposed)
        {
            return;
        }

        ReplaceImage(button, icon.ToBitmap(button.ForeColor, ButtonIconSize(button)));
    }

    private static void Render(ToolStripMenuItem item)
    {
        if (IconOf(item) is not { } icon || item.IsDisposed)
        {
            return;
        }

        var size = item.Owner?.ImageScalingSize.Height ?? 16;
        ReplaceImage(item, icon.ToBitmap(item.ForeColor, size));
    }

    private static void ReplaceImage(Button button, Image? image)
    {
        var old = button.Image;
        button.Image = image;
        old?.Dispose();
    }

    private static void ReplaceImage(ToolStripItem item, Image? image)
    {
        var old = item.Image;
        item.Image = image;
        old?.Dispose();
    }
}
