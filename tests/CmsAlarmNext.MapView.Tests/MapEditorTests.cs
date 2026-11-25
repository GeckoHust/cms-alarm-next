using System.Drawing;
using CmsAlarmNext.MapView.Editing;
using static CmsAlarmNext.MapView.Tests.Samples;

namespace CmsAlarmNext.MapView.Tests;

/// <summary>MAP-03: lõi sửa bản đồ — đặt, dời, gỡ, thuộc tính, hàng rào, kéo và Esc, hoàn tác / làm lại.</summary>
public sealed class MapEditorTests
{
    private readonly MapEditor _editor = new([Item(1, 0.2, 0.2), Item(2, 0.4, 0.6), Item(3, 0.8, 0.4)]);

    // ───────────── Chọn

    [Fact]
    public void Selecting_replaces_toggles_and_ignores_unknown_items()
    {
        _editor.Select(Key(1), toggle: false);
        _editor.Select(Key(2), toggle: false);
        Assert.Equal([Key(2)], _editor.Selection);
        _editor.Select(Key(1), toggle: true);
        Assert.Equal(2, _editor.Selection.Count);
        _editor.Select(Key(1), toggle: false);
        Assert.Equal(2, _editor.Selection.Count);   // bấm vào mục trong nhóm: giữ nhóm để kéo
        _editor.Select(Key(1), toggle: true);
        Assert.Equal([Key(2)], _editor.Selection);
        _editor.Select(Key(99), toggle: false);
        _editor.SelectMany([Key(1), Key(99)], add: true);
        Assert.Equal([Key(1), Key(2)], _editor.Selection.OrderBy(k => k.Id));
        _editor.SelectOnly(Key(3));
        Assert.Equal([Key(3)], _editor.Selection);
        _editor.SelectAll();
        Assert.Equal(3, _editor.Selection.Count);
        _editor.ClearSelection();
        Assert.Empty(_editor.Selection);
        Assert.False(_editor.CanUndo);   // chọn không phải thay đổi
    }

    // ───────────── Đặt, gỡ

    [Fact]
    public void Placing_clamps_into_the_picture_selects_and_refuses_duplicates()
    {
        Assert.True(_editor.Place(Key(9), new MapVec(1.5, -0.2)));
        Assert.Equal(new MapVec(1, 0), _editor.Items[Key(9)].Position);
        Assert.Equal([Key(9)], _editor.Selection);
        Assert.False(_editor.Place(Key(9), new MapVec(0.5, 0.5)));
        Assert.Equal(("", MapLimits.DefaultIconSize, MapLimits.DefaultFontSize), (_editor.Items[Key(9)].Icon, _editor.Items[Key(9)].IconSize, _editor.Items[Key(9)].LabelFontSize));
    }

    [Theory]
    [InlineData(1, 0.05)]
    [InlineData(7, 0.05)]
    [InlineData(300, 0.05)]
    [InlineData(300, 0.4)]     // bước quá rộng cho số cột: co lại
    [InlineData(300, -0.4)]
    public void Grid_places_every_new_item_inside_without_overlap(int count, double step)
    {
        var keys = Enumerable.Range(100, count).Select(n => Key(n)).ToList();
        Assert.Equal(count, _editor.PlaceGrid([Key(1), .. keys, keys[0]], new MapVec(0.95, 0.02), new MapVec(step, step)));   // bỏ mục đã có và mục lặp
        var placed = keys.Select(k => _editor.Items[k].Position).ToList();
        Assert.All(placed, p => Assert.Equal(p, p.Inside()));
        Assert.Equal(count, placed.Distinct().Count());
        Assert.Equal(keys.ToHashSet(), _editor.Selection);
        Assert.True(_editor.Undo());
        Assert.Equal(3, _editor.Items.Count);   // cả lưới là một bước
        Assert.Equal(0, _editor.PlaceGrid([Key(1)], default, default));
    }

    [Fact]
    public void A_full_map_takes_no_more_items()
    {
        var editor = new MapEditor(Enumerable.Range(0, MapLimits.MaxItems - 1).Select(n => Item(n, 0.5, 0.5)));
        Assert.Equal(1, editor.PlaceGrid([Key(90_000), Key(90_001)], new MapVec(0.5, 0.5), new MapVec(0.1, 0.1)));
        Assert.False(editor.Place(Key(90_002), default));
        Assert.False(editor.BeginFence(Key(90_003), 4));
        Assert.Equal(MapLimits.MaxItems, editor.Items.Count);
    }

