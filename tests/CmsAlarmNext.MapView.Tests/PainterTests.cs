using System.Drawing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>MAP-03: màu và dấu theo trạng thái, nháy, thứ tự vẽ, bỏ qua mục ngoài khung, phần sửa.</summary>
public sealed class PainterTests
{
    private static readonly RectangleF All = new(0, 0, 1000, 500);

    [Fact]
    public void States_can_be_told_apart_without_color()
    {
        // Hai trạng thái cùng dấu hiệu (không kể màu) phải là cặp được phép
        string Signs(SceneState s)
        {
            var style = MapStyle.Of(s);
            return $"{style.Dashed}|{style.Mark}|{style.Slash}|{style.Hollow}|{style.Blink}";
        }

        var same = Enum.GetValues<SceneState>().GroupBy(Signs).Where(g => g.Count() > 1).Select(g => string.Join(",", g)).Order().ToList();
        Assert.Equal(["Normal,On", "Off,Empty"], same);   // đầu ra bật / bình thường khác loại icon; tắt / bản đồ trống cũng vậy
        Assert.Equal(("?", "!", "!", true, true), (MapStyle.Of(SceneState.Unknown).Mark, MapStyle.Of(SceneState.Active).Mark, MapStyle.Of(SceneState.Alarm).Mark,
            MapStyle.Of(SceneState.Disconnected).Dashed, MapStyle.Of(SceneState.Disabled).Slash));
        Assert.Equal([SceneState.Alarm], Enum.GetValues<SceneState>().Where(s => MapStyle.Of(s).Blink));
        Assert.Equal(MapStyle.Of(SceneState.Unknown), MapStyle.Of((SceneState)99));   // trạng thái lạ = chưa rõ, không phải bình thường
    }

    [Fact]
    public void Normal_is_green_and_never_shared_with_another_state()
    {
        var normal = MapStyle.Of(SceneState.Normal).Fill;
        Assert.All(Enum.GetValues<SceneState>().Where(s => s != SceneState.Normal), s => Assert.NotEqual(normal, MapStyle.Of(s).Fill));
    }

    [Fact]
    public void Blink_dims_only_alarms_and_the_outline_stays()
    {
        var scene = Scene(Fence(1, SceneState.Alarm, "", (0.1, 0.5), (0.9, 0.5)), Fence(2, SceneState.Active, "", (0.1, 0.6), (0.9, 0.6)));
        var (on, off) = (Paint(scene, blinkOn: true), Paint(scene, blinkOn: false));

        Color Line(RecordingCanvas c, int n) => c.Of("lines").Where(l => l.Color != MapStyle.Outline).ElementAt(n).Color;
        Assert.Equal(255, Line(on, 0).A);
        Assert.InRange(Line(off, 0).A, 1, 100);
        Assert.Equal(Line(on, 1), Line(off, 1));   // kích hoạt: đỏ đứng
        Assert.Equal(2, off.Of("lines").Count(l => l.Color == MapStyle.Outline));
    }

    [Fact]
    public void Blink_phase_changes_the_sprite_of_alarms_only()
    {
        var scene = Scene(Icon(1, 0.2, 0.5, SceneState.Alarm), Icon(2, 0.8, 0.5, SceneState.Active));
        var (on, off) = (Paint(scene, blinkOn: true), Paint(scene, blinkOn: false));
        Assert.NotEqual(on.CacheKeys[0], off.CacheKeys[0]);
        Assert.Equal(on.CacheKeys[1], off.CacheKeys[1]);
        Assert.True(on.Of("fill-ellipse").Count() > off.Of("fill-ellipse").Count());   // hào quang ở pha sáng
    }

    [Fact]
    public void Disconnected_fence_is_dashed_and_unknown_shows_a_question_mark()
    {
        Assert.Contains(Paint(Scene(Fence(1, SceneState.Disconnected, "", (0.1, 0.5), (0.9, 0.5)))).Of("lines"), l => l.Dashed);
        Assert.DoesNotContain(Paint(Scene(Fence(1, SceneState.Normal, "", (0.1, 0.5), (0.9, 0.5)))).Of("lines"), l => l.Dashed);
        Assert.Contains(Paint(Scene(Fence(1, SceneState.Unknown, "", (0.1, 0.5), (0.9, 0.5)))).Of("text"), t => t.Text == "?");
        Assert.Contains(Paint(Scene(Fence(1, SceneState.Disabled, "", (0.1, 0.5), (0.9, 0.5)))).Of("text"), t => t.Text == "/");
        Assert.Contains(Paint(Scene(Icon(1, 0.5, 0.5, SceneState.Unknown))).Of("text"), t => t.Text == "?");
        Assert.DoesNotContain(Paint(Scene(Icon(1, 0.5, 0.5, SceneState.Normal))).Of("text"), t => true);
        Assert.Contains(Paint(Scene(Icon(1, 0.5, 0.5, SceneState.Disconnected))).Of("ellipse"), e => e.Dashed);
    }

