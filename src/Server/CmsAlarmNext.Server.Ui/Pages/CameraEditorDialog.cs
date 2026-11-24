using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Việc hộp Thêm / Sửa camera cần trang làm hộ (trang lo đăng nhập + gọi <see cref="ICameraCatalog"/>). Trả null = huỷ đăng nhập.</summary>
internal sealed record CameraEditorActions(
    Func<Guid?, long, CameraDraft, SecretChange, Task<CameraWriteResult>?> Save,
    Func<Guid?, CameraDraft, SecretChange, CancellationToken, Task<CameraTestResult>?> Test,
    Func<IReadOnlyList<VmsServer>> LoadServers,
    Func<Guid, bool, CancellationToken, Task<VmsChannelList>?> LoadChannels,
    Func<IWin32Window, Guid?> AddServer);

/// <summary>
/// Thêm / sửa camera (CAM-05): ô <b>Loại camera</b> quyết định các ô còn lại — VMS Pro: máy chủ đã lưu + kênh; theo hãng: địa chỉ, cổng, kênh, tài khoản; RTSP tự nhập: link
/// chính / phụ, tài khoản. Link dán có <c>user:pass@</c> thì tách vào ô tài khoản. Mật khẩu để trống = giữ mật khẩu đã lưu. Không chứa luật: lõi kiểm khi lưu.
/// </summary>
internal sealed class CameraEditorDialog : CameraDialogBase
{
    private readonly CameraEditorActions _actions;
    private readonly IReadOnlyList<DeviceSite> _sites;
    private readonly Camera? _editing;
    private readonly CancellationTokenSource _closing = new();
    private readonly FormGrid _form = new();
    private readonly Dictionary<CameraField, (Label Caption, Control Input)> _fields = [];
    private readonly List<(Control Control, Func<CameraType, bool> ShownFor)> _groups = [];
    private readonly ComboBox _typeBox = UiGrid.Combo(200);
    private readonly CheckBox _enabledBox = UiGrid.Check();
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly ComboBox _serverBox = UiGrid.Combo(200);
    private readonly Button _addServerButton = UiGrid.Button();
    private readonly VmsChannelPicker _channels;
    private readonly TextBox _hostBox = UiGrid.Input(200);
    private readonly IntBox _portBox = UiGrid.Number(1, 65535);
    private readonly IntBox _channelBox = UiGrid.Number(1, CameraDraft.MaxChannel);
    private readonly TextBox _mainUrlBox = UiGrid.Input(200);
    private readonly TextBox _subUrlBox = UiGrid.Input(200);
    private readonly TextBox _userBox = UiGrid.Input(200);
    private readonly TextBox _passwordBox = PasswordBox();
    private readonly CheckBox _clearPasswordBox = UiGrid.Check();
    private readonly Label _hintLabel = UiGrid.Label();
    private readonly Button _testButton = UiGrid.Button();
    private readonly Label _testLabel = new();
    private readonly ComboBox _siteBox = UiGrid.Combo(200);
    private readonly TextBox _noteBox = UiGrid.Input(200);
    private (CameraDraft Draft, bool Secret)? _original;
    private string _autoName = string.Empty;
    private CameraType _type;
    private bool _filling;
    private bool _testing;
    private int _channelRequest;

