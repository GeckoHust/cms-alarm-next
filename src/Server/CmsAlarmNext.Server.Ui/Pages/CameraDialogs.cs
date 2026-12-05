using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Nền hộp thoại của trang Camera (CAM-05): như <see cref="DeviceDialogBase"/>, lỗi theo mã của lõi camera.</summary>
internal abstract class CameraDialogBase : DeviceDialogBase
{
    protected CameraDialogBase(IUiErrorReporter errors, Size size)
        : base(errors, size, compact: true)
    {
    }

    /// <summary>Chạy thao tác ghi: thành công ⇒ đóng hộp; lỗi kiểm tra ⇒ hiện theo dòng, giữ hộp mở.</summary>
    protected Task RunAsync(Func<Task<CameraWriteResult>?> action, Func<int, string> describePosition, Action<CameraWriteResult>? rejected = null) =>
        RunAsync(action, r => r.Succeeded, r =>
        {
            ShowProblemLines(CameraFormat.ProblemLines(r, describePosition));
            rejected?.Invoke(r);
        });

    /// <summary>Ô mật khẩu che chữ.</summary>
    protected static TextBox PasswordBox()
    {
        var box = UiGrid.Input(200);
        box.UseSystemPasswordChar = true;
        box.MaxLength = CameraDraft.MaxPasswordLength;
        return box;
    }

    /// <summary>Nút nhỏ + chữ kết quả bên phải, trên một hàng.</summary>
    protected static FlowLayoutPanel ButtonWithResult(Button button, Label result)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 1, 0, 2), BackColor = UiTheme.CardBackground };
        UiTheme.StyleSecondary(button);
        button.Margin = new Padding(0, 0, 10, 0);
        result.AutoSize = true;
        result.Margin = new Padding(0, 6, 0, 0);
        result.UseMnemonic = false;
        row.Controls.AddRange([button, result]);
        return row;
    }
}

/// <summary>
/// Thêm / sửa máy chủ VMS Pro: tên, địa chỉ, cổng API, tài khoản, mật khẩu + Kiểm tra (đăng nhập và đếm camera). Mật khẩu để trống = giữ mật khẩu đã lưu; mật khẩu đã lưu
/// không bao giờ hiện lại.
/// </summary>
internal sealed class VmsServerDialog : CameraDialogBase
{
    private readonly VmsServer? _server;
    private readonly Func<VmsServerDraft, SecretChange, Task<CameraWriteResult>?> _save;
    private readonly Func<VmsServerDraft, SecretChange, CancellationToken, Task<VmsServerTestResult>?> _test;
    private readonly CancellationTokenSource _closing = new();
    private readonly FormGrid _form = new();
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly TextBox _hostBox = UiGrid.Input(200);
    private readonly IntBox _portBox = UiGrid.Number(1, 65535);
    private readonly TextBox _userBox = UiGrid.Input(200);
    private readonly TextBox _passwordBox = PasswordBox();
    private readonly Label _hintLabel = UiGrid.Label();
    private readonly Button _testButton = UiGrid.Button();
    private readonly Label _testLabel = new();

    public VmsServerDialog(
        VmsServer? server,
        Func<VmsServerDraft, SecretChange, Task<CameraWriteResult>?> save,
        Func<VmsServerDraft, SecretChange, CancellationToken, Task<VmsServerTestResult>?> test,
        IUiErrorReporter errors)
        : base(errors, new Size(560, 300))
    {
        _server = server;
        _save = save;
        _test = test;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        UiIcons.Set(_testButton, IconChar.PlugCircleCheck);
        _nameBox.MaxLength = VmsServerDraft.MaxNameLength;
        _hostBox.MaxLength = CameraDraft.MaxHostLength;
        _userBox.MaxLength = CameraDraft.MaxUsernameLength;
        _nameBox.Text = server?.Settings.Name ?? string.Empty;
        _hostBox.Text = server?.Settings.Host ?? string.Empty;
        _portBox.Value = server?.Settings.ApiPort ?? VmsServerDraft.DefaultApiPort;
        _userBox.Text = server?.Settings.Username ?? string.Empty;

        _form.Section("Vms_SecInfo");
        _form.Row();
        _form.Field("Vms_Name", _nameBox, span: 3, required: true);
        _form.Section("Dev_SecConnection");
        _form.Row();
        _form.Field("CamField_Host", _hostBox, required: true);
        _form.Field("Vms_ApiPort", _portBox, column: 2, required: true);
        _form.Row();
        _form.Field("CamField_Username", _userBox, required: true);
        _form.Field("CamField_Password", _passwordBox, column: 2, required: server?.HasPassword != true);
        _form.Row();
        _hintLabel.MaximumSize = new Size(430, 0);
        _form.Full(_hintLabel);
        _form.Row();
        _testLabel.MaximumSize = new Size(300, 0);
        _form.Full(ButtonWithResult(_testButton, _testLabel));
        Body.Controls.Add(_form.Panel);

        AcceptButton = OkButton;
        OkButton.Click += async (_, _) => await SaveAsync();
        _testButton.Click += async (_, _) => await TestAsync();
        Localize();
    }

