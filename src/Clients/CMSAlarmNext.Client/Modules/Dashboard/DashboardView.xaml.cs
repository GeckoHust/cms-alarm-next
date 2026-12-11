using System.Windows;
using System.Windows.Controls;
namespace CMSAlarmNext.Client.Modules.Dashboard;
public partial class DashboardView : UserControl
{
    public static readonly DependencyProperty MetricColumnsProperty = DependencyProperty.Register(nameof(MetricColumns), typeof(int), typeof(DashboardView), new PropertyMetadata(3));
    public int MetricColumns { get => (int)GetValue(MetricColumnsProperty); set => SetValue(MetricColumnsProperty, value); }
    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            var compact = ActualWidth < 950;
            MetricColumns = ActualWidth >= 1350 ? 6 : 3;
            Grid.SetColumn(AlarmsPanel, compact ? 0 : 1); Grid.SetRow(AlarmsPanel, compact ? 1 : 0);
            Grid.SetColumnSpan(StationsPanel, compact ? 2 : 1); Grid.SetColumnSpan(AlarmsPanel, compact ? 2 : 1);
        };
    }
}
