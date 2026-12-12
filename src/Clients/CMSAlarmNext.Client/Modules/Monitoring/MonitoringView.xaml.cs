using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CMSAlarmNext.Client.Presentation.Modules.Monitoring;
namespace CMSAlarmNext.Client.Modules.Monitoring;
public partial class MonitoringView : UserControl
{
    public MonitoringView() => InitializeComponent();
    private void RegionChanged(object sender, RoutedPropertyChangedEventArgs<object> e) { if (DataContext is MonitoringViewModel vm && e.NewValue is not null) vm.SelectRegion(e.NewValue); }
    private void OpenStation(object sender, MouseButtonEventArgs e) { if (DataContext is MonitoringViewModel vm && vm.OpenCommand.CanExecute(null)) vm.OpenCommand.Execute(null); }
    private void StationKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter && DataContext is MonitoringViewModel vm && vm.OpenCommand.CanExecute(null)) { vm.OpenCommand.Execute(null); e.Handled = true; } }
}
