using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Security;

/// <summary>
/// Hộp đăng nhập quản trị. Xác thực chạy bất đồng bộ (không treo giao diện); đóng hộp khi đang chờ → huỷ lời gọi.
/// Sai mật khẩu / không xác thực được → báo trên hộp, không đóng.
/// </summary>
internal sealed class LoginDialog : Form
{
    private readonly AdminSession _session;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Label _promptLabel = new();
    private readonly Label _userLabel = new();
    private readonly TextBox _userBox = new();
    private readonly Label _passwordLabel = new();
    private readonly TextBox _passwordBox = new();
    private readonly Label _errorLabel = new();
    private readonly Button _okButton = new();
    private readonly Button _cancelButton = new();
    private bool _busy;

    public LoginDialog(AdminSession session, string operation)
    {
        _session = session;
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

        _promptLabel.AutoSize = true;
        _promptLabel.MaximumSize = new Size(380, 0);
        _promptLabel.Margin = new Padding(0, 0, 0, 12);
        _promptLabel.Text = UiText.Format("Login_Prompt", operation);
        layout.Controls.Add(_promptLabel, 0, 0);
        layout.SetColumnSpan(_promptLabel, 2);

        _userLabel.AutoSize = true;
        _userLabel.Anchor = AnchorStyles.Left;
        _userLabel.ForeColor = UiTheme.TextSecondary;
        layout.Controls.Add(_userLabel, 0, 1);
        _userBox.Dock = DockStyle.Fill;
        UiTheme.StyleInput(_userBox);
        layout.Controls.Add(_userBox, 1, 1);

        _passwordLabel.AutoSize = true;
        _passwordLabel.Anchor = AnchorStyles.Left;
        _passwordLabel.ForeColor = UiTheme.TextSecondary;
        layout.Controls.Add(_passwordLabel, 0, 2);
        _passwordBox.Dock = DockStyle.Fill;
        _passwordBox.UseSystemPasswordChar = true;
        UiTheme.StyleInput(_passwordBox);
        layout.Controls.Add(_passwordBox, 1, 2);

        _errorLabel.AutoSize = true;
        _errorLabel.MaximumSize = new Size(380, 0);
        _errorLabel.ForeColor = UiTheme.StatusAlarm;
        _errorLabel.Margin = new Padding(0, 8, 0, 0);
        layout.Controls.Add(_errorLabel, 0, 3);
        layout.SetColumnSpan(_errorLabel, 2);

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
        layout.Controls.Add(buttons, 0, 4);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
        ApplyLocalization();
        ResumeLayout(false);
        PerformLayout();
    }

    private void ApplyLocalization()
    {
        Text = UiText.Get("Login_Title");
        _userLabel.Text = UiText.Get("Login_User");
        _passwordLabel.Text = UiText.Get("Login_Password");
        _okButton.Text = UiText.Get("Login_Ok");
        _cancelButton.Text = UiText.Get("Common_Cancel");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _userBox.Focus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Đóng khi đang chờ xác thực → huỷ lời gọi; kết quả về sau bị bỏ qua
        _cancellation.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cancellation.Dispose();
        }

        base.Dispose(disposing);
    }

    private async void OkButton_Click(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var login = _userBox.Text;
        var password = _passwordBox.Text;
        SetBusy(true);
        AuthResult? result = null;
        try
        {
            result = await _session.LoginAsync(login, password, _cancellation.Token);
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

        if (result is null || IsDisposed)
        {
            return;
        }

        if (result.Outcome == AuthOutcome.Succeeded && _session.IsLoggedIn)
        {
            DialogResult = DialogResult.OK;
            return;
        }

        _passwordBox.Clear();
        if (result.Outcome == AuthOutcome.PasswordChangeRequired)
        {
            // Tài khoản mặc định / bị đặt lại: phải có mật khẩu mới rồi mới có phiên (Q-DN1)
            _errorLabel.Text = string.Empty;
            if (ChangePasswordDialog.ShowForced(this, _session, login.Trim(), password) && _session.IsLoggedIn)
            {
                DialogResult = DialogResult.OK;
                return;
            }

            _passwordBox.Focus();
            return;
        }

        // Chỉ đặt focus sau khi ô đã bật lại: Focus() vào ô đang tắt bị bỏ qua → focus nhảy sang nút Huỷ,
        // gõ lại mật khẩu rồi Enter sẽ huỷ hộp (lỗi đã gặp khi chạy thử)
        _errorLabel.Text = ErrorText(result);
        _passwordBox.Focus();
    }

    internal static string ErrorText(AuthResult result) => result.Outcome switch
    {
        AuthOutcome.InvalidCredentials => UiText.Get("Login_Invalid"),
        AuthOutcome.LockedOut => UiText.Format("Login_LockedOut", UiFormat.Time(result.LockedUntil ?? DateTimeOffset.Now)),
        _ => UiText.Get("Login_Unavailable"),
    };

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _userBox.Enabled = !busy;
        _passwordBox.Enabled = !busy;
        _okButton.Enabled = !busy;
        if (busy)
        {
            _errorLabel.ForeColor = UiTheme.TextSecondary;
            _errorLabel.Text = UiText.Get("Login_Busy");
        }
        else
        {
            _errorLabel.ForeColor = UiTheme.StatusAlarm;
            if (_errorLabel.Text == UiText.Get("Login_Busy"))
            {
                _errorLabel.Text = string.Empty;
            }
        }
    }
}

/// <summary>
/// Cửa kiểm cho thao tác ghi: chưa đăng nhập → hiện hộp đăng nhập; đã đăng nhập → kiểm quyền của thao tác.
/// Huỷ / lỗi / thiếu quyền → từ chối (fail-closed).
/// </summary>
public sealed class AdminGate(AdminSession session)
{
    public AdminSession Session { get; } = session;

    public bool Require(IWin32Window? owner, UiOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (!Session.IsLoggedIn)
        {
            using var dialog = new LoginDialog(Session, operation.DisplayText);
            if (owner is null)
            {
                dialog.StartPosition = FormStartPosition.CenterScreen;
            }

            if (dialog.ShowDialog(owner) != DialogResult.OK || !Session.IsLoggedIn)
            {
                return false;
            }
        }

        if (Session.Can(operation))
        {
            return true;
        }

        MessageBox.Show(owner, UiText.Format("Gate_Denied", Session.CurrentUser?.DisplayName, operation.DisplayText),
            UiText.Get("Gate_DeniedTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }
}
