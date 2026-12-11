using System.Windows;
namespace CMSAlarmNext.Client.Modules.Alarms;

// Cửa sổ popup báo động: không lấy focus (ShowActivated = false), luôn trên cùng, đặt ở góc dưới phải vùng làm việc màn hình chính.
public partial class AlarmPopupWindow : Window
{
    public AlarmPopupWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => PlaceBottomRight();
    }
    public void PlaceBottomRight()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 16;
        Top = area.Bottom - ActualHeight - 16;
    }
}
