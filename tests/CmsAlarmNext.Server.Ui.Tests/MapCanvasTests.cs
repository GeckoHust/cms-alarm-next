using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Ui.Maps;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>MAP-03: giới hạn bộ vẽ khớp lõi, ảnh nền, bộ đệm GDI+, khung vẽ (chuột, phím, nháy, vẽ nhanh / mịn, không rò handle). Không hiện cửa sổ.</summary>
public sealed class MapCanvasTests
{
    private const int WmMouseMove = 0x0200;
    private const int WmLeftDown = 0x0201;
    private const int WmLeftUp = 0x0202;
    private const int WmLeftDouble = 0x0203;
    private const int WmRightDown = 0x0204;
    private const int WmRightUp = 0x0205;
    private const int WmMouseWheel = 0x020A;
    private const int WmKeyDown = 0x0100;
    private const int WmCaptureChanged = 0x0215;
    private const int LeftButton = 1;

    // ───────────── Khớp lõi

    [Fact]
    public void Limits_and_icons_match_the_core()
    {
        Assert.Equal(
            (MapItem.MinIconSize, MapItem.MaxIconSize, MapItem.DefaultIconSize, MapFence.MinPoints, MapFence.MaxPoints, MapFence.MinWidth, MapFence.MaxWidth, MapFence.DefaultWidth),
            (MapLimits.MinIconSize, MapLimits.MaxIconSize, MapLimits.DefaultIconSize, MapLimits.MinFencePoints, MapLimits.MaxFencePoints, MapLimits.MinFenceWidth,
                MapLimits.MaxFenceWidth, MapLimits.DefaultFenceWidth));
        Assert.Equal((MapLabel.MinFontSize, MapLabel.MaxFontSize, MapLabel.DefaultFontSize, MapDraft.MaxItems),
            (MapLimits.MinFontSize, MapLimits.MaxFontSize, MapLimits.DefaultFontSize, MapLimits.MaxItems));
        Assert.All(MapIconKeys.Builtin, n => Assert.Contains(n, IconShapes.Names));
        Assert.Equal(MapIconKeys.CustomPrefix, IconShapes.CustomPrefix);
    }

