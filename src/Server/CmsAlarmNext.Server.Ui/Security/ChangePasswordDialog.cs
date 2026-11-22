using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Security;

/// <summary>
/// Hộp đổi mật khẩu, hai chế độ:
/// <list type="bullet">
/// <item>Bắt buộc (sau <see cref="AuthOutcome.PasswordChangeRequired"/>): mật khẩu hiện tại là mật khẩu vừa gõ ở hộp đăng nhập; đổi xong tự đăng nhập
/// bằng mật khẩu mới. Huỷ → không có phiên.</item>
/// <item>Tự đổi (menu ở ô đăng nhập): nhập mật khẩu hiện tại; phiên giữ nguyên.</item>
/// </list>
/// Xác thực / đổi chạy bất đồng bộ; đóng hộp khi đang chờ → huỷ lời gọi. Luật mật khẩu nằm ở lõi — hộp chỉ kiểm hai ô mới khớp nhau.
/// </summary>
internal sealed class ChangePasswordDialog : Form
{
    private readonly AdminSession _session;
    private readonly string _login;
    private readonly bool _forced;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Label _promptLabel = new();
    private readonly Label _currentLabel = new();
    private readonly TextBox _currentBox = new();
    private readonly Label _newLabel = new();
    private readonly TextBox _newBox = new();
    private readonly Label _confirmLabel = new();
    private readonly TextBox _confirmBox = new();
    private readonly Label _hintLabel = new();
    private readonly Label _errorLabel = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();
    private string? _knownCurrentPassword;
    private bool _busy;
    private bool _changedButNotSignedIn;

