using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Ui.Maps;
using GeoBasemap = CmsAlarmNext.Core.Maps.Model.GeoBasemap;
using GeoView = CmsAlarmNext.Core.Maps.Model.GeoView;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>Cả assembly test: nền GIS không bao giờ gọi Map Server thật (bộ tải mặc định trả "không có ô").</summary>
internal static class OfflineTiles
{
    [ModuleInitializer]
    internal static void Install() => GeoTiles.DefaultLoader = new FakeTileLoader { NotFound = true };
}

/// <summary>Bộ tải ô giả: ô một màu theo zoom; có thể chặn, báo lỗi, báo "không có ô". Tự báo tình trạng nền như bộ tải GMap.</summary>
internal sealed class FakeTileLoader : IGeoTileLoader
{
    public ConcurrentQueue<(string BaseUrl, int Zoom, long X, long Y)> Requests { get; } = new();

    public bool Fail { get; set; }

    public bool NotFound { get; set; }

    /// <summary>Chặn mọi lần tải ở mức zoom này tới khi mở cổng.</summary>
    public int? BlockZoom { get; set; }

    public ManualResetEventSlim Gate { get; } = new(false);

    public static Color ColorOf(int zoom) => Color.FromArgb(255, 40 + (zoom * 10), 120, 200 - (zoom * 8));

    public Bitmap? Load(GeoTileRequest request)
    {
        Requests.Enqueue((request.BaseUrl, request.Zoom, request.X, request.Y));
        if (request.Zoom == BlockZoom)
        {
            Gate.Wait(TimeSpan.FromSeconds(10));
        }

        if (NotFound)
        {
            request.NotFound = true;
            request.Health.ReportSuccess();
            return null;
        }

        if (Fail)
        {
            request.Health.ReportFailure();
            return null;
        }

        request.Health.ReportSuccess();
        var bitmap = new Bitmap(256, 256, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(ColorOf(request.Zoom));
        return bitmap;
    }
}

/// <summary>GIS-03a: nền ô (tải ở nền, giữ, mượn ô cha, lỗi nền, không có ô), khung vẽ GIS (khung mặc định, giới hạn zoom / vùng, gom cụm, xoè, nhảy báo động).</summary>
public sealed class GeoMapCanvasTests
{
    private const string Server = "http://map.test";
    private const int WmLeftDown = 0x0201;
    private const int WmLeftUp = 0x0202;
    private const int LeftButton = 1;

    // ───────────── Nền ô

    [Fact]
    public void Tiles_in_view_are_loaded_in_the_background_then_drawn()
    {
        var loader = new FakeTileLoader();
        using var tiles = new GeoTiles(new TileHealth(), loader);
        var arrived = 0;
        tiles.TileArrived += (_, _) => Interlocked.Increment(ref arrived);
        tiles.SetSource(Server, GeoTileStyle.Dark);
        var viewport = Viewport.Geo(16, 106.5, 6, new SizeF(512, 512));

        using var first = Paint(tiles, viewport);
        Drain(tiles);
        Assert.All(loader.Requests, r => Assert.Equal((Server, 6), (r.BaseUrl, r.Zoom)));
        Assert.InRange(loader.Requests.Count, 4, 9);   // 512 px ở zoom 6: 2–3 ô mỗi chiều
        Assert.Equal(loader.Requests.Count, loader.Requests.Distinct().Count());
        Assert.Equal(loader.Requests.Count, arrived);

        using var second = Paint(tiles, viewport);
        AssertColor(FakeTileLoader.ColorOf(6), second.GetPixel(256, 256));
        AssertColor(FakeTileLoader.ColorOf(6), second.GetPixel(5, 5));
        Assert.Equal(arrived, loader.Requests.Count);   // đã giữ: không tải lại
    }