    /// <param name="editing">Camera đang sửa; null = thêm mới.</param>
    /// <param name="defaultSite">Site cho camera mới (site đang lọc trên trang).</param>
    public CameraEditorDialog(
        Camera? editing, Guid? defaultSite, IReadOnlyList<DeviceSite> sites, CameraEditorActions actions, IUiErrorReporter errors, CameraType defaultType = CameraType.VmsPro)
        : base(errors, new Size(660, 620))
    {
        _editing = editing;
        _sites = sites;
        _actions = actions;
        _channels = new VmsChannelPicker(editing?.Id);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        UiIcons.Set(_testButton, IconChar.PlugCircleCheck);
        UiIcons.Set(_addServerButton, IconChar.Plus);
        _nameBox.MaxLength = CameraDraft.MaxNameLength;
        _hostBox.MaxLength = CameraDraft.MaxHostLength;
        _userBox.MaxLength = CameraDraft.MaxUsernameLength;
        _noteBox.MaxLength = CameraDraft.MaxNoteLength;
        _noteBox.Multiline = true;
        _noteBox.AcceptsReturn = true;
        _noteBox.Height = 44;
        _noteBox.MinimumSize = new Size(0, 44);
        _portBox.Value = RtspUrls.DefaultPort;

        BuildForm();
        Body.Controls.Add(_form.Panel);
        AcceptButton = OkButton;

        // Enter trong ô tìm kênh chỉ để tìm, không lưu cả hộp
        _channels.SearchBox.Enter += (_, _) => AcceptButton = null;
        _channels.SearchBox.Leave += (_, _) => AcceptButton = OkButton;
        _typeBox.SelectedIndexChanged += (_, _) => OnTypeChanged();
        _serverBox.SelectedIndexChanged += async (_, _) =>
        {
            if (!_filling)
            {
                _channels.SetSelected(null);
                await LoadChannelsAsync(refresh: false);
            }
        };
        _addServerButton.Click += async (_, _) => await AddServerAsync();
        _channels.RefreshRequested += async (_, _) => await LoadChannelsAsync(refresh: true);
        _channels.Picked += (_, _) => TakeChannelName();
        _mainUrlBox.Leave += (_, _) => SplitAccount(_mainUrlBox);
        _subUrlBox.Leave += (_, _) => SplitAccount(_subUrlBox);
        _clearPasswordBox.CheckedChanged += (_, _) => _passwordBox.Enabled = !_clearPasswordBox.Checked;
        foreach (var box in new[] { _hostBox, _mainUrlBox, _subUrlBox, _userBox, _passwordBox })
        {
            box.TextChanged += (_, _) => ClearTest();
        }

        _portBox.ValueChanged += (_, _) => ClearTest();
        _channelBox.ValueChanged += (_, _) => ClearTest();
        _testButton.Click += async (_, _) => await TestAsync();
        OkButton.Click += async (_, _) => await SaveAsync();

        Fill(editing?.Settings ?? new CameraDraft(
            string.Empty, defaultType, defaultType == CameraType.VmsPro
                ? new VmsProConnection(Guid.Empty, Guid.Empty)
                : defaultType == CameraType.CustomRtsp ? new CustomRtspConnection(string.Empty, null) : new VendorConnection(string.Empty, RtspUrls.DefaultPort, 1),
            string.Empty, defaultSite, true, string.Empty));
        Localize();
        _original = (Read(), HasSecretChange);
    }

    /// <summary>Camera vừa lưu (để trang chọn lại dòng).</summary>
    public IReadOnlyList<Guid> SavedIds { get; private set; } = [];

    internal CameraType SelectedType => _type;

    internal VmsChannelPicker Channels => _channels;

    internal string TestText => _testLabel.Text;

    internal string ProblemText => ProblemLabel.Text;

    internal bool IsDirty => _original is { } original && (Read() != original.Draft || HasSecretChange != original.Secret);