    [Fact]
    public void Removing_takes_the_selection_and_clears_it()
    {
        Assert.False(_editor.RemoveSelected());
        _editor.SelectMany([Key(1), Key(3)], add: false);
        Assert.True(_editor.RemoveSelected());
        Assert.Equal([Key(2)], _editor.Items.Keys);
        Assert.Empty(_editor.Selection);
    }

    // ───────────── Thuộc tính

    [Fact]
    public void Properties_apply_to_the_selection_and_are_clamped()
    {
        _editor.SelectMany([Key(1), Key(2)], add: false);
        Assert.True(_editor.SetIcon("door"));
        Assert.True(_editor.SetIconSize(500));
        Assert.True(_editor.SetLabelFontSize(1));
        Assert.True(_editor.SetLabelHidden(true));
        Assert.Equal(("door", 96, 5.0, true), (_editor.Items[Key(2)].Icon, _editor.Items[Key(2)].IconSize, _editor.Items[Key(2)].LabelFontSize, _editor.Items[Key(2)].LabelHidden));
        Assert.Equal(Item(3, 0.8, 0.4), _editor.Items[Key(3)]);
        Assert.False(_editor.SetLabelFontSize(double.NaN));
        Assert.False(_editor.SetIcon("door"));          // không đổi gì ⇒ không thêm bước hoàn tác
        Assert.False(_editor.SetFenceWidth(5));         // không có hàng rào
        Assert.True(_editor.SetIconSize(-3));
        Assert.Equal(12, _editor.Items[Key(1)].IconSize);
        for (var i = 0; i < 5; i++)
        {
            Assert.True(_editor.Undo());
        }

        Assert.False(_editor.CanUndo);
        Assert.False(_editor.IsDirty);
    }

    // ───────────── Dời

    [Fact]
    public void Dragging_is_one_undo_step_and_the_group_keeps_its_shape_at_the_edge()
    {
        _editor.SelectMany([Key(1), Key(2)], add: false);
        Assert.True(_editor.BeginDragItems());
        _editor.DragTo(new MapVec(0.9, 0.9));            // mục 2 ở (0.4, 0.6): cả nhóm chỉ tiến được (0.6, 0.4)
        Near(new MapVec(0.8, 0.6), _editor.Items[Key(1)].Position);
        Near(new MapVec(1, 1), _editor.Items[Key(2)].Position);
        _editor.DragTo(new MapVec(-0.9, -0.9));          // mục 1 ở (0.2, 0.2): cả nhóm chỉ lùi được 0.2
        _editor.EndDrag();

        Near(new MapVec(0, 0), _editor.Items[Key(1)].Position);
        Near(new MapVec(0.2, 0.4), _editor.Items[Key(2)].Position);
        Assert.Equal(new MapVec(0.8, 0.4), _editor.Items[Key(3)].Position);
        Assert.True(_editor.Undo());
        Assert.Equal(new MapVec(0.2, 0.2), _editor.Items[Key(1)].Position);
        Assert.False(_editor.CanUndo);
    }

    [Fact]
    public void Escape_restores_exactly_and_adds_no_undo_step()
    {
        var before = _editor.Items;
        _editor.SelectOnly(Key(1));
        _editor.BeginDragItems();
        _editor.DragTo(new MapVec(0.3, 0.3));
        Assert.True(_editor.IsDirty);
        Assert.False(_editor.BeginDragItems());
        Assert.False(_editor.SetIcon("x"));
        _editor.CancelDrag();
        Assert.Same(before, _editor.Items);
        Assert.Equal((false, false, false), (_editor.IsDirty, _editor.CanUndo, _editor.IsDragging));
    }

