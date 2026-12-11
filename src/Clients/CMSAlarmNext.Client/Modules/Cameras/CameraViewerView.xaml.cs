using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
namespace CMSAlarmNext.Client.Modules.Cameras;

public partial class CameraViewerView : UserControl
{
    private const string CameraFormat = "CMSAlarmNext.MockCameraId";
    private Point _dragStart;
    private GridLength _treeWidth = new(250);
    public CameraViewerView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CameraViewModel old) old.PropertyChanged -= CameraChanged;
            if (e.NewValue is CameraViewModel current) current.PropertyChanged += CameraChanged;
            UpdateFullscreen();
        };
    }
    private void CameraChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(CameraViewModel.IsFullscreen)) UpdateFullscreen(); }
    private void UpdateFullscreen()
    {
        var full = DataContext is CameraViewModel { IsFullscreen: true };
        if (full)
        {
            if (TreeColumn.Width.Value > 0) _treeWidth = TreeColumn.Width;
            TreeColumn.MinWidth = 0; TreeColumn.Width = new(0);
        }
        else { TreeColumn.MinWidth = 190; TreeColumn.Width = _treeWidth; }
        Grid.SetColumn(VideoArea, full ? 0 : 2); Grid.SetColumnSpan(VideoArea, full ? 3 : 1);
    }
    private void ClearSearch(object sender, RoutedEventArgs e) { if (DataContext is CameraViewModel vm) vm.Search = ""; }
    private void CameraSelected(object sender, RoutedPropertyChangedEventArgs<object> e) { if (DataContext is CameraViewModel vm && e.NewValue is CameraRow row) vm.SelectedCamera = row; }
    private void CameraMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        if (e.ClickCount == 2 && DataContext is CameraViewModel vm && ((FrameworkElement)sender).DataContext is CameraRow row)
        { vm.AssignCameraToTile(row.Camera.Id, vm.SelectedTile); e.Handled = true; }
    }
    private void CameraMouseMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(this);
        if (e.LeftButton != MouseButtonState.Pressed || (Math.Abs(point.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)) return;
        if (((FrameworkElement)sender).DataContext is CameraRow row)
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(CameraFormat, row.Camera.Id), DragDropEffects.Copy);
    }
    private static Guid? DraggedCamera(IDataObject data) => data.GetDataPresent(CameraFormat) && data.GetData(CameraFormat) is Guid id ? id : null;
    private void TileDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DraggedCamera(e.Data) is { } id && DataContext is CameraViewModel vm && vm.Cameras.Any(c => c.Camera.Id == id) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private void TileDrop(object sender, DragEventArgs e)
    {
        if (DraggedCamera(e.Data) is { } id && DataContext is CameraViewModel vm)
            vm.AssignCameraToTile(id, ((FrameworkElement)sender).DataContext as CameraTile);
        e.Handled = true;
    }
    private void TileMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not CameraViewModel vm || ((FrameworkElement)sender).DataContext is not CameraTile tile) return;
        vm.SelectedTile = tile;
        if (e.ClickCount == 2) { vm.ZoomCommand.Execute(tile); e.Handled = true; }
    }
}
