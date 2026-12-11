using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
namespace CMSAlarmNext.Client.Presentation.Tests;
public class CameraTests
{
    private static readonly Guid Allowed = Guid.Empty;
    private static readonly DemoSession Session = new("test", "Operator", new HashSet<Guid> { Allowed }, new HashSet<string> { "Cameras", "CameraViewer" });
    [Fact] public void Catalog_is_fail_closed_and_filters_site_and_search()
    {
        using var vm = new CameraViewModel(new Catalog(), Session, new Text(), false, _ => { });
        Assert.Equal(2, vm.Cameras.Count); Assert.DoesNotContain(vm.Cameras, c => c.SiteName == "SECRET");
        vm.Search = "CAM-2"; Assert.Single(vm.Cameras); Assert.Equal(LinkState.Unknown, vm.SelectedCamera!.Camera.State);
        vm.Search = "missing"; Assert.True(vm.IsEmpty); Assert.Null(vm.SelectedCamera); Assert.False(vm.OpenCommand.CanExecute(null));
        vm.Search = ""; vm.SelectedSite = new("invalid", "invalid"); Assert.Empty(vm.Cameras);
        using var none = new CameraViewModel(new Catalog(), Session with { AllowedSites = new HashSet<Guid>() }, new Text(), true, _ => { });
        Assert.Empty(none.Cameras); Assert.All(none.Tiles, t => Assert.Null(t.Camera));
        using var denied = new CameraViewModel(new Catalog(), Session with { Capabilities = new HashSet<string>() }, new Text(), false, _ => { });
        Assert.Empty(denied.Cameras);
    }
    [Fact] public void Layout_assignment_clear_and_unknown_are_consistent()
    {
        using var vm = new CameraViewModel(new Catalog(), Session, new Text(), true, _ => { });
        foreach (var count in new[] { 1, 4, 9, 16 }) { vm.Layout = count; Assert.Equal(count, vm.Tiles.Count); Assert.Equal(count, vm.Columns * vm.Columns); }
        vm.Layout = 3; Assert.Equal(16, vm.Layout);
        vm.SelectedTile = vm.Tiles[15]; vm.SelectedCamera = vm.Cameras[1]; vm.AssignCommand.Execute(null);
        Assert.Equal("CameraUnknown", vm.Tiles[15].Status); Assert.False(vm.Tiles[15].HasImage);
        vm.ClearCommand.Execute(null); Assert.Null(vm.Tiles[15].Camera);
        vm.SelectedCamera = vm.Cameras[0]; vm.AssignCommand.Execute(null); Assert.True(vm.Tiles[15].HasImage);
        vm.Layout = 1; Assert.Same(vm.Tiles[0], vm.SelectedTile);
        vm.ShowCamera(Guid.NewGuid()); Assert.Equal("CAM-1", vm.Tiles[0].Title);
    }
    [Fact] public void Open_passes_exact_camera_and_dispose_unsubscribes_language()
    {
        var text = new Text(); CameraInfo? opened = null;
        var vm = new CameraViewModel(new Catalog(), Session, text, false, c => opened = c);
        vm.SelectedCamera = vm.Cameras[1]; vm.OpenCommand.Execute(null); Assert.Equal(vm.SelectedCamera.Camera, opened);
        var changes = 0; vm.Cameras.CollectionChanged += (_, _) => changes++;
        text.SetLanguage("en-US"); Assert.True(changes > 0);
        Assert.Equal(1, text.Subscribers); vm.Dispose(); Assert.Equal(0, text.Subscribers); Assert.Empty(vm.Tiles);
    }
    [Fact] public void Zoom_restores_exact_layout_and_rejects_external_drop()
    {
        using var vm = new CameraViewModel(new Catalog(), Session, new Text(), true, _ => { });
        vm.Layout = 9; vm.Tiles[2].Camera = null;
        var before = vm.Tiles.ToArray(); var ids = before.Select(t => t.Camera?.Camera.Id).ToArray();
        vm.ZoomCommand.Execute(vm.Tiles[1]); Assert.True(vm.IsZoomed); Assert.Equal(1, vm.Columns); Assert.Single(vm.VisibleTiles);
        vm.ZoomCommand.Execute(vm.Tiles[1]); Assert.False(vm.IsZoomed); Assert.Equal(3, vm.Columns);
        Assert.Equal(before, vm.Tiles); Assert.Equal(ids, vm.Tiles.Select(t => t.Camera?.Camera.Id));
        Assert.False(vm.AssignCameraToTile(Guid.NewGuid(), vm.Tiles[0]));
        Assert.False(vm.AssignCameraToTile(vm.Cameras[0].Camera.Id, new CameraTile(99, new Text())));
        Assert.True(vm.AssignCameraToTile(vm.Cameras[1].Camera.Id, vm.Tiles[8]));
        vm.CloseTileCommand.Execute(vm.Tiles[8]); Assert.Null(vm.Tiles[8].Camera);
        vm.CloseAllCommand.Execute(null); Assert.All(vm.Tiles, t => Assert.Null(t.Camera));
    }
    [Fact] public void Saved_views_roundtrip_rename_delete_and_filter_lost_permissions()
    {
        var store = new ViewStore();
        using (var vm = new CameraViewModel(new Catalog(), Session, new Text(), true, _ => { }, store))
        {
            vm.Layout = 9; vm.Tiles[1].Camera = null; vm.ViewName = "Gate"; vm.SaveNewViewCommand.Execute(null);
            Assert.Single(vm.SavedViews); vm.CloseAllCommand.Execute(null); vm.OpenViewCommand.Execute(null);
            Assert.Equal("CAM-1", vm.Tiles[0].Title); Assert.Null(vm.Tiles[1].Camera);
            vm.ViewName = "Entry"; vm.RenameViewCommand.Execute(null); Assert.Equal("Entry", vm.SelectedView!.Name);
            vm.SaveNewViewCommand.Execute(null); Assert.Single(vm.SavedViews); Assert.Equal("ViewNameInvalid", vm.ViewMessage);
            vm.ViewName = " "; vm.SaveViewCommand.Execute(null); Assert.Equal("ViewNameInvalid", vm.ViewMessage);
        }
        using var restored = new CameraViewModel(new Catalog(), Session with { AllowedSites = new HashSet<Guid>() }, new Text(), true, _ => { }, store);
        restored.SelectedView = Assert.Single(restored.SavedViews); restored.OpenViewCommand.Execute(null);
        Assert.Equal(9, restored.Layout); Assert.All(restored.Tiles, t => Assert.Null(t.Camera));
        restored.DeleteViewCommand.Execute(null); Assert.Empty(store.Views); Assert.Empty(restored.SavedViews);
    }
    [Fact] public void Failed_save_does_not_claim_success_or_mutate_saved_views()
    {
        var store = new ViewStore { Fail = true };
        using var vm = new CameraViewModel(new Catalog(), Session, new Text(), true, _ => { }, store);
        vm.ViewName = "Gate"; vm.SaveNewViewCommand.Execute(null);
        Assert.Equal("ViewSaveError", vm.ViewMessage); Assert.Empty(vm.SavedViews);
        vm.IsFullscreen = true; vm.Dispose(); Assert.False(vm.IsFullscreen);
    }
    [Fact] public void Malformed_views_are_skipped_and_tree_matches_filter()
    {
        var store = new ViewStore { Views = [new(Guid.NewGuid(), "Bad", 3, []), new(Guid.NewGuid(), "Good", 4, [Guid.NewGuid()])] };
        using var vm = new CameraViewModel(new Catalog(), Session, new Text(), true, _ => { }, store);
        Assert.Single(vm.SavedViews); Assert.All(vm.SavedViews[0].CameraIds, id => Assert.Null(id));
        Assert.Single(vm.Groups); Assert.Equal(2, vm.Groups[0].Cameras.Count);
        vm.Search = "CAM-2"; Assert.Single(vm.Groups[0].Cameras);
        vm.Search = "SECRET"; Assert.Empty(vm.Groups);
    }
    private sealed class ViewStore : ICameraViewStore
    {
        public IReadOnlyList<SavedCameraView> Views { get; set; } = [];
        public bool Fail { get; set; }
        public IReadOnlyList<SavedCameraView> Load(string account) => Views;
        public void Save(string account, IReadOnlyList<SavedCameraView> views) { if (Fail) throw new IOException("Lỗi ghi giả lập"); Views = views.ToArray(); }
    }
    private sealed class Catalog : ICameraCatalog
    {
        public IReadOnlyList<CameraInfo> GetCameras() => [new(new Guid(1,0,0,new byte[8]), Allowed,"CAM-1","ST-01",LinkState.Online), new(new Guid(2,0,0,new byte[8]), Allowed,"CAM-2","ST-01",LinkState.Unknown), new(Guid.NewGuid(),Guid.NewGuid(),"CAM-SECRET","SECRET",LinkState.Offline)];
    }
    private sealed class Text : IText
    {
        private PropertyChangedEventHandler? _changed;
        public int Subscribers { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged { add { _changed += value; Subscribers++; } remove { _changed -= value; Subscribers--; } }
        public string this[string key] => key;
        public string Language => "vi";
        public void SetLanguage(string language) => _changed?.Invoke(this, new("Item[]"));
    }
}