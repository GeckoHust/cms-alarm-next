namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>Hỏi người dùng Có / Không trước một thao tác ảnh hưởng chung (cài ở Desktop, test thay bằng bản giả).</summary>
public interface IConfirmDialog
{
    /// <returns>true = người dùng chọn Có.</returns>
    bool Confirm(string title, string message);
}