    [Fact]
    public void Mark_is_centered_on_the_middle_of_the_fence_and_readable_on_tiny_icons()
    {
        var mark = Paint(Scene(Fence(1, SceneState.Active, "", (0.1, 0.5), (0.3, 0.5)))).Of("fill-ellipse").Single().Bounds;
        Near(new PointF(200, 250), new PointF(mark.X + (mark.Width / 2), mark.Y + (mark.Height / 2)));
        Assert.Equal(14, mark.Width);

        var tiny = Paint(Scene(Icon(1, 0.5, 0.5, SceneState.Active) with { IconSize = 12 })).Of("fill-ellipse").Last().Bounds;
        Assert.InRange(tiny.Width, 9, 11);
        var big = Paint(Scene(Icon(1, 0.5, 0.5, SceneState.Active) with { IconSize = 96 })).Of("fill-ellipse").Last().Bounds;
        Assert.Equal(96 * 0.46f, big.Width, 3);
    }

    [Fact]
    public void Link_badge_counts_up_to_99_and_does_not_fade()
    {
        var link = Icon(1, 0.5, 0.5, SceneState.Alarm, kind: SceneItemKind.Link);
        Assert.Contains(Paint(Scene(link with { Badge = 3 }), blinkOn: false).Of("text"), t => t.Text == "3");
        Assert.Contains(Paint(Scene(link with { Badge = 250 })).Of("text"), t => t.Text == "99");
        Assert.Contains(Paint(Scene(link)).Of("text"), t => t.Text == "!");   // không có số thì hiện dấu
        var badge = Paint(Scene(link with { Badge = 3 }), blinkOn: false).Of("fill-ellipse").Last();
        Assert.Equal(255, badge.Color.A);
    }

    [Fact]
    public void Site_shows_its_arm_state_on_a_badge_and_unknown_is_a_question_mark()
    {
        // GIS-04: A = ARM (xanh), D = DISARM (xám), ? = chưa rõ; mục khác không có huy hiệu ARM
        var site = Icon(1, 0.5, 0.5, kind: SceneItemKind.Site) with { Icon = IconShapes.DefaultOf(SceneItemKind.Site) };
        Assert.Equal("site", site.Icon);
        foreach (var (arm, text) in new[] { (SceneArm.Armed, "A"), (SceneArm.Disarmed, "D"), (SceneArm.Unknown, "?") })
        {
            Assert.Contains(Paint(Scene(site with { Arm = arm })).Of("text"), t => t.Text == text);
        }

        Assert.Equal(MapStyle.Arm(SceneArm.Armed)!.Value.Back, Paint(Scene(site with { Arm = SceneArm.Armed })).Of("fill-ellipse").Last().Color);
        Assert.NotEqual(MapStyle.Arm(SceneArm.Armed)!.Value.Back, MapStyle.Arm(SceneArm.Disarmed)!.Value.Back);
        Assert.Null(MapStyle.Arm(SceneArm.None));
        Assert.DoesNotContain(Paint(Scene(site)).Of("text"), t => t.Text is "A" or "D" or "?");
        Assert.NotEqual(Paint(Scene(site), expand: false).CacheKeys[0], Paint(Scene(site with { Arm = SceneArm.Armed }), expand: false).CacheKeys[0]);   // đổi ARM ⇒ vẽ lại
    }

