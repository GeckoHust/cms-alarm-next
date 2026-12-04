using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;
using ReaLTaiizor.Forms;

namespace CmsAlarmNext.Server.Ui.Shell;

/// <summary>
/// Cửa sổ chính của Server (kế hoạch mục 4.1), theo cách VMS.Server: thanh tiêu đề MaterialForm (tên + phiên bản; đăng nhập, ngôn ngữ
/// sát phải — GD-01b), dải trạng thái (nhãn dữ liệu mẫu, ô chọn site, sự cố, đồng hồ), menu trái chia nhóm như web admin VMS Pro (GD-05a), thanh trạng thái dưới;
/// X → ẩn xuống khay, thoát cần đăng nhập + xác nhận. Form không chứa luật nghiệp vụ — chỉ hiển thị <see cref="UiServices"/> và gọi qua đó.
/// </summary>
public partial class MainForm : MaterialForm
{
    /// <summary>Chiều cao dải tiêu đề của MaterialForm (ACTION_BAR_HEIGHT_DEFAULT, FormStyle mặc định ActionBar_40), đơn vị logic 96 DPI.</summary>
    private const int TitleBarHeight = 40;

    private readonly UiServices _services;
    private readonly AdminSession _session;
    private readonly AdminGate _gate;
    private readonly InactivityMonitor _inactivity;
    private readonly ToolStripMenuItem _changePasswordItem = new();
    private readonly ToolStripMenuItem _logoutItem = new();
    private readonly ContextMenuStrip _accountMenu;
    private readonly List<(PageDefinition Definition, TabPage Tab, PageForm Page)> _pages = [];
    private readonly ImageList _pageIcons = new() { ColorDepth = ColorDepth.Depth32Bit };
    private readonly System.Drawing.Icon _appIcon = (System.Drawing.Icon)SystemIcons.Shield.Clone();
    private readonly SiteScope _scope = new();
    private IReadOnlyList<DeviceSite> _sites = [];
    private long _siteVersion = long.MinValue;
    private ServerStatusSnapshot? _lastSnapshot;
    private bool _exitConfirmed;
    private bool _trayHintShown;
    private bool _closingDown;

    public MainForm(UiServices services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        InitializeComponent();
        UiTheme.ApplySkin(this);
        ApplyChromeColors();
        UiIcons.Set(loginButton, IconChar.UserLarge);
        UiIcons.Set(languageButton, IconChar.Globe);
        ClientSizeChanged += (_, _) => PlaceTitleBarPanel();
        PaddingChanged += (_, _) => PlaceTitleBarPanel();
        titleBarPanel.SizeChanged += (_, _) => PlaceTitleBarPanel();
        Icon = _appIcon;
        notifyIcon.Icon = _appIcon;

        _session = new AdminSession(services.Auth, services.Errors);
        _gate = new AdminGate(_session);
        _inactivity = new InactivityMonitor(_session);
        _accountMenu = CreateAccountMenu();
        _session.Changed += Session_Changed;
        _inactivity.LoggedOutForIdle += Inactivity_LoggedOutForIdle;
        UiText.CultureChanged += UiText_CultureChanged;

        var preferences = services.Preferences.Load();
        UiText.SetCulture(UiText.FromLanguageCode(preferences.Language));
        // Site đã chọn lần trước; còn hay không đối chiếu khi danh mục site nạp xong (RefreshSites)
        _scope.Select(SiteSelection.FromKey(preferences.Shell?.Site));
        _scope.Changed += Scope_Changed;
        navMenu.ItemClicked += NavMenu_ItemClicked;
        demoBadgeLabel.Visible = services.IsDemo;
        BuildPages();
    }

    /// <summary>Phiên quản trị hiện tại (để test và các trang dùng chung).</summary>
    internal AdminSession Session => _session;

    internal IReadOnlyList<PageForm> Pages => _pages.Select(p => p.Page).ToArray();

