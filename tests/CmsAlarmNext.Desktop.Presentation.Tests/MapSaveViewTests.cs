using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>VMC-3: lưu khung đang xem làm khung mặc định của bản đồ GIS — quyền (ẩn khi không rõ), xác nhận, revision / xung đột, dữ liệu mẫu.</summary>
public sealed class MapSaveViewTests : IDisposable
{
    private static readonly Guid G = Id(50);
    private static readonly MapGeoViewDto Home = new(21.0, 105.8, 10, 17);

    private readonly ScriptedMapApi _api = new() { CanSaveGeoView = true };
    private readonly FakePreferences _preferences = new();
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero));
    private readonly FakeConfirm _confirm = new();
    private readonly List<OperatorMapViewModel> _created = [];

    public void Dispose()
    {
        foreach (var vm in _created)
        {
            vm.Dispose();
        }
    }

    [Fact]
    public async Task Pin_shows_only_on_geo_maps_when_the_source_allows_and_a_confirm_dialog_exists()
    {
        Assert.True((await OpenGeo()).CanSaveGeoView);

        _api.CanSaveGeoView = false;   // không có quyền / nguồn không hỗ trợ ⇒ ẩn (fail-closed)
        Assert.False((await OpenGeo()).CanSaveGeoView);

        _api.CanSaveGeoView = true;
        var noConfirm = Create(confirm: false);
        await noConfirm.RefreshAsync(CancellationToken.None);
        Assert.False(noConfirm.CanSaveGeoView);
        Assert.False(await noConfirm.SaveGeoViewAsync(16, 108, 12));
        Assert.Empty(_api.Saves);

        _api.Catalog = new MapCatalogDto(1, [Map(A, null, "A", null)]);
        var floor = Create();
        await floor.RefreshAsync(CancellationToken.None);
        Assert.False(floor.CanSaveGeoView);
        Assert.False(await floor.SaveGeoViewAsync(16, 108, 12));
        Assert.Empty(_api.Saves);
    }

    [Fact]
    public async Task Saving_asks_first_sends_the_revision_and_the_new_view_becomes_home()
    {
        var vm = await OpenGeo();
        var homes = new List<MapGeoViewDto>();
        vm.GeoViewSaved += (_, home) => homes.Add(home);

        _confirm.Answer = false;
        Assert.False(await vm.SaveGeoViewAsync(16.05, 108.2, 12.5));
        Assert.Empty(_api.Saves);
        Assert.Equal(("[vi] Map_SaveViewTitle", "[vi] Map_SaveViewConfirm"), Assert.Single(_confirm.Asked));

        _confirm.Answer = true;
        Assert.True(await vm.SaveGeoViewAsync(16.05, 108.2, 12.5));

        Assert.Equal((G, 3L, 16.05, 108.2, 12.5), Assert.Single(_api.Saves));
        var saved = Assert.Single(homes);
        Assert.Equal((16.05, 108.2, 12.5, 17), (saved.Latitude, saved.Longitude, saved.Zoom, saved.MaxZoom));
        Assert.Equal(4, vm.Current?.Revision);   // đã nạp lại danh mục
        Assert.Equal(12.5, vm.Current?.Geo?.Zoom);
        Assert.Equal("[vi] Map_SaveViewDone", vm.Notice);
        Assert.False(vm.IsSavingGeoView);
    }

    [Theory]
    [InlineData(25.0, 17.0)]   // quá zoom tối đa của bản đồ ⇒ kẹp
    [InlineData(1.0, 2.0)]     // dưới zoom nhỏ nhất ⇒ kẹp
    public async Task Zoom_is_clamped_to_the_map_range(double zoom, double expected)
    {
        var vm = await OpenGeo();
        Assert.True(await vm.SaveGeoViewAsync(16, 108, zoom));
        Assert.Equal(expected, Assert.Single(_api.Saves).Zoom);
    }

    [Fact]
    public async Task A_conflict_reloads_the_catalog_and_never_overwrites()
    {
        var vm = await OpenGeo();
        var homes = 0;
        vm.GeoViewSaved += (_, _) => homes++;
        _api.NextSaveError = new MapConflictException();
        var calls = _api.CatalogCalls;

        Assert.False(await vm.SaveGeoViewAsync(16, 108, 12));

        Assert.Single(_api.Saves);   // không tự thử lại
        Assert.Equal(calls + 1, _api.CatalogCalls);
        Assert.Equal("[vi] Map_SaveViewConflict", vm.Notice);
        Assert.Equal(0, homes);
    }

    [Fact]
    public async Task Missing_map_and_server_errors_are_reported()
    {
        var vm = await OpenGeo();

        _api.NextSaveError = new MapResourceNotFoundException();
        Assert.False(await vm.SaveGeoViewAsync(16, 108, 12));
        Assert.Equal("[vi] Map_SaveViewGone", vm.Notice);

        _api.NextSaveError = new HttpRequestException("503");
        Assert.False(await vm.SaveGeoViewAsync(16, 108, 12));
        Assert.Equal("[vi] Map_SaveViewFailed", vm.Notice);

        _api.NextSaveError = new ServerNotSupportedException("không có quyền");
        Assert.False(await vm.SaveGeoViewAsync(16, 108, 12));
        Assert.Equal("[vi] Map_SaveViewFailed", vm.Notice);
        Assert.False(vm.IsSavingGeoView);
    }

    [Fact]
    public async Task Pin_is_locked_while_saving_and_a_second_press_is_ignored()
    {
        var vm = await OpenGeo();
        _api.SaveGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = vm.SaveGeoViewAsync(16, 108, 12);
        Assert.True(vm.IsSavingGeoView);
        Assert.False(vm.IsSaveGeoViewEnabled);
        Assert.False(await vm.SaveGeoViewAsync(16, 108, 13));

        _api.SaveGate.SetResult();
        Assert.True(await first);
        Assert.Single(_api.Saves);
        Assert.True(vm.IsSaveGeoViewEnabled);
    }

    [Fact]
    public async Task Sample_source_saves_in_memory_and_bumps_revision_and_catalog_version()
    {
        var api = new SampleMapApi(_time, TimeSpan.Zero);
        var catalog = await api.GetCatalogAsync(CancellationToken.None);
        var geo = catalog.Maps.First(m => m.Kind == MapKind.Geo);
        var floor = catalog.Maps.First(m => m.Kind == MapKind.Floor);
        Assert.Equal(1, geo.Revision);
        Assert.True(api.CanSaveGeoView);

        var saved = await api.SaveGeoViewAsync(geo.Id, 1, 16.05, 108.2, 12.5, CancellationToken.None);

        Assert.Equal((16.05, 108.2, 12.5, geo.Geo!.MaxZoom, geo.Geo.Basemap), (saved.Geo!.Latitude, saved.Geo.Longitude, saved.Geo.Zoom, saved.Geo.MaxZoom, saved.Geo.Basemap));
        Assert.Equal(2, saved.Revision);
        var after = await api.GetCatalogAsync(CancellationToken.None);
        Assert.Equal(catalog.Version + 1, after.Version);
        Assert.Equal(after.Version, (await api.GetLiveAsync(CancellationToken.None)).CatalogVersion);   // client khác nạp lại
        Assert.Equal(saved, after.Maps.Single(m => m.Id == geo.Id));

        await Assert.ThrowsAsync<MapConflictException>(() => api.SaveGeoViewAsync(geo.Id, 1, 16, 108, 12, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => api.SaveGeoViewAsync(floor.Id, floor.Revision, 16, 108, 12, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => api.SaveGeoViewAsync(geo.Id, 2, 16, 108, geo.Geo.MaxZoom + 1, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => api.SaveGeoViewAsync(geo.Id, 2, 91, 108, 12, CancellationToken.None));
        await Assert.ThrowsAsync<MapResourceNotFoundException>(() => api.SaveGeoViewAsync(Guid.NewGuid(), 1, 16, 108, 12, CancellationToken.None));
        Assert.False(new UnsupportedMapApi().CanSaveGeoView);
        await Assert.ThrowsAsync<ServerNotSupportedException>(() => new UnsupportedMapApi().SaveGeoViewAsync(geo.Id, 1, 16, 108, 12, CancellationToken.None));
    }

    private async Task<OperatorMapViewModel> OpenGeo()
    {
        _api.Catalog = new MapCatalogDto(1, [new MapDto(G, null, "G", 5, MapKind.Geo, null, null, 0, 0, [], Home, Revision: 3)]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        Assert.True(vm.IsGeo);
        return vm;
    }

    private OperatorMapViewModel Create(bool confirm = true)
    {
        var vm = new OperatorMapViewModel(_api, _preferences, _localizer, _time, NullLogger<OperatorMapViewModel>.Instance, confirm: confirm ? _confirm : null);
        _created.Add(vm);
        return vm;
    }

    private sealed class FakeConfirm : IConfirmDialog
    {
        public bool Answer { get; set; } = true;

        public List<(string Title, string Message)> Asked { get; } = [];

        public bool Confirm(string title, string message)
        {
            Asked.Add((title, message));
            return Answer;
        }
    }
}