    [Fact]
    public void Undo_and_redo_wait_until_the_drag_or_the_drawing_ends()
    {
        _editor.SelectOnly(Key(1));
        _editor.SetIcon("door");
        _editor.SetIcon("fire");
        Assert.True(_editor.Undo());                     // còn cả bước lùi lẫn bước tới
        var before = _editor.Items;
        _editor.BeginDragItems();
        _editor.DragTo(new MapVec(0.3, 0.3));
        Assert.False(_editor.Undo() || _editor.Redo());
        Near(new MapVec(0.5, 0.5), _editor.Items[Key(1)].Position);
        _editor.CancelDrag();
        _editor.BeginFence(Key(2), 4);
        Assert.False(_editor.Undo() || _editor.Redo());
        _editor.CancelFence();
        Assert.Same(before, _editor.Items);
        Assert.True(_editor.Redo());
        Assert.Equal("fire", _editor.Items[Key(1)].Icon);
    }

    [Fact]
    public void A_drag_that_ends_where_it_began_is_not_a_change()
    {
        _editor.SelectOnly(Key(1));
        _editor.BeginDragItems();
        _editor.DragTo(new MapVec(0.3, 0.3));
        _editor.DragTo(default);
        _editor.EndDrag();
        Assert.False(_editor.IsDirty || _editor.CanUndo);
        _editor.EndDrag();                               // gọi thừa không sao
        _editor.DragTo(new MapVec(0.5, 0.5));
        Assert.False(_editor.IsDirty);
        _editor.ClearSelection();
        Assert.False(_editor.BeginDragItems());

        DrawFence(Key(1), (0.1, 0.1), (0.3, 0.1));
        _editor.MarkSaved(_editor.Items);
        var saved = _editor.Items;
        foreach (var begin in new Func<bool>[] { () => _editor.BeginDragLabel(Key(1), new MapVec(0, 0.02)), () => _editor.BeginDragLabel(Key(2), default), () => _editor.BeginDragVertex(Key(1), 0) })
        {
            Assert.True(begin());
            _editor.DragTo(new MapVec(0.1, 0.1));
            Assert.True(_editor.IsDirty);
            _editor.DragTo(default);
            _editor.EndDrag();
            Assert.Same(saved, _editor.Items);           // nhãn mặc định vẫn là mặc định
            Assert.False(_editor.IsDirty);
        }
    }

    [Fact]
    public void Nudge_moves_the_selection_and_stops_at_the_edge()
    {
        _editor.SelectOnly(Key(3));
        Assert.True(_editor.Nudge(new MapVec(0.5, 0)));
        Near(new MapVec(1, 0.4), _editor.Items[Key(3)].Position);
        Assert.False(_editor.Nudge(new MapVec(0.1, 0)));   // đã ở mép
        _editor.ClearSelection();
        Assert.False(_editor.Nudge(new MapVec(0.1, 0)));
    }

    [Theory]
    [InlineData(AlignMode.Left, 0.2, null)]
    [InlineData(AlignMode.CenterX, 0.5, null)]
    [InlineData(AlignMode.Right, 0.8, null)]
    [InlineData(AlignMode.Top, null, 0.2)]
    [InlineData(AlignMode.CenterY, null, 0.4)]
    [InlineData(AlignMode.Bottom, null, 0.6)]
    public void Align_uses_the_edges_of_the_group(AlignMode mode, double? x, double? y)
    {
        _editor.SelectAll();
        Assert.True(_editor.Align(mode));
        Assert.All(_editor.Items.Values, i => Near(new MapVec(x ?? i.Position.X, y ?? i.Position.Y), i.Position));
        Assert.False(_editor.Align(mode));
        _editor.SelectOnly(Key(1));
        Assert.False(_editor.Align(AlignMode.Left));
    }

    [Fact]
    public void Distribute_spreads_the_middle_items_evenly()
    {
        _editor.SelectAll();
        Assert.True(_editor.Distribute(horizontal: true));
        Near(new MapVec(0.5, 0.6), _editor.Items[Key(2)].Position);
        Assert.Equal((0.2, 0.8), (_editor.Items[Key(1)].Position.X, _editor.Items[Key(3)].Position.X));
        Assert.False(_editor.Distribute(horizontal: true));
        Assert.False(_editor.Distribute(horizontal: false));   // theo chiều dọc đã đều sẵn (0.2, 0.4, 0.6)
        Assert.True(_editor.Nudge(new MapVec(0, 0.01)) && _editor.Items[Key(2)].Position.Y > 0.6);
        _editor.SelectMany([Key(1), Key(2)], add: false);
        Assert.False(_editor.Distribute(horizontal: true));
    }

