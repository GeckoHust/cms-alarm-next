using System.Collections.Immutable;
using System.Drawing;
using System.Globalization;

namespace CmsAlarmNext.MapView;

/// <summary>Thứ đang vẽ dở trên bản đồ (chỉ khi sửa), toạ độ màn hình.</summary>
/// <param name="DraftFence">Điểm hàng rào đang vẽ.</param>
/// <param name="Cursor">Con trỏ khi đang vẽ hàng rào.</param>
/// <param name="Band">Khung chọn nhiều.</param>
public sealed record ToolOverlay(ImmutableArray<PointF> DraftFence, PointF? Cursor, RectangleF? Band);

/// <param name="BlinkOn">Pha nháy của báo động.</param>
/// <param name="Selection">Mục đang chọn (chỉ khi sửa).</param>
/// <param name="SelectedFence">Hàng rào hiện đỉnh để sửa.</param>
/// <param name="SelectedCone">Camera hiện tay cầm xoay (MAP-07).</param>
public sealed record PaintOptions(
    bool BlinkOn, IReadOnlySet<SceneKey>? Selection = null, SceneKey? SelectedFence = null, ToolOverlay? Tool = null, SceneKey? SelectedCone = null);

/// <summary>Vẽ một bố cục lên mặt vẽ: nón góc nhìn, hàng rào, biểu tượng, nhãn, rồi phần sửa. Ảnh nền do nơi dùng vẽ trước.</summary>
public static class MapPainter
{
    private const double MinMarkFontSize = 3;
    private const float MinFenceMarkSide = 14;
    private const float MinMarkSide = 11;

    // Cạnh dấu so với cạnh biểu tượng
    private const float MarkRatio = 0.46f;

    /// <param name="clip">Chỉ vẽ mục chạm một trong các vùng này (px màn hình) — khi nháy thường chỉ là vài ô rải rác.</param>
    public static void Paint(IMapCanvas canvas, MapLayout layout, IReadOnlyList<RectangleF> clip, PaintOptions options)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(options);
        var scale = (float)layout.Options.DpiScale;
        var visible = layout.Items.Where(i => clip.Any(c => i.Bounds.IntersectsWith(c))).ToList();
        foreach (var item in visible.Where(i => i.ConeRadius > 0))
        {
            PaintCone(canvas, item, options, scale);
        }

        foreach (var item in visible.Where(i => i.HasFence))
        {
            PaintFence(canvas, item, options, scale);
        }

        foreach (var item in visible.Where(i => !i.HasFence))
        {
            PaintIcon(canvas, item, options, scale);
        }

        foreach (var item in visible)
        {
            PaintLabel(canvas, item, scale);
        }

