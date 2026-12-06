using System.Drawing;

namespace CmsAlarmNext.MapView;

public enum HitKind
{
    None,
    Label,
    Icon,

    /// <summary>Đỉnh của hàng rào đang chọn.</summary>
    Vertex,
    Fence,

    /// <summary>Tay cầm xoay ở đầu nón của camera đang chọn (MAP-07).</summary>
    Rotate,
}

/// <param name="Index">Đỉnh (<see cref="HitKind.Vertex"/>) hoặc đoạn (<see cref="HitKind.Fence"/>); còn lại −1.</param>
public readonly record struct MapHit(HitKind Kind, SceneKey Key, int Index)
{
    public static MapHit None => new(HitKind.None, default, -1);

    public bool IsHit => Kind != HitKind.None;
}

/// <summary>
/// Bấm trúng gì: tay cầm xoay của camera đang chọn, rồi nhãn, rồi biểu tượng, rồi đỉnh của hàng rào đang chọn, rồi đường hàng rào; cùng loại thì thứ nằm trên được
/// trước. Nón góc nhìn không nhận bấm.
/// </summary>
public static class HitTester
{
    private const float VertexRadius = 7;
    private const float LineTolerance = 5;

    /// <param name="selectedFence">Hàng rào đang chọn để sửa đỉnh; null = không bắt đỉnh.</param>
    /// <param name="selectedCone">Camera đang chọn để xoay; null = không bắt tay cầm xoay.</param>
    public static MapHit Test(MapLayout layout, PointF point, SceneKey? selectedFence = null, SceneKey? selectedCone = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var items = layout.Items;
        var scale = (float)layout.Options.DpiScale;
        if (selectedCone is { } rotating && layout.Find(rotating)?.ConeTip is { } tip && FenceGeometry.Distance(tip, point) <= VertexRadius * scale)
        {
            return new MapHit(HitKind.Rotate, rotating, -1);
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].Label is { } label && label.Contains(point))
            {
                return new MapHit(HitKind.Label, items[i].Item.Key, -1);
            }
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            if (!items[i].HasFence && items[i].Icon.Contains(point))
            {
                return new MapHit(HitKind.Icon, items[i].Item.Key, -1);
            }
        }

        if (selectedFence is { } selected && layout.Find(selected) is { HasFence: true } fence)
        {
            for (var v = fence.Fence.Length - 1; v >= 0; v--)
            {
                if (FenceGeometry.Distance(fence.Fence[v], point) <= VertexRadius * scale)
                {
                    return new MapHit(HitKind.Vertex, selected, v);
                }
            }
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            // Bounds đã nới: loại nhanh hàng rào ở xa
            if (items[i].HasFence && items[i].Bounds.Contains(point))
            {
                var (segment, distance) = FenceGeometry.NearestSegment(point, items[i].Fence);
                if (distance <= Math.Max(LineTolerance * scale, (items[i].FenceWidth / 2) + (3 * scale)))
                {
                    return new MapHit(HitKind.Fence, items[i].Item.Key, segment);
                }
            }
        }

        return MapHit.None;
    }

    /// <summary>Mục nằm trong khung chọn: biểu tượng có tâm trong khung, hàng rào có mọi đỉnh trong khung.</summary>
    public static IReadOnlyList<SceneKey> Inside(MapLayout layout, RectangleF band)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return [.. layout.Items.Where(i => i.HasFence ? Array.TrueForAll(i.Fence, band.Contains) : band.Contains(i.Center)).Select(i => i.Item.Key)];
    }
}
