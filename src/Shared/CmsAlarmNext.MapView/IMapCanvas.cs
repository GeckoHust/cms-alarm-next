using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>
/// Mặt vẽ. WinForms cài bằng GDI+, WPF cài bằng <c>DrawingContext</c>. Toạ độ px màn hình; cỡ chữ pt (mặt vẽ tự tính DPI); đường bo tròn đầu và khớp.
/// </summary>
public interface IMapCanvas : ITextMeasurer
{
    void DrawLines(ReadOnlySpan<PointF> points, Color color, float width, bool dashed);

    void FillPolygon(ReadOnlySpan<PointF> points, Color color);

    void DrawRectangle(RectangleF bounds, Color color, float width, bool dashed);

    void FillRectangle(RectangleF bounds, Color color);

    void DrawEllipse(RectangleF bounds, Color color, float width, bool dashed);

    void FillEllipse(RectangleF bounds, Color color);

    /// <param name="startAngle">Độ, 0 = hướng phải, chiều kim đồng hồ.</param>
    void DrawArc(RectangleF bounds, float startAngle, float sweepAngle, Color color, float width);

    void FillPie(RectangleF bounds, float startAngle, float sweepAngle, Color color);

    void DrawText(string text, PointF location, double fontSize, bool bold, Color color);

    /// <summary>Vẽ icon tự thêm vừa khung, giữ tỉ lệ. false = không có icon này (bộ vẽ dùng icon mặc định).</summary>
    bool DrawCustomIcon(string icon, RectangleF bounds);

    /// <summary>
    /// Vẽ một hình nhỏ qua bộ đệm: cùng <paramref name="key"/> thì cùng hình, <paramref name="draw"/> vẽ ở gốc (0, 0). Mặt vẽ có thể làm tròn vị trí về px.
    /// </summary>
    void DrawCached(object key, SizeF size, PointF location, Action<IMapCanvas> draw);
}