    /// <summary>Site đang làm việc, dùng chung cho mọi trang (GD-05a).</summary>
    internal SiteScope Scope => _scope;

    /// <summary>Áp chữ cho khung cửa sổ và mọi trang (test gọi trực tiếp).</summary>
    internal void Localize()
    {
        ApplyLocalization();
        foreach (var (_, _, page) in _pages)
        {
            page.Localize();
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        ApplyLocalization();
        PlaceTitleBarPanel();
        RefreshStatus();
        refreshTimer.Start();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.L))
        {
            ToggleLogin();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Nút X / Alt+F4: ẩn xuống khay, Server vẫn chạy. Windows tắt máy / đăng xuất thì cho đóng.
        if (e.CloseReason == CloseReason.UserClosing && !_exitConfirmed)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        ShutDownUi();
        base.OnFormClosed(e);
    }

    private void ShutDownUi()
    {
        if (_closingDown)
        {
            return;
        }

        _closingDown = true;
        refreshTimer.Stop();
        notifyIcon.Visible = false;
        UiText.CultureChanged -= UiText_CultureChanged;
        _scope.Changed -= Scope_Changed;
        navMenu.ItemClicked -= NavMenu_ItemClicked;
        _session.Changed -= Session_Changed;
        _inactivity.LoggedOutForIdle -= Inactivity_LoggedOutForIdle;
        _inactivity.Dispose();
        if (_session.IsLoggedIn)
        {
            _session.Logout(SignOutReason.Exit);
        }

        foreach (var (_, _, page) in _pages)
        {
            page.Dispose();
        }

        _accountMenu.Dispose();
        _pageIcons.Dispose();
        _appIcon.Dispose();
        UiTheme.RemoveSkin(this);
    }

    private void BuildPages()
    {
        _pageIcons.ImageSize = new Size(24, 24);
        tabControl.ImageList = _pageIcons;
        var context = new PageContext(_services, _session, _gate, Navigate) { Scope = _scope };

        tabControl.SuspendLayout();
        foreach (var definition in PageCatalog.All)
        {
            _pageIcons.Images.Add(definition.Key, definition.Icon.ToBitmap(Color.White, 24));
            var tab = new TabPage
            {
                Name = "tab_" + definition.Key,
                ImageKey = definition.Key,
                BackColor = UiTheme.PageBackground,
                Padding = Padding.Empty,
            };
            var page = definition.Create(context);
            page.TopLevel = false;
            page.FormBorderStyle = FormBorderStyle.None;
            page.Dock = DockStyle.Fill;
            page.Localize();
            tab.Controls.Add(page);
            tabControl.TabPages.Add(tab);
            _pages.Add((definition, tab, page));
            page.Show();
        }

        tabControl.ResumeLayout(true);
        navMenu.SelectedKey = _pages.Count > 0 ? _pages[0].Definition.Key : null;
    }

    /// <summary>
    /// Đặt lại màu dải trạng thái / thanh trạng thái sau khi gắn skin: MaterialSkinManager tô lại nền mọi control thường theo
    /// màu control cha khi thêm form hoặc đổi theme (đã thấy khi chạy: mất nền nhãn "Dữ liệu mẫu" và ô ARM).
    /// </summary>
    private void ApplyChromeColors()
    {
        foreach (var bar in new Control[] { headerPanel, headerLeft, headerRight, footerPanel, hostStatusLabel, footerHintLabel, clockLabel, troubleLabel, siteLabel, navMenu })
        {
            bar.BackColor = UiTheme.HeaderBackground;
        }

        siteLabel.ForeColor = UiTheme.TextSecondary;
        siteCombo.BackColor = UiTheme.InputBackground;
        siteCombo.ForeColor = UiTheme.TextPrimary;

        // Thanh tiêu đề MaterialForm tô màu Primary (BlueGrey800 = ChipBackground): nút đăng nhập / ngôn ngữ dùng cùng nền như VMS
        titleBarPanel.BackColor = UiTheme.ChipBackground;
        foreach (var button in new[] { loginButton, languageButton })
        {
            button.BackColor = UiTheme.ChipBackground;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(69, 90, 100);   // BlueGrey700
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(84, 110, 122);  // BlueGrey600
        }

        languageButton.ForeColor = UiTheme.TextPrimary;

        demoBadgeLabel.BackColor = UiTheme.ChipBackground;
        demoBadgeLabel.ForeColor = UiTheme.Accent;
    }

