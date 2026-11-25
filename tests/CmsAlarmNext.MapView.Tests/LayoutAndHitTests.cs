using System.Drawing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>MAP-03: hình học hàng rào, vị trí biểu tượng / nhãn, bấm chọn.</summary>
public sealed class LayoutAndHitTests
{
    // ───────────── Hình học

    [Fact]
    public void Midpoint_is_halfway_along_the_line()
    {
        Near(new PointF(50, 0), FenceGeometry.Midpoint([new PointF(0, 0), new PointF(100, 0)]));
        Near(new PointF(100, 50), FenceGeometry.Midpoint([new PointF(0, 0), new PointF(100, 0), new PointF(100, 200)]));   // dài 300, giữa ở 150
        Near(new PointF(5, 5), FenceGeometry.Midpoint([new PointF(5, 5), new PointF(5, 5), new PointF(5, 5)]));              // mọi điểm trùng nhau
        Near(new PointF(7, 8), FenceGeometry.Midpoint([new PointF(7, 8)]));
        Near(PointF.Empty, FenceGeometry.Midpoint([]));
        Near(new PointF(50, 0), FenceGeometry.Midpoint([new PointF(0, 0), new PointF(0, 0), new PointF(100, 0)]));           // đoạn dài 0 ở đầu
    }

    [Fact]
    public void Distance_and_nearest_segment()
    {
        PointF[] line = [new(0, 0), new(100, 0), new(100, 100)];
        Assert.Equal((0, 10.0), FenceGeometry.NearestSegment(new PointF(50, 10), line));
        Assert.Equal((1, 5.0), FenceGeometry.NearestSegment(new PointF(105, 60), line));
        Assert.Equal((0, 5.0), FenceGeometry.NearestSegment(new PointF(-3, -4), line));   // ngoài đầu đoạn: tới điểm đầu
        Assert.Equal((0, 5.0), FenceGeometry.NearestSegment(new PointF(3, 4), [new PointF(0, 0)]));
        Assert.Equal(double.PositiveInfinity, FenceGeometry.DistanceToLine(new PointF(0, 0), []));
        Assert.Equal(5, FenceGeometry.DistanceToSegment(new PointF(3, 4), new PointF(0, 0), new PointF(0, 0)));
        Assert.Equal(new RectangleF(0, 0, 100, 100), FenceGeometry.Bounds(line));
    }

    // ───────────── Bố cục

    [Fact]
    public void Icon_is_centered_on_its_position_and_label_sits_below_its_middle()
    {
        var item = Layout(Scene(Icon(1, 0.5, 0.5, label: "abcd"))).Items[0];
        Assert.Equal(new RectangleF(490, 240, 20, 20), item.Icon);
        // Chữ 4 × 6 = 24 px + lề 3 px mỗi bên, cao 15 + 1 px mỗi bên
        Assert.Equal(new RectangleF(485, 260, 30, 17), item.Label);
        Assert.True(item.Bounds.Contains(item.Icon) && item.Bounds.Contains(item.Label!.Value));
    }

    [Fact]
    public void Sizes_follow_dpi_but_not_zoom_while_offsets_follow_zoom()
    {
        var moved = Icon(1, 0.5, 0.5, label: "abcd") with { Label = new SceneLabel("abcd", false, 10, new MapVec(0.1, -0.1)) };
        var normal = Layout(Scene(moved)).Items[0];
        var zoomed = Layout(Scene(moved), Viewport.Fit(Image, View).CenterOn(new MapVec(0.5, 0.5), 2)).Items[0];
        var dpi = Layout(Scene(moved), dpi: 1.5).Items[0];

        Assert.Equal((normal.Icon.Size, normal.Label!.Value.Size), (zoomed.Icon.Size, zoomed.Label!.Value.Size));
        Assert.Equal((new SizeF(30, 30), new SizeF(45, 25.5f)), (dpi.Icon.Size, dpi.Label!.Value.Size));
        Near(new PointF(485 + 100, 260 - 50), normal.Label.Value.Location);
        Near(new PointF(485 + 200, 260 - 100), zoomed.Label.Value.Location);
        Near(normal.Center, dpi.Center);   // vị trí theo ảnh, không theo DPI
        Assert.Equal(6, Layout(Scene(Fence(1, SceneState.Normal, "", (0.1, 0.5), (0.3, 0.5))), dpi: 1.5).Items[0].FenceWidth);
    }

    [Fact]
    public void Fence_replaces_the_icon_and_its_label_sits_below_the_midpoint()
    {
        var item = Layout(Scene(Fence(1, SceneState.Normal, "abcd", (0.1, 0.5), (0.3, 0.5)))).Items[0];
        Assert.True(item.HasFence);
        Assert.Equal(RectangleF.Empty, item.Icon);
        Near(new PointF(200, 250), item.Center);
        Near(new PointF(185, 250 + 2 + 3), item.Label!.Value.Location);

        var moved = Fence(1, SceneState.Normal, "abcd", (0.1, 0.5), (0.3, 0.5));
        moved = moved with { Fence = moved.Fence! with { LabelOffset = new MapVec(0.1, 0.2) } };
        var label = Layout(Scene(moved)).Items[0].Label!.Value;
        Near(new PointF(300, 350), new PointF(label.X + (label.Width / 2), label.Y + (label.Height / 2)));   // đã dời: lệch tính tới tâm nhãn
    }

