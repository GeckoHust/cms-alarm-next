using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Trang Thông báo (LCB-04): tab Danh bạ; tab Email / SMS / Zalo chưa làm, ghi rõ "sẽ làm". Không gửi gì.</summary>
internal sealed class NotificationsPage : PageForm
{
    private readonly PageContext _context;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly (TabHeader Header, string Key)[] _tabs =
        [(new TabHeader(), "Notify_TabContacts"), (new TabHeader(), "Notify_TabEmail"), (new TabHeader(), "Notify_TabSms"), (new TabHeader(), "Notify_TabZalo")];

    private readonly ContactsPanel _contacts;
    private readonly Label _plannedLabel = new();
    private int _tab;

    public NotificationsPage(PageContext context)
    {
        _context = context;
        _contacts = new ContactsPanel(context, RequireActor) { Dock = DockStyle.Fill };
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        for (var i = 0; i < _tabs.Length; i++)
        {
            var index = i;
            _tabs[i].Header.Click += (_, _) => ShowTab(index);
            tabs.Controls.Add(_tabs[i].Header);
        }

        _plannedLabel.Dock = DockStyle.Fill;
        _plannedLabel.ForeColor = UiTheme.TextSecondary;
        _plannedLabel.Padding = new Padding(0, 16, 0, 0);
        _plannedLabel.UseMnemonic = false;
        Controls.Add(_contacts);
        Controls.Add(_plannedLabel);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine });
        Controls.Add(tabs);
        _pollTimer.Tick += (_, _) => _contacts.Poll();
        ResumeLayout(false);
        PerformLayout();
        ShowTab(0);
        _contacts.Poll();
    }

    internal ContactsPanel Contacts => _contacts;

    internal string PlannedText => _plannedLabel.Text;

    internal void ShowTab(int index)
    {
        _tab = index;
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].Header.Selected = i == index;
        }

        _contacts.Visible = index == 0;
        _plannedLabel.Visible = index != 0;
        UpdatePlanned();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _contacts.FitRows();
        _pollTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        (_tab == 0 && _contacts.HandleKey(keyData)) || base.ProcessCmdKey(ref msg, keyData);

    protected override void ApplyLocalization()
    {
        foreach (var (header, key) in _tabs)
        {
            header.Text = UiText.Get(key);
        }

        _contacts.Localize();
        UpdatePlanned();
    }

    private void UpdatePlanned() => _plannedLabel.Text = _tab switch
    {
        1 => UiText.Get("Notify_EmailPlanned"),
        2 => UiText.Get("Notify_SmsPlanned"),
        3 => UiText.Get("Notify_ZaloPlanned"),
        _ => string.Empty,
    };

    /// <summary>Thao tác ghi: đăng nhập quản trị (fail-closed) → người thực hiện; null = từ chối / huỷ.</summary>
    private AdminUser? RequireActor(UiOperation operation) =>
        _context.Gate.Require(FindForm(), operation) ? _context.Session.CurrentUser : null;
}