    /// <summary>
    /// Đặt nhóm Đăng nhập / Ngôn ngữ sát phải thanh tiêu đề MaterialForm, canh giữa theo chiều dọc dải tiêu đề (40 px logic, nằm ngay
    /// trên <see cref="Control.Padding"/>.Top). Gọi lại khi cửa sổ đổi cỡ / DPI hoặc nhóm đổi độ rộng (đổi ngôn ngữ, đăng nhập):
    /// Anchor không đủ vì nhóm AutoSize nở sang phải, chữ dài ra sẽ tràn khỏi cửa sổ.
    /// </summary>
    private void PlaceTitleBarPanel()
    {
        var barHeight = LogicalToDeviceUnits(TitleBarHeight);
        var barTop = Math.Max(0, Padding.Top - barHeight);
        titleBarPanel.Location = new Point(
            Math.Max(0, ClientSize.Width - Padding.Right - titleBarPanel.Width - LogicalToDeviceUnits(8)),
            barTop + Math.Max(0, (barHeight - titleBarPanel.Height) / 2));
    }

    private void Navigate(string pageKey)
    {
        var index = _pages.FindIndex(p => p.Definition.Key == pageKey);
        if (index >= 0)
        {
            tabControl.SelectedIndex = index;
        }
    }

    private void ApplyLocalization()
    {
        Text = UiText.Format("App_TitleWithVersion", _services.Version);
        notifyIcon.Text = UiText.Get("App_Title");
        // Trang Thiết bị / Camera đọc CSDL (bản sao CMS cũ chỉ đọc, hoặc CSDL CMS Alarm Next — DB-02, CAM-05): ghi rõ nguồn để không nhầm với dữ liệu mẫu
        demoBadgeLabel.Text = _services.DeviceSourceName is { } source
            // CSDL CMS Alarm Next (ghi được): không còn là dữ liệu mẫu — ghi rõ tên CSDL
            ? UiText.Format(_services.DeviceSourceWritable ? "Header_Database" : "Header_DemoWithDevices", source)
            : UiText.Get("Header_Demo");
        demoBadgeLabel.AutoSize = false;
        demoBadgeLabel.AutoEllipsis = true;
        demoBadgeLabel.Size = new Size(
            // Hỏi chính nhãn: tự đo bằng TextRenderer thiếu 1 px, đủ để "Dữ liệu mẫu" bị cắt đuôi
            Math.Min(LogicalToDeviceUnits(240), demoBadgeLabel.GetPreferredSize(Size.Empty).Width),
            LogicalToDeviceUnits(28));
        toolTip.SetToolTip(demoBadgeLabel, demoBadgeLabel.Text);
        languageButton.Text = UiText.Get("Header_Language");
        toolTip.SetToolTip(languageButton, UiText.Get("Header_LanguageTip"));
        toolTip.SetToolTip(loginButton, UiText.Get("Header_LoginTip"));
        _changePasswordItem.Text = UiText.Get("Account_ChangePassword");
        _logoutItem.Text = UiText.Get("Account_Logout");
        footerHintLabel.Text = UiText.Get("Footer_HideHint");
        siteLabel.Text = UiText.Get("Header_Site");
        toolTip.SetToolTip(siteCombo, UiText.Get("Header_SiteTip"));
        FillSiteCombo();
        trayShowItem.Text = UiText.Get("Tray_Show");
        trayAboutItem.Text = UiText.Get("Tray_About");
        trayExitItem.Text = UiText.Get("Tray_Exit");

        foreach (var (definition, tab, _) in _pages)
        {
            tab.Text = UiText.Get(definition.TitleKey);
        }

        navMenu.SetEntries(NavEntries());

        UpdateLoginButton();
        if (_lastSnapshot is not null)
        {
            ShowStatus(_lastSnapshot);
        }

        clockLabel.Text = UiFormat.Time(DateTimeOffset.Now);
    }