    /// <summary>Máy chủ vừa lưu.</summary>
    public Guid? SavedId { get; private set; }

    internal string TestText => _testLabel.Text;

    public override void Localize()
    {
        Text = _server is null ? UiText.Get("Vms_Add") : UiText.Format("Vms_EditTitle", _server.Settings.Name);
        _form.Localize();
        _hintLabel.Text = UiText.Get(_server?.HasPassword == true ? "Vms_PasswordKeepHint" : "Vms_AccountHint");
        _testButton.Text = UiText.Get("Dev_TestConnection");
        LocalizeButtons("Common_Save");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _nameBox;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closing.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closing.Dispose();
        }

        base.Dispose(disposing);
    }

    internal void Fill(string name, string host, string user, string password)
    {
        _nameBox.Text = name;
        _hostBox.Text = host;
        _userBox.Text = user;
        _passwordBox.Text = password;
    }

    internal async Task SaveAsync() =>
        await RunAsync(() => TrackSaved(_save(Read(), ReadSecret())), _ => string.Empty, _ => FitHeightToContent());

    internal async Task TestAsync()
    {
        _testButton.Enabled = false;
        ShowTest(UiText.Get("Vms_Testing"), UiTheme.TextSecondary);
        try
        {
            var task = _test(Read(), ReadSecret(), _closing.Token);
            if (task is null)
            {
                ShowTest(string.Empty, UiTheme.TextSecondary);   // huỷ đăng nhập
                return;
            }

            var result = await task;
            ShowTest(CameraFormat.ServerTest(result), CameraFormat.ServerTestColor(result));
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Đóng hộp khi đang kiểm tra
        }
        catch (Exception ex)
        {
            Errors.Report("Kiểm tra máy chủ VMS Pro", ex);
            ShowTest(UiText.Get("DevTest_Unknown") + " — " + ex.Message, UiTheme.StatusTrouble);
        }
        finally
        {
            if (!IsDisposed)
            {
                _testButton.Enabled = true;
            }
        }
    }

    private VmsServerDraft Read() => new(_nameBox.Text, _hostBox.Text, (int)_portBox.Value, _userBox.Text);

    private SecretChange ReadSecret() => _passwordBox.Text.Length > 0 ? SecretChange.Set(_passwordBox.Text) : SecretChange.Keep;

    private void ShowTest(string text, Color color)
    {
        if (IsDisposed)
        {
            return;
        }

        _testLabel.ForeColor = color;
        _testLabel.Text = text;
        if (IsHandleCreated)
        {
            FitHeightToContent();
        }
    }

    private Task<CameraWriteResult>? TrackSaved(Task<CameraWriteResult>? save) => save is null ? null : TrackSavedAsync(save);

    private async Task<CameraWriteResult> TrackSavedAsync(Task<CameraWriteResult> save)
    {
        var result = await save;
        if (result.Succeeded && result.Ids.Count > 0)
        {
            SavedId = result.Ids[0];
        }

        return result;
    }
}