    // ───────────── Nhãn

    [Fact]
    public void Label_drag_starts_from_where_the_label_is_shown()
    {
        _editor.BeginDragLabel(Key(1), new MapVec(0.1, 0));
        _editor.DragTo(new MapVec(0.05, -0.02));
        _editor.EndDrag();
        Near(new MapVec(0.15, -0.02), _editor.Items[Key(1)].LabelOffset!.Value);
        _editor.BeginDragLabel(Key(1), new MapVec(0.15, -0.02));
        _editor.DragTo(new MapVec(5, -5));
        _editor.EndDrag();
        Assert.Equal(new MapVec(1, -1), _editor.Items[Key(1)].LabelOffset);
        _editor.SelectOnly(Key(1));
        Assert.True(_editor.ResetLabels());
        Assert.Null(_editor.Items[Key(1)].LabelOffset);
        Assert.False(_editor.ResetLabels());
        Assert.False(_editor.BeginDragLabel(Key(99), default));
    }

    [Fact]
    public void Effective_label_offset_of_a_fence_is_where_the_default_label_is()
    {
        var fence = Fence(1, SceneState.Normal, "abcd", (0.1, 0.5), (0.3, 0.5));
        var layout = Layout(Scene(fence, Icon(2, 0.5, 0.5, label: "abc")), editing: true);
        var label = layout.Find(Key(1))!.Label!.Value;
        var offset = LabelOffsets.Effective(layout, Key(1));
        Near(new MapVec(0, (label.Y + (label.Height / 2) - 250) / 500), offset, 1e-6);

        // Dời nhãn bằng đúng độ lệch đó thì nhãn đứng yên (không nhảy khi vừa kéo)
        var moved = Layout(Scene(fence with { Fence = fence.Fence! with { LabelOffset = offset } })).Find(Key(1))!.Label!.Value;
        Near(label.Location, moved.Location, 0.01);
        Assert.Equal(default, LabelOffsets.Effective(layout, Key(2)));
        Assert.Equal(default, LabelOffsets.Effective(layout, Key(99)));
        var iconOffset = Icon(3, 0.5, 0.5) with { Label = new SceneLabel("a", false, 10, new MapVec(0.3, 0.1)) };
        Assert.Equal(new MapVec(0.3, 0.1), LabelOffsets.Effective(Layout(Scene(iconOffset)), Key(3)));
    }

    // ───────────── Hàng rào

    [Fact]
    public void Drawing_a_fence_on_a_new_input_places_it_at_the_middle()
    {
        Assert.True(_editor.BeginFence(Key(9), 50));
        Assert.True(_editor.IsDrawingFence);
        Assert.True(_editor.AddFencePoint(new MapVec(0.1, 0.5)));
        Assert.False(_editor.AddFencePoint(new MapVec(0.1, 0.5)));       // nhấp đúp để xong: không thêm điểm trùng
        Assert.True(_editor.AddFencePoint(new MapVec(1.4, 0.5)));        // kẹp vào trong ảnh
        Assert.True(_editor.AddFencePoint(new MapVec(0.2, 0.2)));
        _editor.RemoveLastFencePoint();
        Assert.Equal(Points((0.1, 0.5), (1, 0.5)).AsEnumerable(), _editor.DraftFence);
        Assert.False(_editor.Undo());
        Assert.False(_editor.IsDirty);                                   // đang vẽ chưa phải thay đổi
        Assert.True(_editor.FinishFence());

        var item = _editor.Items[Key(9)];
        Near(new MapVec(0.55, 0.5), item.Position, 1e-6);
        Assert.Equal((MapLimits.MaxFenceWidth, 2, Key(9)), (item.Fence!.Width, item.Fence.Points.Length, _editor.SelectedFence));
        Assert.True(_editor.Undo());
        Assert.False(_editor.Items.ContainsKey(Key(9)));
        Assert.Null(_editor.SelectedFence);
    }

