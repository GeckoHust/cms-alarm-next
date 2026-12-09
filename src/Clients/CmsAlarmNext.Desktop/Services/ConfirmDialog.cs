using System.Windows;
using CmsAlarmNext.Desktop.Presentation;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>Hỏi Có / Không bằng hộp thoại hệ thống, gắn cửa sổ chính; mặc định "Không" (VMC-3 — lưu khung mặc định dùng chung).</summary>
public sealed class ConfirmDialog : IConfirmDialog
{
    public bool Confirm(string title, string message)
    {
        var owner = Application.Current?.MainWindow;
        var result = owner is not null
            ? MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            : MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }
}