/// <summary>
/// Sửa hàng loạt camera: tích trường cần đổi (site, bật / tắt, tài khoản + mật khẩu). Tài khoản chỉ áp cho camera trực tiếp — vùng chọn có camera VMS Pro thì lõi từ chối
/// cả lô, hộp báo trước.
/// </summary>
internal sealed class CameraBulkEditDialog : CameraDialogBase
{
    private readonly int _count;
    private readonly int _vmsCount;
    private readonly Func<CameraPatch, Task<CameraWriteResult>?> _submit;
    private readonly Func<int, string> _describe;
    private readonly IReadOnlyList<DeviceSite> _sites;
    private readonly FormGrid _form = new();
    private readonly CheckBox _siteCheck = UiGrid.Check();
    private readonly CheckBox _enabledCheck = UiGrid.Check();
    private readonly CheckBox _accountCheck = UiGrid.Check();
    private readonly ComboBox _siteBox = UiGrid.Combo(200);
    private readonly ComboBox _enabledBox = UiGrid.Combo(200);
    private readonly TextBox _userBox = UiGrid.Input(200);
    private readonly TextBox _passwordBox = PasswordBox();
    private readonly Label _accountHint = UiGrid.Label();
    private readonly Label _headerLabel = HeaderLabel();

    /// <param name="vmsCount">Số camera VMS Pro trong vùng chọn.</param>
    public CameraBulkEditDialog(
        int count, int vmsCount, IReadOnlyList<DeviceSite> sites, Func<int, string> describe,
        Func<CameraPatch, Task<CameraWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(560, 340))
    {
        _count = count;
        _vmsCount = vmsCount;
        _submit = submit;
        _describe = describe;
        _sites = sites;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.Check);
        _userBox.MaxLength = CameraDraft.MaxUsernameLength;
        SitePicker.Fill(_siteBox, sites, null);

        _form.Section("Dev_SecLocation");
        _form.Row();
        _form.CheckField("Field_Site", _siteCheck, _siteBox, span: 3);
        _form.Section("Dev_SecOther");
        _form.Row();
        _form.CheckField("Field_Enabled", _enabledCheck, _enabledBox, span: 3);
        _form.Section("Cam_SecAccount");
        _form.Row();
        _form.CheckField("CamField_Username", _accountCheck, _userBox, span: 3);
        _form.Row();
        _form.Field("CamField_Password", _passwordBox, span: 3);
        _passwordBox.Enabled = false;
        _accountCheck.CheckedChanged += (_, _) => _passwordBox.Enabled = _accountCheck.Checked;
        _form.Row();
        _accountHint.MaximumSize = new Size(430, 0);
        _accountHint.ForeColor = vmsCount > 0 ? UiTheme.StatusTrouble : UiTheme.TextSecondary;
        _form.Full(_accountHint);

        Body.Controls.AddRange([_form.Panel, _headerLabel]);
        OkButton.Click += async (_, _) => await ApplyAsync();
        Localize();
    }

    public override void Localize()
    {
        Text = UiText.Get("BulkEdit_Title");
        _headerLabel.Text = UiText.Format("Cam_BulkHeader", _count);
        _form.Localize();
        SitePicker.Fill(_siteBox, _sites, SitePicker.Selected(_siteBox));
        UiGrid.SetItems(_enabledBox, [UiText.Get("Dev_Enable"), UiText.Get("Dev_Disable")]);
        _accountHint.Text = _vmsCount > 0 ? UiText.Format("Cam_BulkAccountVms", _vmsCount) : UiText.Get("Cam_BulkAccountHint");
        LocalizeButtons("Common_Apply");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }

    internal void Choose(Guid? site, bool? enabled, (string User, string Password)? account)
    {
        _siteCheck.Checked = site is not null;
        SitePicker.Select(_siteBox, site);
        _enabledCheck.Checked = enabled is not null;
        _enabledBox.SelectedIndex = enabled == false ? 1 : 0;
        _accountCheck.Checked = account is not null;
        _userBox.Text = account?.User ?? string.Empty;
        _passwordBox.Text = account?.Password ?? string.Empty;
    }

    internal async Task ApplyAsync()
    {
        var patch = new CameraPatch(
            _siteCheck.Checked ? new CameraSiteChange(SitePicker.Selected(_siteBox)) : null,
            _enabledCheck.Checked ? _enabledBox.SelectedIndex == 0 : null,
            _accountCheck.Checked ? new CameraAccountChange(_userBox.Text, SecretChange.Set(_passwordBox.Text)) : null);
        if (patch == new CameraPatch())
        {
            ProblemLabel.Text = UiText.Get("BulkEdit_NothingSelected");
            return;
        }

        await RunAsync(() => _submit(patch), _describe, _ => FitHeightToContent());
    }
}