    [Fact]
    public void Google_and_osm_need_no_address_and_switching_source_drops_old_tiles()
    {
        // VMC-2: Google / OSM tải không cần địa chỉ Map Server; đổi nguồn ⇒ bỏ ô cũ, đếm lỗi lại
        var loader = new FakeTileLoader();
        using var tiles = new GeoTiles(new TileHealth(), loader);
        Assert.False(tiles.HasSource);
        tiles.SetSource(GeoBasemap.GoogleMap, string.Empty, GeoTileStyle.Dark);
        Assert.True(tiles.HasSource);
        var viewport = Viewport.Geo(16, 106.5, 6, new SizeF(512, 512));
        using (Paint(tiles, viewport))
        {
            Drain(tiles);
        }

        Assert.NotEmpty(loader.Requests);
        Assert.True(tiles.DecodedCount > 0);
        tiles.SetSource(GeoBasemap.OpenStreetMap, string.Empty, GeoTileStyle.Dark);
        Assert.Equal((GeoBasemap.OpenStreetMap, 0), (tiles.Basemap, tiles.DecodedCount));
        tiles.SetSource(GeoBasemap.MapServer, string.Empty, GeoTileStyle.Dark);
        Assert.False(tiles.HasSource);
        Assert.Equal("© Google", InternetTileProvider.AttributionOf(GeoBasemap.GoogleHybrid));
        Assert.Equal(VmsTileProvider.Attribution, InternetTileProvider.AttributionOf(GeoBasemap.OpenStreetMap));
    }

    [Fact]
    public void Without_an_address_nothing_is_requested()
    {
        var loader = new FakeTileLoader();
        using var tiles = new GeoTiles(new TileHealth(), loader);
        using var bitmap = Paint(tiles, Viewport.Geo(16, 106.5, 6, new SizeF(512, 512)));
        Drain(tiles);
        Assert.Empty(loader.Requests);
    }

    [Fact]
    public void Failing_tiles_mark_the_background_failing_and_wait_before_retrying()
    {
        var loader = new FakeTileLoader { Fail = true };
        var health = new TileHealth();
        var time = new ManualTime();
        using var tiles = new GeoTiles(health, loader, time);
        tiles.SetSource(Server, GeoTileStyle.Dark);
        var viewport = Viewport.Geo(16, 106.5, 6, new SizeF(512, 512));

        using (Paint(tiles, viewport))
        {
        }

        Drain(tiles);
        var tried = loader.Requests.Count;
        Assert.True(tried >= TileHealth.FailureThreshold);
        Assert.True(health.IsFailing);
        using (Paint(tiles, viewport))
        {
        }

        Drain(tiles);
        Assert.Equal(tried, loader.Requests.Count);   // chưa hết giờ chờ: không dồn dập hỏi lại máy chủ đang lỗi

        loader.Fail = false;
        time.Advance(TimeSpan.FromSeconds(16));
        using (Paint(tiles, viewport))
        {
        }

        Drain(tiles);
        Assert.Equal(tried * 2, loader.Requests.Count);
        Assert.False(health.IsFailing);   // tải được một ô là hết lỗi
    }

    [Fact]
    public void Tiles_outside_coverage_are_remembered_empty_and_are_not_a_failure()
    {
        var loader = new FakeTileLoader { NotFound = true };
        var health = new TileHealth();
        using var tiles = new GeoTiles(health, loader);
        tiles.SetSource(Server, GeoTileStyle.Bright);
        var viewport = Viewport.Geo(16, 106.5, 6, new SizeF(512, 512));
        using (Paint(tiles, viewport))
        {
        }

        Drain(tiles);
        var tried = loader.Requests.Count;
        using (Paint(tiles, viewport))
        {
        }

        Drain(tiles);
        Assert.Equal(tried, loader.Requests.Count);
        Assert.False(health.IsFailing);
    }

