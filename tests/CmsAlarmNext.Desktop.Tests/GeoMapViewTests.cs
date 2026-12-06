using System.Windows;
using System.Windows.Interop;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Maps;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;
using GMap.NET;
using Viewport = CmsAlarmNext.MapView.Viewport;

namespace CmsAlarmNext.Desktop.Tests;

/// <summary>
/// GIS-05: control xem bản đồ GIS (lớp con <c>GMapControl</c>) với "Toàn quốc" của dữ liệu mẫu — zoom nguyên trong giới hạn, tâm trong vùng, khung nhìn bộ vẽ khớp
/// điểm ảnh GMap, gom cụm, nhảy báo động, nền lỗi. Không gọi Map Server (nguồn trống / địa chỉ không tới được và không chạy GMap);
/// riêng ảnh harness có ô thật chạy khi đặt <c>CMS_GIS_TILE_URL</c> (vd <c>http://localhost:15020</c>, chỉ đọc ô) cùng <c>CMS_UI_PREVIEW_DIR</c>.
/// </summary>
public class GeoMapViewTests
{
    private static readonly DSize Size = new(900, 600);

    [Fact]
    public void Zoom_moves_in_whole_levels_within_the_map_limits_and_the_center_stays_near_vietnam()
    {
        AppThread.Run(() =>
        {
            var (view, map) = Open();
            Assert.Equal(map.Geo!.Zoom, view.Viewport.Zoom, 9);

            for (var i = 0; i < 30; i++)
            {
                view.ZoomIn();
            }

            Assert.Equal(map.Geo.MaxZoom, view.Viewport.Zoom, 9);
            Assert.Equal(map.Geo.MaxZoom, view.Zoom, 9);   // GMap cùng mức (ô nét)
            for (var i = 0; i < 30; i++)
            {
                view.ZoomOut();
            }

            Assert.Equal(GeoMapView.MinZoomLevel, view.Viewport.Zoom, 9);

            // Kéo ra tận châu Âu: tâm bị giữ lại trong 102–118°E, 6–24°N
            var (latitude, longitude) = WebMercator.ToLatLon(view.Constrain(Viewport.Geo(50, 2, 7.4, Size.Drawing)).Center);
            Assert.InRange(latitude, 6 - 1e-6, 24 + 1e-6);
            Assert.InRange(longitude, 102 - 1e-6, 118 + 1e-6);
            Assert.Equal(7, view.Constrain(Viewport.Geo(21, 105.8, 7.4, Size.Drawing)).Zoom, 9);

            // Bản đồ đặt ở nơi khác: vùng nới ra tới tâm mặc định của nó; "Vừa khung" về đó
            view.Open(view.Scene, new MapGeoViewDto(48.85, 2.35, 11, 15));
            var home = WebMercator.ToLatLon(view.Viewport.Center);
            Assert.Equal(48.85, home.Latitude, 2);
            Assert.Equal(2.35, home.Longitude, 2);
            view.ZoomIn();
            view.FitToView();
            Assert.Equal(11, view.Viewport.Zoom, 9);
        });
    }

    [Fact]
    public void Renderer_viewport_matches_gmap_pixels()
    {
        AppThread.Run(() =>
        {
            var (view, _) = Open(new DSize(901, 601));
            using var host = Hidden(view, 901, 601);
            AppThread.Until(() => view.IsLoaded);
            AppThread.DoEvents();

            (double Latitude, double Longitude)[] places = [(21.0285, 105.8542), (16.0544, 108.2022), (10.7769, 106.7009), (20.9949, 105.8097)];
            foreach (var zoom in new[] { 6, 9, 13, 17 })
            {
                view.Open(view.Scene, new MapGeoViewDto(21.0, 105.85, zoom, 18));
                foreach (var (latitude, longitude) in places)
                {
                    var gmap = view.FromLatLngToLocal(new PointLatLng(latitude, longitude));
                    var ours = view.Viewport.ToScreen(WebMercator.ToVec(latitude, longitude));
                    Assert.InRange(Math.Abs(ours.X - gmap.X), 0, 0.51);   // GMap làm tròn điểm về điểm ảnh nguyên
                    Assert.InRange(Math.Abs(ours.Y - gmap.Y), 0, 0.51);
                }
            }

            view.SetTileSource(null, GeoTileStyle.Dark, null);
        });
    }

    [Fact]
    public void Close_sites_cluster_and_clicking_a_cluster_zooms_in_until_they_separate_or_spread()
    {
        AppThread.Run(() =>
        {
            var (view, _) = Open();
            var cauGiay = Site(SampleWorld.CauGiay);
            Assert.Contains(view.ClusterMarks.Values, c => c.Contains(cauGiay));   // zoom 6: Hà Nội gom một cụm
            var mark = view.ClusterMarks.Single(c => c.Value.Contains(cauGiay));
            Assert.Equal(mark.Value.Members.Length, view.SceneLayout.Find(mark.Key)!.Item.Badge);

            for (var i = 0; i < 20 && view.ClusterMarks.Values.FirstOrDefault(c => c.Contains(cauGiay)) is { } cluster; i++)
            {
                var before = view.Viewport.Zoom;
                view.ExpandCluster(cluster);
                Assert.True(view.Viewport.Zoom > before || view.SpreadItems is not null);
                if (view.SpreadItems is not null)
                {
                    break;
                }
            }

            Assert.True(view.SpreadItems?.Contains(cauGiay) == true || !view.ClusterMarks.Values.Any(c => c.Contains(cauGiay)));
            Assert.NotNull(view.SceneLayout.Find(cauGiay));
        });
    }

