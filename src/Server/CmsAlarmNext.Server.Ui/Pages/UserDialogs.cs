using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Thêm / sửa người dùng (DN-02). Thêm: tên đăng nhập + mật khẩu tạm (người dùng phải đổi ở lần đăng nhập đầu). Sửa: tên đăng nhập không đổi.
/// Ô mật khẩu xoá ngay khi bấm lưu; mật khẩu không vào nhật ký / thông báo lỗi. Lý do lõi từ chối hiện ngay, hộp vẫn mở.
/// </summary>
internal sealed class UserEditorDialog : DeviceDialogBase
{
    private const int VisibleRoleRows = 6;
    private readonly UserSummary? _user;
    private readonly Func<UserDraft, string?, Task<UserAdminResult>?> _save;
    private readonly FormGrid _form = new();
    private readonly TextBox _loginBox = UiGrid.Input(200);
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly TextBox _passwordBox = UiGrid.Input(200);
    private readonly TextBox _confirmBox = UiGrid.Input(200);
    private readonly Label _loginHint = UiGrid.Label();
    private readonly Label _passwordHint = UiGrid.Label();
    private readonly FlowLayoutPanel _rolesPanel = new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = UiTheme.InputBackground, Padding = new Padding(8, 4, 8, 4),
    };

    private readonly List<(CheckBox Box, RoleSummary Role)> _roleChecks = [];
    private readonly Label _rolesHint = UiGrid.Label();

    /// <param name="save">(bản nháp, mật khẩu tạm — null khi sửa) → kết quả; null = huỷ đăng nhập, hộp vẫn mở.</param>
    public UserEditorDialog(UserSummary? user, UserDirectory directory, Func<UserDraft, string?, Task<UserAdminResult>?> save, IUiErrorReporter errors)
        : base(errors, new Size(580, 480), compact: true)
    {
        ArgumentNullException.ThrowIfNull(directory);
        _user = user;
        _save = save;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, user is null ? IconChar.UserPlus : IconChar.FloppyDisk);
        _loginBox.MaxLength = UserAdminRules.LoginMaxLength;
        _nameBox.MaxLength = UserAdminRules.DisplayNameMaxLength;
        foreach (var box in new[] { _passwordBox, _confirmBox })
        {
            box.UseSystemPasswordChar = true;
            box.MaxLength = PasswordPolicy.MaxLength;
        }

        if (user is not null)
        {
            (_loginBox.Text, _nameBox.Text) = (user.Login, user.DisplayName);
            _loginBox.ReadOnly = true;
            _loginBox.TabStop = false;
            _loginBox.ForeColor = UiTheme.TextSecondary;
        }

        foreach (var role in directory.Roles.OrderBy(r => r.IsSystem ? 0 : 1).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var check = UiGrid.Check();
            check.Margin = new Padding(0, 2, 0, 2);
            check.UseMnemonic = false;
            check.Checked = user?.RoleIds.Contains(role.Id) == true;
            _roleChecks.Add((check, role));
            _rolesPanel.Controls.Add(check);
        }

        var rowHeight = Font.Height + 10;
        var rolesHeight = (Math.Clamp(_roleChecks.Count, 1, VisibleRoleRows) * rowHeight) + _rolesPanel.Padding.Vertical;
        _rolesPanel.MinimumSize = new Size(0, rolesHeight);
        _rolesPanel.MaximumSize = new Size(10_000, rolesHeight);
        _rolesPanel.Height = rolesHeight;

        foreach (var label in new[] { _loginHint, _passwordHint, _rolesHint })
        {
            label.MaximumSize = new Size(440, 0);
        }

        _form.Section("User_SecAccount");
        _form.Row();
        _form.Field("UserField_Login", _loginBox, span: 3, required: user is null);
        if (user is null)
        {
            _form.Row();
            _form.Full(_loginHint);
        }

        _form.Row();
        _form.Field("UserField_Name", _nameBox, span: 3);
        if (user is null)
        {
            _form.Section("User_SecPassword");
            _form.Row();
            _form.Field("UserField_Password", _passwordBox, required: true);
            _form.Field("UserField_Confirm", _confirmBox, column: 2, required: true);
            _form.Row();
            _form.Full(_passwordHint);
        }

        _form.Section("User_SecRoles");
        _form.Row();
        _form.Full(_rolesPanel, column: 0, span: 4);
        _rolesPanel.Dock = DockStyle.Fill;
        _form.Row();
        _form.Full(_rolesHint, column: 0, span: 4);
        Body.Controls.Add(_form.Panel);

        AcceptButton = OkButton;
        OkButton.Click += async (_, _) => await SaveAsync();
        Localize();
    }

    /// <summary>Tên đăng nhập của người vừa lưu (để trang chọn lại dòng).</summary>
    public string SavedLogin => _user?.Login ?? _loginBox.Text.Trim();

    internal string ProblemText => ProblemLabel.Text;

    internal IReadOnlyList<long> CheckedRoleIds => [.. _roleChecks.Where(c => c.Box.Checked).Select(c => c.Role.Id)];

    internal string PasswordText => _passwordBox.Text + _confirmBox.Text;

    public override void Localize()
    {
        Text = _user is null ? UiText.Get("Users_Add") : UiText.Format("UserDlg_EditTitle", _user.Login);
        _form.Localize();
        _loginHint.Text = UiText.Format("User_LoginHint", UserAdminRules.LoginMinLength, UserAdminRules.LoginMaxLength);
        _passwordHint.Text = UiText.Format("User_PasswordHint", PasswordPolicy.MinLength);
        _rolesHint.Text = UiText.Get("User_NoRoleHint");
        foreach (var (box, role) in _roleChecks)
        {
            box.Text = role.IsSystem ? $"{role.Name}  ·  {UiText.Get("User_SystemRoleMark")}" : role.Name;
        }

        LocalizeButtons(_user is null ? "Users_Add" : "Common_Save");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _user is null ? _loginBox : _nameBox;
    }

    protected override string DescribeFailure(Exception ex) => UiText.Format("Users_WriteFailed", ex.Message);

    internal void Fill(string login, string displayName, string password, string confirm, IEnumerable<long> roleIds)
    {
        var ids = roleIds.ToHashSet();
        if (_user is null)
        {
            _loginBox.Text = login;
        }

        (_nameBox.Text, _passwordBox.Text, _confirmBox.Text) = (displayName, password, confirm);
        foreach (var (box, role) in _roleChecks)
        {
            box.Checked = ids.Contains(role.Id);
        }
    }

    internal async Task SaveAsync()
    {
        string? password = null;
        if (_user is null)
        {
            if (!string.Equals(_passwordBox.Text, _confirmBox.Text, StringComparison.Ordinal))
            {
                ClearPasswords();
                ProblemLabel.Text = UiText.Get("Pwd_Mismatch");
                FitHeightToContent();
                return;
            }

            // Xoá ô ngay khi đã đọc: lưu được hay không, mật khẩu không nằm lại trên hộp
            password = _passwordBox.Text;
            ClearPasswords();
        }

        var draft = new UserDraft(_user?.Login ?? _loginBox.Text, _nameBox.Text, CheckedRoleIds);
        await RunAsync(() => _save(draft, password), r => r.Succeeded, r =>
        {
            ShowProblemLines(UserFormat.ProblemLines(r));
            FitHeightToContent();
        });
    }

    private void ClearPasswords()
    {
        _passwordBox.Clear();
        _confirmBox.Clear();
    }
}

