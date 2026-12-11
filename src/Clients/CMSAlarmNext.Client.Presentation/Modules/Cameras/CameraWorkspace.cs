using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
namespace CMSAlarmNext.Client.Presentation.Modules.Cameras;

public sealed partial class CameraViewModel
{
    private ICameraViewStore? _store;
    private IClientLog? _viewLog;
    private string _owner = "", _viewName = "", _viewMessage = "";
    private bool _fullscreen;
    private CameraTile? _zoomedTile;
    private SavedCameraView? _selectedView;
    public ObservableCollection<CameraGroup> Groups { get; } = [];
    public ObservableCollection<SavedCameraView> SavedViews { get; } = [];
    public IEnumerable<CameraTile> VisibleTiles => _zoomedTile is { } tile ? new[] { tile } : Tiles;
    public bool IsZoomed => _zoomedTile is not null;
    public bool IsFullscreen { get => _fullscreen; set => SetProperty(ref _fullscreen, value); }
    public string ViewName { get => _viewName; set => SetProperty(ref _viewName, value); }
    public string ViewMessage => Text[_viewMessage];
    public SavedCameraView? SelectedView
    {
        get => _selectedView;
        set { if (SetProperty(ref _selectedView, value)) { ViewName = value?.Name ?? ""; NotifyViewCommands(); } }
    }
    public IRelayCommand<string> SetLayoutCommand { get; private set; } = null!;
    public IRelayCommand RefreshCommand { get; private set; } = null!;
    public IRelayCommand CloseAllCommand { get; private set; } = null!;
    public IRelayCommand<CameraTile> CloseTileCommand { get; private set; } = null!;
    public IRelayCommand<CameraTile> ZoomCommand { get; private set; } = null!;
    public IRelayCommand FullscreenCommand { get; private set; } = null!;
    public IRelayCommand SaveNewViewCommand { get; private set; } = null!;
    public IRelayCommand SaveViewCommand { get; private set; } = null!;
    public IRelayCommand OpenViewCommand { get; private set; } = null!;
    public IRelayCommand RenameViewCommand { get; private set; } = null!;
    public IRelayCommand DeleteViewCommand { get; private set; } = null!;
    private void InitializeViews(ICameraViewStore? store, string owner, IClientLog? log)
    {
        _store = store; _owner = owner; _viewLog = log;
        SetLayoutCommand = new RelayCommand<string>(s => { if (int.TryParse(s, out var size)) { ExitZoom(); Layout = size; } });
        RefreshCommand = new RelayCommand(() => { RebuildSites(); Filter(); });
        CloseAllCommand = new RelayCommand(() => { foreach (var tile in Tiles) tile.Camera = null; });
        CloseTileCommand = new RelayCommand<CameraTile>(tile => { if (tile is not null && Tiles.Contains(tile)) tile.Camera = null; });
        ZoomCommand = new RelayCommand<CameraTile>(ToggleZoom);
        FullscreenCommand = new RelayCommand(() => IsFullscreen = !IsFullscreen);
        SaveNewViewCommand = new RelayCommand(() => SaveView(true));
        SaveViewCommand = new RelayCommand(() => SaveView(false), () => SelectedView is not null);
        OpenViewCommand = new RelayCommand(OpenView, () => SelectedView is not null);
        RenameViewCommand = new RelayCommand(RenameView, () => SelectedView is not null);
        DeleteViewCommand = new RelayCommand(DeleteView, () => SelectedView is not null);
        try
        {
            foreach (var view in (store?.Load(owner) ?? []).Where(v => v is not null && v.Id != Guid.Empty && !string.IsNullOrWhiteSpace(v.Name) && v.Name.Length <= 80 && Layouts.Contains(v.Layout) && v.CameraIds is not null).DistinctBy(v => v.Id).Take(50))
                SavedViews.Add(view with { CameraIds = Enumerable.Range(0, view.Layout).Select(i => i < view.CameraIds.Count && _all.Any(c => c.Camera.Id == view.CameraIds[i]) ? view.CameraIds[i] : null).ToArray() });
        }
        catch (Exception e) { _viewLog?.Error("Đọc bố cục camera", e); Message("ViewLoadError"); }
    }
    public bool AssignCameraToTile(Guid cameraId, CameraTile? tile)
    {
        var camera = _all.FirstOrDefault(c => c.Camera.Id == cameraId);
        if (camera is null || tile is null || !Tiles.Contains(tile)) return false;
        tile.Camera = camera; SelectedTile = tile; return true;
    }
    private void ToggleZoom(CameraTile? tile)
    {
        if (tile is null || !Tiles.Contains(tile)) return;
        _zoomedTile = IsZoomed ? null : tile;
        SelectedTile = tile; NotifyGrid();
    }
    public void ExitZoom() { _zoomedTile = null; NotifyGrid(); }
    private void NotifyGrid() { var selected = _zoomedTile ?? SelectedTile; OnPropertyChanged(nameof(VisibleTiles)); OnPropertyChanged(nameof(IsZoomed)); OnPropertyChanged(nameof(Columns)); if (selected is not null && Tiles.Contains(selected)) SelectedTile = selected; }
    private void NotifyViewCommands()
    {
        SaveViewCommand.NotifyCanExecuteChanged(); OpenViewCommand.NotifyCanExecuteChanged();
        RenameViewCommand.NotifyCanExecuteChanged(); DeleteViewCommand.NotifyCanExecuteChanged();
    }
    private void Message(string key) { _viewMessage = key; OnPropertyChanged(nameof(ViewMessage)); }
    private bool ValidName(Guid? replacing)
    {
        var name = ViewName.Trim();
        if (name.Length is 0 or > 80 || SavedViews.Any(v => v.Id != replacing && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))) { Message("ViewNameInvalid"); return false; }
        return true;
    }
    private bool Persist(IReadOnlyList<SavedCameraView> views, Guid? select)
    {
        try
        {
            if (_store is null) { Message("ViewSaveError"); return false; }
            _store.Save(_owner, views);
            SavedViews.Clear(); foreach (var view in views) SavedViews.Add(view);
            SelectedView = SavedViews.FirstOrDefault(v => v.Id == select);
            Message("ViewSaved"); return true;
        }
        catch (Exception e) { _viewLog?.Error("Lưu bố cục camera", e); Message("ViewSaveError"); return false; }
    }
    private void SaveView(bool create)
    {
        if (!create && SelectedView is null) return;
        if (create && SavedViews.Count >= 50) { Message("ViewLimit"); return; }
        var id = create ? Guid.NewGuid() : SelectedView!.Id;
        if (!ValidName(create ? null : id)) return;
        var next = new SavedCameraView(id, ViewName.Trim(), Layout, Tiles.Select(t => t.Camera?.Camera.Id).ToArray());
        Persist(SavedViews.Where(v => v.Id != id).Append(next).ToArray(), id);
    }
    private void OpenView()
    {
        if (SelectedView is not { } view || !SavedViews.Contains(view)) return;
        ExitZoom(); Layout = view.Layout;
        for (var i = 0; i < Tiles.Count; i++) Tiles[i].Camera = i < view.CameraIds.Count ? _all.FirstOrDefault(c => c.Camera.Id == view.CameraIds[i]) : null;
        SelectedTile = Tiles.FirstOrDefault(); Message("ViewOpened");
    }
    private void RenameView()
    {
        if (SelectedView is not { } view || !ValidName(view.Id)) return;
        Persist(SavedViews.Select(v => v.Id == view.Id ? v with { Name = ViewName.Trim() } : v).ToArray(), view.Id);
    }
    private void DeleteView()
    {
        if (SelectedView is not { } view) return;
        if (Persist(SavedViews.Where(v => v.Id != view.Id).ToArray(), null)) Message("ViewDeleted");
    }
}
