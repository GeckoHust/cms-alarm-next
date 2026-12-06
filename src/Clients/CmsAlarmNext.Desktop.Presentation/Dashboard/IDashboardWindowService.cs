namespace CmsAlarmNext.Desktop.Presentation.Dashboard;

/// <summary>Mở / đóng cửa sổ Tổng quan (một bản duy nhất). Tách khỏi WPF để ViewModel test được.</summary>
public interface IDashboardWindowService
{
    /// <summary>Mở cửa sổ; đã mở thì đưa lên trước (bỏ thu nhỏ).</summary>
    void Show(DashboardViewModel dashboard);

    /// <summary>Đóng cửa sổ nếu đang mở (đăng xuất / đóng màn trực ban).</summary>
    void Close();
}

/// <summary>Vị trí, cỡ cửa sổ đã nhớ (đơn vị WPF, không phải điểm ảnh).</summary>
public sealed record WindowBounds(double Left, double Top, double Width, double Height, bool Maximized)
{
    /// <summary>Phần tối thiểu phải còn nằm trong vùng màn hình để dùng lại vị trí cũ (kéo được thanh tiêu đề).</summary>
    public const double MinVisible = 100;

    /// <summary>
    /// Vị trí cũ còn dùng được trên vùng màn hình hiện có không (vd đã rút màn thứ hai ⇒ không). Cỡ không hợp lệ ⇒ không.
    /// Vùng màn hình là khung bao mọi màn (virtual screen).
    /// </summary>
    public bool IsVisibleOn(double screenLeft, double screenTop, double screenWidth, double screenHeight)
    {
        if (!double.IsFinite(Left) || !double.IsFinite(Top) || !double.IsFinite(Width) || !double.IsFinite(Height)
            || Width <= 0 || Height <= 0)
        {
            return false;
        }

        var overlapWidth = Math.Min(Left + Width, screenLeft + screenWidth) - Math.Max(Left, screenLeft);
        var overlapHeight = Math.Min(Top + Height, screenTop + screenHeight) - Math.Max(Top, screenTop);

        // Thanh tiêu đề (mép trên) phải nằm trong màn hình để còn kéo được.
        return overlapWidth >= MinVisible && overlapHeight >= Math.Min(MinVisible, Height)
            && Top >= screenTop && Top < screenTop + screenHeight;
    }
}
