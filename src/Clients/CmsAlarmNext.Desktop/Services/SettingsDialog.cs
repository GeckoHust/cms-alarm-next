using System.Windows;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CmsAlarmNext.Desktop.Views;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>Mở cửa sổ Cài đặt dạng modal trên cửa sổ chính.</summary>
public sealed class SettingsDialog : ISettingsDialog
{
    public bool Show(SettingsViewModel settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var window = new SettingsWindow(settings) { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true;
    }
}
