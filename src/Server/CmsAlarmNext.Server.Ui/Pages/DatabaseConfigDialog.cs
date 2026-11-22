using System.Globalization;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Hộp "Cấu hình CSDL" (DB-01, như <c>frmDatabaseConfig</c> của VMS.Server): máy chủ / cổng / CSDL / tài khoản / mật khẩu, Kiểm tra kết nối,
/// Cập nhật lược đồ (khi còn migration, hỏi xác nhận), Lưu ⇒ hỏi khởi động lại giao diện. Mật khẩu để trống = giữ mật khẩu đã lưu; mật khẩu đã lưu
/// không bao giờ hiện lại. Không tạo CSDL. Mọi việc CSDL chạy ngoài luồng giao diện; đang cập nhật lược đồ thì không đóng được hộp.
/// </summary>
internal sealed class DatabaseConfigDialog : Form
{
    private const string DefaultHost = "localhost";
    private const int DefaultPort = 5432;
    private const string DefaultDatabase = "cmsnext";
    private const string DefaultUser = "postgres";

    private readonly IDatabaseSetup _setup;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Label _introLabel = new();
    private readonly Label _hostLabel = new();
    private readonly TextBox _hostBox = new();
    private readonly Label _portLabel = new();
    private readonly TextBox _portBox = new();
    private readonly Label _databaseLabel = new();
    private readonly TextBox _databaseBox = new();
    private readonly Label _userLabel = new();
    private readonly TextBox _userBox = new();
    private readonly Label _passwordLabel = new();
    private readonly TextBox _passwordBox = new();
    private readonly Label _passwordHintLabel = new();
    private readonly Label _fileLabel = new();
    private readonly Label _resultLabel = new();
    private readonly Button _testButton = new();
    private readonly Button _migrateButton = new();
    private readonly Button _saveButton = new();
    private readonly Button _cancelButton = new();
    private bool _hasSavedPassword;
    private DatabaseSettingsView? _saved;
    private string? _initialMessage;
    private bool _busy;
    private bool _migrating;
    private DatabaseSettingsInput? _probedInput;
    private DatabaseProbeResult? _probe;