    [Fact]
    public void Missing_tiles_borrow_the_parent_tile_while_loading()
    {
        var loader = new FakeTileLoader();
        using var tiles = new GeoTiles(new TileHealth(), loader);
        tiles.SetSource(Server, GeoTileStyle.Dark);
        using (Paint(tiles, Viewport.Geo(16, 106.5, 5, new SizeF(512, 512))))
        {
        }

        Drain(tiles);
        loader.BlockZoom = 6;
        try
        {
            using var zoomed = Paint(tiles, Viewport.Geo(16, 106.5, 6, new SizeF(512, 512)));
            AssertColor(FakeTileLoader.ColorOf(5), zoomed.GetPixel(256, 256));   // ô zoom 6 chưa về: vẽ phần ô zoom 5 phóng to
        }
        finally
        {
            loader.Gate.Set();
        }

        Drain(tiles);
    }

    [Fact]
    public void Changing_the_source_drops_kept_tiles()
    {
        var loader = new FakeTileLoader();
        using var tiles = new GeoTiles(new TileHealth(), loader);
        tiles.SetSource(Server, GeoTileStyle.Dark);
        using (Paint(tiles, Viewport.Geo(16, 106.5, 6, new SizeF(512, 512))))
        {
        }

        Drain(tiles);
        Assert.True(tiles.DecodedCount > 0);
        tiles.SetSource(Server, GeoTileStyle.Bright);
        Assert.Equal(0, tiles.DecodedCount);
    }

    [Fact]
    public void Tile_urls_follow_the_map_server_layout() =>
        Assert.Equal("http://localhost:15020/raster/vms-dark/12/3245/1801.png", VmsTileProvider.TileUrl("http://localhost:15020", GeoTileStyle.Dark, 12, 3245, 1801));

    // ───────────── Khung vẽ GIS

    [Fact]
    public void Geo_map_opens_on_its_default_view_and_keeps_zoom_and_center_in_range() => Sta.Run(() =>
    {
        using var tiles = new GeoTiles(new TileHealth(), new FakeTileLoader());
        using var canvas = NewCanvas();
        canvas.OpenGeo(Scene(), tiles, new GeoView(21.0285, 105.8542, 12, 14));

        Assert.True(canvas.IsGeo);
        Assert.Equal(12, canvas.Viewport.Zoom, 9);
        NearLatLon((21.0285, 105.8542), canvas.Viewport.Center);
        for (var i = 0; i < 5; i++)
        {
            canvas.ZoomIn();
        }

        Assert.Equal(14, canvas.Viewport.Zoom, 9);   // zoom tối đa của bản đồ
        for (var i = 0; i < 20; i++)
        {
            canvas.ZoomOut();
        }

        Assert.Equal(GeoView.MinZoom, canvas.Viewport.Zoom, 9);
        canvas.FitToView();
        Assert.Equal(12, canvas.Viewport.Zoom, 9);
        NearLatLon((21.0285, 105.8542), canvas.Viewport.Center);

        canvas.PanBy(-1_000_000, -1_000_000);   // kéo thật xa về phía đông nam
        var (latitude, longitude) = WebMercator.ToLatLon(canvas.Viewport.Center);
        Assert.InRange(longitude, 117.99, 118.01);
        Assert.InRange(latitude, 5.99, 6.01);
    });

    [Fact]
    public void Close_items_cluster_and_a_click_zooms_until_they_separate() => Sta.Run(() =>
    {
        using var tiles = new GeoTiles(new TileHealth(), new FakeTileLoader());
        using var canvas = NewCanvas();
        canvas.OpenGeo(Scene(Item(1, 21.0368, 105.8342), Item(2, 21.0335, 105.8380)), tiles, new GeoView(21.035, 105.836, 10, 18));

        var mark = Assert.Single(canvas.SceneLayout.Items);
        var cluster = canvas.ClusterOf(mark.Item.Key);
        Assert.NotNull(cluster);
        Assert.Equal((2, IconShapes.ClusterIcon), (mark.Item.Badge, mark.Item.Icon));
        var clicks = 0;
        canvas.ItemClick += (_, _) => clicks++;

        Click(canvas, mark.Center);
        Assert.Equal(0, clicks);   // bấm cụm không phải bấm mục
        Assert.True(canvas.Viewport.Zoom > 10);
        Assert.Equal(2, canvas.SceneLayout.Items.Count);
        Assert.All(canvas.SceneLayout.Items, i => Assert.Null(canvas.ClusterOf(i.Item.Key)));
    });