    /// <summary>Dòng menu trái theo nhóm của <see cref="PageCatalog"/>: mỗi lần đổi nhóm thì chèn tiêu đề (nhóm System không có tiêu đề).</summary>
    private IEnumerable<NavEntry> NavEntries()
    {
        PageGroup? group = null;
        foreach (var (definition, _, _) in _pages)
        {
            if (definition.Group != group && definition.Group != PageGroup.System)
            {
                yield return NavEntry.Header(UiText.Get(definition.Group == PageGroup.Site ? "Nav_GroupSite" : "Nav_GroupGeneral"));
            }

            group = definition.Group;
            yield return NavEntry.Item(definition.Key, UiText.Get(definition.TitleKey), definition.Icon);
        }
    }

    private void NavMenu_ItemClicked(object? sender, string key) => Navigate(key);

    /// <summary>
    /// Nạp lại danh mục site khi cấu hình thiết bị đổi (gọi mỗi giây, chỉ làm việc khi số phiên bản đổi). Danh mục chưa nạp ⇒ giữ nguyên lựa chọn và thử lại
    /// lượt sau — chưa rõ không phải "site không còn".
    /// </summary>
    private void RefreshSites()
    {
        long version;
        IReadOnlyList<DeviceSite> sites;
        try
        {
            version = _services.Devices.ConfigurationVersion;
            if (version == _siteVersion)
            {
                return;
            }

            sites = _services.Devices.GetSites();
        }
        catch (InvalidOperationException)
        {
            // Danh mục thiết bị chưa nạp xong
            return;
        }

        _siteVersion = version;
        _sites = sites;
        // Site đang chọn đã bị xoá ⇒ về Tất cả (Scope_Changed điền lại ô chọn)
        if (!_scope.Reconcile(sites.Select(s => s.Id)))
        {
            FillSiteCombo();
        }
    }

    /// <summary>Mục ô chọn site trên dải trạng thái.</summary>
    private sealed record SiteItem(SiteSelection Selection, string Text)
    {
        public override string ToString() => Text;
    }

    private void FillSiteCombo()
    {
        List<SiteItem> items =
        [
            new(SiteSelection.All, UiText.Get("Header_AllSites")),
            new(SiteSelection.Local, SitePicker.LocalTextOf(_services.Devices)),
            .. _sites.Select(s => new SiteItem(SiteSelection.Of(s.Id), s.Name)),
        ];
        var current = _scope.Current;
        if (!items.Any(i => i.Selection == current))
        {
            // Site nhớ từ lần trước nhưng danh mục chưa nạp: giữ lựa chọn, ghi "đang nạp"
            items.Add(new SiteItem(current, UiText.Get("Header_SiteLoading")));
        }

        siteCombo.BeginUpdate();
        siteCombo.Items.Clear();
        siteCombo.Items.AddRange([.. items]);
        siteCombo.SelectedIndex = items.FindIndex(i => i.Selection == current);
        siteCombo.EndUpdate();

        // Server chỉ có site Local (như một server độc lập của CMS cũ): "Tất cả site" và "Local" là một ⇒ ẩn ô chọn, hiện lại khi có site thứ hai.
        // Chỉ quyết khi danh mục site đã nạp — chưa rõ thì giữ nguyên.
        var localOnly = _siteVersion != long.MinValue && _sites.Count == 0;
        siteLabel.Visible = !localOnly;
        siteCombo.Visible = !localOnly;
        if (localOnly && current.Kind == SiteScopeKind.Local)
        {
            // Không để các trang khoá ô lọc theo Local khi không còn cách nào bỏ chọn trên thanh trên
            _scope.Select(SiteSelection.All);
        }
    }

