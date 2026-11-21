using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Lớp nền cho mọi trang nhúng vào MainForm (như <c>VmsForm</c> của VMS.Server): MainForm đặt <c>TopLevel = false</c> khi nhúng;
/// trang tự đổi chữ khi đổi ngôn ngữ và tự huỷ đăng ký sự kiện tĩnh khi bị huỷ.
/// </summary>
public class PageForm : Form
{
    private bool _cultureHooked;

    public PageForm()
    {
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
    }

    /// <summary>Áp chữ theo ngôn ngữ hiện tại (MainForm gọi sau khi nhúng; test gọi trực tiếp).</summary>
    public void Localize()
    {
        HookCulture();
        ApplyLocalization();
    }

    /// <summary>MainForm gọi mỗi giây với ảnh chụp trạng thái mới (trên luồng giao diện).</summary>
    public virtual void OnStatusSnapshot(ServerStatusSnapshot snapshot)
    {
    }

    protected virtual void ApplyLocalization()
    {
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _cultureHooked)
        {
            UiText.CultureChanged -= UiText_CultureChanged;
            _cultureHooked = false;
        }

        base.Dispose(disposing);
    }

    private void HookCulture()
    {
        if (_cultureHooked)
        {
            return;
        }

        UiText.CultureChanged += UiText_CultureChanged;
        _cultureHooked = true;
    }

    private void UiText_CultureChanged(object? sender, EventArgs e) => ApplyLocalization();
}