/// <summary>Đặt mật khẩu tạm cho một người dùng (DN-02): người đó phải đổi ở lần đăng nhập tới; tài khoản đang tạm khoá được mở.</summary>
internal sealed class ResetPasswordDialog : DeviceDialogBase
{
    private readonly string _login;
    private readonly Func<string, Task<UserAdminResult>?> _save;
    private readonly FormGrid _form = new();
    private readonly Label _promptLabel = HeaderLabel();
    private readonly TextBox _passwordBox = UiGrid.Input(200);
    private readonly TextBox _confirmBox = UiGrid.Input(200);
    private readonly Label _hintLabel = UiGrid.Label();

    public ResetPasswordDialog(string login, Func<string, Task<UserAdminResult>?> save, IUiErrorReporter errors)
        : base(errors, new Size(520, 260), compact: true)
    {
        _login = login;
        _save = save;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.Key);
        foreach (var box in new[] { _passwordBox, _confirmBox })
        {
            box.UseSystemPasswordChar = true;
            box.MaxLength = PasswordPolicy.MaxLength;
        }

        _promptLabel.MaximumSize = new Size(490, 0);
        _hintLabel.MaximumSize = new Size(400, 0);
        _form.Row();
        _form.Field("UserField_Password", _passwordBox, span: 3, required: true);
        _form.Row();
        _form.Field("UserField_Confirm", _confirmBox, span: 3, required: true);
        _form.Row();
        _form.Full(_hintLabel);

        // Dock.Top: thêm sau nằm trên
        Body.Controls.AddRange([_form.Panel, _promptLabel]);
        AcceptButton = OkButton;
        OkButton.Click += async (_, _) => await SaveAsync();
        Localize();
    }

    internal string ProblemText => ProblemLabel.Text;

    internal string PasswordText => _passwordBox.Text + _confirmBox.Text;

    public override void Localize()
    {
        Text = UiText.Get("ResetDlg_Title");
        _promptLabel.Text = UiText.Format("ResetDlg_Prompt", _login);
        _form.Localize();
        _hintLabel.Text = UiText.Format("User_PasswordRule", PasswordPolicy.MinLength);
        LocalizeButtons("ResetDlg_Ok");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _passwordBox;
    }

    protected override string DescribeFailure(Exception ex) => UiText.Format("Users_WriteFailed", ex.Message);

    internal void Fill(string password, string confirm) => (_passwordBox.Text, _confirmBox.Text) = (password, confirm);

    internal async Task SaveAsync()
    {
        if (!string.Equals(_passwordBox.Text, _confirmBox.Text, StringComparison.Ordinal))
        {
            Clear();
            ProblemLabel.Text = UiText.Get("Pwd_Mismatch");
            FitHeightToContent();
            return;
        }

        var password = _passwordBox.Text;
        Clear();
        await RunAsync(() => _save(password), r => r.Succeeded, r =>
        {
            ShowProblemLines(UserFormat.ProblemLines(r));
            FitHeightToContent();
        });
    }

    private void Clear()
    {
        _passwordBox.Clear();
        _confirmBox.Clear();
    }
}

