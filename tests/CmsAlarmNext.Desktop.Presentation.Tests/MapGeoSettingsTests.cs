using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CmsAlarmNext.MapView;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>GIS-05b: địa chỉ Map Server của máy, kiểu nền, tìm mục trên bản đồ đang xem, hộp "Bản đồ Offline" (VMC-2 — thay tab Bản đồ của hộp Cài đặt), chữ toạ độ.</summary>
public sealed class MapGeoSettingsTests : IDisposable
{
    private readonly ScriptedMapApi _api = new();
    private readonly FakePreferences _preferences = new();
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero));
    private readonly List<IDisposable> _created = [];

    public void Dispose()
    {
        foreach (var item in _created)
        {
            item.Dispose();
        }
    }

    [Theory]
    [InlineData(null, true, null)]
    [InlineData("   ", true, null)]
    [InlineData(" http://maps.local:15020/ ", true, "http://maps.local:15020")]
    [InlineData("https://10.0.0.5/tiles//", true, "https://10.0.0.5/tiles")]
    [InlineData("maps.local:15020", false, null)]
    [InlineData("ftp://maps.local", false, null)]
    [InlineData("http://maps.local/?k=1", false, null)]
    [InlineData("http://maps.local/#x", false, null)]
    [InlineData("http://user:pass@maps.local", false, null)]
    [InlineData("không phải địa chỉ", false, null)]
    public void Map_server_address_accepts_only_plain_http_urls(string? text, bool valid, string? expected)
    {
        Assert.Equal(valid, MapServerAddress.TryNormalize(text, out var url));
        Assert.Equal(expected, url);
    }

    [Fact]
    public void Coordinates_use_six_decimals_and_a_dot_whatever_the_culture()
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("vi-VN");
            Assert.Equal("21.028500, 105.854200", GeoText.Format(21.0285, 105.8542));
            Assert.Equal("-6.100000, -0.000001", GeoText.Format(-6.1, -0.0000012));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    [Fact]
    public async Task Machine_override_wins_over_the_server_address_and_changes_apply_at_once()
    {
        _api.Catalog = Catalog() with { Geo = new MapGeoSettingsDto("http://server-says:15020", "© OSM") };
        var vm = CreateMap();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal("http://server-says:15020", vm.TileBaseUrl);
        Assert.False(vm.BrightTiles);

        changed.Clear();
        _preferences.Update(p => p with { MapServerUrl = "http://my-machine:15020", MapBrightTiles = true });

        Assert.Equal("http://my-machine:15020", vm.TileBaseUrl);
        Assert.True(vm.BrightTiles);
        Assert.Contains(nameof(OperatorMapViewModel.TileBaseUrl), changed);
        Assert.Contains(nameof(OperatorMapViewModel.BrightTiles), changed);

        // Bỏ ghi đè ⇒ về địa chỉ Server; đóng ViewModel thì không nghe tuỳ chọn nữa
        _preferences.Update(p => p with { MapServerUrl = null });
        Assert.Equal("http://server-says:15020", vm.TileBaseUrl);
        vm.Dispose();
        changed.Clear();
        _preferences.Update(p => p with { MapBrightTiles = false });
        Assert.Empty(changed);
    }

    [Fact]
    public async Task Find_centers_matching_items_in_turn_ignoring_case_and_accents()
    {
        var gate = MapObjectRef.Input(Device, 10);
        var door = MapObjectRef.Input(Device, 11);
        var glass = MapObjectRef.Input(Device, 12);
        _api.Catalog = new MapCatalogDto(1,
        [
            Map(A, null, "A", null, Named(gate, "Cửa cuốn số 1"), Named(door, "CUA SAU"), Named(glass, "Kính vỡ")),
            Map(B, null, "B", null, Named(MapObjectRef.Input(Device, 13), "Cửa kho B")) with { SortOrder = 1 },
        ]);
        var vm = CreateMap();
        var centered = new List<SceneKey>();
        vm.CenterRequested += (_, key) => centered.Add(key);
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(A, vm.Current?.Id);

        vm.FindText = "  cua ";
        vm.FindCommand.Execute(null);
        vm.FindCommand.Execute(null);
        vm.FindCommand.Execute(null);   // hết danh sách ⇒ quay lại mục đầu
        Assert.Equal([Key(gate), Key(door), Key(gate)], centered);
        Assert.False(vm.HasNotice);

        Assert.False(vm.FindItem("camera"));
        Assert.Equal("[vi] Map_FindNone", vm.Notice);
        Assert.Equal(3, centered.Count);
        Assert.False(vm.FindItem("   "));

        // Chỉ tìm trên bản đồ đang xem; mở bản đồ khác thì bắt đầu lại từ mục đầu
        Assert.True(vm.FindItem("kính"));
        Assert.False(vm.HasNotice);
        vm.Open(B);
        Assert.True(vm.FindItem("cua"));
        Assert.Equal(Key(MapObjectRef.Input(Device, 13)), centered[^1]);
    }

    [Fact]
    public void Offline_map_dialog_opens_with_the_machine_values_and_saves_them_on_save_only()
    {
        _preferences.Update(p => p with { MapBrightTiles = true, MapServerUrl = "http://old:15020" });
        var saves = _preferences.SaveCount;
        var settings = CreateOffline(new FakeTileCache());

        Assert.True(settings.MapBrightTiles);
        Assert.False(settings.MapDarkTiles);
        Assert.Equal("http://old:15020", settings.MapServerText);

        settings.MapDarkTiles = true;
        settings.MapServerText = " http://new-host:15020/ ";
        Assert.Equal(saves, _preferences.SaveCount);   // chưa lưu thì chưa áp
        settings.SaveCommand.Execute(null);

        Assert.False(_preferences.Current.MapBrightTiles);
        Assert.Equal("http://new-host:15020", _preferences.Current.MapServerUrl);
        Assert.Equal(saves + 1, _preferences.SaveCount);

        // Ô trống ⇒ theo địa chỉ Server
        var again = CreateOffline(null);
        again.MapServerText = "";
        again.SaveCommand.Execute(null);
        Assert.Null(_preferences.Current.MapServerUrl);
    }

    [Fact]
    public void Invalid_map_server_address_is_shown_and_blocks_saving()
    {
        var settings = CreateOffline(null);
        var saves = _preferences.SaveCount;

        settings.MapServerText = "maps.local:15020";

        Assert.True(settings.HasMapServerError);
        Assert.Equal("[vi] Settings_MapServer_Invalid", settings.MapServerError);
        Assert.False(settings.SaveCommand.CanExecute(null));
        settings.SaveCommand.Execute(null);
        Assert.Equal(saves, _preferences.SaveCount);

        _localizer.SetLanguage(Languages.English);
        Assert.Equal("[en] Settings_MapServer_Invalid", settings.MapServerError);

        settings.MapServerText = "http://maps.local:15020";
        Assert.False(settings.HasMapServerError);
        Assert.True(settings.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void Clearing_the_tile_cache_runs_at_once_and_reports_the_result_or_the_error()
    {
        var cache = new FakeTileCache { Removed = 42 };
        var settings = CreateOffline(cache);
        Assert.Null(settings.CacheResult);

        settings.ClearTileCacheCommand.Execute(null);
        Assert.Equal(1, cache.Calls);
        Assert.Equal("[vi] Settings_MapCache_Cleared", settings.CacheResult);
        Assert.False(settings.CacheFailed);

        cache.Error = new IOException("tệp đang bị khoá");
        settings.ClearTileCacheCommand.Execute(null);
        Assert.True(settings.CacheFailed);
        Assert.Equal("[vi] Settings_MapCache_Failed", settings.CacheResult);

        Assert.Equal(2, cache.Calls);
        Assert.Equal(0, _preferences.SaveCount);   // xoá bộ đệm không phải "tuỳ chọn" — không ghi tệp tuỳ chọn

        Assert.False(CreateOffline(null).ClearTileCacheCommand.CanExecute(null));
    }

    private static MapItemDto Named(MapObjectRef target, string name) => Item(target) with { Name = name };

    private static SceneKey Key(MapObjectRef target) => ClientSceneBuilder.ToKey(target);

    private OperatorMapViewModel CreateMap()
    {
        var vm = new OperatorMapViewModel(_api, _preferences, _localizer, _time, NullLogger<OperatorMapViewModel>.Instance);
        _created.Add(vm);
        return vm;
    }

    private OfflineMapViewModel CreateOffline(IMapTileCache? cache)
    {
        var offline = new OfflineMapViewModel(_localizer, _preferences, cache);
        _created.Add(offline);
        return offline;
    }

    private sealed class FakeTileCache : IMapTileCache
    {
        public int Removed { get; set; }

        public Exception? Error { get; set; }

        public int Calls { get; private set; }

        public int Clear()
        {
            Calls++;
            return Error is { } error ? throw error : Removed;
        }
    }
}
