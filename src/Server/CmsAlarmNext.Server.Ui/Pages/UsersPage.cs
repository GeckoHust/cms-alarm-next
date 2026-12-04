using System.ComponentModel;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Người dùng (DN-02): tab Người dùng / Vai trò. Chỉ người đã đăng nhập có quyền <c>users.manage</c> mới thấy danh sách — chưa đăng nhập hay thiếu quyền
/// thì không nạp, control không giữ dữ liệu. Mọi luật (quản trị cuối, không tự khoá mình, chỉ Quản trị sửa Quản trị…) do lõi xét lại trong giao dịch; trang chỉ hiện lý do.
/// </summary>
internal sealed class UsersPage : PageForm
{
    private readonly PageContext _context;
    private readonly IUserCatalog _catalog;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly (TabHeader Header, string Key)[] _tabs = [(new TabHeader(), "Users_TabUsers"), (new TabHeader(), "Users_TabRoles")];
    private readonly UserListPanel _users;
    private readonly RoleListPanel _roles;
    private readonly Panel _lockedPanel = new() { Dock = DockStyle.Fill, BackColor = UiTheme.PageBackground };
    private readonly Label _lockedLabel = UiGrid.Label();
    private readonly Button _loginButton = UiGrid.Primary();
    private long _version = -1;
    private bool? _canView;
    private int _tab;

    public UsersPage(PageContext context)
    {
        _context = context;
        _catalog = context.Services.Users;
        _users = new UserListPanel(this) { Dock = DockStyle.Fill };
        _roles = new RoleListPanel(this) { Dock = DockStyle.Fill };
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

        // Chưa được xem: một dòng hướng dẫn + nút đăng nhập, không có danh sách
        var locked = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = UiTheme.PageBackground, Padding = new Padding(0, 16, 0, 0),
        };
        _lockedLabel.ForeColor = UiTheme.TextPrimary;
        _lockedLabel.Margin = new Padding(0, 0, 0, 10);
        _lockedLabel.MaximumSize = new Size(720, 0);
        UiIcons.Set(_loginButton, IconChar.RightToBracket);
        _loginButton.Click += (_, _) => _context.Gate.Require(FindForm(), UiOperation.UserEdit);
        locked.Controls.AddRange([_lockedLabel, _loginButton]);
        _lockedPanel.Controls.Add(locked);

