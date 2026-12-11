using System.Windows.Controls;
namespace CMSAlarmNext.Client.Modules.Alarms;

public partial class AlarmCenterView : UserControl
{
    // Màn hẹp: cột chi tiết co theo tỷ lệ (340–430 px) trong XAML, không đổi kích thước ở code-behind.
    public AlarmCenterView() => InitializeComponent();
}
