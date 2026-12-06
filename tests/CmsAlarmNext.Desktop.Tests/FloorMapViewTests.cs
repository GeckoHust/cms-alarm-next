using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CmsAlarmNext.Desktop.Maps;
using CmsAlarmNext.MapView;
using DColor = System.Drawing.Color;
using DSizeF = System.Drawing.SizeF;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>TB-09: control xem mặt bằng — mở, bấm trúng mục, phóng / dời, nhấp nháy hai lớp. Ảnh harness: đặt <c>CMS_UI_PREVIEW_DIR</c>.</summary>
public sealed class FloorMapViewTests
{
    private static readonly DSizeF ImageSize = new(800, 600);
    private static readonly DColor Red = DColor.FromArgb(0xEF, 0x44, 0x44);
    private static readonly DColor Green = DColor.FromArgb(0x22, 0xC5, 0x5E);

    [Fact]
    public void Opens_fitted_and_items_are_hit_where_they_are_drawn() => WithView((view, window) =>
    {
        var door = Input(1, 0.25, 0.5, SceneState.Normal, "Cửa chính");
        view.Open(Scene(door, Input(2, 0.75, 0.5, SceneState.Alarm, "Kho")), Background(Colors.SteelBlue));
        Sta.DoEvents();
        Assert.True(view.Viewport.IsFit);
        Assert.True(view.IsSettled);

        var at = view.SceneLayout.Find(door.Key)!.Center;
        Assert.Equal(door.Key, view.ItemAt(new Point(at.X, at.Y)));
        Assert.Null(view.ItemAt(new Point(5, 5)));

        var pixels = Pixels.Render(view, 400, 300);
        Assert.True(pixels.Count(Box(view, door.Key), Green, 30) > 20);
        Assert.True(pixels.Count(new Int32Rect(195, 145, 10, 10), DColor.SteelBlue, 30) > 50);   // ảnh nền phủ giữa khung
        Assert.True(view.CenterOn(door.Key));
        Assert.False(view.CenterOn(new SceneKey(SceneItemKind.Input, Guid.NewGuid(), 0)));
    });

    [Fact]
    public void Blinking_only_swaps_the_two_recorded_layers() => WithView((view, window) =>
    {
        var alarm = Input(1, 0.5, 0.5, SceneState.Alarm, "Kho");
        view.Open(Scene(alarm), null);
        Sta.DoEvents();
        Assert.True(view.IsBlinking);
        var recordings = view.Recordings;
        var box = Box(view, alarm.Key);
        var on = Pixels.Render(view, 400, 300).Count(box, Red, 20);

        view.Blink();
        Assert.False(view.BlinkOn);
        var off = Pixels.Render(view, 400, 300).Count(box, Red, 20);
        view.Blink();
        Assert.Equal(on, Pixels.Render(view, 400, 300).Count(box, Red, 20));
        Assert.Equal(recordings, view.Recordings);   // nháy không ghi lại cảnh
        Assert.NotEqual(on, off);

        // Hết báo động: tắt bộ hẹn giờ; ẩn control: dừng
        view.UpdateScene(Scene(alarm with { State = SceneState.Normal }));
        Assert.False(view.IsBlinking);
        view.UpdateScene(Scene(alarm));
        Assert.True(view.IsBlinking);
        window.Hide();
        Sta.DoEvents();
        Assert.False(view.IsBlinking);
    });

    [Fact]
    public void Zoom_and_pan_move_the_old_recording_until_the_hand_stops() => WithView((view, window) =>
    {
        var door = Input(1, 0.25, 0.5, SceneState.Normal, "Cửa chính");
        view.Open(Scene(door), null);
        Sta.DoEvents();
        var recordings = view.Recordings;
        var moved = 0;
        view.UserMoved += (_, _) => moved++;

        view.ZoomIn();
        Assert.False(view.IsSettled);
        Assert.Equal(recordings, view.Recordings);
        var at = view.SceneLayout.Find(door.Key)!.Center;
        Assert.Equal(door.Key, view.ItemAt(new Point(at.X, at.Y)));   // bấm chọn theo khung nhìn mới ngay cả khi chưa ghi lại

        view.Settle();
        Assert.True(view.IsSettled);
        Assert.Equal(recordings + 1, view.Recordings);
        Assert.Equal(1, moved);

        view.FitToView();
        Assert.True(view.IsSettled && view.Viewport.IsFit);
    });

