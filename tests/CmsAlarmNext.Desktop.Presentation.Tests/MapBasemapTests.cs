using System.Net;
using System.Text;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.Desktop.Presentation.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>VMC-2: nguồn nền GIS (Google mặc định, OSM, Map Server), chọn theo máy, offline, tải trước, tìm địa điểm Nominatim, hộp "Bản đồ Offline".</summary>
public sealed class MapBasemapTests : IDisposable
{
    private static readonly Guid G = Id(50);
    private static readonly MapGeoViewDto Home = new(21.0, 105.8, 10, 17);

    private readonly ScriptedMapApi _api = new();
    private readonly FakePreferences _preferences = new();
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero));
    private readonly List<IDisposable> _created = [];

    public void Dispose()
    {
        foreach (var item in _created)
        {
            item.Dispose();
        }
    }

    [Theory]
    [InlineData(null, MapBasemaps.GoogleMap)]
    [InlineData("osm", MapBasemaps.OpenStreetMap)]
    [InlineData("google_hybrid", MapBasemaps.GoogleHybrid)]
    [InlineData("bing", MapBasemaps.GoogleMap)]   // Server mới hơn gửi nền lạ ⇒ Google, không nền trắng
    public async Task Geo_map_uses_its_own_basemap_or_google(string? own, string expected)
    {
        var vm = await OpenGeo(own);

        Assert.Equal(expected, vm.BasemapChoice);
        Assert.Equal(expected, vm.Basemap);
        Assert.False(vm.IsMapServerFallback);
        Assert.True(vm.CanGoOffline);
        Assert.Equal(MapBasemaps.IsGoogle(expected), vm.CanPrefetch);   // OSM không cho tải hàng loạt
        Assert.Equal("[vi] Map_Basemap_" + expected, vm.BasemapName);
        Assert.Equal(MapBasemaps.All.Count, vm.BasemapOptions.Count);
        Assert.Equal("[vi] Map_Basemap_osm", vm.BasemapOptions.Single(o => o.Value == MapBasemaps.OpenStreetMap).Name);

        _localizer.SetLanguage(Languages.English);
        Assert.Equal("[en] Map_Basemap_osm", vm.BasemapOptions.Single(o => o.Value == MapBasemaps.OpenStreetMap).Name);
    }

    [Fact]
    public async Task Choosing_a_basemap_is_kept_per_machine_per_map_and_choosing_the_maps_own_drops_the_override()
    {
        var vm = await OpenGeo(MapBasemaps.GoogleMap);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.BasemapChoice = MapBasemaps.OpenStreetMap;

        Assert.Equal(MapBasemaps.OpenStreetMap, vm.Basemap);
        Assert.Equal(MapBasemaps.OpenStreetMap, _preferences.Current.MapBasemaps?[G]);
        Assert.Contains(nameof(OperatorMapViewModel.Basemap), changed);
        Assert.False(vm.CanPrefetch);

        // Nền lạ / null bị bỏ qua
        var saves = _preferences.SaveCount;
        vm.BasemapChoice = "bing";
        vm.BasemapChoice = null!;
        Assert.Equal(saves, _preferences.SaveCount);

        // ViewModel mới (mở lại app) vẫn thấy lựa chọn của máy
        var again = await OpenGeo(MapBasemaps.GoogleMap);
        Assert.Equal(MapBasemaps.OpenStreetMap, again.Basemap);

        vm.BasemapChoice = MapBasemaps.GoogleMap;
        Assert.Null(_preferences.Current.MapBasemaps);
    }

    [Fact]
    public async Task Map_server_without_an_address_falls_back_to_google_and_switches_once_an_address_is_set()
    {
        var vm = await OpenGeo(MapBasemaps.MapServer);

        Assert.Equal(MapBasemaps.MapServer, vm.BasemapChoice);
        Assert.Equal(MapBasemaps.GoogleMap, vm.Basemap);
        Assert.True(vm.IsMapServerFallback);
        Assert.True(vm.CanGoOffline);   // đang vẽ Google
        vm.IsOffline = true;

        _preferences.Update(p => p with { MapServerUrl = "http://maps.local:15020" });

        Assert.Equal(MapBasemaps.MapServer, vm.Basemap);
        Assert.False(vm.IsMapServerFallback);
        Assert.False(vm.CanGoOffline);
        Assert.False(vm.IsOffline);   // Map Server: thôi offline, không để kẹt
        Assert.False(vm.CanPrefetch);
        vm.IsOffline = true;
        Assert.False(vm.IsOffline);
    }

    [Fact]
    public async Task Floor_maps_show_no_gis_buttons()
    {
        _api.Catalog = new MapCatalogDto(1, [Map(A, null, "A", null)]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        vm.ShowBasemapPicker = true;

        Assert.False(vm.IsGeo);
        Assert.False(vm.IsBasemapPickerVisible);
        Assert.False(vm.CanGoOffline);
        Assert.False(vm.CanPrefetch);
        Assert.False(vm.IsMapServerFallback);
        var saves = _preferences.SaveCount;
        vm.BasemapChoice = MapBasemaps.OpenStreetMap;
        Assert.Equal(saves, _preferences.SaveCount);
    }

    [Fact]
    public async Task Offline_mode_stops_prefetch_and_prefetch_reports_each_outcome()
    {
        var vm = await OpenGeo(MapBasemaps.GoogleSatellite);
        Assert.True(vm.CanPrefetch);

        vm.ToggleOfflineCommand.Execute(null);
        Assert.True(vm.IsOffline);
        Assert.False(vm.CanPrefetch);
        vm.ToggleOfflineCommand.Execute(null);

        vm.BeginPrefetch(120);
        Assert.True(vm.IsPrefetching);
        Assert.False(vm.CanPrefetch);
        Assert.Equal("[vi] Map_PrefetchRunning", vm.Notice);

        vm.ReportPrefetch(new MapPrefetchResult(120, 3));
        Assert.False(vm.IsPrefetching);
        Assert.True(vm.CanPrefetch);
        Assert.Equal("[vi] Map_PrefetchDone", vm.Notice);

        vm.ReportPrefetch(new MapPrefetchResult(MapPrefetchResult.MaxTiles + 1, TooMany: true));
        Assert.Equal("[vi] Map_PrefetchTooMany", vm.Notice);
        vm.ReportPrefetch(new MapPrefetchResult(10, Error: "đĩa đầy"));
        Assert.Equal("[vi] Map_PrefetchFailed", vm.Notice);
    }

    [Fact]
    public async Task Find_tries_items_first_then_searches_a_place_and_reports_none_or_failure()
    {
        var search = new FakePlaceSearch { Result = new GeoPlace(16.05, 108.2, "Đà Nẵng") };
        var vm = await OpenGeo(null, search, items: [Item(MapObjectRef.Input(Device, 7)) with { Name = "Cổng chính" }]);
        var places = new List<GeoPlace>();
        var centered = 0;
        vm.PlaceRequested += (_, place) => places.Add(place);
        vm.CenterRequested += (_, _) => centered++;

        vm.FindText = "cổng";
        await vm.FindCommand.ExecuteAsync(null);
        Assert.Equal(1, centered);
        Assert.Empty(search.Queries);   // có mục khớp ⇒ không gửi ra Internet

        vm.FindText = " Đà Nẵng ";
        await vm.FindCommand.ExecuteAsync(null);
        Assert.Equal(["Đà Nẵng"], search.Queries);
        Assert.Equal(16.05, Assert.Single(places).Latitude);
        Assert.False(vm.HasNotice);

        search.Result = null;
        await vm.FindCommand.ExecuteAsync(null);
        Assert.Equal("[vi] Map_PlaceNone", vm.Notice);

        search.Error = new HttpRequestException("mất mạng");
        await vm.FindCommand.ExecuteAsync(null);
        Assert.Equal("[vi] Map_PlaceFailed", vm.Notice);
        Assert.Single(places);
    }

    [Fact]
    public async Task Find_on_a_floor_map_never_searches_places()
    {
        var search = new FakePlaceSearch();
        _api.Catalog = new MapCatalogDto(1, [Map(A, null, "A", null)]);
        var vm = Create(search);
        await vm.RefreshAsync(CancellationToken.None);

        vm.FindText = "Hà Nội";
        await vm.FindCommand.ExecuteAsync(null);

        Assert.Empty(search.Queries);
        Assert.Equal("[vi] Map_FindNone", vm.Notice);
    }

    [Fact]
    public async Task Wrench_shows_only_for_map_server_and_saving_the_dialog_applies_the_address()
    {
        var dialog = new FakeOfflineDialog(d =>
        {
            d.MapServerText = "http://maps.local:15020/";
            d.MapBrightTiles = true;
            d.SaveCommand.Execute(null);
        });
        var vm = await OpenGeo(MapBasemaps.GoogleMap, dialog: dialog);
        Assert.False(vm.CanConfigureMapServer);

        vm.ToggleBasemapPickerCommand.Execute(null);
        Assert.True(vm.IsBasemapPickerVisible);
        Assert.False(vm.CanConfigureMapServer);
        vm.BasemapChoice = MapBasemaps.MapServer;
        Assert.True(vm.CanConfigureMapServer);
        Assert.True(vm.IsMapServerFallback);

        vm.ConfigureMapServerCommand.Execute(null);

        Assert.Equal(1, dialog.Shown);
        Assert.Equal("http://maps.local:15020", _preferences.Current.MapServerUrl);
        Assert.True(vm.BrightTiles);
        Assert.Equal(MapBasemaps.MapServer, vm.Basemap);
        Assert.False(vm.IsMapServerFallback);
    }

    [Fact]
    public async Task Offline_dialog_test_button_reports_ok_or_the_error_and_ignores_a_stale_answer()
    {
        var probe = new FakeProbe();
        using var offline = new OfflineMapViewModel(_localizer, _preferences, null, probe);
        Assert.False(offline.TestCommand.CanExecute(null));   // trống ⇒ không có gì để thử

        offline.MapServerText = "http://maps.local:15020";
        var run = offline.TestCommand.ExecuteAsync(null);
        Assert.Equal("[vi] OfflineMap_Testing", offline.TestResult);
        probe.Answer.SetResult(null);
        await run;
        Assert.Equal("[vi] OfflineMap_TestOk", offline.TestResult);
        Assert.False(offline.TestFailed);

        probe.Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        run = offline.TestCommand.ExecuteAsync(null);
        probe.Answer.SetResult("timeout 5 s");
        await run;
        Assert.True(offline.TestFailed);
        Assert.Equal("[vi] OfflineMap_TestFailed", offline.TestResult);
        Assert.Equal(["http://maps.local:15020", "http://maps.local:15020"], probe.Urls);

        // Sửa địa chỉ trong lúc thử ⇒ bỏ kết quả cũ
        probe.Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        run = offline.TestCommand.ExecuteAsync(null);
        offline.MapServerText = "http://other:15020";
        probe.Answer.SetResult(null);
        await run;
        Assert.Null(offline.TestResult);
    }

    [Fact]
    public async Task Nominatim_sends_one_request_a_second_with_a_product_user_agent_and_parses_the_first_valid_place()
    {
        var handler = new ScriptedHandler(
            """[{"lat":"91","lon":"0"},{"lat":"21.0285","lon":"105.8542","display_name":"Hà Nội, Việt Nam"}]""",
            "[]");
        var search = new NominatimPlaceSearch(new HttpClient(handler), _time, "2.1.0");

        var first = await search.SearchAsync(" Hà Nội ", CancellationToken.None);
        Assert.Equal(new GeoPlace(21.0285, 105.8542, "Hà Nội, Việt Nam"), first);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(NominatimPlaceSearch.BuildUri("Hà Nội"), request.Uri);
        Assert.StartsWith("CMSAlarmNext/2.1.0", request.UserAgent, StringComparison.Ordinal);
        Assert.Contains("format=json", request.Uri.Query, StringComparison.Ordinal);
        Assert.Contains("q=H%C3%A0%20N%E1%BB%99i", request.Uri.Query, StringComparison.Ordinal);

        // Lần thứ hai trong cùng giây ⇒ chờ đủ 1 s (chính sách Nominatim)
        var second = search.SearchAsync("không có", CancellationToken.None);
        await Task.Delay(50);
        Assert.Single(handler.Requests);
        _time.Advance(NominatimPlaceSearch.MinInterval);
        Assert.Null(await second);
        Assert.Equal(2, handler.Requests.Count);

        Assert.Null(await search.SearchAsync("   ", CancellationToken.None));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Nominatim_errors_surface_as_http_errors()
    {
        var search = new NominatimPlaceSearch(new HttpClient(new ScriptedHandler("không phải json")), _time, "1.0");
        await Assert.ThrowsAsync<HttpRequestException>(() => search.SearchAsync("x", CancellationToken.None));

        var failing = new NominatimPlaceSearch(new HttpClient(new ScriptedHandler(HttpStatusCode.TooManyRequests)), _time, "1.0");
        _time.Advance(NominatimPlaceSearch.MinInterval);
        await Assert.ThrowsAsync<HttpRequestException>(() => failing.SearchAsync("x", CancellationToken.None));
    }

    private async Task<OperatorMapViewModel> OpenGeo(string? basemap, IPlaceSearch? search = null, IOfflineMapDialog? dialog = null, MapItemDto[]? items = null)
    {
        _api.Catalog = new MapCatalogDto(1,
            [new MapDto(G, null, "G", 5, MapKind.Geo, null, null, 0, 0, items ?? [], Home with { Basemap = basemap })]);
        var vm = Create(search, dialog);
        await vm.RefreshAsync(CancellationToken.None);
        Assert.True(vm.IsGeo);
        return vm;
    }

    private OperatorMapViewModel Create(IPlaceSearch? search = null, IOfflineMapDialog? dialog = null)
    {
        var vm = new OperatorMapViewModel(_api, _preferences, _localizer, _time, NullLogger<OperatorMapViewModel>.Instance, search, dialog);
        _created.Add(vm);
        return vm;
    }

    private sealed class FakePlaceSearch : IPlaceSearch
    {
        public GeoPlace? Result { get; set; }

        public Exception? Error { get; set; }

        public List<string> Queries { get; } = [];

        public Task<GeoPlace?> SearchAsync(string text, CancellationToken cancellationToken)
        {
            Queries.Add(text);
            return Error is { } error ? Task.FromException<GeoPlace?>(error) : Task.FromResult(Result);
        }
    }

    private sealed class FakeOfflineDialog(Action<OfflineMapViewModel> act) : IOfflineMapDialog
    {
        public int Shown { get; private set; }

        public bool Show(OfflineMapViewModel viewModel)
        {
            Shown++;
            act(viewModel);
            return true;
        }
    }

    private sealed class FakeProbe : IMapServerProbe
    {
        public TaskCompletionSource<string?> Answer { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string> Urls { get; } = [];

        public Task<string?> ProbeAsync(string baseUrl, CancellationToken cancellationToken)
        {
            Urls.Add(baseUrl);
            return Answer.Task;
        }
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<string> _bodies;
        private readonly HttpStatusCode _status = HttpStatusCode.OK;

        public ScriptedHandler(params string[] bodies) => _bodies = new(bodies);

        public ScriptedHandler(HttpStatusCode status)
        {
            _bodies = new(["[]"]);
            _status = status;
        }

        public List<(Uri Uri, string UserAgent)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!, request.Headers.UserAgent.ToString()));
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_bodies.Dequeue(), Encoding.UTF8, "application/json"),
            });
        }
    }
}