    [Fact]
    public void Redrawing_replaces_the_fence_and_removing_it_brings_the_icon_back()
    {
        DrawFence(Key(1), (0.1, 0.1), (0.3, 0.1));
        Assert.Equal(new MapVec(0.2, 0.2), _editor.Items[Key(1)].Position);   // vị trí biểu tượng giữ nguyên
        DrawFence(Key(1), (0.5, 0.5), (0.6, 0.6), (0.7, 0.5));
        Assert.Equal(3, _editor.Items[Key(1)].Fence!.Points.Length);
        Assert.True(_editor.SetFenceWidth(99));
        Assert.Equal(12, _editor.Items[Key(1)].Fence!.Width);
        Assert.True(_editor.RemoveFences());
        Assert.Null(_editor.Items[Key(1)].Fence);
        Assert.True(_editor.Items.ContainsKey(Key(1)));
    }

    [Fact]
    public void Cancelled_or_too_short_fences_leave_nothing()
    {
        var before = _editor.Items;
        _editor.BeginFence(Key(1), 4);
        _editor.AddFencePoint(new MapVec(0.1, 0.1));
        Assert.False(_editor.FinishFence());
        _editor.BeginFence(Key(9), 4);
        _editor.AddFencePoint(new MapVec(0.1, 0.1));
        _editor.AddFencePoint(new MapVec(0.2, 0.1));
        _editor.CancelFence();
        _editor.RemoveLastFencePoint();
        Assert.False(_editor.FinishFence());
        Assert.False(_editor.AddFencePoint(default));
        Assert.Same(before, _editor.Items);
        foreach (var kind in new[] { SceneItemKind.Output, SceneItemKind.Camera, SceneItemKind.Link })
        {
            Assert.False(_editor.BeginFence(Key(5, kind), 4));
        }
    }

    [Fact]
    public void Fence_points_are_limited()
    {
        _editor.BeginFence(Key(1), 4);
        for (var i = 0; i < MapLimits.MaxFencePoints; i++)
        {
            Assert.True(_editor.AddFencePoint(new MapVec(i / 1000.0, 0.5)));
        }

        Assert.False(_editor.AddFencePoint(new MapVec(0.9, 0.9)));
        _editor.FinishFence();
        Assert.False(_editor.InsertVertex(Key(1), 0, new MapVec(0.5, 0.5)));
    }

    [Fact]
    public void Vertices_can_be_moved_inserted_and_removed()
    {
        DrawFence(Key(1), (0.1, 0.1), (0.5, 0.1), (0.9, 0.1));
        Assert.True(_editor.BeginDragVertex(Key(1), 1));
        _editor.DragTo(new MapVec(0.2, -0.5));
        _editor.EndDrag();
        Near(new MapVec(0.7, 0), _editor.Items[Key(1)].Fence!.Points[1]);

        Assert.True(_editor.InsertVertex(Key(1), 1, new MapVec(0.8, 0.3)));
        Assert.Equal(Points((0.1, 0.1), (0.7, 0), (0.8, 0.3), (0.9, 0.1)).AsEnumerable(), _editor.Items[Key(1)].Fence!.Points);
        Assert.True(_editor.RemoveVertex(Key(1), 0));
        Assert.True(_editor.RemoveVertex(Key(1), 1));
        Assert.Equal(2, _editor.Items[Key(1)].Fence!.Points.Length);
        Assert.False(_editor.RemoveVertex(Key(1), 0));                   // luôn còn hai điểm

        Assert.False(_editor.BeginDragVertex(Key(1), 9));
        Assert.False(_editor.BeginDragVertex(Key(2), 0));
        Assert.False(_editor.InsertVertex(Key(1), 1, default));          // đoạn cuối là 0
        Assert.False(_editor.InsertVertex(Key(1), -1, default));
        Assert.False(_editor.RemoveVertex(Key(1), -1));
    }

    [Fact]
    public void Moving_a_fence_moves_every_point_and_stops_at_the_edge()
    {
        DrawFence(Key(1), (0.1, 0.1), (0.5, 0.3));
        _editor.SelectOnly(Key(1));
        _editor.BeginDragItems();
        _editor.DragTo(new MapVec(0.9, 0.1));
        _editor.EndDrag();
        Near(new MapVec(0.6, 0.2), _editor.Items[Key(1)].Fence!.Points[0]);
        Near(new MapVec(1, 0.4), _editor.Items[Key(1)].Fence!.Points[1]);
        Near(new MapVec(0.7, 0.3), _editor.Items[Key(1)].Position);       // vị trí biểu tượng đi theo
    }

