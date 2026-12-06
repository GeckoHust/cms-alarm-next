using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>VMC-1: bố cục tab Bản đồ theo VMSPro.Client — đường dẫn bấm được, bản đồ con chưa đặt, đếm camera, kết quả chọn vùng, kéo giãn mặt bằng.</summary>
public sealed class MapBrowseTests : IDisposable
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

    [Fact]
    public async Task Breadcrumb_lists_the_path_and_any_ancestor_opens_on_click()
    {
        _api.Catalog = Catalog();
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Open(C);

        Assert.Equal([new MapCrumb(A, "A", false), new MapCrumb(B, "B", false), new MapCrumb(C, "C", true)], vm.Breadcrumb);
        Assert.Contains(nameof(OperatorMapViewModel.Breadcrumb), changed);

        vm.OpenMapCommand.Execute(A);
        Assert.Equal(A, vm.Current?.Id);
        Assert.Equal([new MapCrumb(A, "A", true)], vm.Breadcrumb);
        Assert.Equal(A, _preferences.Current.LastMapId);
    }

    [Fact]
    public async Task Child_maps_without_a_link_item_are_offered_as_unplaced()
    {
        _api.Catalog = Catalog();
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);

        vm.Open(A);
        Assert.False(vm.HasUnplacedChildren);   // B đã đặt trên A

        vm.Open(B);
        Assert.True(vm.HasUnplacedChildren);
        Assert.Equal([C], vm.UnplacedChildren.Select(m => m.Id));

        vm.Open(C);
        Assert.Empty(vm.UnplacedChildren);
    }

    [Fact]
    public async Task Camera_count_follows_the_open_map()
    {
        var camera = MapObjectRef.Camera(Id(500));
        _api.Catalog = new MapCatalogDto(1, [Map(A, null, "A", null, Item(X), Item(camera), Item(MapObjectRef.Camera(Id(501)))), Map(D, null, "D", null, Item(Z))]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);

        vm.Open(A);
        Assert.Equal(2, vm.CameraCount);
        Assert.True(vm.HasCameras);
        Assert.Equal("[vi] Map_CameraCount", vm.CameraText);

        vm.Open(D);
        Assert.False(vm.HasCameras);
    }

    [Fact]
    public async Task Area_selection_lists_named_items_and_a_row_flies_to_its_item()
    {
        var gate = MapObjectRef.Input(Device, 10);
        var door = MapObjectRef.Input(Device, 11);
        _api.Catalog = new MapCatalogDto(1,
        [
            Map(A, null, "A", null, Item(gate) with { Name = "Cổng" }, Item(door) with { Name = "Cửa sau" }, Item(Z) with { Name = "Ngoài vùng" }),
            Map(D, null, "D", null) with { SortOrder = 1 },
        ]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        vm.Open(A);
        var centered = new List<SceneKey>();
        vm.CenterRequested += (_, key) => centered.Add(key);

        vm.ShowSelection([Key(door), Key(gate), new SceneKey(SceneItemKind.Input, Guid.NewGuid(), 0)]);

        Assert.True(vm.HasSelection);
        Assert.Equal(["Cổng", "Cửa sau"], vm.SelectedItems.Select(r => r.Name));   // theo tên; mục lạ bỏ qua
        Assert.Equal("[vi] Map_SelectionTitle", vm.SelectionTitle);
        vm.GoToItemCommand.Execute(vm.SelectedItems[1]);
        Assert.Equal([Key(door)], centered);

        vm.CloseSelectionCommand.Execute(null);
        Assert.False(vm.HasSelection);

        // Vùng trống: báo, không mở ô
        vm.ShowSelection([]);
        Assert.False(vm.HasSelection);
        Assert.Equal("[vi] Map_SelectionNone", vm.Notice);

        // Đổi bản đồ thì đóng ô kết quả
        vm.ShowSelection([Key(gate)]);
        vm.Open(D);
        Assert.False(vm.HasSelection);
    }

    [Fact]
    public void Floor_stretch_is_remembered_per_machine()
    {
        var vm = Create();
        Assert.False(vm.FloorStretch);

        vm.FloorStretch = true;

        Assert.True(_preferences.Current.MapFloorStretch);
        Assert.True(Create().FloorStretch);
    }

    private static SceneKey Key(MapObjectRef target) => ClientSceneBuilder.ToKey(target);

    private OperatorMapViewModel Create()
    {
        var vm = new OperatorMapViewModel(_api, _preferences, _localizer, _time, NullLogger<OperatorMapViewModel>.Instance);
        _created.Add(vm);
        return vm;
    }
}
