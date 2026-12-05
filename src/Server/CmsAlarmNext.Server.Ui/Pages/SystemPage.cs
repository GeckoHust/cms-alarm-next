using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

internal sealed class SystemPage : PageForm
{
    private readonly PageContext _context;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly (TabHeader Header, string Key)[] _tabs =
    [
        (new(), "System_TabOrganization"), (new(), "System_TabSecurity"),
        (new(), "System_TabDatabase"), (new(), "System_TabCleanup"),
    ];
    private readonly Panel _lockedPanel = new() { Dock = DockStyle.Fill };
    private readonly Label _lockedLabel = UiGrid.Label();
    private readonly Label _planned = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 16, 0, 0), UseMnemonic = false };
    private readonly SystemOrganizationPanel _organization;
    private bool? _canView;
    private long _version = -1;
    private int _tab;

    public SystemPage(PageContext context)
    {
        _context = context;
        _organization = new SystemOrganizationPanel(context) { Dock = DockStyle.Fill };
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground };
        for (var i = 0; i < _tabs.Length; i++)
        {
            var index = i;
            _tabs[i].Header.Click += (_, _) => ShowTab(index);
            tabs.Controls.Add(_tabs[i].Header);
        }

        var locked = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new Padding(0, 16, 0, 0),
        };
        _lockedLabel.MaximumSize = new Size(720, 0);
        _lockedLabel.Margin = new Padding(0, 0, 0, 10);
        locked.Controls.Add(_lockedLabel);
        _lockedPanel.Controls.Add(locked);
        _planned.ForeColor = UiTheme.TextSecondary;
        Controls.AddRange([_organization, _planned, _lockedPanel,
            new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine }, tabs]);
        _pollTimer.Tick += (_, _) => Poll();
        context.Session.Changed += Session_Changed;
        ShowTab(0);
        Poll();
    }

    internal SystemOrganizationPanel Organization => _organization;
    internal bool IsLocked => _canView != true;
    internal string LockedText => _lockedLabel.Text;
    internal string PlannedText => _planned.Text;

    internal void Poll()
    {
        if (IsDisposed) return;
        var canView = _context.Session.Can(UiOperation.SystemSettings);
        if (canView != _canView)
        {
            _canView = canView;
            _version = -1;
            ApplyAccess();
        }

        if (!canView) return;
        var catalog = _context.Services.Settings;
        if (_version == catalog.Version) return;
        _version = catalog.IsLoaded ? catalog.Version : -1;
        _organization.Synchronize();
    }

    internal void ShowTab(int index)
    {
        _tab = index;
        for (var i = 0; i < _tabs.Length; i++) _tabs[i].Header.Selected = i == index;
        ApplyAccess();
        UpdatePlanned();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _pollTimer.Start();
    }

    protected override void ApplyLocalization()
    {
        foreach (var (header, key) in _tabs) header.Text = UiText.Get(key);
        UpdateLockedText();
        UpdatePlanned();
        _organization.Localize();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
            _context.Session.Changed -= Session_Changed;
        }

        base.Dispose(disposing);
    }

    private void Session_Changed(object? sender, EventArgs e)
    {
        UpdateLockedText();
        Poll();
    }

    private void ApplyAccess()
    {
        var canView = _canView == true;
        if (!canView) _organization.Clear();
        _lockedPanel.Visible = !canView;
        _organization.Visible = canView && _tab == 0;
        _planned.Visible = canView && _tab != 0;
        UpdateLockedText();
    }

    private void UpdateLockedText()
    {
        var user = _context.Session.CurrentUser;
        // Chưa đăng nhập: trang trống, không chữ / nút đăng nhập trong trang (chủ dự án chốt 2026-12-05) — đăng nhập ở thanh tiêu đề
        _lockedLabel.Text = user is null ? string.Empty : UiText.Format("System_Denied", user.DisplayName);
        _lockedLabel.Visible = user is not null;
    }

    private void UpdatePlanned() => _planned.Text = _tab switch
    {
        1 => UiText.Get("System_SecurityPlanned"),
        2 => UiText.Get("System_DatabasePlanned"),
        3 => UiText.Get("System_CleanupPlanned"),
        _ => string.Empty,
    };
}