    internal DatabaseConfigDialog(IDatabaseSetup setup)
    {
        _setup = setup;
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

        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, BackColor = UiTheme.PageBackground };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300F));

        var row = 0;
        AddSpanning(layout, _introLabel, row++, new Padding(0, 0, 0, 12), UiTheme.TextPrimary);
        AddField(layout, _hostLabel, _hostBox, row++);
        AddField(layout, _portLabel, _portBox, row++);
        AddField(layout, _databaseLabel, _databaseBox, row++);
        AddField(layout, _userLabel, _userBox, row++);
        AddField(layout, _passwordLabel, _passwordBox, row++);
        _passwordBox.UseSystemPasswordChar = true;
        // Nhãn riêng thay PlaceholderText: chữ mờ trong ô khó đọc trên nền tối và không hiện khi ô đang có focus
        _passwordHintLabel.AutoSize = true;
        _passwordHintLabel.ForeColor = UiTheme.TextSecondary;
        _passwordHintLabel.Margin = new Padding(3, 0, 3, 0);
        layout.Controls.Add(_passwordHintLabel, 1, row++);
        AddSpanning(layout, _fileLabel, row++, new Padding(0, 8, 0, 0), UiTheme.TextSecondary);
        AddSpanning(layout, _resultLabel, row++, new Padding(0, 8, 0, 0), UiTheme.TextSecondary);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 0),
            BackColor = UiTheme.PageBackground,
        };
        foreach (var button in new[] { _cancelButton, _saveButton, _migrateButton, _testButton })
        {
            button.AutoSize = true;
            UiTheme.StyleButton(button, button == _saveButton ? UiTheme.Selection : null);
            buttons.Controls.Add(button);
        }

        _cancelButton.DialogResult = DialogResult.Cancel;
        _testButton.Click += TestButton_Click;
        _migrateButton.Click += MigrateButton_Click;
        _saveButton.Click += SaveButton_Click;
        _migrateButton.Enabled = false;
        layout.Controls.Add(buttons, 0, row);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        CancelButton = _cancelButton;
        LoadSettings();
        ApplyLocalization();
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Mở hộp; lưu xong thì hỏi khởi động lại giao diện để Server dùng cấu hình mới (như VMS.Server).</summary>
    public static void ShowAndApply(IWin32Window? owner, IDatabaseSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        using var dialog = new DatabaseConfigDialog(setup);
        if (owner is null)
        {
            dialog.StartPosition = FormStartPosition.CenterScreen;
        }

        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return;
        }

        var restart = MessageBox.Show(owner, UiText.Get("DbConfig_RestartPrompt"), UiText.Get("DbConfig_Title"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
        if (restart == DialogResult.Yes)
        {
            // Npgsql giữ pool theo chuỗi kết nối cũ, bộ đăng nhập dựng lúc khởi động: khởi động lại là cách chắc chắn (VMS làm như vậy)
            Application.Restart();
        }
    }

    /// <summary>Chữ kết quả kiểm tra (dùng chung, test được).</summary>
    internal static string ProbeText(DatabaseProbeResult probe, string database) => probe.Outcome switch
    {
        DatabaseProbeOutcome.Ready => UiText.Get("DbConfig_Ready"),
        DatabaseProbeOutcome.NeedsMigration => UiText.Format("DbConfig_NeedsMigration", probe.PendingMigrations),
        DatabaseProbeOutcome.DatabaseMissing => UiText.Format("DbConfig_DatabaseMissing", database),
        DatabaseProbeOutcome.ForeignDatabase => UiText.Format("DbConfig_ForeignDatabase", database),
        DatabaseProbeOutcome.AuthenticationFailed => UiText.Get("DbConfig_AuthFailed"),
        DatabaseProbeOutcome.InvalidSettings => UiText.Format("DbConfig_Invalid", probe.Detail),
        DatabaseProbeOutcome.Unreachable => UiText.Format("DbConfig_Unreachable", probe.Detail),
        _ => UiText.Format("DbConfig_Unknown", probe.Detail),
    };

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        (_hasSavedPassword ? _hostBox : _passwordBox).Focus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_migrating)
        {
            // Đang ghi lược đồ: không bỏ dở giữa chừng
            e.Cancel = true;
            return;
        }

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

    private static void AddField(TableLayoutPanel layout, Label label, TextBox box, int row)
    {
        label.AutoSize = true;
        label.Anchor = AnchorStyles.Left;
        label.ForeColor = UiTheme.TextSecondary;
        layout.Controls.Add(label, 0, row);
        box.Dock = DockStyle.Fill;
        UiTheme.StyleInput(box);
        layout.Controls.Add(box, 1, row);
    }

    private static void AddSpanning(TableLayoutPanel layout, Label label, int row, Padding margin, Color color)
    {
        label.AutoSize = true;
        label.MaximumSize = new Size(440, 0);
        label.Margin = margin;
        label.ForeColor = color;
        layout.Controls.Add(label, 0, row);
        layout.SetColumnSpan(label, 2);
    }

    private void LoadSettings()
    {
        var saved = _setup.LoadSaved();
        var s = saved.Settings;
        _hostBox.Text = s?.Host ?? DefaultHost;
        _portBox.Text = (s?.Port ?? DefaultPort).ToString(CultureInfo.InvariantCulture);
        _databaseBox.Text = s?.Database ?? DefaultDatabase;
        _userBox.Text = s?.Username ?? DefaultUser;
        _hasSavedPassword = s?.HasPassword == true;
        _saved = s;
        _initialMessage = saved.Error;
    }

    private void ApplyLocalization()
    {
        Text = UiText.Get("DbConfig_Title");
        _introLabel.Text = UiText.Get("DbConfig_Intro") + _setup.ActiveSource switch
        {
            DatabaseConfigSource.CommandLine => Environment.NewLine + UiText.Get("DbConfig_SourceCommandLine"),
            DatabaseConfigSource.Disabled => Environment.NewLine + UiText.Get("DbConfig_SourceDisabled"),
            _ => string.Empty,
        };
        _hostLabel.Text = UiText.Get("DbConfig_Host");
        _portLabel.Text = UiText.Get("DbConfig_Port");
        _databaseLabel.Text = UiText.Get("DbConfig_Database");
        _userLabel.Text = UiText.Get("DbConfig_User");
        _passwordLabel.Text = UiText.Get("DbConfig_Password");
        _passwordHintLabel.Text = UiText.Get("DbConfig_KeepPassword");
        _passwordHintLabel.Visible = _hasSavedPassword;
        _fileLabel.Text = UiText.Format("DbConfig_File", _setup.ConfigPath);
        if (_initialMessage is not null)
        {
            ShowResult(UiText.Format("DbConfig_LoadError", _initialMessage), UiTheme.StatusAlarm);
        }

        _testButton.Text = UiText.Get("DbConfig_Test");
        _migrateButton.Text = UiText.Get("DbConfig_Migrate");
        _saveButton.Text = UiText.Get("Common_Save");
        _cancelButton.Text = UiText.Get("Common_Cancel");
    }

    private DatabaseSettingsInput? ReadInput()
    {
        if (!int.TryParse(_portBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            ShowResult(UiText.Get("DbConfig_InvalidPort"), UiTheme.StatusAlarm);
            _portBox.Focus();
            return null;
        }

        var input = new DatabaseSettingsInput(_hostBox.Text.Trim(), port, _databaseBox.Text.Trim(), _userBox.Text.Trim(),
            string.IsNullOrEmpty(_passwordBox.Text) ? null : _passwordBox.Text);
        if (_saved?.RequiresNewPassword(input) == true)
        {
            // Review S1.1: không đem mật khẩu đã lưu đi thử với máy chủ / tài khoản khác
            ShowResult(UiText.Get("DbConfig_PasswordRequired"), UiTheme.StatusAlarm);
            _passwordBox.Focus();
            return null;
        }

        return input;
    }

    private async void TestButton_Click(object? sender, EventArgs e)
    {
        if (_busy || ReadInput() is not { } input)
        {
            return;
        }

        await ProbeAsync(input);
    }

    private async Task ProbeAsync(DatabaseSettingsInput input)
    {
        SetBusy(true, "Login_Busy");
        DatabaseProbeResult? probe = null;
        try
        {
            probe = await _setup.TestAsync(input, _cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // Hộp đã đóng
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false, null);
            }
        }

        if (probe is null || IsDisposed)
        {
            return;
        }

        _probe = probe;
        _probedInput = input;
        var color = probe.Outcome switch
        {
            DatabaseProbeOutcome.Ready => UiTheme.StatusOk,
            DatabaseProbeOutcome.NeedsMigration => UiTheme.StatusTrouble,
            _ => UiTheme.StatusAlarm,
        };
        ShowResult(ProbeText(probe, input.Database), color);
        _migrateButton.Enabled = probe.Outcome == DatabaseProbeOutcome.NeedsMigration;
    }

    private async void MigrateButton_Click(object? sender, EventArgs e)
    {
        if (_busy || ReadInput() is not { } input)
        {
            return;
        }

        if (_probe?.Outcome != DatabaseProbeOutcome.NeedsMigration || _probedInput != input)
        {
            // Thông số đã đổi sau lần kiểm: kiểm lại rồi mới cho cập nhật
            await ProbeAsync(input);
            return;
        }

        var confirm = MessageBox.Show(this, UiText.Format("DbConfig_MigrateConfirm", input.Database, $"{input.Host}:{input.Port}", _probe.PendingMigrations),
            UiText.Get("DbConfig_Migrate"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        _migrating = true;
        SetBusy(true, "DbConfig_Migrating");
        DatabaseMigrationResult result;
        try
        {
            // Không huỷ giữa chừng khi đóng hộp (đóng hộp bị chặn trong lúc này)
            result = await _setup.MigrateAsync(input, CancellationToken.None);
        }
        finally
        {
            _migrating = false;
            if (!IsDisposed)
            {
                SetBusy(false, null);
            }
        }

        if (IsDisposed)
        {
            return;
        }

        if (!result.Succeeded)
        {
            _migrateButton.Enabled = false;
            ShowResult(UiText.Format("DbConfig_MigrateFailed", result.Error), UiTheme.StatusAlarm);
            return;
        }

        await ProbeAsync(input);
        if (!IsDisposed)
        {
            _resultLabel.Text = UiText.Format("DbConfig_MigrateDone", result.Applied) + Environment.NewLine + _resultLabel.Text;
        }
    }

    private void SaveButton_Click(object? sender, EventArgs e)
    {
        if (_busy || ReadInput() is not { } input)
        {
            return;
        }

        if ((_probe?.Outcome != DatabaseProbeOutcome.Ready || _probedInput != input)
            && MessageBox.Show(this, UiText.Get("DbConfig_SaveUntested"), UiText.Get("DbConfig_Title"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        if (_setup.Save(input) is { } error)
        {
            ShowResult(UiText.Format("DbConfig_SaveFailed", error), UiTheme.StatusAlarm);
            return;
        }

        _passwordBox.Clear();
        DialogResult = DialogResult.OK;
    }

    private void ShowResult(string text, Color color)
    {
        _resultLabel.ForeColor = color;
        _resultLabel.Text = text;
    }

    private void SetBusy(bool busy, string? messageKey)
    {
        _busy = busy;
        foreach (var control in new Control[] { _hostBox, _portBox, _databaseBox, _userBox, _passwordBox, _testButton, _saveButton })
        {
            control.Enabled = !busy;
        }

        _cancelButton.Enabled = !_migrating;
        if (busy)
        {
            _migrateButton.Enabled = false;
            ShowResult(UiText.Get(messageKey ?? "Login_Busy"), UiTheme.TextSecondary);
        }
    }
}