    [Fact]
    public void A_fence_with_too_few_points_is_shown_as_an_icon() => Assert.False(Layout(Scene(Fence(1, SceneState.Normal, "a", (0.1, 0.5)))).Items[0].HasFence);

    [Fact]
    public void Labels_hide_when_asked_but_show_faded_while_editing()
    {
        var hidden = Icon(1, 0.5, 0.5) with { Label = new SceneLabel("abc", true, 10, null) };
        var shown = Icon(2, 0.5, 0.5, label: "abc");
        Assert.Equal([false, true], Layout(Scene(hidden, shown)).Items.Select(i => i.Label is not null));
        Assert.Equal([false, false], Layout(Scene(hidden, shown), labels: false).Items.Select(i => i.Label is not null));
        var editing = Layout(Scene(hidden, shown), labels: false, editing: true).Items;
        Assert.Equal([(true, true), (true, false)], editing.Select(i => (i.Label is not null, i.LabelFaded)));
        Assert.Null(Layout(Scene(Icon(3, 0.5, 0.5))).Items[0].Label);   // tên trống
    }

    [Fact]
    public void Deleted_objects_only_show_while_editing()
    {
        var scene = Scene(Icon(1, 0.5, 0.5, SceneState.Deleted), Icon(2, 0.5, 0.5));
        Assert.Equal([Key(2)], Layout(scene).Items.Select(i => i.Item.Key));
        Assert.Null(Layout(scene).Find(Key(1)));
        Assert.Equal(2, Layout(scene, editing: true).Items.Count);
    }

    [Fact]
    public void Map_without_a_picture_gets_a_default_size()
    {
        Assert.Equal((false, MapScene.DefaultImageSize), (MapScene.Empty.HasImage, MapScene.Empty.ImageSize));
        Assert.Equal((true, Image), (Scene().HasImage, Scene().ImageSize));
        Assert.Empty(new MapScene(Image, default).Items);
    }

    // ───────────── Bấm chọn

    [Fact]
    public void Labels_win_over_icons_icons_over_vertices_vertices_over_lines()
    {
        var fence = Fence(1, SceneState.Normal, "", (0.1, 0.5), (0.5, 0.5), (0.9, 0.5));
        var icon = Icon(2, 0.5, 0.5);
        var label = Icon(3, 0.5, 0.45, label: "abcdefgh");   // nhãn của nó đè lên biểu tượng 2

        Assert.Equal(new MapHit(HitKind.Label, Key(3), -1), HitTester.Test(Layout(Scene(fence, icon, label)), new PointF(500, 244), Key(1)));
        Assert.Equal(new MapHit(HitKind.Icon, Key(2), -1), HitTester.Test(Layout(Scene(fence, icon)), new PointF(500, 250), Key(1)));
        Assert.Equal(new MapHit(HitKind.Vertex, Key(1), 1), HitTester.Test(Layout(Scene(fence)), new PointF(504, 254), Key(1)));
        Assert.Equal(new MapHit(HitKind.Fence, Key(1), 1), HitTester.Test(Layout(Scene(fence)), new PointF(700, 254), Key(1)));
        Assert.Equal(new MapHit(HitKind.Fence, Key(1), 0), HitTester.Test(Layout(Scene(fence)), new PointF(495, 250)));   // hàng rào chưa chọn: không bắt đỉnh
        Assert.False(HitTester.Test(Layout(Scene(fence, icon)), new PointF(700, 270)).IsHit);
        Assert.False(HitTester.Test(Layout(Scene()), new PointF(1, 1)).IsHit);
    }

    [Fact]
    public void The_item_drawn_on_top_is_hit_first()
    {
        var scene = Scene(Icon(1, 0.5, 0.5), Icon(2, 0.505, 0.5));
        Assert.Equal(Key(2), HitTester.Test(Layout(scene), new PointF(500, 250)).Key);
        var fences = Scene(Fence(1, SceneState.Normal, "", (0.1, 0.5), (0.9, 0.5)), Fence(2, SceneState.Normal, "", (0.1, 0.5), (0.9, 0.5)));
        Assert.Equal(Key(2), HitTester.Test(Layout(fences), new PointF(300, 250)).Key);
    }

    [Theory]
    [InlineData(1.0, 5, true)]
    [InlineData(1.0, 5.5, false)]
    [InlineData(1.5, 7.5, true)]
    [InlineData(1.5, 8, false)]
    public void Line_tolerance_follows_dpi(double dpi, double distance, bool hit) =>
        Assert.Equal(hit, HitTester.Test(Layout(Scene(Fence(1, SceneState.Normal, "", (0.1, 0.5), (0.9, 0.5))), dpi: dpi), new PointF(400, (float)(250 + distance))).IsHit);

    [Fact]
    public void Band_takes_icons_by_center_and_fences_only_whole()
    {
        var scene = Scene(Icon(1, 0.5, 0.5), Icon(2, 0.9, 0.5), Fence(3, SceneState.Normal, "", (0.42, 0.5), (0.48, 0.5)), Fence(4, SceneState.Normal, "", (0.42, 0.5), (0.9, 0.5)));
        Assert.Equal([Key(1), Key(3)], HitTester.Inside(Layout(scene), new RectangleF(400, 200, 110, 100)));
    }
}
