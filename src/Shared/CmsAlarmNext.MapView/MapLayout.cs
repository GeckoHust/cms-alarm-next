using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>Đo chữ (px màn hình, đã tính DPI). Nơi cài nên nhớ kết quả — bố cục đo lại mỗi lần vẽ.</summary>
public interface ITextMeasurer
{
    SizeF Measure(string text, double fontSize, bool bold);
}

/// <param name="DpiScale">1 = 96 DPI.</param>
/// <param name="ShowLabels">Hiện nhãn tên (nút Nhãn trên trang).</param>
/// <param name="Editing">Đang sửa: nhãn ẩn hiện mờ, mục đã xoá hiện ra.</param>
public sealed record LayoutOptions(double DpiScale, bool ShowLabels, bool Editing);

/// <summary>Vị trí trên màn hình của một mục.</summary>
/// <param name="Icon">Rỗng khi mục vẽ hàng rào.</param>
/// <param name="Label">null = không hiện nhãn.</param>
/// <param name="LabelFaded">Nhãn đang ẩn, chỉ hiện mờ vì đang sửa.</param>
/// <param name="Fence">Trống khi mục không có hàng rào.</param>
/// <param name="FenceWidth">Độ dày đường (px màn hình).</param>
/// <param name="Bounds">Vùng phủ mọi nét của mục (để vẽ lại khi nháy, bỏ qua mục ngoài khung).</param>
public sealed record ItemLayout(
    SceneItem Item, PointF Center, RectangleF Icon, RectangleF? Label, bool LabelFaded, PointF[] Fence, float FenceWidth, RectangleF Bounds)
{
    public bool HasFence => Fence.Length > 0;
}

/// <summary>
/// Bố cục một cảnh ở một khung nhìn — <b>vẽ và bấm chọn dùng chung</b> nên chỗ thấy luôn là chỗ bấm. Cỡ icon, nhãn, độ dày theo DPI, không theo mức phóng.
/// </summary>
public sealed class MapLayout
{
    internal const float LabelPadX = 3;
    internal const float LabelPadY = 1;
    private const float FenceLabelGap = 3;

    private readonly Dictionary<SceneKey, ItemLayout> _byKey;

    private MapLayout(MapScene scene, Viewport viewport, LayoutOptions options, IReadOnlyList<ItemLayout> items)
    {
        Scene = scene;
        Viewport = viewport;
        Options = options;
        Items = items;
        _byKey = items.ToDictionary(i => i.Item.Key);
    }

    public MapScene Scene { get; }

    public Viewport Viewport { get; }

    public LayoutOptions Options { get; }

    /// <summary>Theo thứ tự vẽ: sau nằm trên.</summary>
    public IReadOnlyList<ItemLayout> Items { get; }

    public static MapLayout Create(MapScene scene, Viewport viewport, ITextMeasurer text, LayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(viewport);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);
        var items = new List<ItemLayout>(scene.Items.Length);
        foreach (var item in scene.Items)
        {
            if (item.State != SceneState.Deleted || options.Editing)
            {
                items.Add(Arrange(item, viewport, text, options));
            }
        }

        return new MapLayout(scene, viewport, options, items);
    }

    /// <summary>null = mục không có trong cảnh, hoặc đang không hiện.</summary>
    public ItemLayout? Find(SceneKey key) => _byKey.GetValueOrDefault(key);

    private static ItemLayout Arrange(SceneItem item, Viewport viewport, ITextMeasurer text, LayoutOptions options)
    {
        var scale = (float)options.DpiScale;
        var center = viewport.ToScreen(item.Position);
        if (item.Fence is { Points.Length: >= MapLimits.MinFencePoints } fence)
        {
            var points = new PointF[fence.Points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = viewport.ToScreen(fence.Points[i]);
            }

            var width = fence.Width * scale;
            var middle = FenceGeometry.Midpoint(points);
            var label = LabelSize(item.Label, text, options) is { } size ? FenceLabel(middle, size, width, fence.LabelOffset, viewport, scale) : (RectangleF?)null;
            // Viền tối, hào quang báo động và đỉnh khi sửa nằm trong phần nới
            var bounds = RectangleF.Inflate(FenceGeometry.Bounds(points), width + (10 * scale), width + (10 * scale));
            return new ItemLayout(item, middle, RectangleF.Empty, label, item.Label.Hidden, points, width, Union(bounds, label));
        }

        var side = item.IconSize * scale;
        var icon = new RectangleF(center.X - (side / 2), center.Y - (side / 2), side, side);
        var iconLabel = LabelSize(item.Label, text, options) is { } labelSize ? IconLabel(icon, labelSize, item.Label.Offset, viewport) : (RectangleF?)null;
        // Dấu, số đếm, vòng chọn nằm trong phần nới
        var pad = (side * 0.35f) + (6 * scale);
        return new ItemLayout(item, center, icon, iconLabel, item.Label.Hidden, [], 0, Union(RectangleF.Inflate(icon, pad, pad), iconLabel));
    }

    private static SizeF? LabelSize(SceneLabel label, ITextMeasurer text, LayoutOptions options)
    {
        if (label.Text.Length == 0 || (label.Hidden && !options.Editing) || (!options.ShowLabels && !options.Editing))
        {
            return null;
        }

        var size = text.Measure(label.Text, label.FontSize, bold: true);
        var scale = (float)options.DpiScale;
        return new SizeF(size.Width + (2 * LabelPadX * scale), size.Height + (2 * LabelPadY * scale));
    }

    // Giữa cạnh dưới biểu tượng + độ lệch (như CMS cũ)
    private static RectangleF IconLabel(RectangleF icon, SizeF size, MapVec? offset, Viewport viewport)
    {
        var shift = offset is { } o ? viewport.ToScreenOffset(o) : SizeF.Empty;
        return new RectangleF(icon.X + (icon.Width / 2) - (size.Width / 2) + shift.Width, icon.Bottom + shift.Height, size.Width, size.Height);
    }

    // Mặc định ngay dưới điểm giữa đường; đã dời: tâm nhãn = điểm giữa + độ lệch (như CMS cũ)
    private static RectangleF FenceLabel(PointF middle, SizeF size, float width, MapVec? offset, Viewport viewport, float scale)
    {
        if (offset is not { } o)
        {
            return new RectangleF(middle.X - (size.Width / 2), middle.Y + (width / 2) + (FenceLabelGap * scale), size.Width, size.Height);
        }

        var shift = viewport.ToScreenOffset(o);
        return new RectangleF(middle.X + shift.Width - (size.Width / 2), middle.Y + shift.Height - (size.Height / 2), size.Width, size.Height);
    }

    private static RectangleF Union(RectangleF a, RectangleF? b) => b is { } other ? RectangleF.Union(a, other) : a;
}