    [Fact]
    public void Items_closer_than_the_spread_distance_spread_instead_of_zooming() => Sta.Run(() =>
    {
        using var tiles = new GeoTiles(new TileHealth(), new FakeTileLoader());
        using var canvas = NewCanvas();
        canvas.OpenGeo(Scene(Item(1, 21.02450, 105.84120), Item(2, 21.02455, 105.84125)), tiles, new GeoView(21.0245, 105.8412, 12, 18));

        var mark = Assert.Single(canvas.SceneLayout.Items);
        Click(canvas, mark.Center);
        Assert.Equal(12, canvas.Viewport.Zoom, 9);
        Assert.NotNull(canvas.SpreadItems);
        var spread = canvas.SceneLayout.Items;
        Assert.Equal(2, spread.Count);
        Assert.True(Distance(spread[0].Center, spread[1].Center) >= 30);   // xếp vòng, không chồng lên nhau

        Click(canvas, new PointF(10, 10));   // bấm ra ngoài: thu lại
        Assert.Null(canvas.SpreadItems);
        Assert.Single(canvas.SceneLayout.Items);
    });

    [Fact]
    public void Alarm_in_a_cluster_blinks_the_mark_and_a_jump_zooms_to_the_item() => Sta.Run(() =>
    {
        using var tiles = new GeoTiles(new TileHealth(), new FakeTileLoader());
        using var canvas = NewCanvas();
        canvas.OpenGeo(Scene(Item(1, 21.0368, 105.8342), Item(2, 21.0335, 105.8380, SceneState.Alarm)), tiles, new GeoView(16, 106.5, 6, 18));

        var mark = Assert.Single(canvas.SceneLayout.Items);
        Assert.Equal(SceneState.Alarm, mark.Item.State);
        Assert.Equal(1, canvas.ClusterOf(mark.Item.Key)!.AlarmCount);
        Assert.True(canvas.IsBlinking);

        Assert.True(canvas.CenterOn(Key(2)));
        Assert.True(canvas.Viewport.Zoom >= MapCanvas.AlarmZoom);
        Assert.NotNull(canvas.SceneLayout.Find(Key(2)));   // đứng riêng, không còn trong cụm
        NearLatLon((21.0335, 105.8380), canvas.Viewport.Center);
        Assert.False(canvas.CenterOn(Key(9)));
    });

    [Fact]
    public void A_jump_to_items_that_never_separate_spreads_their_cluster() => Sta.Run(() =>
    {
        using var tiles = new GeoTiles(new TileHealth(), new FakeTileLoader());
        using var canvas = NewCanvas();
        canvas.OpenGeo(Scene(Item(1, 21.02450, 105.84120, SceneState.Alarm), Item(2, 21.02450, 105.84120)), tiles, new GeoView(16, 106.5, 6, 17));

        Assert.True(canvas.CenterOn(Key(1)));
        Assert.Equal(17, canvas.Viewport.Zoom, 9);   // trùng vị trí: phóng tới tối đa rồi xoè
        Assert.NotNull(canvas.SpreadItems);
        Assert.NotNull(canvas.SceneLayout.Find(Key(1)));
    });

    [Fact]
    public void Floor_maps_are_not_clustered_and_reopening_a_floor_map_leaves_geo_mode() => Sta.Run(() =>
    {
        using var tiles = new GeoTiles(new TileHealth(), new FakeTileLoader());
        using var canvas = NewCanvas();
        var close = new MapScene(new SizeF(400, 300), [Flat(1, 0.5, 0.5), Flat(2, 0.505, 0.5)]);
        canvas.OpenGeo(Scene(), tiles, GeoView.Vietnam);
        canvas.Open(close, null);

        Assert.False(canvas.IsGeo);
        Assert.Null(canvas.Tiles);
        Assert.Equal(2, canvas.SceneLayout.Items.Count);
    });