    /// <summary>Ô chọn site đang hiện (test).</summary>
    internal bool SitePickerShown => siteCombo.Visible;

    private void SiteCombo_SelectionChangeCommitted(object? sender, EventArgs e)
    {
        if (siteCombo.SelectedItem is SiteItem item)
        {
            _scope.Select(item.Selection);
        }
    }

    private void Scope_Changed(object? sender, EventArgs e)
    {
        FillSiteCombo();
        try
        {
            _services.Preferences.Save(new UiPreferences(UiText.LanguageCode) { Shell = new ShellPreferences(_scope.Current.ToKey()) });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Không lưu được sở thích: lựa chọn vẫn áp dụng trong lần chạy này
            _services.Errors.Report("Lưu site đang làm việc", ex);
        }
    }

    private void RefreshTimer_Tick(object? sender, EventArgs e) => RefreshStatus();

    /// <summary>Chạy ngay một lượt làm mới như nhịp 1 giây (test).</summary>
    internal void RefreshNow() => RefreshStatus();

    private void RefreshStatus()
    {
        clockLabel.Text = UiFormat.Time(DateTimeOffset.Now);
        RefreshSites();
        ServerStatusSnapshot snapshot;
        try
        {
            snapshot = _services.Status.GetSnapshot();
        }
        catch (Exception ex)
        {
            // Không đọc được trạng thái: báo lỗi, giữ số cũ, chỉ ghi một lần mỗi lượt
            _services.Errors.Report("Đọc trạng thái Server cho giao diện", ex);
            return;
        }

        ShowStatus(snapshot);
        foreach (var (_, tab, page) in _pages)
        {
            // Chỉ trang đang mở cập nhật mỗi giây; trang khác cập nhật khi được chọn
            if (tab == tabControl.SelectedTab)
            {
                page.OnStatusSnapshot(snapshot);
            }
        }
    }

    private void ShowStatus(ServerStatusSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        // Chưa có nguồn sự cố (chạy với CSDL) ⇒ ẩn, không hiện số mẫu
        var troubles = snapshot.Troubles?.Unacknowledged ?? 0;
        troubleLabel.Visible = troubles > 0;
        troubleLabel.Text = "▲ " + UiText.Format("Header_Troubles", troubles);

        var host = snapshot.Host;
        // Chưa có host web ⇒ không ghi địa chỉ nghe
        hostStatusLabel.Text = string.Join("     ", new[]
        {
            "● " + UiText.Get(host.Running ? "Footer_Running" : "Footer_Stopped"),
            host.ListenAddress,
            UiText.Format("Footer_Mode", UiFormat.RunMode(host.Mode)),
        }.Where(part => part.Length > 0));
        hostStatusLabel.ForeColor = host.Running ? UiTheme.StatusOk : UiTheme.StatusAlarm;
    }

    private void TabControl_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (tabControl.SelectedIndex >= 0 && tabControl.SelectedIndex < _pages.Count)
        {
            navMenu.SelectedKey = _pages[tabControl.SelectedIndex].Definition.Key;
        }

        if (_lastSnapshot is null || tabControl.SelectedIndex < 0 || tabControl.SelectedIndex >= _pages.Count)
        {
            return;
        }

