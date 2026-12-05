using System.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation;

/// <summary>
/// Lấy chữ hiển thị theo ngôn ngữ hiện tại (VI/EN), đổi được lúc chạy. Cài đặt bằng resx trong project Desktop.
/// Đổi ngôn ngữ phát <see cref="INotifyPropertyChanged.PropertyChanged"/> với tên <c>Item[]</c> để mọi binding <c>[Khoa]</c> cập nhật.
/// </summary>
public interface ILocalizer : INotifyPropertyChanged
{
    /// <summary>Chữ theo khoá; khoá không có trả về chính khoá để dễ phát hiện thiếu bản dịch.</summary>
    string this[string key] { get; }

    /// <summary>Mã ngôn ngữ hiện tại: <c>vi</c> hoặc <c>en</c>.</summary>
    string Language { get; }

    /// <summary>Đổi ngôn ngữ (<c>vi</c> / <c>en</c>); mã khác bị bỏ qua.</summary>
    void SetLanguage(string language);
}

/// <summary>Mã ngôn ngữ hỗ trợ.</summary>
public static class Languages
{
    public const string Vietnamese = "vi";
    public const string English = "en";
}
