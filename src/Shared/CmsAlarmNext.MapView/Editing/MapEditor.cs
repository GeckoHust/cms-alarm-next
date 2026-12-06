using System.Collections.Immutable;
using System.Drawing;

namespace CmsAlarmNext.MapView.Editing;

/// <summary>Một mục trong bản đang sửa.</summary>
/// <param name="Icon">Trống = icon mặc định theo loại.</param>
public sealed record EditItem(
    SceneKey Key, MapVec Position, string Icon, int IconSize, bool LabelHidden, double LabelFontSize, MapVec? LabelOffset, SceneFence? Fence)
{
    public static EditItem Create(SceneKey key, MapVec position) =>
        new(key, position.Inside(), string.Empty, MapLimits.DefaultIconSize, false, MapLimits.DefaultFontSize, null, null);

    /// <summary>Nón góc nhìn — chỉ camera; null = không có (MAP-07).</summary>
    public SceneCone? Cone { get; init; }
}

public enum AlignMode
{
    Left,
    CenterX,
    Right,
    Top,
    CenterY,
    Bottom,
}

/// <summary>
/// Lõi sửa một bản đồ: bản đang sửa (bất biến, đổi là thay bản mới), mục đang chọn, hoàn tác / làm lại, kéo thả, vẽ hàng rào. Không biết chuột, control hay nơi lưu. Chỉ dùng trên
/// luồng giao diện.
/// </summary>
public sealed class MapEditor
{
    private const int MaxUndo = 200;

    private readonly List<ImmutableDictionary<SceneKey, EditItem>> _undo = [];
    private readonly List<ImmutableDictionary<SceneKey, EditItem>> _redo = [];
    private ImmutableDictionary<SceneKey, EditItem> _items;
    private ImmutableDictionary<SceneKey, EditItem> _saved;
    private ImmutableHashSet<SceneKey> _selection = [];
    private Drag? _drag;
    private FenceDraft? _fence;

    public MapEditor(IEnumerable<EditItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = _saved = items.ToImmutableDictionary(i => i.Key);
    }

    /// <summary>Bản đang sửa hoặc mục đang chọn vừa đổi.</summary>
    public event EventHandler? Changed;

    public ImmutableDictionary<SceneKey, EditItem> Items => _items;

    public IReadOnlySet<SceneKey> Selection => _selection;

    /// <summary>Hàng rào hiện đỉnh để sửa: đang chọn đúng một mục có hàng rào.</summary>
    public SceneKey? SelectedFence => _selection.Count == 1 && _items.GetValueOrDefault(_selection.First())?.Fence is not null ? _selection.First() : null;

    /// <summary>Camera hiện tay cầm xoay: đang chọn đúng một camera có nón.</summary>
    public SceneKey? SelectedCone => _selection.Count == 1 && _items.GetValueOrDefault(_selection.First()) is { Cone: not null } item ? item.Key : null;

    /// <summary>Có thay đổi chưa lưu. Hoàn tác về đúng bản đã lưu thì hết.</summary>
    public bool IsDirty => !ReferenceEquals(_items, _saved);

    public bool CanUndo => _undo.Count > 0 && !IsBusy;

    public bool CanRedo => _redo.Count > 0 && !IsBusy;

    public bool IsDragging => _drag is not null;

    public bool IsDrawingFence => _fence is not null;

    /// <summary>Điểm hàng rào đang vẽ.</summary>
    public ImmutableArray<MapVec> DraftFence => _fence?.Points ?? [];

    private bool IsBusy => _drag is not null || _fence is not null;

    // ───────────── Chọn

    /// <param name="toggle">Ctrl: thêm / bớt; false: chỉ chọn mục này (mục đang nằm trong nhóm chọn thì giữ cả nhóm để kéo).</param>
    public void Select(SceneKey key, bool toggle)
    {
        if (!_items.ContainsKey(key))
        {
            return;
        }

        if (toggle)
        {
            SetSelection(_selection.Contains(key) ? _selection.Remove(key) : _selection.Add(key));
        }
        else if (!_selection.Contains(key))
        {
            SetSelection([key]);
        }
    }