    [Fact]
    public void Centering_on_an_alarm_zooms_to_at_least_level_16_and_never_leaves_it_inside_a_cluster()
    {
        AppThread.Run(() =>
        {
            var (view, _) = Open();
            var panic = ClientSceneBuilder.ToKey(SampleMaps.TellerPanic);

            Assert.True(view.CenterOn(panic));

            Assert.True(view.Viewport.Zoom >= GeoMapView.AlarmZoom);
            Assert.DoesNotContain(view.ClusterMarks.Values, c => c.Contains(panic));
            var at = view.SceneLayout.Find(panic)!.Center;
            Assert.InRange(at.X, (Size.Width / 2) - 40, (Size.Width / 2) + 40);
            Assert.InRange(at.Y, (Size.Height / 2) - 40, (Size.Height / 2) + 40);
            Assert.False(view.CenterOn(new SceneKey(SceneItemKind.Input, Guid.NewGuid(), 0)));
        });
    }

    [Fact]
    public void Five_failed_tiles_mark_the_background_failing_and_a_new_source_starts_over()
    {
        AppThread.Run(() =>
        {
            var (view, _) = Open();
            var changes = 0;
            view.TileHealthChanged += (_, _) => changes++;
            // Không chạy GMap (control chưa nạp) ⇒ không tải gì; báo lỗi giả như luồng tải ô
            view.SetTileSource("http://127.0.0.1:9/", GeoTileStyle.Dark, SampleMaps.Attribution);
            Assert.Equal("http://127.0.0.1:9", view.TileBaseUrl);
            for (var i = 0; i < TileHealth.FailureThreshold; i++)
            {
                Assert.False(view.IsTileFailing);
                view.Health.ReportFailure();
            }

            AppThread.Until(() => changes >= 2);
            Assert.True(view.IsTileFailing);

            view.SetTileSource(null, GeoTileStyle.Dark, null);
            Assert.False(view.IsTileFailing);
            Assert.Null(VmsTileProvider.Source);
        });
    }

    [Fact]
    public void Harness_with_real_tiles_when_a_map_server_is_given()
    {
        if (Environment.GetEnvironmentVariable("CMS_GIS_TILE_URL") is not { Length: > 0 } url
            || Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR") is not { Length: > 0 })
        {
            return;
        }

        AppThread.Run(() =>
        {
            var (view, map) = Open(new DSize(1100, 650));
            using var host = Hidden(view, 1100, 650);
            AppThread.Until(() => view.IsLoaded);
            var loaded = false;
            view.OnTileLoadComplete += _ => loaded = true;
            view.SetTileSource(url, GeoTileStyle.Dark, SampleMaps.Attribution);
            view.Open(view.Scene, map.Geo);
            AppThread.Until(() => loaded, 30_000);
            Settle();
            Pixels.Render(view, 1100, 650).SaveIfRequested("gis05-tiles-nationwide");

            view.CenterOn(ClientSceneBuilder.ToKey(SampleMaps.TellerPanic));
            loaded = false;
            AppThread.Until(() => loaded, 30_000);
            Settle();
            Pixels.Render(view, 1100, 650).SaveIfRequested("gis05-tiles-jump");

            // GIS-05b: nền sáng của cùng Map Server
            loaded = false;
            view.SetTileSource(url, GeoTileStyle.Bright, SampleMaps.Attribution);
            AppThread.Until(() => loaded, 30_000);
            Settle();
            Pixels.Render(view, 1100, 650).SaveIfRequested("gis05b-tiles-bright");
            view.SetTileSource(null, GeoTileStyle.Dark, null);
        });
    }

    // Ô về rồi GMap còn vẽ lại vài nhịp: chờ một chút trước khi chụp
    private static void Settle()
    {
        var until = Environment.TickCount64 + 1500;
        AppThread.Until(() => Environment.TickCount64 > until);
        AppThread.DoEvents();
    }

    private static SceneKey Site(SiteKey site) => ClientSceneBuilder.ToKey(MapObjectRef.Site(site.Value));

    /// <summary>"Toàn quốc" mẫu với trạng thái sống, mở trong control đã đo / xếp (không cửa sổ).</summary>
    private static (GeoMapView View, MapDto Map) Open(DSize? size = null)
    {
        var api = new SampleMapApi(TimeProvider.System, TimeSpan.Zero);
        var catalog = api.GetCatalogAsync(CancellationToken.None).GetAwaiter().GetResult();
        var live = api.GetLiveAsync(CancellationToken.None).GetAwaiter().GetResult();
        var map = catalog.Maps.Single(m => m.Id == SampleMaps.Nationwide);
        var view = new GeoMapView();
        var (width, height) = size ?? Size;
        view.Measure(new System.Windows.Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        view.Open(ClientSceneBuilder.Build(map, live), map.Geo);
        return (view, map);
    }

    /// <summary>Cửa sổ ẩn (không WS_VISIBLE — không hiện gì lên màn hình) để GMap chạy như trong app.</summary>
    private static HwndSource Hidden(FrameworkElement view, int width, int height)
    {
        const int PopupStyle = unchecked((int)0x80000000);
        return new HwndSource(new HwndSourceParameters("cms-gis05-test", width, height) { WindowStyle = PopupStyle }) { RootVisual = view };
    }

    private readonly record struct DSize(int Width, int Height)
    {
        public System.Drawing.SizeF Drawing => new(Width, Height);
    }
}