    [Fact]
    public void Fences_go_under_icons_and_labels_on_top()
    {
        var canvas = Paint(Scene(Icon(1, 0.5, 0.5, label: "abc"), Fence(2, SceneState.Normal, "def", (0.1, 0.5), (0.9, 0.5))), expand: false);
        var kinds = canvas.Commands.Select(c => c.Kind).ToList();
        Assert.Equal(["lines", "lines", "cached", "cached", "cached"], kinds);   // hàng rào, biểu tượng, hai nhãn
        Assert.Contains("IconSprite", canvas.CacheKeys[0].ToString(), StringComparison.Ordinal);
        Assert.All(canvas.CacheKeys.Skip(1), k => Assert.Contains("LabelSprite", k.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void Items_outside_the_clip_are_skipped()
    {
        var scene = Scene(Icon(1, 0.1, 0.5), Icon(2, 0.9, 0.5), Fence(3, SceneState.Normal, "", (0.8, 0.1), (0.9, 0.2)));
        var canvas = new RecordingCanvas { ExpandCached = false };
        MapPainter.Paint(canvas, Layout(scene), [new RectangleF(0, 0, 300, 500)], new PaintOptions(true));
        Assert.Equal(["cached"], canvas.Commands.Select(c => c.Kind));

        var two = new RecordingCanvas { ExpandCached = false };
        MapPainter.Paint(two, Layout(scene), [new RectangleF(90, 240, 20, 20), new RectangleF(890, 240, 20, 20)], new PaintOptions(true));   // hai ô rải rác: không vẽ thứ ở giữa
        Assert.Equal(["cached", "cached"], two.Commands.Select(c => c.Kind));
        var none = new RecordingCanvas();
        MapPainter.Paint(none, Layout(scene), [], new PaintOptions(true));
        Assert.Empty(none.Commands);
    }

    [Fact]
    public void Same_looking_icons_and_labels_share_one_sprite()
    {
        var canvas = Paint(Scene(Icon(1, 0.1, 0.5, label: "abc"), Icon(2, 0.9, 0.5, label: "abc")));
        Assert.Equal(2, canvas.CacheKeys.Distinct().Count());
        Assert.Equal(4, canvas.CacheKeys.Count);
    }

    [Fact]
    public void Every_builtin_icon_draws_and_unknown_icons_fall_back()
    {
        Assert.Equal(17, IconShapes.Names.Count);   // 15 icon + dấu cụm GIS + site (GIS-04)
        Assert.All(IconShapes.Names, name =>
        {
            var canvas = new RecordingCanvas();
            Assert.True(IconShapes.Draw(canvas, name, new RectangleF(100, 100, 50, 50), Color.White, Color.Red));
            Assert.NotEmpty(canvas.Commands);
            Assert.All(canvas.Commands, c => Assert.True(new RectangleF(98, 98, 54, 54).Contains(c.Bounds), $"{name}: {c}"));   // không vẽ ra ngoài khung
        });
        Assert.False(IconShapes.Draw(new RecordingCanvas(), "la", new RectangleF(0, 0, 10, 10), Color.White, Color.Red));
        Assert.All(Enum.GetValues<SceneItemKind>(), k => Assert.Contains(IconShapes.DefaultOf(k), IconShapes.Names));

        var known = Paint(Scene(Icon(1, 0.5, 0.5)));
        var fallback = Paint(Scene(Icon(1, 0.5, 0.5) with { Icon = "la" }));
        Assert.Equal(known.Commands.Count, fallback.Commands.Count);   // icon lạ ⇒ vẽ icon mặc định, không để trống
    }

    [Fact]
    public void Custom_icon_keeps_its_picture_and_shows_the_state_on_a_ring()
    {
        var scene = Scene(Icon(1, 0.5, 0.5, SceneState.Active) with { Icon = "custom:a" });
        var canvas = new RecordingCanvas();
        canvas.CustomIcons.Add("custom:a");
        MapPainter.Paint(canvas, Layout(scene), [All], new PaintOptions(true));
        Assert.Single(canvas.Of("custom"));
        Assert.Contains(canvas.Of("ellipse"), e => e.Color == MapStyle.Of(SceneState.Active).Fill);

        Assert.Empty(Paint(scene).Of("custom"));                                         // chưa có ảnh ⇒ icon mặc định
        Assert.Equal(Paint(Scene(Icon(1, 0.5, 0.5, SceneState.Active))).Commands.Count, Paint(scene).Commands.Count);
    }

    [Fact]
    public void Editing_shows_selection_vertices_draft_and_band()
    {
        var scene = Scene(Icon(1, 0.2, 0.5), Fence(2, SceneState.Normal, "", (0.4, 0.5), (0.5, 0.6), (0.6, 0.5)));
        var layout = Layout(scene, editing: true);
        var plain = new RecordingCanvas();
        MapPainter.Paint(plain, layout, [All], new PaintOptions(true));
        Assert.DoesNotContain(plain.Commands, c => c.Color == MapStyle.Selection);

        var canvas = new RecordingCanvas();
        var tool = new ToolOverlay([new PointF(10, 10), new PointF(20, 20)], new PointF(30, 10), new RectangleF(1, 2, 3, 4));
        MapPainter.Paint(canvas, layout, [All], new PaintOptions(true, new HashSet<SceneKey> { Key(1), Key(2) }, Key(2), tool));
        Assert.Contains(canvas.Of("ellipse"), e => e.Color == MapStyle.Selection);                                  // vòng chọn biểu tượng
        Assert.Contains(canvas.Of("lines"), l => l.Color == MapStyle.Selection && l.Points.Length == 3 && !l.Dashed);   // hàng rào chọn
        Assert.Equal(3, canvas.Of("rectangle").Count(r => r.Color == MapStyle.Outline));                            // ba đỉnh
        Assert.Contains(canvas.Of("lines"), l => l.Dashed && l.Points is [.., { X: 30, Y: 10 }]);                   // đường nháp tới con trỏ
        Assert.Contains(canvas.Of("rectangle"), r => r.Bounds == new RectangleF(1, 2, 3, 4) && r.Dashed);
    }

    [Fact]
    public void Label_text_is_drawn_faded_when_hidden_while_editing()
    {
        var scene = Scene(Icon(1, 0.5, 0.5) with { Label = new SceneLabel("abc", true, 10, null) });
        var canvas = new RecordingCanvas();
        MapPainter.Paint(canvas, Layout(scene, editing: true), [All], new PaintOptions(true));
        Assert.True(canvas.Of("text").Single().Color.A < 255);
        Assert.Empty(Paint(scene).Of("text"));
    }

    private static RecordingCanvas Paint(MapScene scene, bool blinkOn = true, bool expand = true)
    {
        var canvas = new RecordingCanvas { ExpandCached = expand };
        MapPainter.Paint(canvas, Layout(scene), [All], new PaintOptions(blinkOn));
        return canvas;
    }
}
