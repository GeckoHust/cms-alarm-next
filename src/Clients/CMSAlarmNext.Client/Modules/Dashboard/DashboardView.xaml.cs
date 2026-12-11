using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Modules.Dashboard;

public partial class DashboardView : UserControl
{
    // Kiểm mỗi 15 s; ViewModel tự quyết đã tới hạn làm mới (1 / 5 phút / tắt) hay chưa.
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(15) };
    public DashboardView()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) =>
        {
            if (DataContext is DashboardViewModel vm && IsVisible) await vm.RefreshIfDueAsync();
        };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
        SizeChanged += (_, _) => ApplyLayout(ActualWidth);
    }
    // Màn hẹp: mỗi hàng thẻ xếp dọc thay vì chia cột.
    private void ApplyLayout(double width)
    {
        Stack(RowOne, width < 1100);
        Stack(RowTwo, width < 1250);
        Stack(RowThree, width < 1100);
    }
    private static void Stack(Grid grid, bool compact)
    {
        var columns = grid.ColumnDefinitions.Count;
        var index = 0;
        foreach (UIElement child in grid.Children)
        {
            Grid.SetColumn(child, compact ? 0 : index);
            Grid.SetRow(child, compact ? index : 0);
            Grid.SetColumnSpan(child, compact ? columns : 1);
            index++;
        }
    }
}