/// <summary>Thêm / sửa vai trò tuỳ chỉnh (DN-02): tên, mô tả, các quyền theo nhóm. Vai trò Quản trị không mở hộp này.</summary>
internal sealed class RoleEditorDialog : DeviceDialogBase
{
    private readonly RoleSummary? _role;
    private readonly Func<RoleDraft, Task<UserAdminResult>?> _save;
    private readonly FormGrid _form = new();
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly TextBox _descriptionBox = UiGrid.Input(200);
    private readonly List<(CheckBox Box, string Permission)> _permissionChecks = [];

    public RoleEditorDialog(RoleSummary? role, Func<RoleDraft, Task<UserAdminResult>?> save, IUiErrorReporter errors)
        : base(errors, new Size(620, 520), compact: true)
    {
        _role = role;
        _save = save;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        _nameBox.MaxLength = UserAdminRules.RoleNameMaxLength;
        _descriptionBox.MaxLength = UserAdminRules.DescriptionMaxLength;
        (_nameBox.Text, _descriptionBox.Text) = (role?.Name ?? string.Empty, role?.Description ?? string.Empty);

        _form.Section("Dev_SecInfo");
        _form.Row();
        _form.Field("RoleField_Name", _nameBox, span: 3, required: true);
        _form.Row();
        _form.Field("RoleField_Description", _descriptionBox, span: 3);
        _form.Section("RoleDlg_SecPermissions");

        // Mỗi nhóm: nhãn nhóm + tối đa hai quyền một hàng (cột 1 và 3)
        foreach (var (groupKey, permissions) in UserFormat.PermissionGroups)
        {
            for (var i = 0; i < permissions.Count; i += 2)
            {
                _form.Row();
                var first = PermissionCheck(permissions[i], role);
                if (i == 0)
                {
                    _form.Field(groupKey, first);
                }
                else
                {
                    _form.Full(first, column: 1, span: 1);
                }

                if (i + 1 < permissions.Count)
                {
                    _form.Full(PermissionCheck(permissions[i + 1], role), column: 3, span: 1);
                }
            }
        }

        Body.Controls.Add(_form.Panel);
        AcceptButton = OkButton;
        OkButton.Click += async (_, _) => await SaveAsync();
        Localize();
    }

    /// <summary>Tên vai trò vừa lưu (để trang chọn lại dòng).</summary>
    public string SavedName => _nameBox.Text.Trim();

    internal string ProblemText => ProblemLabel.Text;

    internal IReadOnlyList<string> CheckedPermissions => [.. _permissionChecks.Where(c => c.Box.Checked).Select(c => c.Permission)];

    internal IReadOnlyList<string> OfferedPermissions => [.. _permissionChecks.Select(c => c.Permission)];

    public override void Localize()
    {
        Text = _role is null ? UiText.Get("Roles_Add") : UiText.Format("RoleDlg_EditTitle", _role.Name);
        _form.Localize();
        foreach (var (box, permission) in _permissionChecks)
        {
            box.Text = UserFormat.PermissionName(permission);
        }

        LocalizeButtons("Common_Save");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _nameBox;
    }

    protected override string DescribeFailure(Exception ex) => UiText.Format("Users_WriteFailed", ex.Message);

    internal void Fill(string name, string description, IEnumerable<string> permissions)
    {
        var set = permissions.ToHashSet(StringComparer.Ordinal);
        (_nameBox.Text, _descriptionBox.Text) = (name, description);
        foreach (var (box, permission) in _permissionChecks)
        {
            box.Checked = set.Contains(permission);
        }
    }

    internal Task SaveAsync()
    {
        var draft = new RoleDraft(_nameBox.Text, _descriptionBox.Text, CheckedPermissions);
        return RunAsync(() => _save(draft), r => r.Succeeded, r =>
        {
            ShowProblemLines(UserFormat.ProblemLines(r));
            FitHeightToContent();
        });
    }

    private CheckBox PermissionCheck(string permission, RoleSummary? role)
    {
        var check = UiGrid.Check();
        check.UseMnemonic = false;
        check.Checked = role?.Permissions.Contains(permission) == true;
        _permissionChecks.Add((check, permission));
        return check;
    }
}
