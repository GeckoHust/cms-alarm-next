using System.Collections.ObjectModel;
using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Modules.Cameras;

public record CameraInfo(Guid Id, Guid SiteId, string Name, string SiteName, LinkState State);
public interface ICameraCatalog { IReadOnlyList<CameraInfo> GetCameras(); }
public record CameraRow(CameraInfo Camera, IText Text)
{
    public string Name => Camera.Name;
    public string SiteName => Camera.SiteName;
    public string Status => Text["Camera" + Camera.State];
}
public sealed class CameraTile(int number, IText text) : ObservableObject
{
    private CameraRow? _camera;
    public int Number { get; } = number;
    public CameraRow? Camera { get => _camera; set { if (SetProperty(ref _camera, value)) Refresh(); } }
    public string Title => Camera?.Name ?? text["EmptyTile"];
    public string Status => Camera?.Status ?? text["AssignHint"];
    public bool HasImage => Camera?.Camera.State == LinkState.Online;
    public void Refresh() { OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(HasImage)); }
}
public sealed partial class CameraViewModel : ObservableObject, IDisposable
{
    private readonly CameraRow[] _all;
    private readonly Action<CameraInfo> _open;
    private string _search = "";
    private Choice? _site;
    private CameraRow? _selectedCamera;
    private CameraTile? _selectedTile;
    private int _layout = 4;
    private bool _disposed;
    public IText Text { get; }
    public bool IsViewer { get; }
    public ObservableCollection<CameraRow> Cameras { get; } = [];
    public ObservableCollection<Choice> Sites { get; } = [];
    public ObservableCollection<CameraTile> Tiles { get; } = [];
    public IReadOnlyList<int> Layouts { get; } = new[] { 1, 4, 9, 16 };
    public int Layout { get => _layout; set { if (!Layouts.Contains(value) || !SetProperty(ref _layout, value)) return; Resize(); } }
    public int Columns => IsZoomed ? 1 : (int)Math.Sqrt(Layout);
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) Filter(); } }
    public Choice? SelectedSite { get => _site; set { if (SetProperty(ref _site, value)) Filter(); } }
    public CameraRow? SelectedCamera { get => _selectedCamera; set { if (SetProperty(ref _selectedCamera, value)) { AssignCommand.NotifyCanExecuteChanged(); OpenCommand.NotifyCanExecuteChanged(); } } }
    public CameraTile? SelectedTile { get => _selectedTile; set { if (SetProperty(ref _selectedTile, value)) { AssignCommand.NotifyCanExecuteChanged(); ClearCommand.NotifyCanExecuteChanged(); } } }
    public bool IsEmpty => Cameras.Count == 0;
    public IRelayCommand AssignCommand { get; }
    public IRelayCommand ClearCommand { get; }
    public IRelayCommand OpenCommand { get; }
    public CameraViewModel(ICameraCatalog? catalog, DemoSession session, IText text, bool viewer, Action<CameraInfo> open, ICameraViewStore? store = null, IClientLog? log = null)
    {
        Text = text; IsViewer = viewer; _open = open;
        var permitted = session.Capabilities.Contains(viewer ? "CameraViewer" : "Cameras");
        _all = (permitted ? catalog?.GetCameras() ?? [] : []).Where(c => session.AllowedSites.Contains(c.SiteId)).DistinctBy(c => c.Id).Select(c => new CameraRow(c, text)).ToArray();
        AssignCommand = new RelayCommand(() => { SelectedTile!.Camera = SelectedCamera; }, () => SelectedTile is not null && SelectedCamera is not null && Cameras.Contains(SelectedCamera));
        ClearCommand = new RelayCommand(() => { SelectedTile!.Camera = null; }, () => SelectedTile is not null);
        OpenCommand = new RelayCommand(() => _open(SelectedCamera!.Camera), () => SelectedCamera is not null && session.Capabilities.Contains("CameraViewer"));
        RebuildSites(); Resize();
        for (var i = 0; i < Math.Min(Tiles.Count, _all.Length); i++) Tiles[i].Camera = _all[i];
        InitializeViews(store, session.Account, log);
        Text.PropertyChanged += LanguageChanged;
    }
    public void ShowCamera(Guid id)
    {
        var camera = _all.FirstOrDefault(c => c.Camera.Id == id);
        if (camera is null) return;
        SelectedTile ??= Tiles.FirstOrDefault();
        if (SelectedTile is not null) SelectedTile.Camera = camera;
    }
    private void Resize()
    {
        while (Tiles.Count > Layout) Tiles.RemoveAt(Tiles.Count - 1);
        while (Tiles.Count < Layout) Tiles.Add(new(Tiles.Count + 1, Text));
        if (SelectedTile is null || !Tiles.Contains(SelectedTile)) SelectedTile = Tiles.FirstOrDefault();
        _zoomedTile = null;
        NotifyGrid();
    }
    private void Filter()
    {
        Cameras.Clear();
        foreach (var c in _all.Where(c => SelectedSite is not null && (SelectedSite.Key == "*" || SelectedSite.Key == c.Camera.SiteId.ToString()) && (string.IsNullOrWhiteSpace(Search) || c.Name.Contains(Search, StringComparison.OrdinalIgnoreCase) || c.SiteName.Contains(Search, StringComparison.OrdinalIgnoreCase)))) Cameras.Add(c);
        if (SelectedCamera is null || !Cameras.Contains(SelectedCamera)) SelectedCamera = Cameras.FirstOrDefault();
        Groups.Clear();
        foreach (var group in Cameras.GroupBy(c => c.SiteName)) Groups.Add(new(group.Key, group.ToArray()));
        OnPropertyChanged(nameof(IsEmpty)); AssignCommand.NotifyCanExecuteChanged();
    }
    private void RebuildSites()
    {
        var key = SelectedSite?.Key ?? "*";
        Sites.Clear(); Sites.Add(new("*", Text["CameraAllSites"]));
        foreach (var site in _all.DistinctBy(c => c.Camera.SiteId)) Sites.Add(new(site.Camera.SiteId.ToString(), site.SiteName));
        SelectedSite = Sites.FirstOrDefault(s => s.Key == key) ?? Sites[0];
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) { RebuildSites(); Filter(); OnPropertyChanged(nameof(ViewMessage)); foreach (var tile in Tiles) tile.Refresh(); }
    public void Dispose() { if (_disposed) return; _disposed = true; IsFullscreen = false; Text.PropertyChanged -= LanguageChanged; Tiles.Clear(); }
}