    [Fact]
    public void Wheel_step_is_fifteen_percent_and_jumping_slides_then_rings_the_item() => WithView((view, window) =>
    {
        var door = Input(1, 0.1, 0.2, SceneState.Normal, "Cửa chính");
        var store = Input(2, 0.8, 0.8, SceneState.Normal, "Kho");
        view.Open(Scene(door, store), null);
        Sta.DoEvents();
        var fit = view.Viewport.Scale;

        // VMC-1: một nấc = 15 % (như VMSPro)
        view.ZoomIn();
        Assert.Equal(fit * FloorMapView.WheelFactor, view.Viewport.Scale, 9);
        view.FitToView();

        view.FlyDuration = TimeSpan.FromSeconds(1);
        Assert.True(view.CenterOn(door.Key));
        Assert.True(view.IsFlying);
        var start = view.Viewport.Center;
        view.AdvanceFly(0.5);
        var half = view.Viewport.Center;
        view.AdvanceFly(1);
        var end = view.Viewport.Center;
        Assert.False(view.IsFlying);
        Assert.Equal(start.X + ((end.X - start.X) * 0.5), half.X, 6);   // ease-in-out: nửa thời gian = nửa quãng
        Assert.Equal(door.Key, view.FocusedItem);
        var ring = view.FocusCenter!.Value;
        var at = view.SceneLayout.Find(door.Key)!.Center;
        Assert.Equal(at.X, ring.X, 3);

        // Vòng đỏ vẽ trên cùng (đang nháy: tới 1,6 lần đường kính)
        view.Settle();
        Sta.DoEvents();
        var pixels = Pixels.Render(view, 400, 300);
        Assert.True(pixels.Count(new Int32Rect((int)ring.X - 40, (int)ring.Y - 40, 80, 80), Red, 40) > 20);

        // Bấm chỗ trống thôi vòng; đổi bản đồ cũng thôi
        view.ClearFocus();
        Assert.Null(view.FocusedItem);
        view.FlyDuration = TimeSpan.Zero;
        view.CenterOn(store.Key);
        Assert.Equal(store.Key, view.FocusedItem);
        view.Open(Scene(door, store), null);
        Assert.Null(view.FocusedItem);
    });

    [Fact]
    public void Stretch_fills_the_whole_view_and_items_stay_on_the_image() => WithView((view, window) =>
    {
        var corner = Input(1, 1, 1, SceneState.Normal, "Góc");
        view.Open(Scene(corner), Background(Colors.SteelBlue));
        Sta.DoEvents();
        // 800×600 trong 400×300 vừa khít; dùng khung khác tỉ lệ để thấy khác biệt
        window.Width = 500;
        Sta.DoEvents();
        Assert.True(view.Viewport.ImageBounds.Width < view.ActualWidth - 1);

        view.Stretch = true;
        Sta.DoEvents();
        var bounds = view.Viewport.ImageBounds;
        Assert.Equal(view.ActualWidth, bounds.Width, 1);
        Assert.Equal(view.ActualHeight, bounds.Height, 1);
        var at = view.SceneLayout.Find(corner.Key)!.Center;
        Assert.Equal(bounds.Right, at.X, 1);   // mục ở góc ảnh vẫn ở góc ảnh đã giãn
        Assert.Equal(bounds.Bottom, at.Y, 1);

        view.Stretch = false;
        Assert.True(view.Viewport.ImageBounds.Width < view.ActualWidth - 1);
    });

