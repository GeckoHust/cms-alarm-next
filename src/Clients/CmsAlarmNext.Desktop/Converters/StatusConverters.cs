using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Presentation.Operator;

namespace CmsAlarmNext.Desktop.Converters;

/// <summary>Nhóm màu trạng thái — cùng nghĩa với Server UI (Bình thường xanh, Báo động đỏ, Sự cố cam, Tắt / không rõ xám).</summary>
public enum StatusTone
{
    Off,
    Ok,
    Alarm,
    Fault,
    Info,
}

/// <summary>
/// Trạng thái (enum của client) → cọ màu. Bảng ánh xạ ở <see cref="ToneOf"/>; cọ gán từ XAML để đổi màu không phải sửa code.
/// Màu luôn đi kèm chữ / icon ở View — không chỉ dựa vào màu.
/// </summary>
public sealed class StatusBrushConverter : IValueConverter
{
    public Brush Off { get; set; } = Brushes.Gray;

    public Brush Ok { get; set; } = Brushes.Green;

    public Brush Alarm { get; set; } = Brushes.Red;

    public Brush Fault { get; set; } = Brushes.Orange;

    public Brush Info { get; set; } = Brushes.SteelBlue;

    public static StatusTone ToneOf(object? value) => value switch
    {
        LinkHealth.Online => StatusTone.Ok,
        LinkHealth.Degraded => StatusTone.Fault,
        LinkHealth.Offline => StatusTone.Alarm,

        // Như Server UI: ARM xanh, DISARM xám, không rõ cam (không bao giờ hiện như DISARM).
        ArmState.Armed => StatusTone.Ok,
        ArmState.Disarmed => StatusTone.Off,
        ArmState.Unknown => StatusTone.Fault,

        IncidentKind.Alarm => StatusTone.Alarm,
        IncidentKind.Fault => StatusTone.Fault,

        EventSeverity.Alarm => StatusTone.Alarm,
        EventSeverity.Fault => StatusTone.Fault,
        EventSeverity.Normal => StatusTone.Ok,
        EventSeverity.Info => StatusTone.Info,

        // Tổng quan (TQ-01): mất kết nối hẳn đỏ như LinkHealth.Offline; không rõ / một phần cam; chưa có dữ liệu xám.
        SiteSeverity.Alarm or SiteSeverity.Offline => StatusTone.Alarm,
        SiteSeverity.Fault or SiteSeverity.Unknown or SiteSeverity.Degraded => StatusTone.Fault,
        SiteSeverity.Normal => StatusTone.Ok,
        DashboardTone.Critical => StatusTone.Alarm,
        DashboardTone.Warning => StatusTone.Fault,
        DashboardTone.Ok => StatusTone.Ok,
        DashboardTone.Unknown => StatusTone.Off,

        ServerState.Online => StatusTone.Ok,
        ServerState.Offline => StatusTone.Alarm,

        // Bộ đếm báo động: có ⇒ đỏ.
        bool flag => flag ? StatusTone.Alarm : StatusTone.Off,
        int count => count > 0 ? StatusTone.Alarm : StatusTone.Off,
        _ => StatusTone.Off,
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => ToneOf(value) switch
    {
        StatusTone.Ok => Ok,
        StatusTone.Alarm => Alarm,
        StatusTone.Fault => Fault,
        StatusTone.Info => Info,
        _ => Off,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Hiện / ẩn theo giá trị: bool true, số khác 0, chuỗi khác rỗng, đối tượng khác null ⇒ Visible.
/// <see cref="Invert"/> đảo ngược.
/// </summary>
public sealed class VisibleWhenConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = value switch
        {
            null => false,
            bool flag => flag,
            int number => number != 0,
            long number => number != 0,
            string text => text.Length > 0,
            _ => true,
        };
        return visible != Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
