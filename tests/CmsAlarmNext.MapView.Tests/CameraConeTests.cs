using System.Drawing;
using CmsAlarmNext.MapView.Editing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>MAP-07: nón góc nhìn của camera — hình học, bố cục, vẽ, bấm, xoay khi sửa.</summary>
public sealed class CameraConeTests
{
    private static readonly SceneKey Cam = Key(1, SceneItemKind.Camera);

    private static SceneItem Camera(int direction = 90, int angle = 60, SceneState state = SceneState.Normal) =>
        Icon(1, 0.5, 0.5, state, kind: SceneItemKind.Camera) with { Cone = new SceneCone(direction, angle) };

    // ───────────── Hình học

    [Theory]
    [InlineData(0, 0, -10)]    // lên
    [InlineData(90, 10, 0)]    // phải
    [InlineData(180, 0, 10)]   // xuống
    [InlineData(270, -10, 0)]  // trái
    public void Direction_zero_is_up_and_turns_clockwise(int direction, float dx, float dy)
    {
        Near(new PointF(100 + dx, 100 + dy), ConeGeometry.Tip(new PointF(100, 100), 10, direction), 1e-3);
        Assert.Equal(direction, ConeGeometry.Rotation(new PointF(100, 100), new PointF(100 + dx, 100 + dy), snap: false));
    }

    [Fact]
    public void Rotation_rounds_to_a_degree_and_snaps_to_15_with_shift()
    {
        var center = new PointF(0, 0);
        var at = ConeGeometry.Tip(center, 100, 0);
        Assert.Equal(0, ConeGeometry.Rotation(center, at, snap: false));
        var tilted = new PointF((float)(100 * Math.Sin(37.4 * Math.PI / 180)), (float)(-100 * Math.Cos(37.4 * Math.PI / 180)));
        Assert.Equal(37, ConeGeometry.Rotation(center, tilted, snap: false));
        Assert.Equal(30, ConeGeometry.Rotation(center, tilted, snap: true));
        Assert.Equal(0, ConeGeometry.Rotation(center, new PointF(-1, -1000), snap: true));   // 359,9° ⇒ 360 ⇒ 0
        Assert.Equal(0, ConeGeometry.Rotation(center, center, snap: false));                 // trùng tâm
        Assert.Equal((359, 1, 0), (SceneCone.Normalize(-1), SceneCone.Normalize(361), SceneCone.Normalize(720)));
    }

    [Fact]
    public void Pie_starts_half_the_view_angle_before_the_direction_from_the_x_axis()
    {
        Assert.Equal(-120, ConeGeometry.StartAngle(new SceneCone(0, 60)));   // lên: −90 ± 30
        Assert.Equal(-30, ConeGeometry.StartAngle(new SceneCone(90, 60)));
    }

    // ───────────── Bố cục

    [Fact]
    public void Cone_radius_follows_the_icon_side_and_dpi_and_bounds_cover_it()
    {
        var item = Layout(Scene(Camera())).Items[0];
        Assert.Equal(20 * MapLimits.ConeRadiusRatio, item.ConeRadius);
        Near(new PointF(500 + 70, 250), item.ConeTip!.Value);
        Assert.True(item.Bounds.Contains(RectangleF.Inflate(new RectangleF(500, 250, 0, 0), 70, 70)));

        var hiDpi = Layout(Scene(Camera()), dpi: 1.5).Items[0];
        Assert.Equal(20 * 1.5f * MapLimits.ConeRadiusRatio, hiDpi.ConeRadius);

        // Phóng to: bán kính theo màn hình, không đổi
        var zoomed = Layout(Scene(Camera()), Viewport.Fit(Image, View).ZoomAt(new PointF(500, 250), 2)).Items[0];
        Assert.Equal(item.ConeRadius, zoomed.ConeRadius);
    }

    [Fact]
    public void Only_cameras_with_a_cone_get_one()
    {
        var noCone = Layout(Scene(Icon(1, 0.5, 0.5, kind: SceneItemKind.Camera))).Items[0];
        var input = Layout(Scene(Icon(2, 0.5, 0.5) with { Cone = new SceneCone(0, 60) })).Items[0];
        Assert.Equal((0f, (PointF?)null), (noCone.ConeRadius, noCone.ConeTip));
        Assert.Equal(0f, input.ConeRadius);
    }

    // ───────────── Vẽ