        Controls.Add(_users);
        Controls.Add(_roles);
        Controls.Add(_lockedPanel);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine });
        Controls.Add(tabs);
        _pollTimer.Tick += (_, _) => Poll();
        context.Session.Changed += Session_Changed;
        ResumeLayout(false);
        PerformLayout();
        ShowTab(0);
        Poll();
    }

    // ───────────────────────────── Cho hai tab + test

    internal IUserCatalog Catalog => _catalog;

    internal IUiErrorReporter Errors => _context.Services.Errors;

    /// <summary>Người đang đăng nhập (để báo "không tự xoá mình" sớm — lõi vẫn kiểm lại).</summary>
    internal string? CurrentLogin => _context.Session.CurrentUser?.Login;

    internal UserListPanel Users => _users;

    internal RoleListPanel Roles => _roles;

    internal bool IsLocked => !(_canView ?? false);

    internal string LockedText => _lockedLabel.Text;

    /// <summary>Thao tác ghi: đăng nhập quản trị (fail-closed) → người thực hiện; null = từ chối / huỷ.</summary>
    internal AdminUser? RequireActor(UiOperation operation) =>
        _context.Gate.Require(FindForm(), operation) ? _context.Session.CurrentUser : null;

    /// <summary>Đọc trạng thái quyền + danh sách mới (mỗi giây, sau mỗi lần ghi, khi đăng nhập / đăng xuất).</summary>
    internal void Poll()
    {
        if (IsDisposed)
        {
            return;
        }

        var canView = _context.Session.Can(UiOperation.UserEdit);
        if (canView != _canView)
        {
            _canView = canView;
            _version = -1;
            ApplyAccess();
            if (canView)
            {
                _ = RefreshAsync();
            }
        }

        if (!canView)
        {
            return;
        }

        var version = _catalog.Version;
        if (version == _version)
        {
            return;
        }

        _version = version;
        var directory = _catalog.Directory;
        _users.Show(directory, _catalog.IsLoaded, _catalog.LoadError);
        _roles.Show(directory, _catalog.IsLoaded, _catalog.LoadError);
    }

    /// <summary>Đọc lại ở nền rồi hiện (nơi khác — web, máy khác — có thể vừa sửa).</summary>
    internal async Task RefreshAsync()
    {
        await _catalog.RefreshAsync();
        Poll();
    }

    internal void ShowTab(int index)
    {
        _tab = index;
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].Header.Selected = i == index;
        }

        ApplyAccess();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _users.FitRows();
        _roles.FitRows();
        _pollTimer.Start();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && _canView == true)
        {
            _ = RefreshAsync();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _context.Session.Changed -= Session_Changed;
            _pollTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        (_canView == true && (_tab == 0 ? _users.HandleKey(keyData) : _roles.HandleKey(keyData))) || base.ProcessCmdKey(ref msg, keyData);

    protected override void ApplyLocalization()
    {
        foreach (var (header, key) in _tabs)
        {
            header.Text = UiText.Get(key);
        }

        _loginButton.Text = UiText.Get("Users_LoginButton");
        UpdateLockedText();
        _users.Localize();
        _roles.Localize();
    }

    private void Session_Changed(object? sender, EventArgs e)
    {
        // Đổi người đăng nhập mà quyền xem không đổi (vd hai người cùng không có quyền): vẫn phải đổi dòng hướng dẫn
        UpdateLockedText();
        Poll();
    }

    private void ApplyAccess()
    {
        var canView = _canView == true;
        if (!canView)
        {
            // Không giữ dữ liệu trên control khi người xem không có quyền
            _users.Show(UserDirectory.Empty, loaded: false, error: null);
            _roles.Show(UserDirectory.Empty, loaded: false, error: null);
        }

        _lockedPanel.Visible = !canView;
        _users.Visible = canView && _tab == 0;
        _roles.Visible = canView && _tab == 1;
        UpdateLockedText();
    }

    private void UpdateLockedText()
    {
        var user = _context.Session.CurrentUser;
        _lockedLabel.Text = user is null ? UiText.Get("Users_Locked") : UiText.Format("Users_Denied", user.DisplayName);
        _loginButton.Visible = user is null;
    }
}

/// <summary>Tab Người dùng: danh sách, thêm / sửa / đặt lại mật khẩu / vô hiệu hoá / kích hoạt / mở khoá / xoá.</summary>
internal sealed class UserListPanel : UserControl
{
    private readonly UsersPage _page;
    private readonly ToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _resetButton = UiGrid.Button();
    private readonly Button _moreButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly ContextMenuStrip _moreMenu = new();
    private readonly ToolStripMenuItem _disableItem = new();
    private readonly ToolStripMenuItem _enableItem = new();
    private readonly ToolStripMenuItem _unlockItem = new();
    private readonly TextBox _searchBox = UiGrid.Input(190);
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly Label _statusLabel = UiGrid.Label();
    private UserDirectory _directory = UserDirectory.Empty;
    private List<UserSummary> _visible = [];
    private bool _loaded;
    private string? _loadError;
    private Func<(string Text, Color Color)>? _message;
    private bool _busy;
    private bool _restoring;

    public UserListPanel(UsersPage page)
    {
        _page = page;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        Confirm = (title, text) => MessageBox.Show(FindForm(), text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            == DialogResult.Yes;
        Build();
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Rebuild();
        };
    }

    // ───────────────────────────── Test

    internal DataGridView Grid => _grid;

    internal IReadOnlyList<UserSummary> VisibleUsers => _visible;

    internal string StatusText => _statusLabel.Text;

    /// <summary>Hỏi xác nhận (tiêu đề, câu hỏi) → đồng ý. Test thay bằng hàm trả lời sẵn.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, bool> Confirm { get; set; }

    internal void Search(string text)
    {
        _searchBox.Text = text;
        _searchDelay.Stop();
        Rebuild();
    }

    internal void SelectLogin(string login)
    {
        var index = _visible.FindIndex(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            Select(index);
            UpdateButtons();
            UpdateStatus();
        }
    }

    // ───────────────────────────── Trang gọi

    public void Show(UserDirectory directory, bool loaded, string? error)
    {
        (_directory, _loaded, _loadError) = (directory, loaded, error);
        Rebuild();
    }

    public void FitRows()
    {
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowTemplate.Height += LogicalToDeviceUnits(4);
        _grid.RowCount = 0;
        Rebuild();
    }