    [Fact]
    public void Ctrl_drag_selection_reports_the_items_inside_the_box() => WithView((view, window) =>
    {
        var door = Input(1, 0.1, 0.2, SceneState.Normal, "Cửa chính");
        var store = Input(2, 0.8, 0.8, SceneState.Normal, "Kho");
        view.Open(Scene(door, store), null);
        Sta.DoEvents();
        var at = view.SceneLayout.Find(door.Key)!.Center;

        var inside = MapSelection.ItemsIn(view.SceneLayout, new Rect(at.X - 10, at.Y - 10, 20, 20));

        Assert.Equal([door.Key], inside);
        Assert.Equal(2, MapSelection.ItemsIn(view.SceneLayout, new Rect(0, 0, 400, 300)).Count);
    });

    [Fact]
    public void Harness_draws_every_state_like_the_server_ui() => WithView((view, window) =>
    {
        // Ảnh so với Server UI (MapView PainterTests / harness map07): cùng bộ vẽ, khác mặt vẽ
        var states = Enum.GetValues<SceneState>();
        var items = states.Select((state, i) => Input(i, 0.1 + (i % 6 * 0.16), 0.2 + (i / 6 * 0.3), state, state.ToString())).ToList();
        var camera = new SceneItem(new SceneKey(SceneItemKind.Camera, Guid.NewGuid(), 0), new MapVec(0.5, 0.85), new SceneLabel("Cổng", false, 9, null),
            SceneState.Normal, IconShapes.DefaultOf(SceneItemKind.Camera), 24, Cone: new SceneCone(45, 70));
        var fence = new SceneItem(new SceneKey(SceneItemKind.Input, Guid.NewGuid(), 9), new MapVec(0.2, 0.9), new SceneLabel("Hàng rào", false, 9, null),
            SceneState.Alarm, IconShapes.DefaultOf(SceneItemKind.Input), 24, new SceneFence([new MapVec(0.05, 0.95), new MapVec(0.3, 0.8), new MapVec(0.35, 0.95)], 5, null));
        var link = new SceneItem(new SceneKey(SceneItemKind.Link, Guid.NewGuid(), 0), new MapVec(0.85, 0.85), new SceneLabel("Tầng 2", false, 9, null),
            SceneState.Alarm, IconShapes.DefaultOf(SceneItemKind.Link), 30, Badge: 3);
        view.Open(new MapScene(ImageSize, [.. items, camera, fence, link]), Background(Color.FromRgb(0xE5, 0xE7, 0xEB)));
        Sta.DoEvents();
        var on = Pixels.Render(view, 400, 300);
        on.SaveIfRequested("tb09-states-on");
        view.Blink();
        Pixels.Render(view, 400, 300).SaveIfRequested("tb09-states-off");
        Assert.True(on.Count(new Int32Rect(0, 0, 400, 300), Red, 20) > 100);
    });

    private static void WithView(Action<FloorMapView, Window> test) => Sta.Run(() =>
    {
        var view = new FloorMapView();
        var window = new Window
        {
            Content = view, Width = 400, Height = 300, SizeToContent = SizeToContent.Manual, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
        };
        window.Show();
        Sta.DoEvents();
        try
        {
            test(view, window);
        }
        finally
        {
            window.Close();
        }
    });

    private static MapScene Scene(params SceneItem[] items) => new(ImageSize, [.. items]);

    private static SceneItem Input(int n, double x, double y, SceneState state, string label) => new(
        new SceneKey(SceneItemKind.Input, Guid.Parse($"00000000-0000-0000-0000-{n:D12}"), 0), new MapVec(x, y), new SceneLabel(label, false, 9, null), state,
        IconShapes.DefaultOf(SceneItemKind.Input), 24);

    private static Int32Rect Box(FloorMapView view, SceneKey key)
    {
        var icon = view.SceneLayout.Find(key)!.Icon;
        return new Int32Rect((int)icon.X - 6, (int)icon.Y - 6, (int)icon.Width + 12, (int)icon.Height + 12);
    }

    private static BitmapSource Background(Color color)
    {
        var bitmap = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgr32, null, Enumerable.Repeat(new byte[] { color.B, color.G, color.R, 0 }, 48).SelectMany(b => b).ToArray(), 32);
        bitmap.Freeze();
        return bitmap;
    }
}