    [Fact]
    public void Cone_is_painted_under_every_icon_in_the_state_colour()
    {
        var canvas = new RecordingCanvas();
        var layout = Layout(Scene(Icon(2, 0.1, 0.1), Camera(state: SceneState.Alarm)));
        MapPainter.Paint(canvas, layout, [new RectangleF(0, 0, 1000, 500)], new PaintOptions(BlinkOn: true));
        var pie = Assert.Single(canvas.Of("pie"));
        Assert.Equal(new RectangleF(430, 180, 140, 140), pie.Bounds);
        Assert.InRange(pie.Color.A, 1, 254);   // nửa trong suốt
        Assert.Equal(MapStyle.Of(SceneState.Alarm).Fill.ToArgb() & 0xFFFFFF, pie.Color.ToArgb() & 0xFFFFFF);
        var first = canvas.Commands.FindIndex(c => c.Kind == "cached");
        Assert.True(canvas.Commands.IndexOf(pie) < first);   // trước mọi biểu tượng

        // Pha tắt của báo động: nón mờ hơn
        var off = new RecordingCanvas();
        MapPainter.Paint(off, layout, [new RectangleF(0, 0, 1000, 500)], new PaintOptions(BlinkOn: false));
        Assert.True(Assert.Single(off.Of("pie")).Color.A < pie.Color.A);
    }

    [Fact]
    public void Blink_redraw_of_the_cone_edge_repaints_the_cone()
    {
        var canvas = new RecordingCanvas();
        // Vùng vẽ lại chỉ chạm mép nón (xa biểu tượng)
        MapPainter.Paint(canvas, Layout(Scene(Camera())), [new RectangleF(565, 245, 4, 4)], new PaintOptions(BlinkOn: true));
        Assert.Single(canvas.Of("pie"));
    }

    [Fact]
    public void Rotate_handle_is_painted_and_hit_only_for_the_selected_cone()
    {
        var layout = Layout(Scene(Camera()), editing: true);
        var tip = layout.Items[0].ConeTip!.Value;
        var canvas = new RecordingCanvas();
        MapPainter.Paint(canvas, layout, [new RectangleF(0, 0, 1000, 500)], new PaintOptions(true, new HashSet<SceneKey> { Cam }, SelectedCone: Cam));
        Assert.Contains(canvas.Of("fill-ellipse"), c => !c.Cached && c.Bounds.Contains(tip) && c.Color == MapStyle.Selection);

        Assert.Equal(new MapHit(HitKind.Rotate, Cam, -1), HitTester.Test(layout, tip, selectedCone: Cam));
        Assert.Equal(HitKind.None, HitTester.Test(layout, tip).Kind);   // nón không nhận bấm
        Assert.Equal(HitKind.None, HitTester.Test(layout, new PointF(540, 250)).Kind);
    }

    // ───────────── Sửa

    [Fact]
    public void Editor_turns_cones_on_and_off_for_cameras_only()
    {
        var input = EditItem.Create(Key(2), new MapVec(0.2, 0.2));
        var editor = new MapEditor([EditItem.Create(Cam, new MapVec(0.5, 0.5)), input]);
        editor.SelectAll();
        Assert.True(editor.SetCone(true));
        Assert.Equal(new SceneCone(0, MapLimits.DefaultViewAngle), editor.Items[Cam].Cone);
        Assert.Null(editor.Items[Key(2)].Cone);
        Assert.Null(editor.SelectedCone);   // chọn hai mục: không có tay cầm

        Assert.True(editor.SetConeDirection(-90));
        Assert.True(editor.SetConeViewAngle(500));
        Assert.Equal(new SceneCone(270, MapLimits.MaxViewAngle), editor.Items[Cam].Cone);
        Assert.False(editor.SetConeDirection(270));   // không đổi gì

        editor.SelectOnly(Cam);
        Assert.Equal(Cam, editor.SelectedCone);
        Assert.False(editor.SetCone(true));   // đã có: giữ nguyên hướng, không thêm bước hoàn tác
        Assert.True(editor.SetCone(false));
        Assert.Null(editor.Items[Cam].Cone);
        Assert.Null(editor.SelectedCone);
        editor.Undo();
        Assert.Equal(new SceneCone(270, MapLimits.MaxViewAngle), editor.Items[Cam].Cone);
    }

    [Fact]
    public void Rotating_is_one_undo_step_and_escape_restores()
    {
        var editor = new MapEditor([EditItem.Create(Cam, new MapVec(0.5, 0.5)) with { Cone = new SceneCone(10, 60) }]);
        Assert.False(editor.BeginRotate(Key(9, SceneItemKind.Camera)));
        Assert.True(editor.BeginRotate(Cam));
        editor.RotateTo(40);
        editor.RotateTo(400);
        Assert.Equal(40, editor.Items[Cam].Cone!.Value.Direction);
        Assert.False(editor.CanUndo);
        editor.EndDrag();
        Assert.True(editor.CanUndo);
        editor.Undo();
        Assert.Equal(10, editor.Items[Cam].Cone!.Value.Direction);
        Assert.False(editor.CanUndo);

        Assert.True(editor.BeginRotate(Cam));
        editor.RotateTo(200);
        editor.CancelDrag();
        Assert.Equal(10, editor.Items[Cam].Cone!.Value.Direction);
        Assert.False(editor.IsDirty);

        // Ngoài lúc xoay: RotateTo không làm gì
        editor.RotateTo(99);
        Assert.Equal(10, editor.Items[Cam].Cone!.Value.Direction);
    }
}