    private ChangePasswordDialog(AdminSession session, string login, string? knownCurrentPassword)
    {
        _session = session;
        _login = login;
        _knownCurrentPassword = knownCurrentPassword;
        _forced = knownCurrentPassword is not null;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Font = UiTheme.BodyFont;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            BackColor = UiTheme.PageBackground,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240F));

        var row = 0;
        AddSpanning(layout, _promptLabel, row++, new Padding(0, 0, 0, 12));
        if (!_forced)
        {
            AddField(layout, _currentLabel, _currentBox, row++);
        }

        AddField(layout, _newLabel, _newBox, row++);
        AddField(layout, _confirmLabel, _confirmBox, row++);
        _hintLabel.ForeColor = UiTheme.TextSecondary;
        AddSpanning(layout, _hintLabel, row++, new Padding(0, 8, 0, 0));
        _errorLabel.ForeColor = UiTheme.StatusAlarm;
        AddSpanning(layout, _errorLabel, row++, new Padding(0, 8, 0, 0));

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 0),
            BackColor = UiTheme.PageBackground,
        };
        _cancelButton.AutoSize = true;
        _cancelButton.DialogResult = DialogResult.Cancel;
        UiTheme.StyleButton(_cancelButton);
        _okButton.AutoSize = true;
        UiTheme.StyleButton(_okButton, UiTheme.Selection);
        _okButton.Click += OkButton_Click;
        buttons.Controls.Add(_cancelButton);
        buttons.Controls.Add(_okButton);
        layout.Controls.Add(buttons, 0, row);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        ApplyLocalization();
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Đổi bắt buộc sau đăng nhập; true = đã đổi và đã đăng nhập bằng mật khẩu mới.</summary>
    public static bool ShowForced(IWin32Window? owner, AdminSession session, string login, string currentPassword)
    {
        using var dialog = new ChangePasswordDialog(session, login, currentPassword);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    /// <summary>Người đang đăng nhập tự đổi mật khẩu; không đăng nhập thì không làm gì.</summary>
    public static void ShowForCurrentUser(IWin32Window? owner, AdminSession session)
    {
        if (session.CurrentUser is not { } user)
        {
            return;
        }

        using var dialog = new ChangePasswordDialog(session, user.Login, null);
        if (owner is null)
        {
            dialog.StartPosition = FormStartPosition.CenterScreen;
        }

        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            MessageBox.Show(owner, UiText.Get("Pwd_Changed"), UiText.Get("Pwd_Title"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    /// <summary>Chữ báo lỗi theo kết quả đổi mật khẩu (dùng chung, test được).</summary>
    internal static string ErrorText(PasswordChangeResult result) => result.Outcome switch
    {
        PasswordChangeOutcome.InvalidCurrentPassword => UiText.Get("Pwd_InvalidCurrent"),
        PasswordChangeOutcome.PolicyViolation => string.Join(Environment.NewLine, result.Violations.Select(ViolationText)),
        PasswordChangeOutcome.LockedOut => UiText.Format("Login_LockedOut", UiFormat.Time(result.LockedUntil ?? DateTimeOffset.Now)),
        PasswordChangeOutcome.NotSupported => UiText.Get("Pwd_NotSupported"),
        _ => UiText.Get("Login_Unavailable"),
    };

    internal static string ViolationText(PasswordRuleViolation violation) => violation switch
    {
        PasswordRuleViolation.TooShort => UiText.Format("Pwd_Rule_TooShort", PasswordPolicy.MinLength),
        PasswordRuleViolation.TooLong => UiText.Format("Pwd_Rule_TooLong", PasswordPolicy.MaxLength),
        _ => UiText.Get("Pwd_Rule_" + violation),
    };

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        (_forced ? _newBox : _currentBox).Focus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cancellation.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cancellation.Dispose();
            _knownCurrentPassword = null;
        }

        base.Dispose(disposing);
    }

    private static void AddField(TableLayoutPanel layout, Label label, TextBox box, int row)
    {
        label.AutoSize = true;
        label.Anchor = AnchorStyles.Left;
        label.ForeColor = UiTheme.TextSecondary;
        layout.Controls.Add(label, 0, row);
        box.Dock = DockStyle.Fill;
        box.UseSystemPasswordChar = true;
        UiTheme.StyleInput(box);
        layout.Controls.Add(box, 1, row);
    }

    private static void AddSpanning(TableLayoutPanel layout, Label label, int row, Padding margin)
    {
        label.AutoSize = true;
        label.MaximumSize = new Size(380, 0);
        label.Margin = margin;
        layout.Controls.Add(label, 0, row);
        layout.SetColumnSpan(label, 2);
    }

    private void ApplyLocalization()
    {
        Text = UiText.Get("Pwd_Title");
        _promptLabel.Text = UiText.Format(_forced ? "Pwd_PromptForced" : "Pwd_Prompt", _login);
        _currentLabel.Text = UiText.Get("Pwd_Current");
        _newLabel.Text = UiText.Get("Pwd_New");
        _confirmLabel.Text = UiText.Get("Pwd_Confirm");
        _hintLabel.Text = UiText.Format("Pwd_Hint", PasswordPolicy.MinLength);
        _okButton.Text = UiText.Get("Pwd_Ok");
        _cancelButton.Text = UiText.Get("Common_Cancel");
    }

    private async void OkButton_Click(object? sender, EventArgs e)
    {
        if (_busy || _changedButNotSignedIn)
        {
            return;
        }

        if (!string.Equals(_newBox.Text, _confirmBox.Text, StringComparison.Ordinal))
        {
            ShowError(UiText.Get("Pwd_Mismatch"), _confirmBox);
            return;
        }

        var current = _forced ? _knownCurrentPassword ?? string.Empty : _currentBox.Text;
        var newPassword = _newBox.Text;
        SetBusy(true);
        PasswordChangeResult? change = null;
        AuthResult? login = null;
        try
        {
            change = await _session.ChangePasswordAsync(_login, current, newPassword, _cancellation.Token);
            if (change.Outcome == PasswordChangeOutcome.Succeeded && _forced && !IsDisposed)
            {
                login = await _session.LoginAsync(_login, newPassword, _cancellation.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // Hộp đã đóng trong lúc chờ
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }

        if (change is null || IsDisposed)
        {
            return;
        }

        if (change.Outcome != PasswordChangeOutcome.Succeeded)
        {
            ShowError(ErrorText(change), change.Outcome == PasswordChangeOutcome.InvalidCurrentPassword && !_forced ? _currentBox : _newBox);
            return;
        }

        if (!_forced || (login?.Outcome == AuthOutcome.Succeeded && _session.IsLoggedIn))
        {
            DialogResult = DialogResult.OK;
            return;
        }

        // Mật khẩu đã đổi nhưng chưa đăng nhập được (vd CSDL vừa mất kết nối): không cho bấm lại (mật khẩu cũ đã hết hiệu lực)
        _changedButNotSignedIn = true;
        _okButton.Enabled = false;
        _newBox.Enabled = false;
        _confirmBox.Enabled = false;
        _errorLabel.Text = UiText.Format("Pwd_ChangedLoginFailed", login is null ? UiText.Get("Login_Unavailable") : LoginDialog.ErrorText(login));
    }

    private void ShowError(string text, TextBox focus)
    {
        _errorLabel.ForeColor = UiTheme.StatusAlarm;
        _errorLabel.Text = text;
        _newBox.Clear();
        _confirmBox.Clear();
        if (focus == _currentBox)
        {
            _currentBox.Clear();
        }

        focus.Focus();
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _currentBox.Enabled = !busy;
        _newBox.Enabled = !busy;
        _confirmBox.Enabled = !busy;
        _okButton.Enabled = !busy;
        if (busy)
        {
            _errorLabel.ForeColor = UiTheme.TextSecondary;
            _errorLabel.Text = UiText.Get("Login_Busy");
        }
        else if (_errorLabel.Text == UiText.Get("Login_Busy"))
        {
            _errorLabel.ForeColor = UiTheme.StatusAlarm;
            _errorLabel.Text = string.Empty;
        }
    }
}