        _pages[tabControl.SelectedIndex].Page.OnStatusSnapshot(_lastSnapshot);
    }

    private void UiText_CultureChanged(object? sender, EventArgs e) => ApplyLocalization();

    private void LanguageButton_Click(object? sender, EventArgs e)
    {
        UiText.SetCulture(UiText.IsVietnamese ? UiText.English : UiText.Vietnamese);
        try
        {
            _services.Preferences.Save(new UiPreferences(UiText.LanguageCode));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Không lưu được sở thích: ngôn ngữ vẫn đổi trong lần chạy này
            _services.Errors.Report("Lưu ngôn ngữ giao diện", ex);
        }
    }

    /// <summary>Chưa đăng nhập → hộp đăng nhập; đã đăng nhập → menu Đổi mật khẩu / Đăng xuất.</summary>
    private void LoginButton_Click(object? sender, EventArgs e)
    {
        if (_session.IsLoggedIn)
        {
            _accountMenu.Show(loginButton, new Point(0, loginButton.Height));
        }
        else
        {
            _gate.Require(this, UiOperation.Login);
        }
    }

    /// <summary>Ctrl+L: đăng nhập / đăng xuất ngay (như trước).</summary>
    private void ToggleLogin()
    {
        if (_session.IsLoggedIn)
        {
            _session.Logout(SignOutReason.Manual);
        }
        else
        {
            _gate.Require(this, UiOperation.Login);
        }
    }

    private ContextMenuStrip CreateAccountMenu()
    {
        var menu = new ContextMenuStrip();
        _changePasswordItem.Click += (_, _) => ChangePasswordDialog.ShowForCurrentUser(this, _session);
        _logoutItem.Click += (_, _) => _session.Logout(SignOutReason.Manual);
        menu.Items.AddRange([_changePasswordItem, _logoutItem]);
        UiMenus.ApplyDark(menu);
        // Gắn icon sau khi mục đã nằm trong menu: icon vẽ theo ImageScalingSize của menu chứa
        UiIcons.Set(_changePasswordItem, IconChar.Key);
        UiIcons.Set(_logoutItem, IconChar.RightFromBracket);
        return menu;
    }

    private void Session_Changed(object? sender, EventArgs e) => UpdateLoginButton();

    /// <summary>Như VMS: tên đăng nhập + "(Đã đăng nhập)" màu xanh; chưa đăng nhập màu cam. Icon đổi màu theo chữ (UiIcons).</summary>
    private void UpdateLoginButton()
    {
        var user = _session.CurrentUser;
        loginButton.Text = user is null
            ? UiText.Get("Header_NotLoggedIn")
            : UiText.Format("Header_LoggedIn", user.Login);
        loginButton.ForeColor = user is null ? UiTheme.StatusTrouble : UiTheme.StatusOk;
    }

    private void Inactivity_LoggedOutForIdle(object? sender, EventArgs e)
    {
        notifyIcon.ShowBalloonTip(5000, UiText.Get("App_Title"),
            UiText.Format("Login_AutoLoggedOut", (int)_session.IdleTimeout.TotalMinutes), ToolTipIcon.Info);
    }


    private void TroubleLabel_Click(object? sender, EventArgs e) => Navigate(PageCatalog.Map);

    private void HideToTray()
    {
        Hide();
        if (_trayHintShown)
        {
            return;
        }

        _trayHintShown = true;
        notifyIcon.ShowBalloonTip(4000, UiText.Get("App_Title"), UiText.Get("Tray_StillRunning"), ToolTipIcon.Info);
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
    }

    private void NotifyIcon_MouseDoubleClick(object? sender, MouseEventArgs e) => ShowFromTray();

    private void TrayShowItem_Click(object? sender, EventArgs e) => ShowFromTray();

    private void TrayAboutItem_Click(object? sender, EventArgs e)
    {
        MessageBox.Show(Visible ? this : null, UiText.Format("About_Text", _services.Version), UiText.Get("Tray_About"),
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void TrayExitItem_Click(object? sender, EventArgs e) => RequestExit();

    /// <summary>Thoát thật: cần đăng nhập quản trị + xác nhận (dừng Server = ngừng xử lý báo động).</summary>
    private void RequestExit()
    {
        IWin32Window? owner = Visible ? this : null;
        if (!_gate.Require(owner, UiOperation.Exit))
        {
            return;
        }

        var answer = MessageBox.Show(owner, UiText.Get("Exit_ConfirmText"), UiText.Get("Exit_ConfirmTitle"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        _exitConfirmed = true;
        Close();
    }
}