        PaintSelectedFence(canvas, layout, options, scale);
        PaintSelectedCone(canvas, layout, options, scale);
        PaintTool(canvas, options.Tool, scale);
    }

    /// <summary>Vẽ riêng một biểu tượng (ô chọn icon, chú giải).</summary>
    public static void PaintIcon(IMapCanvas canvas, SceneItem item, RectangleF icon, bool blinkOn)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(item);
        var style = MapStyle.Of(item.State);
        var fill = MapStyle.Phase(style, blinkOn);
        var disc = style.Hollow ? MapStyle.MarkBackground : fill;
        var glyph = style.Hollow ? style.Fill : MapStyle.Glyph;
        var ring = Math.Max(1, icon.Width * 0.05f);
        var body = RectangleF.Inflate(icon, -icon.Width * 0.04f, -icon.Height * 0.04f);
        if (style.Blink && blinkOn)
        {
            canvas.FillEllipse(RectangleF.Inflate(icon, icon.Width * 0.18f, icon.Height * 0.18f), Color.FromArgb(90, style.Fill));
        }

        var custom = IconShapes.IsCustom(item.Icon);
        if (!custom || !canvas.DrawCustomIcon(item.Icon, RectangleF.Inflate(icon, -icon.Width * 0.12f, -icon.Height * 0.12f)))
        {
            custom = false;
            canvas.FillEllipse(body, disc);
            if (!IconShapes.Draw(canvas, item.Icon, icon, glyph, disc))
            {
                IconShapes.Draw(canvas, IconShapes.DefaultOf(item.Key.Kind), icon, glyph, disc);
            }
        }

        canvas.DrawEllipse(body, MapStyle.Outline, ring + (custom ? 2 : 0), false);
        if (custom || style.Dashed || style.Hollow)
        {
            // Icon tự thêm giữ nguyên ảnh, trạng thái hiện ở vòng
            canvas.DrawEllipse(body, style.Dashed ? MapStyle.Glyph : fill, ring * (custom ? 2 : 1.4f), style.Dashed);
        }

        if (style.Slash)
        {
            var inset = icon.Width * 0.2f;
            PointF[] line = [new PointF(icon.Left + inset, icon.Bottom - inset), new PointF(icon.Right - inset, icon.Top + inset)];
            canvas.DrawLines(line, MapStyle.Outline, ring * 3.4f, false);
            canvas.DrawLines(line, MapStyle.Glyph, ring * 1.8f, false);
        }

        var mark = item.Badge > 0 ? Math.Min(item.Badge, 99).ToString(CultureInfo.InvariantCulture) : style.Mark;
        // Biểu tượng bé: dấu vẫn đủ lớn để đọc. Số đếm không mờ theo pha nháy
        var markSide = Math.Max(icon.Width * MarkRatio, Math.Min(MinMarkSide, icon.Width * 0.8f));
        if (mark.Length > 0)
        {
            PaintMark(canvas, new RectangleF(icon.Right - (markSide * 0.72f), icon.Top - (markSide * 0.28f), markSide, markSide), mark,
                item.Badge > 0 ? style.Fill : MapStyle.MarkBackground);
        }

        if (MapStyle.Arm(item.Arm) is { } arm)
        {
            // Huy hiệu ARM góc dưới trái (mục Site, GIS-04)
            PaintMark(canvas, new RectangleF(icon.Left - (markSide * 0.28f), icon.Bottom - (markSide * 0.72f), markSide, markSide), arm.Text, arm.Back);
        }
    }

    private static void PaintIcon(IMapCanvas canvas, ItemLayout layout, PaintOptions options, float scale)
    {
        var item = layout.Item;
        var style = MapStyle.Of(item.State);
        var side = layout.Icon.Width;
        // Chỗ cho hào quang và dấu; phần lớn mục không có thì hình đệm gọn hơn, vẽ nhanh hơn
        var pad = side * (style.Blink || style.Mark.Length > 0 || item.Badge > 0 || item.Arm != SceneArm.None ? 0.35f : 0.08f);
        var blinkOn = !style.Blink || options.BlinkOn;
        var size = new SizeF(side + (2 * pad), side + (2 * pad));
        canvas.DrawCached(new IconSprite(item.Icon, item.Key.Kind, item.State, side, blinkOn, item.Badge, item.Arm), size,
            new PointF(layout.Icon.X - pad, layout.Icon.Y - pad),
            c => PaintIcon(c, item, new RectangleF(pad, pad, side, side), blinkOn));
        if (options.Selection?.Contains(item.Key) == true)
        {
            canvas.DrawEllipse(RectangleF.Inflate(layout.Icon, 3 * scale, 3 * scale), MapStyle.Selection, 2 * scale, false);
        }
    }

    // Nằm dưới mọi biểu tượng, nửa trong suốt theo màu trạng thái, nháy cùng biểu tượng
    private static void PaintCone(IMapCanvas canvas, ItemLayout layout, PaintOptions options, float scale)
    {
        var cone = layout.Item.Cone!.Value;
        var color = MapStyle.Phase(MapStyle.Of(layout.Item.State), options.BlinkOn);
        var r = layout.ConeRadius;
        var circle = new RectangleF(layout.Center.X - r, layout.Center.Y - r, 2 * r, 2 * r);
        var start = ConeGeometry.StartAngle(cone);
        canvas.FillPie(circle, start, cone.ViewAngle, Color.FromArgb(color.A * 70 / 255, color));
        canvas.DrawArc(circle, start, cone.ViewAngle, Color.FromArgb(color.A * 170 / 255, color), 1.2f * scale);
        var left = ConeGeometry.Tip(layout.Center, r, cone.Direction - (cone.ViewAngle / 2));
        var right = ConeGeometry.Tip(layout.Center, r, cone.Direction + (cone.ViewAngle / 2));
        canvas.DrawLines([left, layout.Center, right], Color.FromArgb(color.A * 170 / 255, color), 1.2f * scale, false);
    }

    private static void PaintSelectedCone(IMapCanvas canvas, MapLayout layout, PaintOptions options, float scale)
    {
        if (options.SelectedCone is not { } key || layout.Find(key) is not { ConeTip: { } tip } cone)
        {
            return;
        }

        canvas.DrawLines([cone.Center, tip], MapStyle.Selection, 1.5f * scale, true);
        var handle = new RectangleF(tip.X - (5 * scale), tip.Y - (5 * scale), 10 * scale, 10 * scale);
        canvas.FillEllipse(handle, MapStyle.Selection);
        canvas.DrawEllipse(handle, MapStyle.Outline, 1.5f * scale, false);
    }

    private static void PaintMark(IMapCanvas canvas, RectangleF circle, string mark, Color back)
    {
        canvas.FillEllipse(circle, back);
        canvas.DrawEllipse(circle, MapStyle.Glyph, Math.Max(1, circle.Width * 0.09f), false);
        // Chữ trong dấu cao theo vòng tròn, không theo cỡ chữ nhãn
        var fontSize = FontSizeFor(canvas, mark, circle.Height * (mark.Length > 1 ? 0.8f : 1));
        var text = canvas.Measure(mark, fontSize, bold: true);
        canvas.DrawText(mark, new PointF(circle.X + ((circle.Width - text.Width) / 2), circle.Y + ((circle.Height - text.Height) / 2)), fontSize, true, MapStyle.Glyph);
    }

    private static double FontSizeFor(IMapCanvas canvas, string text, float height)
    {
        var reference = canvas.Measure(text, 10, bold: true).Height;
        return reference <= 0 ? MinMarkFontSize : Math.Max(MinMarkFontSize, 10 * height / reference);
    }

    private static void PaintFence(IMapCanvas canvas, ItemLayout layout, PaintOptions options, float scale)
    {
        var style = MapStyle.Of(layout.Item.State);
        var color = MapStyle.Phase(style, options.BlinkOn);
        var selected = options.Selection?.Contains(layout.Item.Key) == true;
        if (selected)
        {
            canvas.DrawLines(layout.Fence, MapStyle.Selection, layout.FenceWidth + (7 * scale), false);
        }

        canvas.DrawLines(layout.Fence, MapStyle.Outline, layout.FenceWidth + (3 * scale), false);
        canvas.DrawLines(layout.Fence, color, layout.FenceWidth, style.Dashed);
        if (style.Mark.Length > 0 || style.Slash)
        {
            // Đường không có chỗ cho dấu: đặt ở điểm giữa
            var side = Math.Max(MinFenceMarkSide * scale, layout.FenceWidth * 3);
            PaintMark(canvas, new RectangleF(layout.Center.X - (side / 2), layout.Center.Y - (side / 2), side, side), style.Slash ? "/" : style.Mark, MapStyle.MarkBackground);
        }
    }

    private static void PaintLabel(IMapCanvas canvas, ItemLayout layout, float scale)
    {
        if (layout.Label is not { } bounds)
        {
            return;
        }

        var label = layout.Item.Label;
        var faded = layout.LabelFaded;
        canvas.DrawCached(new LabelSprite(label.Text, label.FontSize, faded), bounds.Size, bounds.Location, c =>
        {
            c.FillRectangle(new RectangleF(PointF.Empty, bounds.Size), faded ? Color.FromArgb(60, MapStyle.LabelBackground) : MapStyle.LabelBackground);
            c.DrawText(label.Text, new PointF(MapLayout.LabelPadX * scale, MapLayout.LabelPadY * scale), label.FontSize, true,
                faded ? Color.FromArgb(110, MapStyle.LabelText) : MapStyle.LabelText);
        });
    }

    private static void PaintSelectedFence(IMapCanvas canvas, MapLayout layout, PaintOptions options, float scale)
    {
        if (options.SelectedFence is not { } key || layout.Find(key) is not { HasFence: true } fence)
        {
            return;
        }

        foreach (var point in fence.Fence)
        {
            var handle = new RectangleF(point.X - (4 * scale), point.Y - (4 * scale), 8 * scale, 8 * scale);
            canvas.FillRectangle(handle, MapStyle.Glyph);
            canvas.DrawRectangle(handle, MapStyle.Outline, 1.5f * scale, false);
        }
    }

    private static void PaintTool(IMapCanvas canvas, ToolOverlay? tool, float scale)
    {
        if (tool is null)
        {
            return;
        }

        if (!tool.DraftFence.IsDefaultOrEmpty)
        {
            PointF[] points = tool.Cursor is { } cursor ? [.. tool.DraftFence, cursor] : [.. tool.DraftFence];
            if (points.Length > 1)
            {
                canvas.DrawLines(points, MapStyle.Outline, 6 * scale, false);
                canvas.DrawLines(points, MapStyle.Selection, 3 * scale, true);
            }

            foreach (var point in tool.DraftFence)
            {
                canvas.FillEllipse(new RectangleF(point.X - (4 * scale), point.Y - (4 * scale), 8 * scale, 8 * scale), MapStyle.Selection);
            }
        }

        if (tool.Band is { } band)
        {
            canvas.FillRectangle(band, Color.FromArgb(40, MapStyle.Selection));
            canvas.DrawRectangle(band, MapStyle.Selection, scale, true);
        }
    }

    private sealed record IconSprite(string Icon, SceneItemKind Kind, SceneState State, float Side, bool BlinkOn, int Badge, SceneArm Arm);

    private sealed record LabelSprite(string Text, double FontSize, bool Faded);
}