/// <summary>Xác nhận xoá camera (xoá mềm) + lựa chọn "Tắt thay vì xoá". Không đặt AcceptButton: Enter không được xoá.</summary>
internal sealed class DeleteCamerasDialog : CameraDialogBase
{
    private const int MaxNames = 5;
    private readonly IReadOnlyList<string> _names;
    private readonly int? _rules;
    private readonly int? _mapItems;
    private readonly Label _questionLabel = HeaderLabel();
    private readonly Label _namesLabel = HeaderLabel();
    private readonly Label _noteLabel = HeaderLabel();
    private readonly Button _disableButton = UiGrid.Button();

    /// <param name="rules">Số luật cảnh báo đang dùng các camera này; null = chưa biết (danh mục luật chưa nạp), không phải 0. Luật giữ nguyên nên không chặn xoá.</param>
    /// <param name="mapItems">Số biểu tượng trên bản đồ của các camera này (MAP-06); null = chưa biết. Biểu tượng giữ nguyên ("cần xem lại") nên không chặn xoá.</param>
    public DeleteCamerasDialog(IReadOnlyList<string> names, int? rules, int? mapItems, IUiErrorReporter errors)
        : base(errors, new Size(520, 240))
    {
        _names = names;
        _rules = rules;
        _mapItems = mapItems;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.TrashCan);
        _questionLabel.Font = UiTheme.TitleFont;
        _namesLabel.ForeColor = UiTheme.TextSecondary;
        _noteLabel.ForeColor = UiTheme.TextSecondary;
        foreach (var label in new[] { _questionLabel, _namesLabel, _noteLabel })
        {
            label.MaximumSize = new Size(500, 0);
        }

        // Dock.Top: thêm sau nằm trên
        Body.Controls.AddRange([_noteLabel, _namesLabel, _questionLabel]);
        OkStyle = b => UiTheme.StyleDanger(b, filled: true);
        ApplyOkStyle();
        UiTheme.StyleSecondary(_disableButton);
        UiIcons.Set(_disableButton, IconChar.Ban);
        _disableButton.Margin = new Padding(6, 0, 0, 0);
        ButtonBar.Controls.Add(_disableButton);
        ButtonBar.Controls.SetChildIndex(_disableButton, 1);
        OkButton.DialogResult = DialogResult.OK;
        _disableButton.Click += (_, _) =>
        {
            DisableInstead = true;
            DialogResult = DialogResult.OK;
        };
        Localize();
    }

    public bool DisableInstead { get; private set; }

    internal string NoteText => _noteLabel.Text;

    public override void Localize()
    {
        Text = UiText.Get("Op_CameraDelete");
        _questionLabel.Text = UiText.Format("Cam_DeleteQuestion", _names.Count);
        _namesLabel.Text = string.Join(", ", _names.Take(MaxNames))
            + (_names.Count > MaxNames ? " " + UiText.Format("Cam_AndMore", _names.Count - MaxNames) : string.Empty);
        _noteLabel.Text = UiText.Get("Cam_DeleteNote") + (_rules == 0
            ? string.Empty
            : Environment.NewLine + (_rules is { } rules ? UiText.Format("Cam_DeleteRules", rules) : UiText.Get("Cam_DeleteRulesUnknown")))
            + (_mapItems == 0
                ? string.Empty
                : Environment.NewLine + (_mapItems is { } items ? UiText.Format("Cam_DeleteMap", items) : UiText.Get("Cam_DeleteMapUnknown")));
        OkButton.Text = UiText.Format("Cam_DeleteConfirm", _names.Count);
        _disableButton.Text = UiText.Get("Delete_DisableInstead");
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }
}