    public override void Localize()
    {
        Text = _editing is null ? UiText.Get("Cam_Add") : UiText.Format("Cam_EditTitle", _editing.Settings.Name);
        _form.Localize();
        _filling = true;
        try
        {
            UiGrid.SetItems(_typeBox, Enum.GetValues<CameraType>().Select(CameraFormat.Type));
            _typeBox.SelectedIndex = (int)_type;
            SitePicker.Fill(_siteBox, _sites, SitePicker.Selected(_siteBox));
        }
        finally
        {
            _filling = false;
        }

        _enabledBox.Text = UiText.Get("Cam_EnabledHint");
        _clearPasswordBox.Text = UiText.Get("Cam_ClearPassword");
        _testButton.Text = UiText.Get("Dev_TestConnection");
        _channels.Localize();
        LocalizeButtons("Common_Save");
        UpdateHint();
    }

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _nameBox;
        if (_type == CameraType.VmsPro)
        {
            await LoadChannelsAsync(refresh: false);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult != DialogResult.OK && e.CloseReason is CloseReason.None or CloseReason.UserClosing && IsDirty
            && MessageBox.Show(this, UiText.Get("Cam_DiscardChanges"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            e.Cancel = true;
        }

        base.OnFormClosing(e);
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

    /// <summary>Đổi loại (test; người dùng đổi qua ô chọn).</summary>
    internal void SelectType(CameraType type) => _typeBox.SelectedIndex = (int)type;

    internal void SetText(CameraField field, string text)
    {
        switch (field)
        {
            case CameraField.Name: _nameBox.Text = text; break;
            case CameraField.Host: _hostBox.Text = text; break;
            case CameraField.MainUrl: _mainUrlBox.Text = text; break;
            case CameraField.SubUrl: _subUrlBox.Text = text; break;
            case CameraField.Username: _userBox.Text = text; break;
            case CameraField.Password: _passwordBox.Text = text; break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }
    }

    internal bool IsShown(CameraField field) => _groups.Where(g => g.Control == _fields[field].Input).All(g => g.ShownFor(_type));

    internal CameraDraft Read()
    {
        CameraConnection connection = _type switch
        {
            CameraType.VmsPro => new VmsProConnection(VmsServerItem.Selected(_serverBox) ?? Guid.Empty, _channels.SelectedId ?? Guid.Empty),
            CameraType.CustomRtsp => new CustomRtspConnection(_mainUrlBox.Text, string.IsNullOrWhiteSpace(_subUrlBox.Text) ? null : _subUrlBox.Text),
            _ => new VendorConnection(_hostBox.Text, (int)_portBox.Value, _type == CameraType.Uniview ? 1 : (int)_channelBox.Value),
        };
        return new CameraDraft(
            _nameBox.Text, _type, connection, CameraRules.IsDirect(_type) ? _userBox.Text : string.Empty,
            SitePicker.Selected(_siteBox), _enabledBox.Checked, _noteBox.Text);
    }

    internal SecretChange ReadSecret() =>
        !CameraRules.IsDirect(_type) ? SecretChange.Keep
        : _clearPasswordBox.Checked ? SecretChange.Clear
        : _passwordBox.Text.Length > 0 ? SecretChange.Set(_passwordBox.Text)
        : SecretChange.Keep;

    internal async Task SaveAsync()
    {
        SplitAccount(_mainUrlBox);
        SplitAccount(_subUrlBox);
        MarkProblems([]);
        await RunAsync(
            () => TrackSaved(_actions.Save(_editing?.Id, _editing?.Revision ?? 0, Read(), ReadSecret())),
            _ => string.Empty,
            result => MarkProblems(result.Problems.Select(p => p.Problem)));
        if (!IsDisposed && IsHandleCreated)
        {
            FitHeightToContent();
        }
    }

    internal async Task TestAsync()
    {
        SplitAccount(_mainUrlBox);
        SplitAccount(_subUrlBox);
        _testing = true;
        _testButton.Enabled = false;
        ShowTest(UiText.Get("Cam_Testing"), UiTheme.TextSecondary);
        try
        {
            var task = _actions.Test(_editing?.Id, Read(), ReadSecret(), _closing.Token);
            if (task is null)
            {
                ShowTest(string.Empty, UiTheme.TextSecondary);   // huỷ đăng nhập
                return;
            }

            var result = await task;
            ShowTest(CameraFormat.Test(result), CameraFormat.TestColor(result));
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Đóng hộp khi đang kiểm tra
        }
        catch (Exception ex)
        {
            // Lỗi giữa chừng = chưa rõ, không phải "thất bại"
            Errors.Report("Kiểm tra kết nối camera", ex);
            ShowTest(UiText.Get("DevTest_Unknown") + " — " + ex.Message, UiTheme.StatusTrouble);
        }
        finally
        {
            _testing = false;
            if (!IsDisposed)
            {
                _testButton.Enabled = true;
            }
        }
    }

    internal async Task LoadChannelsAsync(bool refresh)
    {
        var request = ++_channelRequest;
        if (VmsServerItem.Selected(_serverBox) is not { } server)
        {
            _channels.ShowNoServer();
            return;
        }

        _channels.ShowLoading();
        try
        {
            var task = _actions.LoadChannels(server, refresh, _closing.Token);
            var list = task is null ? null : await task;
            if (request != _channelRequest || IsDisposed)
            {
                return;   // đã chọn máy chủ khác / đóng hộp
            }

            if (list is null)
            {
                _channels.ShowNoServer();   // huỷ đăng nhập
            }
            else if (list.Succeeded)
            {
                _channels.ShowChoices(list.Choices);
            }
            else
            {
                _channels.ShowProblem(() => CameraFormat.ChannelListProblem(list));
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Đóng hộp khi đang lấy danh sách
        }
        catch (Exception ex)
        {
            Errors.Report("Lấy danh sách kênh VMS Pro", ex);
            if (request == _channelRequest && !IsDisposed)
            {
                _channels.ShowProblem(() => ex.Message);
            }
        }
    }

    private bool HasSecretChange => _passwordBox.Text.Length > 0 || _clearPasswordBox.Checked;

    private void BuildForm()
    {
        _form.Section("Dev_SecInfo");
        _form.Row();
        Field(CameraField.Type, "CamField_Type", _typeBox, required: true);
        _form.Full(_enabledBox, column: 2, span: 2);
        _enabledBox.Margin = new Padding(14, 5, 0, 0);
        _form.Row();
        Field(CameraField.Name, "CamField_Name", _nameBox, span: 3, required: true);
        _form.Section("Dev_SecConnection");

        // VMS Pro
        _form.Row();
        var server = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty, BackColor = UiTheme.CardBackground };
        server.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        server.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _serverBox.Dock = DockStyle.Fill;
        _serverBox.Margin = new Padding(0, 2, 6, 0);
        UiTheme.StyleSecondary(_addServerButton);
        _addServerButton.AutoSize = false;
        _addServerButton.Size = new Size(34, 27);
        _addServerButton.Margin = Padding.Empty;
        server.Controls.Add(_serverBox, 0, 0);
        server.Controls.Add(_addServerButton, 1, 0);
        Field(CameraField.VmsServer, "CamField_VmsServer", server, span: 3, required: true, shownFor: t => t == CameraType.VmsPro);
        _form.Row();
        var channelCaption = Field(CameraField.VmsChannel, "CamField_VmsChannel", _channels, span: 3, required: true, shownFor: t => t == CameraType.VmsPro);
        channelCaption.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        channelCaption.Margin = new Padding(0, 10, 8, 0);

        // Theo hãng
        _form.Row();
        Field(CameraField.Host, "CamField_Host", _hostBox, required: true, shownFor: CameraRules.IsVendor);
        Field(CameraField.Port, "CamField_Port", _portBox, column: 2, required: true, shownFor: CameraRules.IsVendor);
        _form.Row();
        Field(CameraField.Channel, "CamField_Channel", _channelBox, required: true, shownFor: t => CameraRules.IsVendor(t) && t != CameraType.Uniview);

        // RTSP tự nhập
        _form.Row();
        Field(CameraField.MainUrl, "CamField_MainUrl", _mainUrlBox, span: 3, required: true, shownFor: t => t == CameraType.CustomRtsp);
        _form.Row();
        Field(CameraField.SubUrl, "CamField_SubUrl", _subUrlBox, span: 3, shownFor: t => t == CameraType.CustomRtsp);

        // Tài khoản camera trực tiếp
        _form.Row();
        Field(CameraField.Username, "CamField_Username", _userBox, shownFor: CameraRules.IsDirect);
        Field(CameraField.Password, "CamField_Password", _passwordBox, column: 2, shownFor: CameraRules.IsDirect);
        _form.Row();
        _hintLabel.MaximumSize = new Size(520, 0);
        _form.Full(_hintLabel);
        _form.Row();
        _form.Full(_clearPasswordBox);
        _groups.Add((_clearPasswordBox, t => CameraRules.IsDirect(t) && _editing?.HasPassword == true));

        _form.Row();
        _testLabel.MaximumSize = new Size(380, 0);
        _form.Full(ButtonWithResult(_testButton, _testLabel));

        _form.Section("Dev_SecOther");
        _form.Row();
        Field(CameraField.Site, "CamField_Site", _siteBox);
        _form.Row();
        var noteCaption = Field(CameraField.Note, "CamField_Note", _noteBox, span: 3);
        noteCaption.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        noteCaption.Margin = new Padding(0, 6, 8, 0);
    }

    private Label Field(CameraField field, string key, Control input, int column = 0, int span = 1, bool required = false, Func<CameraType, bool>? shownFor = null)
    {
        var caption = _form.Field(key, input, column, span, required);
        _fields[field] = (caption, input);
        if (shownFor is not null)
        {
            _groups.Add((caption, shownFor));
            _groups.Add((input, shownFor));
        }

        return caption;
    }

    private void Fill(CameraDraft draft)
    {
        _filling = true;
        try
        {
            _type = draft.Type;
            _nameBox.Text = draft.Name;
            _userBox.Text = draft.Username;
            _enabledBox.Checked = draft.Enabled;
            _noteBox.Text = draft.Note;
            SitePicker.Fill(_siteBox, _sites, draft.SiteId);
            var vms = draft.Connection as VmsProConnection;
            VmsServerItem.Fill(_serverBox, _actions.LoadServers(), vms?.ServerId);
            _channels.SetSelected(vms is null || vms.ChannelId == Guid.Empty ? null : vms.ChannelId);
            switch (draft.Connection)
            {
                case VendorConnection vendor:
                    _hostBox.Text = vendor.Host;
                    _portBox.Value = vendor.RtspPort;
                    _channelBox.Value = vendor.Channel;
                    break;
                case CustomRtspConnection custom:
                    _mainUrlBox.Text = custom.MainUrl;
                    _subUrlBox.Text = custom.SubUrl ?? string.Empty;
                    break;
            }
        }
        finally
        {
            _filling = false;
        }

        ApplyType();
    }

    /// <summary>Đổi loại khi sửa camera đã có ⇒ hỏi: kết nối đang lưu sẽ bị thay bằng kết nối theo loại mới.</summary>
    private void OnTypeChanged()
    {
        if (_filling || _typeBox.SelectedIndex < 0)
        {
            return;
        }

        var type = (CameraType)_typeBox.SelectedIndex;
        if (type == _type)
        {
            return;
        }

        if (_editing is not null && _type == _editing.Settings.Type && Visible
            && MessageBox.Show(this, UiText.Format("Cam_ChangeType", CameraFormat.Type(_type), CameraFormat.Type(type)), Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            _filling = true;
            _typeBox.SelectedIndex = (int)_type;
            _filling = false;
            return;
        }

        _type = type;
        ApplyType();
        if (type == CameraType.VmsPro && IsHandleCreated)
        {
            _ = LoadChannelsAsync(refresh: false);
        }
    }

    private void ApplyType()
    {
        _form.Panel.SuspendLayout();
        foreach (var (control, shownFor) in _groups)
        {
            control.Visible = shownFor(_type);
        }

        _form.Panel.ResumeLayout(true);
        MarkProblems([]);
        ProblemLabel.Text = string.Empty;
        ClearTest();
        UpdateHint();
        if (IsHandleCreated)
        {
            FitHeightToContent();
            CenterOnOwner();
        }
    }

    /// <summary>Hộp cao lên khi sang VMS Pro: kéo lại vào trong màn hình.</summary>
    private void CenterOnOwner()
    {
        var area = Screen.FromControl(this).WorkingArea;
        Location = new Point(
            Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)),
            Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }

    private void UpdateHint() => _hintLabel.Text = UiText.Get(
        _type == CameraType.VmsPro ? "Cam_VmsHint"
        : _editing?.HasPassword == true ? "Cam_PasswordKeepHint"
        : "Cam_DirectHint");

    /// <summary>Tên tự điền theo kênh, trừ khi người dùng đã tự gõ tên.</summary>
    private void TakeChannelName()
    {
        ClearTest();
        if (_channels.SelectedChoice is not { } choice || (_nameBox.Text.Length > 0 && _nameBox.Text != _autoName))
        {
            return;
        }

        _autoName = choice.Name.Length > CameraDraft.MaxNameLength ? choice.Name[..CameraDraft.MaxNameLength] : choice.Name;
        _nameBox.Text = _autoName;
    }

    /// <summary>
    /// Link dán có <c>user:pass@</c> ⇒ tách vào ô tài khoản / mật khẩu. Link phụ có tài khoản khác ô tài khoản thì để nguyên — lõi báo lỗi, không tự chọn bên nào.
    /// </summary>
    private void SplitAccount(TextBox box)
    {
        if (_type != CameraType.CustomRtsp || !RtspUrls.TryParse(box.Text, out var parsed, out _) || parsed!.Username is null)
        {
            return;
        }

        var password = parsed.Password ?? string.Empty;
        if (box == _subUrlBox && _userBox.Text.Length > 0
            && (_userBox.Text.Trim() != parsed.Username || (password.Length > 0 && _passwordBox.Text.Length > 0 && _passwordBox.Text != password)))
        {
            return;
        }

        _userBox.Text = parsed.Username;
        if (password.Length > 0)
        {
            _clearPasswordBox.Checked = false;
            _passwordBox.Text = password;
        }

        box.Text = parsed.Url;
    }

    private async Task AddServerAsync()
    {
        if (_actions.AddServer(this) is not { } added)
        {
            return;
        }

        _filling = true;
        VmsServerItem.Fill(_serverBox, _actions.LoadServers(), added);
        _filling = false;
        _channels.SetSelected(null);
        await LoadChannelsAsync(refresh: false);
    }

    private void MarkProblems(IEnumerable<CameraProblem> problems)
    {
        var fields = problems.Where(p => p.Field is not null).Select(p => p.Field!.Value).ToList();
        foreach (var (field, (caption, _)) in _fields)
        {
            caption.ForeColor = fields.Contains(field) ? UiTheme.StatusAlarm : UiTheme.TextSecondary;
        }

        if (fields.Count > 0 && _fields.TryGetValue(fields[0], out var first))
        {
            (first.Input == _channels ? _channels.SearchBox : first.Input).Focus();
        }
    }

    private void ClearTest()
    {
        if (!_testing && _testLabel.Text.Length > 0)
        {
            ShowTest(string.Empty, UiTheme.TextSecondary);
        }
    }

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
        if (result.Succeeded)
        {
            SavedIds = result.Ids;
        }

        return result;
    }
}
