using CmsAlarmNext.Core.Maps.Model;
using CoreMercator = CmsAlarmNext.Core.Maps.Model.WebMercator;
using ViewMercator = CmsAlarmNext.MapView.WebMercator;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GIS-01: bản sao Web Mercator của <c>MapView</c> (client WPF không tham chiếu Core) phải khớp bản của Core.</summary>
public sealed class GeoParityTests
{
    [Fact]
    public void Both_projections_give_the_same_numbers()
    {
        Assert.Equal(CoreMercator.MaxLatitude, ViewMercator.MaxLatitude);
        Assert.Equal(CoreMercator.EarthCircumference, ViewMercator.EarthCircumference);
        var random = new Random(20261205);
        for (var i = 0; i < 500; i++)
        {
            var latitude = (random.NextDouble() * 180) - 90;
            var longitude = (random.NextDouble() * 360) - 180;
            var core = CoreMercator.ToPoint(latitude, longitude);
            var view = ViewMercator.ToVec(latitude, longitude);
            Assert.Equal((core.X, core.Y), (view.X, view.Y));
            Assert.Equal(CoreMercator.ToLatLon(core), ViewMercator.ToLatLon(view));
            Assert.Equal(CoreMercator.MetersPerUnit(core.Y), ViewMercator.MetersPerUnit(view.Y));
        }
    }

    [Fact]
    public void Zoom_limits_match_the_viewport_tile_size()
    {
        // Thế giới 256 px ở zoom 0 — như ô nền GMap.NET và Map Server
        Assert.Equal(256, CmsAlarmNext.MapView.Viewport.TileSize);
        Assert.Equal((2, 20), (GeoView.MinZoom, GeoView.MaxZoomLimit));
    }
}
