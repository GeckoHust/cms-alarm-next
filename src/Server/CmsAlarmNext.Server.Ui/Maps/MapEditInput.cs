using System.Collections.Immutable;
using CmsAlarmNext.MapView;
using CmsAlarmNext.MapView.Editing;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>
/// Chuột / phím của khung vẽ khi sửa (MAP-05) — chỉ dịch thao tác thành lệnh của <see cref="MapEditor"/>; không giữ bản đang sửa. Bấm chọn, Ctrl+bấm thêm / bớt, kéo mục / nhãn / đỉnh,
/// kéo nền trống = khung chọn, chuột giữa hoặc Space + kéo = dời khung nhìn; vẽ hàng rào: nhấp thêm điểm, đúp / Enter xong, chuột phải bỏ điểm cuối, Esc huỷ.
/// </summary>
internal sealed class MapEditInput(MapCanvas canvas, MapEditor editor)
{
    private const int DragThreshold = 4;
    private const int NudgePixels = 1;
    private const int NudgePixelsLarge = 10;

    private Pending _pending;
    private MapHit _hit = MapHit.None;
    private Point _down;
    private Point _panFrom;
    private bool _moved;
    private bool _additive;
    private bool _space;

    private enum Pending
    {
        None,
        Click,
        DragItems,
        DragLabel,
        DragVertex,

        /// <summary>Kéo tay cầm xoay của camera (MAP-07).</summary>
        Rotate,
        Band,
        Pan,
    }

    public MapEditor Editor => editor;

    /// <summary>Khung chọn đang kéo (toạ độ màn hình).</summary>
    public RectangleF? Band { get; private set; }

    /// <summary>Con trỏ khi đang vẽ hàng rào (đoạn nối từ điểm cuối).</summary>
    public PointF? Cursor { get; private set; }

    public PaintOptions Paint(bool blinkOn)
    {
        var viewport = canvas.Viewport;
        var draft = editor.DraftFence.Select(viewport.ToScreen).ToImmutableArray();
        var tool = draft.IsEmpty && Band is null ? null : new ToolOverlay(draft, editor.IsDrawingFence ? Cursor : null, Band);
        return new PaintOptions(blinkOn, editor.Selection, editor.SelectedFence, tool, editor.SelectedCone);
    }

