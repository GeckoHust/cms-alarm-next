using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang chưa làm ở đợt hiện tại: hiện tiêu đề, nội dung sẽ có (tab con) và đợt sẽ làm theo kế hoạch giao diện.
/// </summary>
internal sealed class PlannedPage : PageForm
{
    private readonly string _titleKey;
    private readonly string _descriptionKey;
    private readonly string _wave;
    private readonly string _section;
    private readonly Label _titleLabel = new();
    private readonly Label _descriptionLabel = new();
    private readonly Label _waveLabel = new();

    public PlannedPage(string titleKey, string descriptionKey, string wave, string section)
    {
        _titleKey = titleKey;
        _descriptionKey = descriptionKey;
        _wave = wave;
        _section = section;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(24);

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.PageBackground,
        };
        _titleLabel.AutoSize = true;
        _titleLabel.Font = UiTheme.PageTitleFont;
        _titleLabel.ForeColor = UiTheme.Accent;
        _titleLabel.Margin = new Padding(0, 0, 0, 12);
        _descriptionLabel.AutoSize = true;
        _descriptionLabel.MaximumSize = new Size(760, 0);
        _descriptionLabel.ForeColor = UiTheme.TextPrimary;
        _descriptionLabel.Margin = new Padding(0, 0, 0, 16);
        _waveLabel.AutoSize = true;
        _waveLabel.MaximumSize = new Size(760, 0);
        _waveLabel.ForeColor = UiTheme.TextSecondary;
        layout.Controls.AddRange([_titleLabel, _descriptionLabel, _waveLabel]);
        Controls.Add(layout);
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Báo chức năng chưa làm ở đợt hiện tại.</summary>
    public static void ShowNotYet(IWin32Window? owner, string wave, string section) =>
        MessageBox.Show(owner, UiText.Format("NotYet_Text", wave, section), UiText.Get("NotYet_Title"),
            MessageBoxButtons.OK, MessageBoxIcon.Information);

    protected override void ApplyLocalization()
    {
        _titleLabel.Text = UiText.Get(_titleKey);
        _descriptionLabel.Text = UiText.Get(_descriptionKey);
        _waveLabel.Text = UiText.Format("Planned_Wave", _wave, _section);
    }
}