    public void Localize()
    {
        _addButton.Text = UiText.Get("Users_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _resetButton.Text = UiText.Get("Users_ResetPassword");
        _moreButton.Text = UiText.Get("Dev_More") + "  ▾";
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _disableItem.Text = UiText.Get("Users_Disable");
        _enableItem.Text = UiText.Get("Users_Enable");
        _unlockItem.Text = UiText.Get("Users_Unlock");
        _searchBox.PlaceholderText = UiText.Get("Users_SearchPlaceholder");
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.HeaderText = UiText.Get("UserCol_" + column.Name);
        }

        UpdateStatus();
        _grid.Invalidate();
    }

    public bool HandleKey(Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            _searchBox.Focus();
            return true;
        }

        if (_busy)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.N:
                OpenEditor(null);
                return true;
            case Keys.F2:
                EditSelected();
                return true;
            case Keys.Delete when _grid.ContainsFocus:
                _ = DeleteSelectedAsync();
                return true;
            default:
                return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _searchDelay.Dispose();
            _moreMenu.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    // ───────────────────────────── Dựng giao diện

    private void Build()
    {
        foreach (var (button, icon) in new (Button, IconChar)[]
        {
            (_addButton, IconChar.UserPlus), (_editButton, IconChar.PenToSquare), (_resetButton, IconChar.Key),
            (_moreButton, IconChar.EllipsisVertical), (_deleteButton, IconChar.TrashCan),
        })
        {
            UiIcons.Set(button, icon);
        }

        UiIcons.Set(_disableItem, IconChar.Ban);
        UiIcons.Set(_enableItem, IconChar.Check);
        UiIcons.Set(_unlockItem, IconChar.LockOpen);

        var commandRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 6) };
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_resetButton);
        UiTheme.StyleSecondary(_moreButton);
        commands.Controls.AddRange([_addButton, _editButton, _resetButton, _moreButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteButton]);
        _searchBox.Anchor = AnchorStyles.Right;
        _searchBox.Margin = new Padding(12, 4, 0, 0);
        commandRow.Controls.Add(commands, 0, 0);
        commandRow.Controls.Add(_searchBox, 1, 0);
        _searchBox.TextChanged += (_, _) =>
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        _addButton.Click += (_, _) => OpenEditor(null);
        _editButton.Click += (_, _) => EditSelected();
        _resetButton.Click += (_, _) => ResetPassword();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        _moreButton.Click += (_, _) =>
        {
            UpdateButtons();
            _moreMenu.Show(_moreButton, new Point(0, _moreButton.Height));
        };
        _disableItem.Click += async (_, _) => await SetDisabledAsync(true);
        _enableItem.Click += async (_, _) => await SetDisabledAsync(false);
        _unlockItem.Click += async (_, _) => await UnlockAsync();
        _moreMenu.Items.AddRange([_disableItem, _enableItem, new ToolStripSeparator(), _unlockItem]);
        UiMenus.ApplyDark(_moreMenu);

        _grid.Columns.AddRange(
            UiGrid.Column("index", 6), UiGrid.Column("login", 14), UiGrid.Column("name", 18), UiGrid.Column("roles", 22),
            UiGrid.Column("state", 19), UiGrid.Column("lastLogin", 17));
        _grid.Columns["index"]!.MinimumWidth = LogicalToDeviceUnits(44);
        _grid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellPainting += Grid_CellPainting;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditSelected();
            }
        };
        _grid.SelectionChanged += (_, _) =>
        {
            if (!_restoring)
            {
                _message = null;
                UpdateButtons();
                UpdateStatus();
            }
        };

        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _statusLabel, commandRow]);
    }

    // ───────────────────────────── Danh sách

    private void Rebuild()
    {
        var selectedId = SelectedUser()?.Id;
        var search = _searchBox.Text.Trim();
        _visible = [.. _directory.Users
            .Where(u => search.Length == 0 || SearchTexts(u).Any(t => t.Contains(search, StringComparison.CurrentCultureIgnoreCase)))
            .OrderBy(u => u.Login, StringComparer.OrdinalIgnoreCase)];
        _restoring = true;
        try
        {
            if (_grid.RowCount != _visible.Count)
            {
                _grid.RowCount = _visible.Count;
            }

            var index = selectedId is null ? -1 : _visible.FindIndex(u => u.Id == selectedId);
            if (index >= 0)
            {
                Select(index);
            }
        }
        finally
        {
            _restoring = false;
        }

        _grid.Invalidate();
        UpdateButtons();
        UpdateStatus();
    }

    private IEnumerable<string> SearchTexts(UserSummary user) => [user.Login, user.DisplayName, UserFormat.Roles(user, _directory)];

    private void Select(int index)
    {
        if (_grid.CurrentCell?.RowIndex != index)
        {
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }

        _grid.Rows[index].Selected = true;
    }

    private UserSummary? SelectedUser() =>
        _grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < _visible.Count).Select(r => _visible[r.Index]).FirstOrDefault();

    private void UpdateButtons()
    {
        foreach (var button in new[] { _addButton, _editButton, _resetButton, _moreButton, _deleteButton })
        {
            button.Enabled = !_busy;
        }

        var user = SelectedUser();
        _disableItem.Enabled = !_busy && user is { IsDisabled: false };
        _enableItem.Enabled = !_busy && user is { IsDisabled: true };
        _unlockItem.Enabled = !_busy && user is not null && UserFormat.IsLocked(user, DateTimeOffset.UtcNow);
    }

    private void UpdateStatus()
    {
        if (_loadError is { } error)
        {
            SetStatus(UiText.Format("Users_LoadError", error), UiTheme.StatusAlarm);
            return;
        }

        if (!_loaded)
        {
            SetStatus(UiText.Get("Users_NotLoaded"), UiTheme.StatusTrouble);
            return;
        }

        var counts = UiText.Format("Users_Status", UiFormat.Number(_visible.Count), UiFormat.Number(_directory.Users.Count),
            UiFormat.Number(_directory.Users.Count(u => !u.IsDisabled)));
        if (_message?.Invoke() is { } message)
        {
            SetStatus($"{counts}   ·   {message.Text}", message.Color);
            return;
        }

        SetStatus(counts, UiTheme.TextSecondary);
    }

    private void SetStatus(string text, Color color)
    {
        (_statusLabel.Text, _statusLabel.ForeColor) = (text, color);
        _toolTip.SetToolTip(_statusLabel, text);
    }

    private void ShowMessage(Func<(string Text, Color Color)> message)
    {
        _message = message;
        if (!IsDisposed)
        {
            UpdateStatus();
        }
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var user = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "login" => user.Login,
            "name" => user.DisplayName,
            "roles" => UserFormat.Roles(user, _directory),
            "state" => UserFormat.State(user, DateTimeOffset.UtcNow),
            _ => UserFormat.LastLogin(user),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && _visible[e.RowIndex].IsDisabled)
        {
            e.CellStyle.ForeColor = UiTheme.StatusOff;
        }
    }

    /// <summary>Trạng thái: chấm màu + chữ (như Danh bạ, Camera).</summary>
    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.ColumnIndex < 0 || e.Graphics is null || _grid.Columns[e.ColumnIndex].Name != "state")
        {
            return;
        }

        var user = _visible[e.RowIndex];
        var now = DateTimeOffset.UtcNow;
        var color = UserFormat.StateColor(user, now);
        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var size = Math.Max(6, Font.Height / 2);
        var x = e.CellBounds.X + LogicalToDeviceUnits(6);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(color))
        {
            e.Graphics.FillEllipse(brush, x, e.CellBounds.Y + ((e.CellBounds.Height - size) / 2), size, size);
        }

        var left = x + size + LogicalToDeviceUnits(6);
        TextRenderer.DrawText(e.Graphics, UserFormat.State(user, now), e.CellStyle?.Font ?? Font,
            new Rectangle(left, e.CellBounds.Y, Math.Max(0, e.CellBounds.Right - left), e.CellBounds.Height),
            color == UiTheme.StatusOk ? UiTheme.TextSecondary : color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    // ───────────────────────────── Thao tác

    /// <summary>Đăng nhập hỏi ngay khi mở; trước khi lưu vẫn kiểm lại vì phiên có thể hết khi hộp đang mở.</summary>
    private void OpenEditor(UserSummary? user)
    {
        var operation = user is null ? UiOperation.UserAdd : UiOperation.UserEdit;
        if (_busy || _page.RequireActor(operation) is null)
        {
            return;
        }

        using var dialog = new UserEditorDialog(user, _directory,
            (draft, password) => _page.RequireActor(operation) is not { } actor ? null
                : user is null ? _page.Catalog.CreateUserAsync(draft, password ?? string.Empty, actor, CancellationToken.None)
                : _page.Catalog.UpdateUserAsync(user.Id, draft, actor, CancellationToken.None),
            _page.Errors);
        var saved = dialog.ShowDialog(FindForm()) == DialogResult.OK;

        // Kể cả khi lỗi rồi huỷ: danh sách đã đọc lại trong lúc ghi
        _page.Poll();
        if (saved)
        {
            SelectLogin(dialog.SavedLogin);
        }

        _grid.Focus();
    }

    private void EditSelected()
    {
        if (RequireOne() is { } user)
        {
            OpenEditor(user);
        }
    }

    private void ResetPassword()
    {
        if (_busy || RequireOne() is not { } user || _page.RequireActor(UiOperation.UserResetPassword) is null)
        {
            return;
        }

        using var dialog = new ResetPasswordDialog(user.Login,
            password => _page.RequireActor(UiOperation.UserResetPassword) is { } actor
                ? _page.Catalog.ResetPasswordAsync(user.Id, password, actor, CancellationToken.None)
                : null,
            _page.Errors);
        var saved = dialog.ShowDialog(FindForm()) == DialogResult.OK;
        _page.Poll();
        if (saved)
        {
            ShowMessage(() => (UiText.Format("Users_PasswordReset", user.Login), UiTheme.StatusOk));
        }
    }

    internal async Task SetDisabledAsync(bool disabled)
    {
        if (_busy || RequireOne() is not { } user || _page.RequireActor(UiOperation.UserEdit) is null)
        {
            return;
        }

        if (disabled && !Confirm(UiOperation.UserEdit.DisplayText, UiText.Format("Users_DisableConfirm", user.Login)))
        {
            return;
        }

        if (_page.RequireActor(UiOperation.UserEdit) is { } actor)
        {
            await RunWriteAsync(() => _page.Catalog.SetDisabledAsync(user.Id, disabled, actor, CancellationToken.None));
        }
    }

    internal async Task UnlockAsync()
    {
        if (!_busy && RequireOne() is { } user && _page.RequireActor(UiOperation.UserEdit) is { } actor)
        {
            await RunWriteAsync(() => _page.Catalog.UnlockAsync(user.Id, actor, CancellationToken.None));
        }
    }

    internal async Task DeleteSelectedAsync()
    {
        if (_busy || RequireOne() is not { } user)
        {
            return;
        }

        // Báo sớm, không hỏi xác nhận khi chắc chắn bị từ chối (lõi vẫn kiểm lại)
        if (string.Equals(user.Login, _page.CurrentLogin, StringComparison.OrdinalIgnoreCase))
        {
            ShowMessage(() => (UiText.Get("UserProblem_CannotDeleteSelf"), UiTheme.StatusAlarm));
            return;
        }

        if (_page.RequireActor(UiOperation.UserDelete) is null
            || !Confirm(UiOperation.UserDelete.DisplayText, UiText.Format("Users_DeleteConfirm", user.Login)))
        {
            return;
        }

        if (_page.RequireActor(UiOperation.UserDelete) is { } actor)
        {
            await RunWriteAsync(() => _page.Catalog.DeleteUserAsync(user.Id, actor, CancellationToken.None));
        }
    }

    private UserSummary? RequireOne()
    {
        var user = SelectedUser();
        if (user is null)
        {
            ShowMessage(() => (UiText.Get("Users_SelectOne"), UiTheme.StatusTrouble));
        }

        return user;
    }

    /// <summary>Thao tác ghi không có hộp riêng: lý do từ chối / lỗi hiện ở dòng trạng thái.</summary>
    private async Task RunWriteAsync(Func<Task<UserAdminResult>> action)
    {
        SetBusy(true);
        try
        {
            var result = await action();
            _message = null;
            _page.Poll();
            if (!result.Succeeded)
            {
                ShowMessage(() => (UserFormat.Problem(result), UiTheme.StatusAlarm));
            }
        }
        catch (Exception ex)
        {
            // Không biết đã lưu hay chưa: danh sách đã được đọc lại
            _page.Errors.Report("Trang Người dùng — ghi", ex);
            _page.Poll();
            ShowMessage(() => (UiText.Format("Users_WriteFailed", ex.Message), UiTheme.StatusAlarm));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        if (!IsDisposed)
        {
            _busy = busy;
            UseWaitCursor = busy;
            UpdateButtons();
        }
    }
}

/// <summary>Tab Vai trò: vai trò Quản trị (chỉ xem) và vai trò tuỳ chỉnh (thêm / sửa / xoá).</summary>
internal sealed class RoleListPanel : UserControl
{
    private readonly UsersPage _page;
    private readonly ToolTip _toolTip = new();
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly Label _statusLabel = UiGrid.Label();
    private UserDirectory _directory = UserDirectory.Empty;
    private List<RoleSummary> _visible = [];
    private bool _loaded;
    private string? _loadError;
    private Func<(string Text, Color Color)>? _message;
    private bool _busy;
    private bool _restoring;

    public RoleListPanel(UsersPage page)
    {
        _page = page;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        Confirm = (title, text) => MessageBox.Show(FindForm(), text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            == DialogResult.Yes;
        Build();
    }

    // ───────────────────────────── Test

    internal DataGridView Grid => _grid;

    internal IReadOnlyList<RoleSummary> VisibleRoles => _visible;

    internal string StatusText => _statusLabel.Text;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, bool> Confirm { get; set; }

    internal void SelectRole(long id)
    {
        var index = _visible.FindIndex(r => r.Id == id);
        if (index >= 0)
        {
            Select(index);
            UpdateStatus();
        }
    }

    // ───────────────────────────── Trang gọi

    public void Show(UserDirectory directory, bool loaded, string? error)
    {
        (_directory, _loaded, _loadError) = (directory, loaded, error);
        var selectedId = SelectedRole()?.Id;
        _visible = [.. directory.Roles.OrderBy(r => r.IsSystem ? 0 : 1).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];
        _restoring = true;
        try
        {
            if (_grid.RowCount != _visible.Count)
            {
                _grid.RowCount = _visible.Count;
            }

            var index = selectedId is null ? -1 : _visible.FindIndex(r => r.Id == selectedId);
            if (index >= 0)
            {
                Select(index);
            }
        }
        finally
        {
            _restoring = false;
        }

        _grid.Invalidate();
        UpdateStatus();
    }

    public void FitRows()
    {
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowTemplate.Height += LogicalToDeviceUnits(4);
        _grid.RowCount = 0;
        Show(_directory, _loaded, _loadError);
    }

    public void Localize()
    {
        _addButton.Text = UiText.Get("Roles_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.HeaderText = UiText.Get("RoleCol_" + column.Name);
        }

        UpdateStatus();
        _grid.Invalidate();
    }

    public bool HandleKey(Keys keyData)
    {
        if (_busy)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.N:
                OpenEditor(null);
                return true;
            case Keys.F2:
                EditSelected();
                return true;
            case Keys.Delete when _grid.ContainsFocus:
                _ = DeleteSelectedAsync();
                return true;
            default:
                return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Build()
    {
        UiIcons.Set(_addButton, IconChar.Plus);
        UiIcons.Set(_editButton, IconChar.PenToSquare);
        UiIcons.Set(_deleteButton, IconChar.TrashCan);
        var commands = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 6),
        };
        UiTheme.StyleSecondary(_editButton);
        commands.Controls.AddRange([_addButton, _editButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteButton]);
        _addButton.Click += (_, _) => OpenEditor(null);
        _editButton.Click += (_, _) => EditSelected();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();

        _grid.Columns.AddRange(
            UiGrid.Column("index", 6), UiGrid.Column("name", 22), UiGrid.Column("description", 44), UiGrid.Column("permissions", 14), UiGrid.Column("users", 14));
        _grid.Columns["index"]!.MinimumWidth = LogicalToDeviceUnits(44);
        _grid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _grid.Columns["users"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && _visible[e.RowIndex].IsSystem
                && _grid.Columns[e.ColumnIndex].Name == "permissions")
            {
                e.CellStyle.ForeColor = UiTheme.Accent;
            }
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditSelected();
            }
        };
        _grid.SelectionChanged += (_, _) =>
        {
            if (!_restoring)
            {
                _message = null;
                UpdateStatus();
            }
        };

        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _statusLabel, commands]);
    }

    private void Select(int index)
    {
        if (_grid.CurrentCell?.RowIndex != index)
        {
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }

        _grid.Rows[index].Selected = true;
    }

    private RoleSummary? SelectedRole() =>
        _grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < _visible.Count).Select(r => _visible[r.Index]).FirstOrDefault();

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var role = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "name" => role.Name,
            "description" => role.IsSystem ? UiText.Get("Roles_SystemDescription") : role.Description ?? string.Empty,
            "permissions" => UserFormat.PermissionCount(role),
            _ => UiFormat.Number(_directory.CountUsers(role.Id)),
        };
    }

    private void UpdateStatus()
    {
        if (_loadError is { } error)
        {
            SetStatus(UiText.Format("Users_LoadError", error), UiTheme.StatusAlarm);
            return;
        }

        if (!_loaded)
        {
            SetStatus(UiText.Get("Users_NotLoaded"), UiTheme.StatusTrouble);
            return;
        }

        var counts = UiText.Format("Roles_Status", UiFormat.Number(_visible.Count));
        if (_message?.Invoke() is { } message)
        {
            SetStatus($"{counts}   ·   {message.Text}", message.Color);
            return;
        }

        SetStatus(counts, UiTheme.TextSecondary);
    }

    private void SetStatus(string text, Color color)
    {
        (_statusLabel.Text, _statusLabel.ForeColor) = (text, color);
        _toolTip.SetToolTip(_statusLabel, text);
    }

    private void ShowMessage(Func<(string Text, Color Color)> message)
    {
        _message = message;
        if (!IsDisposed)
        {
            UpdateStatus();
        }
    }

    private void OpenEditor(RoleSummary? role)
    {
        if (_busy || _page.RequireActor(UiOperation.RoleManage) is null)
        {
            return;
        }

        using var dialog = new RoleEditorDialog(role,
            draft => _page.RequireActor(UiOperation.RoleManage) is { } actor ? _page.Catalog.SaveRoleAsync(role?.Id, draft, actor, CancellationToken.None) : null,
            _page.Errors);
        var saved = dialog.ShowDialog(FindForm()) == DialogResult.OK;
        _page.Poll();
        if (saved)
        {
            var name = UserAdminRules.NormalizeRoleName(dialog.SavedName);
            if (_visible.FirstOrDefault(r => UserAdminRules.NormalizeRoleName(r.Name) == name) is { } savedRole)
            {
                SelectRole(savedRole.Id);
            }
        }

        _grid.Focus();
    }

    private void EditSelected()
    {
        if (RequireOne() is not { } role)
        {
            return;
        }

        if (role.IsSystem)
        {
            ShowMessage(() => (UiText.Get("UserProblem_SystemRoleReadOnly"), UiTheme.StatusTrouble));
            return;
        }

        OpenEditor(role);
    }

    internal async Task DeleteSelectedAsync()
    {
        if (_busy || RequireOne() is not { } role)
        {
            return;
        }

        // Báo sớm khi chắc chắn bị từ chối (lõi vẫn kiểm lại trong giao dịch)
        var users = _directory.CountUsers(role.Id);
        if (role.IsSystem || users > 0)
        {
            ShowMessage(() => (role.IsSystem ? UiText.Get("UserProblem_SystemRoleReadOnly") : UiText.Format("UserProblem_RoleInUse", UiFormat.Number(users)),
                UiTheme.StatusAlarm));
            return;
        }

        if (_page.RequireActor(UiOperation.RoleManage) is null
            || !Confirm(UiOperation.RoleManage.DisplayText, UiText.Format("Roles_DeleteConfirm", role.Name)))
        {
            return;
        }

        if (_page.RequireActor(UiOperation.RoleManage) is not { } actor)
        {
            return;
        }

        _busy = true;
        UseWaitCursor = true;
        try
        {
            var result = await _page.Catalog.DeleteRoleAsync(role.Id, actor, CancellationToken.None);
            _message = null;
            _page.Poll();
            if (!result.Succeeded)
            {
                ShowMessage(() => (UserFormat.Problem(result), UiTheme.StatusAlarm));
            }
        }
        catch (Exception ex)
        {
            _page.Errors.Report("Trang Người dùng — xoá vai trò", ex);
            _page.Poll();
            ShowMessage(() => (UiText.Format("Users_WriteFailed", ex.Message), UiTheme.StatusAlarm));
        }
        finally
        {
            if (!IsDisposed)
            {
                _busy = false;
                UseWaitCursor = false;
            }
        }
    }

    private RoleSummary? RequireOne()
    {
        var role = SelectedRole();
        if (role is null)
        {
            ShowMessage(() => (UiText.Get("Roles_SelectOne"), UiTheme.StatusTrouble));
        }

        return role;
    }
}