    /// <param name="add">Ctrl: thêm vào nhóm đang chọn.</param>
    public void SelectMany(IEnumerable<SceneKey> keys, bool add)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var known = keys.Where(_items.ContainsKey);
        SetSelection(add ? _selection.Union(known) : [.. known]);
    }

    public void SelectOnly(SceneKey key) => SelectMany([key], add: false);

    public void SelectAll() => SetSelection([.. _items.Keys]);

    public void ClearSelection() => SetSelection([]);

    // ───────────── Đặt, gỡ

    /// <summary>Đặt một mục. false = đã có trên bản đồ, hoặc bản đồ đầy.</summary>
    public bool Place(SceneKey key, MapVec at)
    {
        if (IsBusy || _items.ContainsKey(key) || _items.Count >= MapLimits.MaxItems)
        {
            return false;
        }

        Commit(_items.Add(key, EditItem.Create(key, at)));
        SetSelection([key]);
        return true;
    }

    /// <summary>Đặt nhiều mục theo lưới quanh một điểm (bỏ qua mục đã có), chọn các mục vừa đặt. Trả số mục đã đặt.</summary>
    /// <param name="step">Khoảng cách giữa hai mục; tự co lại để cả lưới nằm trong ảnh.</param>
    public int PlaceGrid(IReadOnlyList<SceneKey> keys, MapVec center, MapVec step)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (IsBusy)
        {
            return 0;
        }

        var added = keys.Distinct().Where(k => !_items.ContainsKey(k)).Take(MapLimits.MaxItems - _items.Count).ToList();
        if (added.Count == 0)
        {
            return 0;
        }

        var columns = (int)Math.Ceiling(Math.Sqrt(added.Count));
        var rows = (added.Count + columns - 1) / columns;
        var (stepX, startX) = Axis(columns, center.X, step.X);
        var (stepY, startY) = Axis(rows, center.Y, step.Y);
        Commit(_items.AddRange(added.Select((k, i) =>
            KeyValuePair.Create(k, EditItem.Create(k, new MapVec(startX + (i % columns * stepX), startY + (i / columns * stepY)))))));
        SetSelection([.. added]);
        return added.Count;
    }

    /// <summary>Gỡ các mục đang chọn khỏi bản đồ.</summary>
    public bool RemoveSelected()
    {
        if (IsBusy || _selection.Count == 0)
        {
            return false;
        }

        Commit(_items.RemoveRange(_selection));
        return true;
    }

    // ───────────── Thuộc tính của các mục đang chọn

    /// <param name="icon">Trống = mặc định theo loại.</param>
    public bool SetIcon(string icon) => Update(i => i with { Icon = icon });

    public bool SetIconSize(int size) => Update(i => i with { IconSize = Math.Clamp(size, MapLimits.MinIconSize, MapLimits.MaxIconSize) });

    public bool SetLabelHidden(bool hidden) => Update(i => i with { LabelHidden = hidden });

    public bool SetLabelFontSize(double size) =>
        !double.IsNaN(size) && Update(i => i with { LabelFontSize = Math.Clamp(size, MapLimits.MinFontSize, MapLimits.MaxFontSize) });

    /// <summary>Đưa nhãn về vị trí mặc định (nhãn biểu tượng và nhãn hàng rào).</summary>
    public bool ResetLabels() => Update(i => i with { LabelOffset = null, Fence = i.Fence is { } f ? f with { LabelOffset = null } : null });

    public bool SetFenceWidth(int width) =>
        Update(i => i.Fence is { } f ? i with { Fence = f with { Width = Math.Clamp(width, MapLimits.MinFenceWidth, MapLimits.MaxFenceWidth) } } : i);

    /// <summary>Bỏ hàng rào của các mục đang chọn — biểu tượng hiện lại ở vị trí của mục.</summary>
    public bool RemoveFences() => Update(i => i with { Fence = null });

    /// <summary>Bật / tắt nón góc nhìn cho các camera đang chọn (bật: hướng 0°, góc nhìn mặc định; đã có thì giữ).</summary>
    public bool SetCone(bool on) => Update(i => i.Key.Kind != SceneItemKind.Camera
        ? i
        : i with { Cone = on ? i.Cone ?? new SceneCone(0, MapLimits.DefaultViewAngle) : null });

    /// <summary>Đổi hướng các camera đang chọn có nón.</summary>
    public bool SetConeDirection(int direction) => Update(i => i.Cone is { } cone ? i with { Cone = cone with { Direction = SceneCone.Normalize(direction) } } : i);

    /// <summary>Đổi góc nhìn các camera đang chọn có nón (kẹp vào giới hạn).</summary>
    public bool SetConeViewAngle(int angle) =>
        Update(i => i.Cone is { } cone ? i with { Cone = cone with { ViewAngle = Math.Clamp(angle, MapLimits.MinViewAngle, MapLimits.MaxViewAngle) } } : i);

    /// <summary>Dời các mục đang chọn (phím mũi tên); cả nhóm dừng ở mép ảnh.</summary>
    public bool Nudge(MapVec delta) => !IsBusy && _selection.Count > 0 && Commit(Moved(_items, _selection, delta));

    /// <summary>Căn các biểu tượng đang chọn (không tính hàng rào) theo mép / giữa của nhóm. Cần ít nhất hai.</summary>
    public bool Align(AlignMode mode)
    {
        var icons = SelectedIcons();
        if (IsBusy || icons.Count < 2)
        {
            return false;
        }

        var (minX, maxX) = (icons.Min(i => i.Position.X), icons.Max(i => i.Position.X));
        var (minY, maxY) = (icons.Min(i => i.Position.Y), icons.Max(i => i.Position.Y));
        return Commit(_items.SetItems(icons.Select(i => KeyValuePair.Create(i.Key, i with
        {
            Position = mode switch
            {
                AlignMode.Left => i.Position with { X = minX },
                AlignMode.CenterX => i.Position with { X = (minX + maxX) / 2 },
                AlignMode.Right => i.Position with { X = maxX },
                AlignMode.Top => i.Position with { Y = minY },
                AlignMode.CenterY => i.Position with { Y = (minY + maxY) / 2 },
                _ => i.Position with { Y = maxY },
            },
        }))));
    }

    /// <summary>Giãn đều các biểu tượng đang chọn giữa hai mục ngoài cùng. Cần ít nhất ba.</summary>
    public bool Distribute(bool horizontal)
    {
        double Coordinate(EditItem i) => horizontal ? i.Position.X : i.Position.Y;
        var icons = SelectedIcons().OrderBy(Coordinate).ThenBy(i => i.Key.Id).ThenBy(i => i.Key.Index).ToList();
        if (IsBusy || icons.Count < 3)
        {
            return false;
        }

        var first = Coordinate(icons[0]);
        var step = (Coordinate(icons[^1]) - first) / (icons.Count - 1);
        return Commit(_items.SetItems(icons.Select((item, n) =>
        {
            var value = n == icons.Count - 1 ? Coordinate(item) : first + (n * step);
            return KeyValuePair.Create(item.Key, item with { Position = horizontal ? item.Position with { X = value } : item.Position with { Y = value } });
        })));
    }

    // ───────────── Kéo: Begin… → DragTo (nhiều lần, độ dời tính từ lúc bắt đầu) → EndDrag (một bước hoàn tác) hoặc CancelDrag

    /// <summary>Kéo các mục đang chọn.</summary>
    public bool BeginDragItems() => _selection.Count > 0 && Begin(delta => Moved(_drag!.Before, _selection, delta));

    /// <param name="effectiveOffset">Độ lệch đang hiện của nhãn (<see cref="LabelOffsets.Effective"/>) — nhãn ở vị trí mặc định chưa có độ lệch lưu.</param>
    public bool BeginDragLabel(SceneKey key, MapVec effectiveOffset) => _items.ContainsKey(key) && Begin(delta =>
    {
        var item = _drag!.Before[key];
        var offset = new MapVec(Math.Clamp(effectiveOffset.X + delta.X, -1, 1), Math.Clamp(effectiveOffset.Y + delta.Y, -1, 1));
        return _drag.Before.SetItem(key, item.Fence is { } fence ? item with { Fence = fence with { LabelOffset = offset } } : item with { LabelOffset = offset });
    });

    public bool BeginDragVertex(SceneKey key, int vertex) =>
        _items.GetValueOrDefault(key)?.Fence is { } fence && vertex >= 0 && vertex < fence.Points.Length && Begin(delta =>
        {
            var before = _drag!.Before[key];
            var points = before.Fence!.Points;
            return _drag.Before.SetItem(key, before with { Fence = before.Fence with { Points = points.SetItem(vertex, (points[vertex] + delta).Inside()) } });
        });

    /// <summary>Kéo tay cầm xoay của một camera có nón: <see cref="RotateTo"/> nhiều lần → <see cref="EndDrag"/> (một bước hoàn tác).</summary>
    public bool BeginRotate(SceneKey key)
    {
        if (_items.GetValueOrDefault(key)?.Cone is null || !Begin(_ => _drag!.Before))
        {
            return false;
        }

        _drag = _drag! with { Rotate = key };
        return true;
    }

    public void RotateTo(int direction)
    {
        if (_drag is { Rotate: { } key } drag && drag.Before[key] is { Cone: { } cone } before)
        {
            var normalized = SceneCone.Normalize(direction);
            _items = normalized == cone.Direction ? drag.Before : drag.Before.SetItem(key, before with { Cone = cone with { Direction = normalized } });
            OnChanged();
        }
    }

    public void DragTo(MapVec delta)
    {
        if (_drag is { } drag)
        {
            _items = delta == default ? drag.Before : drag.Apply(delta);
            OnChanged();
        }
    }

    public void EndDrag()
    {
        if (_drag is { } drag)
        {
            _drag = null;
            var after = _items;
            _items = drag.Before;
            if (!Commit(after))
            {
                OnChanged();
            }
        }
    }

    /// <summary>Esc khi đang kéo: trở lại đúng như trước khi kéo.</summary>
    public void CancelDrag()
    {
        if (_drag is { } drag)
        {
            _drag = null;
            _items = drag.Before;
            OnChanged();
        }
    }

    // ───────────── Hàng rào

    /// <summary>Bắt đầu vẽ hàng rào cho một đầu vào (đã hoặc chưa có trên bản đồ).</summary>
    public bool BeginFence(SceneKey key, int width)
    {
        if (IsBusy || key.Kind != SceneItemKind.Input || (!_items.ContainsKey(key) && _items.Count >= MapLimits.MaxItems))
        {
            return false;
        }

        _fence = new FenceDraft(key, Math.Clamp(width, MapLimits.MinFenceWidth, MapLimits.MaxFenceWidth), []);
        OnChanged();
        return true;
    }

    /// <summary>Thêm điểm (kẹp vào trong ảnh). false = không đang vẽ, trùng điểm trước (nhấp đúp), hoặc đủ số điểm.</summary>
    public bool AddFencePoint(MapVec point)
    {
        point = point.Inside();
        if (_fence is not { } draft || draft.Points.Length >= MapLimits.MaxFencePoints || (draft.Points.Length > 0 && draft.Points[^1] == point))
        {
            return false;
        }

        _fence = draft with { Points = draft.Points.Add(point) };
        OnChanged();
        return true;
    }

    /// <summary>Bỏ điểm cuối; hết điểm thì vẫn đang vẽ.</summary>
    public void RemoveLastFencePoint()
    {
        if (_fence is { Points.Length: > 0 } draft)
        {
            _fence = draft with { Points = draft.Points.RemoveAt(draft.Points.Length - 1) };
            OnChanged();
        }
    }

    /// <summary>Xong: từ hai điểm trở lên thì thành hàng rào (thay hàng rào cũ), ít hơn thì bỏ. true = đã tạo.</summary>
    public bool FinishFence()
    {
        if (_fence is not { } draft)
        {
            return false;
        }

        _fence = null;
        if (draft.Points.Length < MapLimits.MinFencePoints)
        {
            OnChanged();
            return false;
        }

        var item = _items.GetValueOrDefault(draft.Key) ?? EditItem.Create(draft.Key, Middle(draft.Points));
        Commit(_items.SetItem(draft.Key, item with { Fence = new SceneFence(draft.Points, draft.Width, null) }));
        SetSelection([draft.Key]);
        return true;
    }

    public void CancelFence()
    {
        if (_fence is not null)
        {
            _fence = null;
            OnChanged();
        }
    }

    /// <summary>Thêm đỉnh vào một đoạn.</summary>
    public bool InsertVertex(SceneKey key, int segment, MapVec point) =>
        !IsBusy && _items.GetValueOrDefault(key) is { Fence: { } fence } item && segment >= 0 && segment < fence.Points.Length - 1 && fence.Points.Length < MapLimits.MaxFencePoints
        && Commit(_items.SetItem(key, item with { Fence = fence with { Points = fence.Points.Insert(segment + 1, point.Inside()) } }));

    /// <summary>Bỏ một đỉnh; hàng rào luôn còn ít nhất hai điểm.</summary>
    public bool RemoveVertex(SceneKey key, int vertex) =>
        !IsBusy && _items.GetValueOrDefault(key) is { Fence: { } fence } item && vertex >= 0 && vertex < fence.Points.Length && fence.Points.Length > MapLimits.MinFencePoints
        && Commit(_items.SetItem(key, item with { Fence = fence with { Points = fence.Points.RemoveAt(vertex) } }));

    // ───────────── Hoàn tác

    public bool Undo() => !IsBusy && Step(_undo, _redo);

    public bool Redo() => !IsBusy && Step(_redo, _undo);

    /// <summary>Đã lưu xong <paramref name="saved"/> — bản đã gửi đi lưu, không phải bản hiện tại: sửa tiếp trong lúc đang lưu vẫn là chưa lưu. Vẫn hoàn tác được về trước khi lưu.</summary>
    public void MarkSaved(ImmutableDictionary<SceneKey, EditItem> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        _saved = saved;
        OnChanged();
    }

    private bool Step(List<ImmutableDictionary<SceneKey, EditItem>> from, List<ImmutableDictionary<SceneKey, EditItem>> to)
    {
        if (from.Count == 0)
        {
            return false;
        }

        to.Add(_items);
        _items = from[^1];
        from.RemoveAt(from.Count - 1);
        DropMissingSelection();
        OnChanged();
        return true;
    }

    /// <summary>false = không đổi gì (không thêm bước hoàn tác).</summary>
    private bool Commit(ImmutableDictionary<SceneKey, EditItem> next)
    {
        if (ReferenceEquals(next, _items))
        {
            return false;
        }

        _undo.Add(_items);
        if (_undo.Count > MaxUndo)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        _items = next;
        DropMissingSelection();
        OnChanged();
        return true;
    }

    private bool Update(Func<EditItem, EditItem> change)
    {
        if (IsBusy)
        {
            return false;
        }

        var next = _items;
        foreach (var key in _selection)
        {
            var (before, after) = (_items[key], change(_items[key]));
            // So theo nội dung của record; hàng rào không đổi thì change trả chính nó
            if (after != before)
            {
                next = next.SetItem(key, after);
            }
        }

        return Commit(next);
    }

    private bool Begin(Func<MapVec, ImmutableDictionary<SceneKey, EditItem>> apply)
    {
        if (IsBusy)
        {
            return false;
        }

        _drag = new Drag(_items, apply);
        return true;
    }

    private List<EditItem> SelectedIcons() => [.. _selection.Select(k => _items[k]).Where(i => i.Fence is null)];

    private void SetSelection(ImmutableHashSet<SceneKey> selection)
    {
        if (!_selection.SetEquals(selection))
        {
            _selection = selection;
            OnChanged();
        }
    }

    private void DropMissingSelection() => _selection = [.. _selection.Where(_items.ContainsKey)];

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>Dời cả nhóm; độ dời bị kẹp chung để giữ nguyên hình của nhóm và không mục nào ra ngoài ảnh.</summary>
    private static ImmutableDictionary<SceneKey, EditItem> Moved(ImmutableDictionary<SceneKey, EditItem> items, IEnumerable<SceneKey> keys, MapVec delta)
    {
        var moving = keys.Select(k => items[k]).ToList();
        var points = moving.SelectMany(i => i.Fence is { } f ? f.Points : [i.Position]).ToList();
        if (points.Count == 0)
        {
            return items;
        }

        var dx = Math.Clamp(delta.X, -points.Min(p => p.X), 1 - points.Max(p => p.X));
        var dy = Math.Clamp(delta.Y, -points.Min(p => p.Y), 1 - points.Max(p => p.Y));
        var move = new MapVec(dx, dy);
        return move == default
            ? items
            : items.SetItems(moving.Select(i => KeyValuePair.Create(i.Key, i with
            {
                // Vị trí biểu tượng đi theo hàng rào (hiện lại khi bỏ hàng rào)
                Position = (i.Position + move).Inside(),
                Fence = i.Fence is { } f ? f with { Points = [.. f.Points.Select(p => (p + move).Inside())] } : null,
            })));
    }

    private static (double Step, double Start) Axis(int count, double center, double step)
    {
        step = Math.Min(Math.Abs(step), 1.0 / count);
        var length = step * (count - 1);
        return (step, Math.Clamp(center - (length / 2), 0, 1 - length));
    }

    private static MapVec Middle(ImmutableArray<MapVec> points)
    {
        var middle = FenceGeometry.Midpoint(points.Select(p => new PointF((float)p.X, (float)p.Y)).ToArray());
        return new MapVec(middle.X, middle.Y);
    }

    /// <param name="Rotate">Camera đang xoay (kéo tay cầm); null = kéo theo độ dời.</param>
    private sealed record Drag(ImmutableDictionary<SceneKey, EditItem> Before, Func<MapVec, ImmutableDictionary<SceneKey, EditItem>> Apply, SceneKey? Rotate = null);

    private sealed record FenceDraft(SceneKey Key, int Width, ImmutableArray<MapVec> Points);
}

/// <summary>Độ lệch nhãn đang hiện trên màn hình.</summary>
public static class LabelOffsets
{
    /// <summary>
    /// Độ lệch của nhãn như đang thấy: biểu tượng chưa dời nhãn là (0, 0); hàng rào chưa dời nhãn là độ lệch từ điểm giữa tới tâm nhãn mặc định. Dùng làm gốc khi bắt đầu kéo nhãn — nếu
    /// lấy (0, 0) thì nhãn hàng rào nhảy khi vừa kéo.
    /// </summary>
    public static MapVec Effective(MapLayout layout, SceneKey key)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Find(key) is not { } item)
        {
            return default;
        }

        if (!item.HasFence)
        {
            return item.Item.Label.Offset ?? default;
        }

        if (item.Item.Fence!.LabelOffset is { } offset)
        {
            return offset;
        }

        if (item.Label is not { } label)
        {
            return default;
        }

        var image = layout.Viewport.ImageBounds;
        return new MapVec((label.X + (label.Width / 2) - item.Center.X) / image.Width, (label.Y + (label.Height / 2) - item.Center.Y) / image.Height);
    }
}