    [Fact]
    public void Align_ignores_fences()
    {
        DrawFence(Key(1), (0.1, 0.1), (0.5, 0.3));
        _editor.SelectAll();
        Assert.True(_editor.Align(AlignMode.Left));
        Assert.Equal(new MapVec(0.2, 0.2), _editor.Items[Key(1)].Position);
        Near(new MapVec(0.4, 0.4), _editor.Items[Key(3)].Position);
    }

    // ───────────── Hoàn tác

    [Fact]
    public void Undo_returns_to_the_very_first_state_and_redo_comes_back()
    {
        var start = _editor.Items;
        _editor.Place(Key(9), new MapVec(0.5, 0.5));
        DrawFence(Key(1), (0.1, 0.1), (0.2, 0.2));
        _editor.SelectAll();
        _editor.RemoveSelected();
        var end = _editor.Items;

        while (_editor.Undo())
        {
        }

        Assert.Same(start, _editor.Items);
        Assert.False(_editor.IsDirty);
        while (_editor.Redo())
        {
        }

        Assert.Same(end, _editor.Items);
        Assert.True(_editor.Undo());
        _editor.SelectOnly(Key(2));
        _editor.SetIcon("door");
        Assert.False(_editor.CanRedo);   // đã rẽ nhánh
    }

    [Fact]
    public void Saving_marks_the_current_state_and_undo_past_it_is_dirty_again()
    {
        _editor.Place(Key(9), new MapVec(0.5, 0.5));
        Assert.True(_editor.IsDirty);
        _editor.MarkSaved(_editor.Items);
        Assert.False(_editor.IsDirty);
        Assert.True(_editor.Undo());
        Assert.True(_editor.IsDirty);
        Assert.True(_editor.Redo());
        Assert.False(_editor.IsDirty);
    }

    [Fact]
    public void Changes_made_while_a_save_is_running_stay_unsaved()
    {
        _editor.Place(Key(9), new MapVec(0.5, 0.5));
        var sent = _editor.Items;
        _editor.SetIcon("door");
        _editor.MarkSaved(sent);
        Assert.True(_editor.IsDirty);
        Assert.True(_editor.Undo());
        Assert.False(_editor.IsDirty);
    }

    [Fact]
    public void Undo_history_is_bounded()
    {
        _editor.SelectOnly(Key(1));
        for (var i = 0; i < 300; i++)
        {
            Assert.True(_editor.SetIcon($"i{i}"));
        }

        var steps = 0;
        while (_editor.Undo())
        {
            steps++;
        }

        Assert.Equal(200, steps);
    }

    [Fact]
    public void Undo_drops_selected_items_that_no_longer_exist()
    {
        _editor.Place(Key(9), new MapVec(0.5, 0.5));
        Assert.True(_editor.Undo());
        Assert.Empty(_editor.Selection);
        Assert.False(_editor.RemoveSelected());
    }

    [Fact]
    public void Every_visible_change_raises_the_event()
    {
        var events = 0;
        _editor.Changed += (_, _) => events++;
        void Raises(Action action)
        {
            var before = events;
            action();
            Assert.True(events > before);
        }

        Raises(() => _editor.SelectOnly(Key(1)));
        Raises(() => _editor.SetIcon("x"));
        Raises(() => _editor.Undo());
        Raises(() => _editor.Redo());
        _editor.BeginDragItems();
        Raises(() => _editor.DragTo(new MapVec(0.1, 0)));
        Raises(_editor.CancelDrag);
        Raises(() => _editor.BeginFence(Key(1), 4));
        Raises(() => _editor.AddFencePoint(default));
        Raises(_editor.RemoveLastFencePoint);
        Raises(_editor.CancelFence);
        Raises(() => _editor.MarkSaved(_editor.Items));
    }

    private static EditItem Item(int n, double x, double y) => EditItem.Create(Key(n), new MapVec(x, y));

    private void DrawFence(SceneKey key, params (double X, double Y)[] points)
    {
        Assert.True(_editor.BeginFence(key, 4));
        foreach (var (x, y) in points)
        {
            Assert.True(_editor.AddFencePoint(new MapVec(x, y)));
        }

        Assert.True(_editor.FinishFence());
    }
}