    public void MouseDown(MouseEventArgs e)
    {
        var point = (PointF)e.Location;
        if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && _space))
        {
            Start(Pending.Pan, e.Location, MapHit.None);
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            if (editor.IsDrawingFence)
            {
                editor.RemoveLastFencePoint();
            }
            else if (Test(point) is { Kind: HitKind.Vertex } vertex)
            {
                editor.RemoveVertex(vertex.Key, vertex.Index);
            }

            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var ctrl = (Control.ModifierKeys & Keys.Control) != 0;
        var shift = (Control.ModifierKeys & Keys.Shift) != 0;
        if (editor.IsDrawingFence)
        {
            // Lần nhấn thứ hai của nhấp đúp: xong (điểm đã thêm ở lần nhấn đầu)
            if (e.Clicks >= 2)
            {
                editor.FinishFence();
            }
            else
            {
                editor.AddFencePoint(canvas.Viewport.ToMap(point));
            }

            return;
        }

        var hit = Test(point);
        if (e.Clicks >= 2)
        {
            if (hit is { Kind: HitKind.Fence } line && line.Key == editor.SelectedFence)
            {
                editor.InsertVertex(line.Key, line.Index, canvas.Viewport.ToMap(point));
            }

            return;
        }

        switch (hit.Kind)
        {
            case HitKind.Vertex:
                Start(Pending.DragVertex, e.Location, hit);
                break;
            case HitKind.Rotate:
                Start(Pending.Rotate, e.Location, hit);
                break;
            case HitKind.Label:
                editor.Select(hit.Key, toggle: ctrl);
                // Bản đồ GIS: nhãn không có độ lệch (luật GIS) ⇒ kéo nhãn là kéo cả mục
                Start(ctrl ? Pending.Click : canvas.IsGeo ? Pending.DragItems : Pending.DragLabel, e.Location, hit);
                break;
            case HitKind.Icon or HitKind.Fence:
                editor.Select(hit.Key, toggle: ctrl);
                Start(ctrl ? Pending.Click : Pending.DragItems, e.Location, hit);
                break;
            default:
                _additive = ctrl || shift;
                Start(Pending.Band, e.Location, hit);
                break;
        }
    }

    public void MouseMove(MouseEventArgs e)
    {
        if (editor.IsDrawingFence)
        {
            Cursor = e.Location;
            canvas.Invalidate();
        }

        if (_pending == Pending.None)
        {
            return;
        }

        if (!_moved && Math.Abs(e.X - _down.X) < DragThreshold && Math.Abs(e.Y - _down.Y) < DragThreshold)
        {
            return;
        }

        var first = !_moved;
        _moved = true;
        switch (_pending)
        {
            case Pending.Pan:
                canvas.PanBy(e.X - _panFrom.X, e.Y - _panFrom.Y);
                _panFrom = e.Location;
                break;
            case Pending.Band:
                Band = RectangleF.FromLTRB(Math.Min(_down.X, e.X), Math.Min(_down.Y, e.Y), Math.Max(_down.X, e.X), Math.Max(_down.Y, e.Y));
                canvas.Invalidate();
                break;
            case Pending.DragItems or Pending.DragLabel or Pending.DragVertex:
                if (first && !BeginDrag())
                {
                    _pending = Pending.None;
                    return;
                }

                editor.DragTo(canvas.Viewport.ToMap(e.Location) - canvas.Viewport.ToMap(_down));
                break;
            case Pending.Rotate:
                if ((first && !editor.BeginRotate(_hit.Key)) || canvas.SceneLayout.Find(_hit.Key) is not { } camera)
                {
                    _pending = Pending.None;
                    return;
                }

                // Làm tròn 1°, giữ Shift ⇒ bước 15°
                editor.RotateTo(ConeGeometry.Rotation(camera.Center, e.Location, (Control.ModifierKeys & Keys.Shift) != 0));
                break;
        }
    }

    public void MouseUp(MouseEventArgs e)
    {
        if (e.Button is not (MouseButtons.Left or MouseButtons.Middle) || _pending == Pending.None)
        {
            return;
        }

        var (pending, moved) = (_pending, _moved);
        _pending = Pending.None;
        switch (pending)
        {
            case Pending.DragItems or Pending.DragLabel or Pending.DragVertex or Pending.Rotate when moved:
                editor.EndDrag();
                break;
            case Pending.Band when moved && Band is { } band:
                editor.SelectMany(HitTester.Inside(canvas.SceneLayout, band), _additive);
                break;
            case Pending.Band when !_additive:
                // Bấm nền trống: bỏ chọn
                editor.ClearSelection();
                break;
        }

        Band = null;
        canvas.Invalidate();
    }

    /// <summary>Mất chuột giữa chừng (hộp thoại bật lên): bỏ thao tác đang kéo, không coi là thả.</summary>
    public void CaptureLost()
    {
        if (_pending is Pending.DragItems or Pending.DragLabel or Pending.DragVertex or Pending.Rotate && _moved)
        {
            editor.CancelDrag();
        }

        _pending = Pending.None;
        Band = null;
        canvas.Invalidate();
    }

    /// <summary>true = đã xử lý phím.</summary>
    public bool KeyDown(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var modifiers = keyData & Keys.Modifiers;
        switch (key)
        {
            case Keys.Space when modifiers == Keys.None:
                _space = true;
                return true;
            case Keys.Escape:
                if (editor.IsDragging)
                {
                    editor.CancelDrag();
                    _pending = Pending.None;
                }
                else if (editor.IsDrawingFence)
                {
                    editor.CancelFence();
                }
                else
                {
                    editor.ClearSelection();
                }

                return true;
            case Keys.Enter when editor.IsDrawingFence:
                editor.FinishFence();
                return true;
            case Keys.Delete when modifiers == Keys.None:
                editor.RemoveSelected();
                return true;
            case Keys.Z when modifiers == Keys.Control:
                editor.Undo();
                return true;
            case Keys.Y when modifiers == Keys.Control:
            case Keys.Z when modifiers == (Keys.Control | Keys.Shift):
                editor.Redo();
                return true;
            case Keys.A when modifiers == Keys.Control:
                editor.SelectAll();
                return true;
            case Keys.Left or Keys.Right or Keys.Up or Keys.Down when editor.Selection.Count > 0 && modifiers is Keys.None or Keys.Shift:
                Nudge(key, modifiers == Keys.Shift ? NudgePixelsLarge : NudgePixels);
                return true;
            default:
                return false;
        }
    }

    public void KeyUp(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Space)
        {
            _space = false;
        }
    }

    /// <summary>Thả các đối tượng từ danh sách "Chưa đặt" tại điểm màn hình.</summary>
    public int Drop(IReadOnlyList<SceneKey> keys, Point at)
    {
        var center = canvas.Viewport.ToMap(at).Inside();
        return editor.PlaceGrid(keys, center, MapEditBridge.GridStep(canvas.Viewport, canvas.DeviceDpi / 96.0));
    }

    private MapHit Test(PointF point) => HitTester.Test(canvas.SceneLayout, point, editor.SelectedFence, editor.SelectedCone);

    private void Start(Pending pending, Point at, MapHit hit)
    {
        _pending = pending;
        _hit = hit;
        _down = _panFrom = at;
        _moved = false;
        Band = null;
    }

    private bool BeginDrag() => _pending switch
    {
        Pending.DragItems => editor.BeginDragItems(),
        Pending.DragLabel => editor.BeginDragLabel(_hit.Key, LabelOffsets.Effective(canvas.SceneLayout, _hit.Key)),
        Pending.DragVertex => editor.BeginDragVertex(_hit.Key, _hit.Index),
        _ => false,
    };

    // Bước theo điểm ảnh trên màn hình: phóng to thì dời mịn hơn
    private void Nudge(Keys key, int pixels)
    {
        var viewport = canvas.Viewport;
        var (dx, dy) = key switch
        {
            Keys.Left => (-pixels, 0),
            Keys.Right => (pixels, 0),
            Keys.Up => (0, -pixels),
            _ => (0, pixels),
        };
        editor.Nudge(new MapVec(dx / (viewport.Image.Width * viewport.Scale), dy / (viewport.Image.Height * viewport.Scale)));
    }
}