    // ───────────── Ảnh nền

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("bmp")]
    public void Background_decodes_every_stored_format(string format)
    {
        using var background = MapBackground.Load(Encoded(TwoColors(80, 40), format switch { "png" => ImageFormat.Png, "jpeg" => ImageFormat.Jpeg, _ => ImageFormat.Bmp }));
        Assert.Equal(new SizeF(80, 40), background.Size);
    }

    [Fact]
    public async Task Broken_pictures_are_reported_not_drawn()
    {
        Assert.Throws<InvalidDataException>(() => MapBackground.Load(default));
        Assert.Throws<InvalidDataException>(() => MapBackground.Load(new byte[100]));
        var png = Encoded(TwoColors(200, 200), ImageFormat.Png);
        Assert.Throws<InvalidDataException>(() => MapBackground.Load(png.AsMemory(0, 40)));   // chỉ có đầu tệp (qua được kiểm đầu tệp của lõi)
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MapBackground.LoadAsync(png, cancelled.Token));
        using var loaded = await MapBackground.LoadAsync(png, default);
        Assert.Equal(new SizeF(200, 200), loaded.Size);
    }

    [Theory]
    [InlineData(1, 80, 40, true)]
    [InlineData(3, 80, 40, false)]   // xoay 180: đỏ sang phải
    [InlineData(6, 40, 80, true)]    // xoay 90: rộng ↔ cao
    [InlineData(8, 40, 80, false)]
    public void Phone_orientation_is_applied(byte orientation, int width, int height, bool redFirst)
    {
        using var source = TwoColors(80, 40);
        var property = (PropertyItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
        (property.Id, property.Type, property.Len, property.Value) = (0x0112, 3, 2, [orientation, 0]);
        source.SetPropertyItem(property);
        using var background = MapBackground.Load(Encoded(source, ImageFormat.Jpeg));

        Assert.Equal(new SizeF(width, height), background.Size);
        using var bitmap = Render(background, Viewport.Fit(background.Size, background.Size), fast: false);
        var first = bitmap.GetPixel(3, 3);
        Assert.Equal(redFirst, first.R > first.B);
    }

    [Theory]
    [InlineData(1.0, 300, 150)]     // mức gốc
    [InlineData(0.4, 300, 150)]     // mức 1/2
    [InlineData(0.2, 80, 40)]       // mức 1/4
    [InlineData(3.0, 300, 150)]     // phóng to, chỉ vẽ phần đang thấy
    public void Every_level_puts_the_picture_in_the_right_place(double scale, int width, int height)
    {
        using var background = MapBackground.Load(Encoded(TwoColors(400, 200), ImageFormat.Png));
        var viewport = Viewport.Fit(background.Size, new SizeF(width, height)).ZoomTo(scale);
        Assert.Equal(scale, viewport.Scale, 6);
        foreach (var fast in new[] { true, false })
        {
            using var bitmap = Render(background, viewport, fast);
            var middle = viewport.ToScreen(new MapVec(0.5, 0.5));
            AssertColor(Color.Red, bitmap.GetPixel((int)middle.X - 4, (int)middle.Y));
            AssertColor(Color.Blue, bitmap.GetPixel((int)middle.X + 4, (int)middle.Y));
            var bounds = Rectangle.Intersect(Rectangle.Round(viewport.ImageBounds), new Rectangle(0, 0, width, height));
            AssertColor(Color.Red, bitmap.GetPixel(bounds.Left + 1, bounds.Top + 1));          // mép không bị viền tối
            AssertColor(Color.Blue, bitmap.GetPixel(bounds.Right - 2, bounds.Bottom - 2));
        }
    }

    [Fact]
    public void Small_scales_use_the_matching_reduced_picture()
    {
        using var stripes = new Bitmap(400, 200, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(stripes))
        {
            for (var x = 0; x < 400; x += 4)
            {
                graphics.FillRectangle(Brushes.White, x, 0, 2, 200);
            }
        }

        using var background = MapBackground.Load(Encoded(stripes, ImageFormat.Png));
        int Contrast(double scale)
        {
            using var bitmap = Render(background, Viewport.Fit(background.Size, new SizeF((float)(400 * scale), (float)(200 * scale))), fast: true);
            var row = Enumerable.Range(10, bitmap.Width - 20).Select(x => (int)bitmap.GetPixel(x, bitmap.Height / 2).R).ToList();
            return row.Max() - row.Min();
        }

        Assert.InRange(Contrast(0.2), 0, 40);       // mức 1/4 đã trộn sọc 2 px: kéo nhanh không lấp lánh
        Assert.InRange(Contrast(0.4), 90, 170);     // mức 1/2
        Assert.InRange(Contrast(0.8), 220, 255);    // ảnh gốc
    }

    [Fact]
    public void Enlarged_picture_has_no_see_through_edge()
    {
        using var background = MapBackground.Load(Encoded(TwoColors(40, 20), ImageFormat.Png));
        using var bitmap = Render(background, Viewport.Fit(background.Size, new SizeF(300, 150)), fast: false);
        Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(0, 75).ToArgb());       // nội suy không trộn mép ảnh với trong suốt
        Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(299, 75).ToArgb());
    }

    [Fact]
    public void Background_outside_the_view_draws_nothing()
    {
        using var background = MapBackground.Load(Encoded(TwoColors(400, 200), ImageFormat.Png));
        using var bitmap = Render(background, Viewport.Fit(new SizeF(400, 200), new SizeF(400, 400)), fast: false);
        Assert.Equal(0, bitmap.GetPixel(200, 10).A);   // phần khung không có ảnh
        AssertColor(Color.Red, bitmap.GetPixel(10, 200));
    }

    // ───────────── Bộ đệm GDI+

    [Fact]
    public void Same_label_is_drawn_once_and_dpi_change_starts_over()
    {
        using var cache = new GdiMapCache(96);
        using var bitmap = new Bitmap(300, 100);
        using var graphics = Graphics.FromImage(bitmap);
        var canvas = new GdiMapCanvas(graphics, cache);
        var drawn = 0;
        for (var i = 0; i < 3; i++)
        {
            canvas.DrawCached("key", new SizeF(20, 10), new PointF(5, 5), c =>
            {
                drawn++;
                c.FillRectangle(new RectangleF(0, 0, 20, 10), Color.Lime);
            });
        }

        Assert.Equal((1, 1), (drawn, cache.SpriteCount));
        AssertColor(Color.Lime, bitmap.GetPixel(15, 10));
        Assert.NotEqual(Color.Lime.ToArgb(), bitmap.GetPixel(26, 16).ToArgb());   // đúng 1:1, không co giãn
        var small = cache.Measure("Cửa chính", 8, true);
        cache.SetDpi(96);
        Assert.Equal(1, cache.SpriteCount);
        cache.SetDpi(144);
        Assert.Equal(0, cache.SpriteCount);
        Assert.InRange(cache.Measure("Cửa chính", 8, true).Width / small.Width, 1.4, 1.6);
        canvas.DrawCached("key", new SizeF(20, 10), default, _ => { });
        Assert.Equal(1, cache.SpriteCount);
        cache.Dispose();
        Assert.Equal(0, cache.SpriteCount);
    }

    [Fact]
    public void Custom_icons_keep_their_ratio_and_are_replaced()
    {
        using var cache = new GdiMapCache(96);
        var wide = new Bitmap(40, 20);
        using (var g = Graphics.FromImage(wide))
        {
            g.Clear(Color.Magenta);
        }

        cache.SetCustomIcons(new Dictionary<string, Bitmap> { ["custom:a"] = wide });
        using var bitmap = new Bitmap(100, 100);
        using var graphics = Graphics.FromImage(bitmap);
        var canvas = new GdiMapCanvas(graphics, cache);
        Assert.True(canvas.DrawCustomIcon("custom:a", new RectangleF(0, 0, 100, 100)));
        AssertColor(Color.Magenta, bitmap.GetPixel(50, 50));
        Assert.Equal(0, bitmap.GetPixel(50, 10).A);
        Assert.False(canvas.DrawCustomIcon("custom:b", new RectangleF(0, 0, 100, 100)));
        cache.SetCustomIcons(new Dictionary<string, Bitmap>());
        Assert.False(canvas.DrawCustomIcon("custom:a", new RectangleF(0, 0, 100, 100)));
    }

    // ───────────── Khung vẽ

    [Fact]
    public void Canvas_draws_the_picture_and_items_where_the_layout_says() => Sta.Run(() =>
    {
        using var background = MapBackground.Load(Encoded(TwoColors(400, 200), ImageFormat.Png));
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(background.Size, Icon(1, 0.25, 0.5, SceneState.Normal)), background);
        using var fast = Draw(canvas);
        Assert.False(canvas.IsSettled);
        canvas.Settle();
        Assert.True(canvas.IsSettled);
        using var settled = Draw(canvas);
        foreach (var bitmap in new[] { fast, settled })
        {
            AssertColor(Color.Red, bitmap.GetPixel(20, 20));
            AssertColor(Color.Blue, bitmap.GetPixel(380, 180));
            var green = MapStyle.Of(SceneState.Normal).Fill;
            AssertColor(green, bitmap.GetPixel(100 - 7, 100 - 6));   // đĩa của biểu tượng ở (100, 100)
        }
    });

    [Fact]
    public void Map_without_a_picture_still_draws_its_items() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(SizeF.Empty, Icon(1, 0.5, 0.5, SceneState.Normal)), null);
        using var bitmap = Draw(canvas);
        AssertColor(MapStyle.EmptyBackground, bitmap.GetPixel(5, 5));
        Assert.NotEqual(MapStyle.EmptyBackground.ToArgb(), bitmap.GetPixel(200 - 7, 100 - 6).ToArgb());
    });

    [Fact]
    public void Wheel_zooms_under_the_cursor_and_dragging_pans() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(new SizeF(4000, 2000)), null);
        var moved = 0;
        canvas.UserMoved += (_, _) => moved++;
        var under = canvas.Viewport.ToMap(new PointF(300, 150));
        Wheel(canvas, 300, 150, 120);
        Assert.Equal(0.1 * 1.2, canvas.Viewport.Scale, 6);
        Near(under, canvas.Viewport.ToMap(new PointF(300, 150)));
        Wheel(canvas, 300, 150, -120);
        Assert.Equal(0.1, canvas.Viewport.Scale, 6);

        Wheel(canvas, 200, 100, 120 * 6);
        var before = canvas.Viewport;
        Mouse(canvas, WmLeftDown, 200, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 230, 90, LeftButton);
        Mouse(canvas, WmMouseMove, 240, 80, LeftButton);
        Mouse(canvas, WmLeftUp, 240, 80);
        Assert.Equal((before.OffsetX + 40, before.OffsetY - 20), (canvas.Viewport.OffsetX, canvas.Viewport.OffsetY));
        Mouse(canvas, WmMouseMove, 300, 100);   // đã nhả: không dời nữa
        Assert.Equal(before.OffsetX + 40, canvas.Viewport.OffsetX);
        Assert.True(moved >= 5);
    });

    [Fact]
    public void Clicks_report_the_item_but_a_drag_does_not() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(new SizeF(400, 200), Icon(1, 0.5, 0.5, SceneState.Normal)), null);
        var log = new List<string>();
        canvas.ItemClick += (_, e) => log.Add($"click {e.Key.Id.ToString()[7]} {e.Location.X}");
        canvas.ItemDoubleClick += (_, _) => log.Add("double");
        canvas.ItemContext += (_, _) => log.Add("context");

        Click(canvas, 200, 100);
        Click(canvas, 20, 20);                                   // nền
        Assert.Equal(["click 1 200"], log);
        Mouse(canvas, WmLeftDown, 200, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 203, 100, LeftButton);        // rung tay dưới ngưỡng vẫn là bấm
        Mouse(canvas, WmLeftUp, 203, 100);
        Assert.Equal(2, log.Count);
        Mouse(canvas, WmLeftDown, 200, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 260, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 200, 100, LeftButton);
        Mouse(canvas, WmLeftUp, 200, 100);                       // kéo đi rồi về: không phải bấm
        Assert.Equal(2, log.Count);
        Mouse(canvas, WmLeftDouble, 200, 100, LeftButton);
        Mouse(canvas, WmLeftUp, 200, 100);
        Mouse(canvas, WmRightDown, 200, 100);
        Mouse(canvas, WmRightUp, 200, 100);
        Assert.Equal(["double", "context"], log.Skip(2));

        Mouse(canvas, WmLeftDown, 200, 100, LeftButton);
        SendMessage(canvas.Handle, WmCaptureChanged, 0, 0);      // hộp thoại bật lên giữa chừng
        Mouse(canvas, WmLeftUp, 200, 100);
        Assert.Equal(4, log.Count);
    });

    [Fact]
    public void Hover_changes_only_when_the_item_changes() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var item = Icon(1, 0.5, 0.5, SceneState.Normal);
        canvas.Open(Scene(new SizeF(400, 200), item), null);
        var changes = 0;
        canvas.HoverChanged += (_, _) => changes++;
        Mouse(canvas, WmMouseMove, 10, 10);
        Mouse(canvas, WmMouseMove, 200, 100);
        Mouse(canvas, WmMouseMove, 202, 102);
        Assert.Equal((1, item.Key), (changes, canvas.HoveredItem));
        canvas.UpdateScene(Scene(new SizeF(400, 200)));          // mục vừa bị gỡ
        Assert.Equal((2, null), (changes, canvas.HoveredItem));
    });

    [Fact]
    public void Keyboard_zooms_pans_and_fits() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(new SizeF(4000, 2000)), null);
        Key(canvas, Keys.Add);
        Key(canvas, Keys.Oemplus);
        Assert.Equal(0.1 * 1.2 * 1.2, canvas.Viewport.Scale, 6);
        Key(canvas, Keys.Subtract);
        Assert.Equal(0.1 * 1.2, canvas.Viewport.Scale, 6);
        var x = canvas.Viewport.OffsetX;
        Key(canvas, Keys.Right);
        Assert.Equal(x - 40, canvas.Viewport.OffsetX, 6);
        Key(canvas, Keys.Left);
        Assert.Equal(x, canvas.Viewport.OffsetX, 6);
        var y = canvas.Viewport.OffsetY;
        Key(canvas, Keys.Down);
        Assert.True(canvas.Viewport.OffsetY < y);
        Key(canvas, Keys.Up);
        Assert.Equal(y, canvas.Viewport.OffsetY, 6);
        Key(canvas, Keys.D0);
        Assert.True(canvas.Viewport.IsFit);
    });

    [Fact]
    public void Centering_on_an_item_or_fence_works_and_unknown_items_are_refused() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var fence = Icon(2, 0.1, 0.1, SceneState.Normal) with { Fence = new SceneFence([new MapVec(0.6, 0.6), new MapVec(0.8, 0.6)], 4, null) };
        canvas.Open(Scene(new SizeF(4000, 2000), Icon(1, 0.4, 0.5, SceneState.Normal), fence), null);
        for (var i = 0; i < 8; i++)
        {
            canvas.ZoomIn();
        }

        Assert.True(canvas.CenterOn(Icon(1, 0, 0, SceneState.Normal).Key));
        Near(new MapVec(0.4, 0.5), canvas.Viewport.ToMap(new PointF(200, 100)));
        Assert.True(canvas.CenterOn(fence.Key));
        Near(new MapVec(0.7, 0.6), canvas.Viewport.ToMap(new PointF(200, 100)));
        Assert.False(canvas.CenterOn(Icon(9, 0, 0, SceneState.Normal).Key));
    });

    [Fact]
    public void Updating_the_scene_keeps_the_view_but_a_new_picture_size_fits_again() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(new SizeF(4000, 2000), Icon(1, 0.5, 0.5, SceneState.Normal)), null);
        canvas.ZoomIn();
        var viewport = canvas.Viewport;
        canvas.UpdateScene(Scene(new SizeF(4000, 2000), Icon(1, 0.5, 0.5, SceneState.Active)));
        Assert.Equal((viewport, SceneState.Active), (canvas.Viewport, canvas.SceneLayout.Items[0].Item.State));
        canvas.Size = new Size(800, 400);
        Assert.Equal(viewport.Scale, canvas.Viewport.Scale, 9);
        canvas.UpdateScene(Scene(new SizeF(1000, 1000)));
        Assert.True(canvas.Viewport.IsFit);
        canvas.Size = new Size(300, 300);
        Assert.True(canvas.Viewport.IsFit);
    });

    [Fact]
    public void Blink_timer_runs_only_for_visible_alarms_and_redraws_only_them() => Sta.Run(() =>
    {
        using var host = new Panel { Size = new Size(400, 200) };
        using var canvas = NewCanvas(400, 200);
        host.Controls.Add(canvas);
        host.CreateControl();
        canvas.Open(Scene(new SizeF(400, 200), Icon(1, 0.2, 0.5, SceneState.Active), Icon(2, 0.8, 0.5, SceneState.Normal)), null);
        Assert.False(canvas.IsBlinking);
        canvas.UpdateScene(Scene(new SizeF(400, 200), Icon(1, 0.2, 0.5, SceneState.Alarm), Icon(2, 0.8, 0.5, SceneState.Normal)));
        Assert.True(canvas.IsBlinking);

        var dirty = new List<Rectangle>();
        canvas.Invalidated += (_, e) => dirty.Add(e.InvalidRect);
        canvas.Blink();
        Assert.Single(dirty);
        Assert.True(dirty[0].Contains(80, 100) && !dirty[0].Contains(320, 100));

        host.Visible = false;                                    // chuyển sang trang khác: nhịp kế tiếp tự dừng
        canvas.Blink();
        Assert.False(canvas.IsBlinking);
        host.Visible = true;
        Assert.True(canvas.IsBlinking);
        canvas.UpdateScene(Scene(new SizeF(400, 200)));
        Assert.False(canvas.IsBlinking);
    });

    [Fact]
    public void Scattered_regions_are_painted_alone() => Sta.Run(() =>
    {
        using var background = MapBackground.Load(Encoded(TwoColors(400, 200), ImageFormat.Png));
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(background.Size, Icon(1, 0.1, 0.5, SceneState.Alarm), Icon(2, 0.5, 0.5, SceneState.Normal), Icon(3, 0.9, 0.5, SceneState.Alarm)), background);
        foreach (var settle in new[] { false, true })
        {
            if (settle)
            {
                canvas.Settle();
            }

            using var bitmap = new Bitmap(400, 200, PixelFormat.Format32bppPArgb);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.Lime);
            canvas.PaintMap(graphics, [new RectangleF(20, 80, 40, 40), new RectangleF(340, 80, 40, 40)]);
            AssertColor(MapStyle.Of(SceneState.Alarm).Fill, bitmap.GetPixel(40 - 7, 100 - 6));
            AssertColor(MapStyle.Of(SceneState.Alarm).Fill, bitmap.GetPixel(360 - 7, 100 - 6));
            AssertColor(Color.Red, bitmap.GetPixel(22, 82));
            AssertColor(Color.Blue, bitmap.GetPixel(378, 82));
            Assert.All(new[] { (200, 100), (193, 94), (40, 70), (62, 100), (5, 100) }, p => AssertColor(Color.Lime, bitmap.GetPixel(p.Item1, p.Item2)));   // ngoài vùng: không đụng tới
        }
    });

    [Fact]
    public void Blink_phases_look_different() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(new SizeF(400, 200), Icon(1, 0.5, 0.5, SceneState.Alarm)), null);
        using var on = Draw(canvas);
        canvas.Blink();
        using var off = Draw(canvas);
        canvas.Blink();
        using var onAgain = Draw(canvas);
        Assert.NotEqual(on.GetPixel(193, 94), off.GetPixel(193, 94));
        Assert.Equal(on.GetPixel(193, 94), onAgain.GetPixel(193, 94));
    });

    [Fact]
    public void Moving_drops_the_smooth_picture_until_the_hand_stops() => Sta.Run(() =>
    {
        using var background = MapBackground.Load(Encoded(TwoColors(400, 200), ImageFormat.Png));
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(background.Size), background);
        canvas.Settle();
        Assert.True(canvas.IsSettled);
        canvas.ZoomIn();
        Assert.False(canvas.IsSettled);
        canvas.Settle();
        Assert.True(canvas.IsSettled);
        canvas.Size = new Size(500, 300);
        Assert.False(canvas.IsSettled);
        canvas.FitToView();
        canvas.Settle();
        Assert.True(canvas.IsSettled);

        using var green = new Bitmap(400, 200, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(green))
        {
            graphics.Clear(Color.Lime);
        }

        using var other = MapBackground.Load(Encoded(green, ImageFormat.Png));
        canvas.Open(Scene(other.Size), other);                   // bản đồ khác cùng cỡ ảnh, cùng khung nhìn: không dùng lại hình của bản đồ cũ
        Assert.False(canvas.IsSettled);
        using var bitmap = Draw(canvas);
        AssertColor(Color.Lime, bitmap.GetPixel(250, 150));
    });

    [Fact]
    public void Labels_can_be_hidden() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        canvas.Open(Scene(new SizeF(400, 200), Icon(1, 0.5, 0.5, SceneState.Normal)), null);
        Assert.NotNull(canvas.SceneLayout.Items[0].Label);
        canvas.ShowLabels = false;
        Assert.Null(canvas.SceneLayout.Items[0].Label);
    });

    [Fact]
    public void Opening_many_maps_does_not_leak_gdi_handles() => Sta.Run(() =>
    {
        var data = Encoded(TwoColors(400, 300), ImageFormat.Png);
        using var canvas = NewCanvas(400, 200);
        void OpenOne(int n)
        {
            using var background = MapBackground.Load(data);
            canvas.Open(Scene(background.Size, [.. Enumerable.Range(0, 20).Select(i => Icon((n * 100) + i, 0.5, 0.5, (SceneState)(i % 11)))]), background);
            canvas.Size = new Size(400 + (n % 7), 200 + (n % 5));
            canvas.Settle();
            canvas.ShowLabels = !canvas.ShowLabels;
            Draw(canvas).Dispose();
            canvas.Open(MapScene.Empty, null);
        }

        for (var i = 0; i < 10; i++)
        {
            OpenOne(i);
        }

        var before = GdiObjects();
        for (var i = 0; i < 200; i++)
        {
            OpenOne(i);
        }

        Assert.InRange(GdiObjects() - before, int.MinValue, 20);
    });

    [Fact]
    public void Large_map_paints_fast_enough() => Sta.Run(() =>
    {
        using var source = TwoColors(4000, 3000);
        using var background = MapBackground.Load(Encoded(source, ImageFormat.Png));
        var random = new Random(7);
        var items = Enumerable.Range(0, 1000).Select(i => Icon(i, random.NextDouble(), random.NextDouble(), (SceneState)(i % 11)))
            .Concat(Enumerable.Range(5000, 50).Select(i => Icon(i, 0.5, 0.5, SceneState.Normal) with
            {
                Fence = new SceneFence([.. Enumerable.Range(0, 20).Select(_ => new MapVec(0.3 + (random.NextDouble() * 0.1), 0.3 + (random.NextDouble() * 0.1)))], 4, null),
            }));
        using var canvas = NewCanvas(1920, 1080);
        canvas.Open(Scene(background.Size, [.. items]), background);
        canvas.Settle();
        using var bitmap = new Bitmap(1920, 1080, PixelFormat.Format32bppPArgb);
        canvas.DrawToBitmap(bitmap, new Rectangle(0, 0, 1920, 1080));   // lần đầu vẽ các hình đệm
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            canvas.DrawToBitmap(bitmap, new Rectangle(0, 0, 1920, 1080));
        }

        // Ngưỡng rộng để máy chậm không đỏ oan; số đo thật ở phiếu MAP-03
        Assert.True(watch.ElapsedMilliseconds / 5.0 < 300, $"{watch.ElapsedMilliseconds / 5.0:F0} ms mỗi lần vẽ");
    });

    // ───────────── Chế độ sửa (MAP-05)

    [Fact]
    public void Editing_click_selects_drag_moves_band_selects_and_lost_mouse_undoes_the_drag() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var editor = Editing(canvas, Icon(1, 0.25, 0.5, SceneState.Normal), Icon(2, 0.75, 0.5, SceneState.Normal));
        var (one, two) = (Key(1), Key(2));
        var clicks = 0;
        canvas.ItemClick += (_, _) => clicks++;

        Click(canvas, 100, 100);
        Assert.Equal([one], editor.Selection);
        Assert.Equal(0, clicks);                                  // khi sửa bấm là chọn, không mở thông tin
        Click(canvas, 20, 20);
        Assert.Empty(editor.Selection);

        Mouse(canvas, WmLeftDown, 100, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 140, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 160, 100, LeftButton);
        Mouse(canvas, WmLeftUp, 160, 100);
        Assert.Equal(0.40, editor.Items[one].Position.X, 6);
        Assert.True(editor.CanUndo);
        Assert.Equal(0.40, canvas.Scene.Items.Single(i => i.Key == one).Position.X, 6);   // cảnh theo bản đang sửa

        Mouse(canvas, WmLeftDown, 5, 5, LeftButton);
        Mouse(canvas, WmMouseMove, 395, 195, LeftButton);
        Assert.NotNull(canvas.EditInput!.Band);
        Mouse(canvas, WmLeftUp, 395, 195);
        Assert.Equal([one, two], editor.Selection.OrderBy(k => k.Id));
        Assert.Null(canvas.EditInput.Band);

        editor.Undo();
        Assert.Equal(0.25, editor.Items[one].Position.X, 6);
        editor.SelectOnly(two);
        Mouse(canvas, WmLeftDown, 300, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 340, 100, LeftButton);
        Assert.True(editor.IsDragging);
        SendMessage(canvas.Handle, WmCaptureChanged, 0, 0);       // hộp thoại bật lên giữa chừng
        Mouse(canvas, WmLeftUp, 340, 100);
        Assert.False(editor.IsDragging);
        Assert.Equal(0.75, editor.Items[two].Position.X, 6);
        Assert.False(editor.CanUndo);                              // không thêm bước hoàn tác

        Mouse(canvas, WmLeftDown, 300, 100, LeftButton);
        Mouse(canvas, WmMouseMove, 340, 100, LeftButton);
        Key(canvas, Keys.Escape);
        Mouse(canvas, WmLeftUp, 340, 100);
        Assert.Equal(0.75, editor.Items[two].Position.X, 6);
    });

    [Fact]
    public void Editing_right_click_removes_a_vertex_and_nudge_follows_the_zoom() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var editor = Editing(canvas, Icon(1, 0.25, 0.5, SceneState.Normal));
        Assert.True(editor.BeginFence(Key(1), 4));
        foreach (var x in new[] { 40, 200, 360 })
        {
            Click(canvas, x, 40);
        }

        Key(canvas, Keys.Enter);
        Assert.Equal(3, editor.Items[Key(1)].Fence!.Points.Length);
        Assert.Equal(Key(1), editor.SelectedFence);
        Mouse(canvas, WmRightDown, 200, 40);
        Mouse(canvas, WmRightUp, 200, 40);
        Assert.Equal(2, editor.Items[Key(1)].Fence!.Points.Length);

        editor.RemoveFences();
        canvas.ZoomIn();
        canvas.ZoomIn();
        var scale = canvas.Viewport.Scale;
        Assert.True(scale > 1.2);
        var before = editor.Items[Key(1)].Position.X;
        Key(canvas, Keys.Right);
        Assert.Equal(before + (1 / (400 * scale)), editor.Items[Key(1)].Position.X, 9);   // một điểm ảnh màn hình, không phải một điểm ảnh nền
    });

    [Fact]
    public void Editing_keys_delete_and_nudge_by_screen_pixels() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var editor = Editing(canvas, Icon(1, 0.25, 0.5, SceneState.Normal), Icon(2, 0.75, 0.5, SceneState.Normal));
        editor.SelectOnly(Key(1));
        Key(canvas, Keys.Right);
        Assert.Equal(0.25 + (1.0 / 400), editor.Items[Key(1)].Position.X, 9);
        Key(canvas, Keys.Up);
        Assert.Equal(0.5 - (1.0 / 200), editor.Items[Key(1)].Position.Y, 9);
        Key(canvas, Keys.Delete);
        Assert.False(editor.Items.ContainsKey(Key(1)));
        Key(canvas, Keys.Escape);
        Assert.Empty(editor.Selection);
        Key(canvas, Keys.Left);                                     // không chọn gì: mũi tên dời khung nhìn, không dời mục
        Assert.Equal(0.75, editor.Items[Key(2)].Position.X, 9);
    });

    [Fact]
    public void Editing_draws_a_fence_with_clicks_and_finishes_with_double_click_or_enter() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var editor = Editing(canvas, Icon(1, 0.25, 0.5, SceneState.Normal));
        Assert.True(editor.BeginFence(Key(1), 5));
        Click(canvas, 40, 40);
        Click(canvas, 200, 40);
        Click(canvas, 360, 40);
        Mouse(canvas, WmRightDown, 360, 40);                          // chuột phải: bỏ điểm cuối
        Mouse(canvas, WmRightUp, 360, 40);
        Assert.Equal(2, editor.DraftFence.Length);
        Assert.NotNull(canvas.EditInput!.Paint(blinkOn: true).Tool);  // đường đang vẽ có trên lớp vẽ
        Key(canvas, Keys.Enter);
        Assert.False(editor.IsDrawingFence);
        Assert.Equal(2, editor.Items[Key(1)].Fence!.Points.Length);
        Assert.Equal(5, editor.Items[Key(1)].Fence!.Width);

        Assert.True(editor.BeginFence(Key(1), 4));
        Click(canvas, 40, 160);
        Click(canvas, 200, 160);
        Mouse(canvas, WmLeftDouble, 200, 160, LeftButton);
        Mouse(canvas, WmLeftUp, 200, 160);
        Assert.False(editor.IsDrawingFence);
        Assert.Equal(0.8, editor.Items[Key(1)].Fence!.Points[0].Y, 6);

        Assert.True(editor.BeginFence(Key(1), 4));
        Click(canvas, 40, 100);
        Key(canvas, Keys.Escape);                                     // Esc: huỷ, hàng rào cũ giữ nguyên
        Assert.False(editor.IsDrawingFence);
        Assert.Equal(0.8, editor.Items[Key(1)].Fence!.Points[0].Y, 6);
    });

    [Fact]
    public void Editing_drop_places_items_and_leaving_edit_restores_viewing() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var editor = Editing(canvas, Icon(1, 0.25, 0.5, SceneState.Normal));
        Assert.True(canvas.AllowDrop);
        Assert.Equal(2, canvas.EditInput!.Drop([Key(5), Key(6)], new Point(200, 100)));
        Assert.Equal(3, editor.Items.Count);
        Assert.Equal([Key(5), Key(6)], editor.Selection.OrderBy(k => k.Id));
        Assert.Equal(0, canvas.EditInput.Drop([Key(5)], new Point(200, 100)));   // đã có trên bản đồ

        canvas.SetEditor(null);
        Assert.Null(canvas.EditInput);
        Assert.False(canvas.AllowDrop);
        var clicks = 0;
        canvas.ItemClick += (_, _) => clicks++;
        Click(canvas, 100, 100);
        Assert.Equal(1, clicks);
    });

    [Fact]
    public void Editing_rotate_handle_turns_the_selected_camera_in_one_undo_step() => Sta.Run(() =>
    {
        using var canvas = NewCanvas(400, 200);
        var camera = new SceneKey(SceneItemKind.Camera, new Guid(7, 0, 0, new byte[8]), 0);
        var editor = Editing(canvas, Icon(1, 0.25, 0.5, SceneState.Normal) with { Key = camera, Cone = new SceneCone(90, 60) });
        var item = canvas.SceneLayout.Find(camera)!;
        var tip = Point.Round(item.ConeTip!.Value);
        var below = Point.Round(new PointF(item.Center.X, item.Center.Y + item.ConeRadius));

        // Chưa chọn: nón không nhận bấm, kéo từ đầu nón là khung chọn
        Mouse(canvas, WmLeftDown, tip.X, tip.Y, LeftButton);
        Mouse(canvas, WmMouseMove, below.X, below.Y, LeftButton);
        Mouse(canvas, WmLeftUp, below.X, below.Y);
        Assert.Equal(90, editor.Items[camera].Cone!.Value.Direction);
        Assert.False(editor.CanUndo);

        editor.SelectOnly(camera);
        Assert.Equal(camera, canvas.EditInput!.Paint(blinkOn: true).SelectedCone);
        Mouse(canvas, WmLeftDown, tip.X, tip.Y, LeftButton);
        Mouse(canvas, WmMouseMove, tip.X, tip.Y + 20, LeftButton);
        Mouse(canvas, WmMouseMove, below.X, below.Y, LeftButton);
        Assert.Equal(180, editor.Items[camera].Cone!.Value.Direction);
        Mouse(canvas, WmLeftUp, below.X, below.Y);
        Assert.Equal(new MapVec(0.25, 0.5), editor.Items[camera].Position);   // xoay không dời camera
        Assert.True(editor.Undo());
        Assert.Equal(90, editor.Items[camera].Cone!.Value.Direction);
        Assert.False(editor.CanUndo);                                          // cả lần kéo là một bước
    });

    /// <summary>Khung vẽ đang sửa các mục cho sẵn; cảnh vẽ lại theo bản đang sửa như trang làm.</summary>
    private static MapView.Editing.MapEditor Editing(MapCanvas canvas, params SceneItem[] items)
    {
        var editor = new MapView.Editing.MapEditor(items.Select(i => MapView.Editing.EditItem.Create(i.Key, i.Position) with { Cone = i.Cone }));
        SceneItem ToScene(MapView.Editing.EditItem e) =>
            new(e.Key, e.Position, new SceneLabel("Mục", e.LabelHidden, e.LabelFontSize, e.LabelOffset), SceneState.Normal, "sensor", e.IconSize, e.Fence, Cone: e.Cone);
        canvas.Open(Scene(new SizeF(400, 200), [.. editor.Items.Values.Select(ToScene)]), null);
        editor.Changed += (_, _) => canvas.UpdateScene(Scene(new SizeF(400, 200), [.. editor.Items.Values.Select(ToScene)]));
        canvas.SetEditor(editor);
        return editor;
    }

    private static SceneKey Key(int n) => new(SceneItemKind.Input, new Guid(n, 0, 0, new byte[8]), 0);

    private static MapCanvas NewCanvas(int width, int height)
    {
        var canvas = new MapCanvas { Size = new Size(width, height) };
        canvas.CreateControl();
        _ = canvas.Handle;
        return canvas;
    }

    private static SceneItem Icon(int n, double x, double y, SceneState state) =>
        new(new SceneKey(SceneItemKind.Input, new Guid(n, 0, 0, new byte[8]), 0), new MapVec(x, y), new SceneLabel($"Cảm biến {n}", false, 6.75, null), state, "sensor", 24);

    private static MapScene Scene(SizeF size, params SceneItem[] items) => new(size, [.. items]);

    /// <summary>Nửa trái đỏ, nửa phải xanh dương.</summary>
    private static Bitmap TwoColors(int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Red);
        graphics.FillRectangle(Brushes.Blue, width / 2, 0, width - (width / 2), height);
        return bitmap;
    }

    private static byte[] Encoded(Bitmap bitmap, ImageFormat format)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, format);
        return stream.ToArray();
    }

    private static Bitmap Render(MapBackground background, Viewport viewport, bool fast)
    {
        var bitmap = new Bitmap((int)viewport.View.Width, (int)viewport.View.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        background.Draw(graphics, viewport, fast);
        return bitmap;
    }

    private static Bitmap Draw(MapCanvas canvas)
    {
        var bitmap = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
        canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, canvas.Size));
        return bitmap;
    }

    private static void AssertColor(Color expected, Color actual) =>
        Assert.True(Math.Abs(expected.R - actual.R) + Math.Abs(expected.G - actual.G) + Math.Abs(expected.B - actual.B) <= 12, $"mong {expected}, có {actual}");

    private static void Near(MapVec expected, MapVec actual) =>
        Assert.True(Math.Abs(expected.X - actual.X) < 1e-4 && Math.Abs(expected.Y - actual.Y) < 1e-4, $"mong {expected}, có {actual}");

    private static void Click(MapCanvas canvas, int x, int y)
    {
        Mouse(canvas, WmLeftDown, x, y, LeftButton);
        Mouse(canvas, WmLeftUp, x, y);
    }

    private static void Mouse(MapCanvas canvas, int message, int x, int y, int buttons = 0) => SendMessage(canvas.Handle, message, buttons, Pack(x, y));

    private static void Wheel(MapCanvas canvas, int x, int y, int delta)
    {
        var screen = canvas.PointToScreen(new Point(x, y));
        SendMessage(canvas.Handle, WmMouseWheel, delta << 16, Pack(screen.X, screen.Y));
    }

    private static void Key(MapCanvas canvas, Keys key) => SendMessage(canvas.Handle, WmKeyDown, (int)key, 0);

    private static nint Pack(int x, int y) => (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));

    private static int GdiObjects() => GetGuiResources(Process.GetCurrentProcess().Handle, 0);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(nint process, int flags);
}