    [Fact]
    public void Background_tiles_are_painted_under_the_items_with_the_attribution() => Sta.Run(() =>
    {
        var loader = new FakeTileLoader();
        using var tiles = new GeoTiles(new TileHealth(), loader);
        tiles.SetSource(Server, GeoTileStyle.Dark);
        using var canvas = NewCanvas();
        canvas.OpenGeo(Scene(Item(1, 16, 106.5)), tiles, GeoView.Vietnam);

        using (Draw(canvas))
        {
        }

        Drain(tiles);
        using var bitmap = Draw(canvas);
        AssertColor(FakeTileLoader.ColorOf(6), bitmap.GetPixel(10, 10));
        var corner = bitmap.GetPixel(canvas.Width - 1, canvas.Height - 1);   // nền tối của ô ghi công (ngoài chữ)
        Assert.True(corner.R + corner.G + corner.B < 300, $"ghi công: {corner}");
    });

    // ───────────── Hỗ trợ

    private static SceneKey Key(int n) => new(SceneItemKind.Input, new Guid(n, 0, 0, new byte[8]), 0);

    private static SceneItem Item(int n, double latitude, double longitude, SceneState state = SceneState.Normal) =>
        new(Key(n), WebMercator.ToVec(latitude, longitude), new SceneLabel(string.Empty, false, 6.75, null), state, "sensor", 24);

    private static SceneItem Flat(int n, double x, double y) =>
        new(Key(n), new MapVec(x, y), new SceneLabel(string.Empty, false, 6.75, null), SceneState.Normal, "sensor", 24);

    private static MapScene Scene(params SceneItem[] items) => new(new SizeF(256, 256), [.. items]);

    private static MapCanvas NewCanvas()
    {
        var canvas = new MapCanvas { Size = new Size(640, 480) };
        canvas.CreateControl();
        _ = canvas.Handle;
        return canvas;
    }

    private static Bitmap Paint(GeoTiles tiles, Viewport viewport)
    {
        var bitmap = new Bitmap((int)viewport.View.Width, (int)viewport.View.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Black);
        tiles.Draw(graphics, viewport, [new RectangleF(PointF.Empty, viewport.View)], 18);
        return bitmap;
    }

    private static Bitmap Draw(MapCanvas canvas)
    {
        var bitmap = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppPArgb);
        canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, canvas.Size));
        return bitmap;
    }

    // Chờ hàng tải chạy hết (bộ tải giả trả ngay)
    private static void Drain(GeoTiles tiles)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (tiles.Running > 0 && DateTime.UtcNow < until)
        {
            Thread.Sleep(5);
        }

        Assert.Equal(0, tiles.Running);
    }

    private static void NearLatLon((double Latitude, double Longitude) expected, MapVec actual)
    {
        var (latitude, longitude) = WebMercator.ToLatLon(actual);
        Assert.True(Math.Abs(expected.Latitude - latitude) < 1e-6 && Math.Abs(expected.Longitude - longitude) < 1e-6, $"mong {expected}, có ({latitude}, {longitude})");
    }

    private static double Distance(PointF a, PointF b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static void AssertColor(Color expected, Color actual) =>
        Assert.True(Math.Abs(expected.R - actual.R) + Math.Abs(expected.G - actual.G) + Math.Abs(expected.B - actual.B) <= 12, $"mong {expected}, có {actual}");

    private static void Click(MapCanvas canvas, PointF at)
    {
        var lParam = (nint)((((int)at.Y & 0xFFFF) << 16) | ((int)at.X & 0xFFFF));
        SendMessage(canvas.Handle, WmLeftDown, LeftButton, lParam);
        SendMessage(canvas.Handle, WmLeftUp, 0, lParam);
    }

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
