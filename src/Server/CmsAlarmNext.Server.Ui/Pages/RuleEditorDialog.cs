using System.ComponentModel;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Nền hộp thoại ghi luật: lỗi lúc ghi là "chưa xác định đã lưu hay chưa" (không phải "thất bại"), và không đóng được khi đang ghi — đóng lúc đó thì người dùng không biết kết quả.
/// </summary>
internal abstract class RuleDialogBase : DeviceDialogBase
{
    private bool _saving;

    protected RuleDialogBase(IUiErrorReporter errors, Size size)
        : base(errors, size, compact: true)
    {
    }

    /// <summary>Luật vừa lưu.</summary>
    public IReadOnlyList<Guid> SavedIds { get; private set; } = [];

    internal string ProblemText => ProblemLabel.Text;

    protected override string DescribeFailure(Exception ex) => UiText.Format("Rule_SaveUnknown", ex.Message);

    protected Task RunRuleAsync(Func<Task<CatalogWriteResult<RuleProblem>>?> action, Action<CatalogWriteResult<RuleProblem>> showProblems) =>
        RunAsync(() => action() is { } task ? TrackAsync(task) : null, r => r.Succeeded, showProblems);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_saving && e.CloseReason is CloseReason.None or CloseReason.UserClosing)
        {
            e.Cancel = true;
        }

        base.OnFormClosing(e);
    }

    private async Task<CatalogWriteResult<RuleProblem>> TrackAsync(Task<CatalogWriteResult<RuleProblem>> save)
    {
        _saving = true;
        try
        {
            var result = await save;
            if (result.Succeeded)
            {
                SavedIds = result.Ids;
            }

            return result;
        }
        finally
        {
            _saving = false;
        }
    }
}

/// <summary>
/// Thêm / sửa luật cảnh báo (LCB-05), ba tab: Chung, Hành động, Người nhận. Danh sách đầu vào khác rỗng ⇒ tạo mỗi đầu vào một luật cùng nội dung, tên tự đặt. Không chứa luật nghiệp
/// vụ: lõi kiểm khi lưu; ô nhập sai được chuyển nguyên thành giá trị sai để lõi từ chối, không bao giờ âm thầm thành giá trị mặc định. Đợt này chỉ lưu cấu hình.
/// </summary>
internal sealed class RuleEditorDialog : RuleDialogBase
{
    private readonly UiServices _services;
    private readonly IRuleCatalog _catalog;
    private readonly IReadOnlyList<InputRef> _inputs;
    private readonly Func<Guid?, long, AlarmRuleDraft, Task<CatalogWriteResult<RuleProblem>>?> _save;
    private readonly FormGrid _general = new();
    private readonly FormGrid _actions = new();
    private readonly TabHeader[] _tabs = [Tab(), Tab(), Tab()];
    private readonly Panel[] _pages = [Page(), Page(), Page()];
    private readonly bool[] _tabHasError = new bool[3];
    private readonly Dictionary<RuleField, Control> _captions = [];
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly TextBox _inputList = UiGrid.Input(200);
    private readonly ComboBox _priorityBox = UiGrid.Combo(200);
    private readonly CheckBox _enabledBox = UiGrid.Check();
    private readonly InputPicker _picker = new();
    private readonly Label _inputHint = UiGrid.Label();
    private readonly RadioButton _whenArmedBox = new() { AutoSize = true, Checked = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 4, 18, 0) };
    private readonly RadioButton _alwaysBox = new() { AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 4, 0, 0) };
    private readonly Label _conditionHint = UiGrid.Label();
    private readonly ActiveTimeEditor _active = new();
    private readonly IntBox _rearmBox = UiGrid.Number(AlarmRuleDraft.MinRearmSeconds, AlarmRuleDraft.MaxRearmSeconds, 80);
    private readonly Label _rearmUnit = UiGrid.Label();
    private readonly TextBox _noteBox = UiGrid.Input(200);
    private readonly CheckBox _mapBox = UiGrid.Check();
    private readonly CheckBox _soundBox = UiGrid.Check();
    private readonly RefList<Guid> _cameras;
    private readonly CheckBox _presetCheck = UiGrid.Check();
    private readonly IntBox _presetBox = UiGrid.Number(1, AlarmRuleDraft.MaxPreset, 60);
    private readonly CheckBox _tourCheck = UiGrid.Check();
    private readonly IntBox _tourBox = UiGrid.Number(1, AlarmRuleDraft.MaxTour, 60);
    private readonly Label _ptzHint = UiGrid.Label();
    private readonly RefList<OutputRef> _outputs;
    private readonly IntBox _outputTimeBox = UiGrid.Number(AlarmRuleDraft.MinOutputSeconds, AlarmRuleDraft.MaxOutputSeconds, 80);
    private readonly Label _outputTimeUnit = UiGrid.Label();
    private readonly CheckBox _keepOutputBox = UiGrid.Check();
    private readonly Label _actionsNote = UiGrid.Label();
    private readonly Label _recipientsNote = UiGrid.Label();
    private readonly RecipientsEditor _recipients;
    private readonly Button _reloadButton = UiGrid.Button();
    private AlarmRuleRow? _rule;
    private AlarmRuleDraft? _original;
    private string _autoName = string.Empty;
    private bool _gone;

    /// <param name="rule">Luật đang sửa; null = thêm mới.</param>
    /// <param name="inputs">Khác rỗng = tạo luật cho nhiều đầu vào (không có ô Tên và Đầu vào).</param>
    /// <param name="save">null = huỷ đăng nhập, hộp vẫn mở.</param>
    /// <param name="addContact">Mở hộp thêm người nhận; null = huỷ.</param>
    public RuleEditorDialog(
        UiServices services,
        AlarmRuleRow? rule,
        IReadOnlyList<InputRef> inputs,
        Func<Guid?, long, AlarmRuleDraft, Task<CatalogWriteResult<RuleProblem>>?> save,
        Func<IWin32Window, Guid?> addContact)
        : base(services.Errors, new Size(820, 620))
    {
        _services = services;
        _catalog = services.Rules;
        _rule = rule;
        _inputs = inputs;
        _save = save;
        Confirm = question => MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        FormBorderStyle = FormBorderStyle.Sizable;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        _cameras = new RefList<Guid>(DescribeCamera, 104, n => $"{n} / {AlarmRuleDraft.MaxCameras}");
        _outputs = new RefList<OutputRef>(DescribeOutput, 104, n => n == 0 ? string.Empty : UiFormat.Number(n));
        _recipients = new RecipientsEditor(_catalog, services.Errors, addContact, 200);
        _nameBox.MaxLength = AlarmRuleDraft.MaxNameLength;
        _noteBox.MaxLength = AlarmRuleDraft.MaxNoteLength;
        _noteBox.Multiline = true;
        _noteBox.AcceptsReturn = true;
        _noteBox.ScrollBars = ScrollBars.Vertical;
        _noteBox.MinimumSize = new Size(0, 44);
        _inputList.Multiline = true;
        _inputList.ReadOnly = true;
        _inputList.ScrollBars = ScrollBars.Vertical;
        _inputList.MinimumSize = new Size(0, 110);

        BuildGeneral();
        BuildActions();
        BuildRecipients();
        BuildTabs();
        UiTheme.StyleSecondary(_reloadButton);
        UiIcons.Set(_reloadButton, IconChar.RotateRight);
        _reloadButton.Visible = false;
        _reloadButton.Margin = new Padding(6, 0, 0, 0);
        ButtonBar.Controls.Add(_reloadButton);
        AcceptButton = OkButton;
        WireEvents();
        Fill(rule?.Settings ?? NewRule());
        Localize();
        _original = Read();
    }

    /// <summary>Hỏi Có / Không (test thay bằng câu trả lời cố định).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool> Confirm { get; set; }

    internal bool IsDirty => _original is { } original && Read() != original;

    internal InputPicker Picker => _picker;

    internal ActiveTimeEditor Active => _active;

    internal RefList<Guid> Cameras => _cameras;

    internal RefList<OutputRef> Outputs => _outputs;

    internal RecipientsEditor Recipients => _recipients;

    internal IntBox RearmBox => _rearmBox;

    internal IntBox OutputTimeBox => _outputTimeBox;

    internal CheckBox PresetCheck => _presetCheck;

    internal CheckBox TourCheck => _tourCheck;

    internal TextBox NameBox => _nameBox;

    internal string InputHint => _inputHint.Text;

    internal string InputListText => _inputList.Text;

    internal string PtzHint => _ptzHint.Text;

    internal IReadOnlyList<string> TabTexts => [.. _tabs.Select(t => t.Text)];

    internal int SelectedTab => Array.FindIndex(_tabs, t => t.Selected);

    internal bool ReloadOffered { get; private set; }

    internal bool CanSave => OkButton.Enabled && !_gone;

    public override void Localize()
    {
        Text = _inputs.Count > 0 ? UiText.Format("Rule_CreateTitle", _inputs.Count)
            : _rule is null ? UiText.Get("Rule_Add") : UiText.Format("Rule_EditTitle", _rule.Settings.Name);
        _general.Localize();
        _actions.Localize();
        UiGrid.SetItems(_priorityBox, Enumerable.Range(0, AlarmRuleDraft.MaxPriority + 1).Select(RuleFormat.Priority));
        _enabledBox.Text = UiText.Get("RuleField_Enabled");
        _picker.FindButton.Text = UiText.Get("Rule_FindInput");
        _whenArmedBox.Text = UiText.Get("RuleCondition_WhenArmed");
        _alwaysBox.Text = UiText.Get("Rule_AlwaysChoice");
        _conditionHint.Text = UiText.Get("Rule_ConditionHint");
        _active.Localize();
        _rearmUnit.Text = UiText.Get("Rule_RearmUnit");
        _mapBox.Text = UiText.Get("RuleField_Map");
        _soundBox.Text = UiText.Get("RuleField_Sound");
        _cameras.Localize("Rule_AddCamera");
        _presetCheck.Text = UiText.Get("RuleField_Preset");
        _tourCheck.Text = UiText.Get("RuleField_Tour");
        _outputs.Localize("Rule_AddOutput");
        _outputTimeUnit.Text = UiText.Get("Rule_OutputTimeUnit");
        _keepOutputBox.Text = UiText.Get("Rule_KeepOutput");
        _actionsNote.Text = UiText.Get("Rule_ActionsNote");
        _recipientsNote.Text = UiText.Get("Rule_RecipientsNote");
        _recipients.Localize();
        _reloadButton.Text = UiText.Get("Rule_Reload");
        LocalizeButtons("Common_Save");
        if (_inputs.Count > 0)
        {
            OkButton.Text = UiText.Format("Rule_CreateConfirm", _inputs.Count);
        }

        if (_gone)
        {
            CancelButtonControl.Text = UiText.Get("Common_Close");
        }

        UpdateInputHint();
        UpdatePtzHint();
        UpdateTabs();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        MinimumSize = new Size(LogicalToDeviceUnits(720), LogicalToDeviceUnits(480));
        ActiveControl = _inputs.Count > 0 ? _priorityBox : _rule is null ? _picker.DeviceBox : _nameBox;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && DialogResult != DialogResult.OK && e.CloseReason is CloseReason.None or CloseReason.UserClosing && !_gone && IsDirty
            && !Confirm(UiText.Get("Rule_DiscardChanges")))
        {
            e.Cancel = true;
        }
    }

    internal void SelectTab(int index)
    {
        for (var i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].Selected = i == index;
            _pages[i].Visible = i == index;
        }
    }

    /// <summary>Nội dung đang nhập. Ô sai ⇒ giá trị sai (lõi từ chối), không rơi về mặc định.</summary>
    internal AlarmRuleDraft Read() => new(
        _nameBox.Text,
        _inputs.Count > 0 ? _inputs[0] : _picker.Selected ?? default,
        _priorityBox.SelectedIndex,
        _enabledBox.Checked,
        _alwaysBox.Checked ? ArmCondition.Always : ArmCondition.WhenArmed,
        ValueOf(_rearmBox),
        _active.Value,
        new RuleActions(
            _mapBox.Checked,
            _soundBox.Checked,
            _cameras.Items.ToValueList(),
            _presetCheck.Checked ? ValueOf(_presetBox) : null,
            _tourCheck.Checked ? ValueOf(_tourBox) : null,
            _outputs.Items.ToValueList(),
            ValueOf(_outputTimeBox),
            _keepOutputBox.Checked,
            _recipients.Items.ToValueList()),
        _noteBox.Text);

    internal void Fill(AlarmRuleDraft draft)
    {
        var actions = draft.Actions;
        (_nameBox.Text, _enabledBox.Checked, _noteBox.Text) = (draft.Name, draft.Enabled, draft.Note);
        if (_priorityBox.Items.Count == 0)
        {
            UiGrid.SetItems(_priorityBox, Enumerable.Range(0, AlarmRuleDraft.MaxPriority + 1).Select(RuleFormat.Priority));
        }

        _priorityBox.SelectedIndex = Math.Clamp(draft.Priority, 0, AlarmRuleDraft.MaxPriority);
        if (_inputs.Count == 0)
        {
            _picker.Load(_services.Devices, _catalog.Versions.DevicesLoaded, draft.Input == default ? null : draft.Input, _catalog.References.Input);
        }

        (draft.Condition == ArmCondition.Always ? _alwaysBox : _whenArmedBox).Checked = true;
        _active.Set(draft.Active);
        _rearmBox.Value = draft.RearmSeconds;
        (_mapBox.Checked, _soundBox.Checked) = (actions.FlashMap, actions.PlaySound);
        _cameras.Set(actions.Cameras);
        (_presetCheck.Checked, _presetBox.Value) = (actions.Preset is not null, actions.Preset ?? 1);
        (_tourCheck.Checked, _tourBox.Value) = (actions.Tour is not null, actions.Tour ?? 1);
        _outputs.Set(actions.Outputs);
        (_outputTimeBox.Value, _keepOutputBox.Checked) = (actions.OutputMinSeconds, actions.KeepOutputUntilNormal);
        _recipients.Set(actions.Recipients);
    }

    internal async Task SaveAsync()
    {
        MarkProblems([]);
        await RunRuleAsync(() => _gone ? null : _save(_rule?.Id, _rule?.Revision ?? 0, Read()), ShowRejected);
    }

    /// <summary>Nạp lại bản đang lưu (nơi khác vừa sửa). Phần đang nhập mất nên hỏi trước.</summary>
    internal void Reload()
    {
        if (_rule is null || (IsDirty && !Confirm(UiText.Get("Rule_ReloadQuestion"))))
        {
            return;
        }

        if (!_catalog.State.Rules.TryGetValue(_rule.Id, out var latest))
        {
            ShowGone();
            return;
        }

        _rule = latest;
        OfferReload(false);
        ProblemLabel.Text = string.Empty;
        MarkProblems([]);
        Fill(latest.Settings);
        Localize();
        _original = Read();
    }

    private static TabHeader Tab() => new() { BackColor = UiTheme.CardBackground };

    private static Panel Page() => new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.CardBackground, Visible = false };

    /// <summary>Mặc định như CMS cũ: ưu tiên 0, đang bật, 5 giây, output 60 giây, không tích hành động nào (kể cả nhấp nháy bản đồ — chủ dự án chốt 2026-11-24).</summary>
    private static AlarmRuleDraft NewRule() => new(
        string.Empty, default, 0, true, ArmCondition.WhenArmed, AlarmRuleDraft.DefaultRearmSeconds, ActiveTime.AllDay, RuleActions.None, string.Empty);

    /// <summary>Chữ đang gõ không dùng được (Enter không làm rời ô nên chưa bị kẹp) ⇒ 0, ngoài mọi dải cho phép.</summary>
    private static int ValueOf(IntBox box) => box.IsTextAccepted ? (int)box.Value : 0;

    private static int TabOf(RuleField field) => field switch
    {
        RuleField.Map or RuleField.Sound or RuleField.Cameras or RuleField.Preset or RuleField.Tour or RuleField.Outputs or RuleField.OutputTime => 1,
        RuleField.Recipients => 2,
        _ => 0,
    };

    private void BuildGeneral()
    {
        if (_inputs.Count > 0)
        {
            _general.Section("Rule_SecInputs");
            _general.Row();
            _captions[RuleField.Input] = _general.Field("Rule_WillCreate", _inputList, span: 3);
            _general.Section("Dev_SecInfo");
        }
        else
        {
            _general.Section("Dev_SecInfo");
            _general.Row();
            _captions[RuleField.Name] = _general.Field("RuleField_Name", _nameBox, span: 3, required: true);
        }

        _general.Row();
        _captions[RuleField.Priority] = _general.Field("RuleField_Priority", _priorityBox);
        _general.Full(Centered(_enabledBox), column: 3, span: 1);
        _captions[RuleField.Enabled] = _enabledBox;
        if (_inputs.Count == 0)
        {
            _general.Section("RuleField_Input");
            _general.Row();
            _captions[RuleField.Input] = _general.Field("Rule_Device", _picker.DeviceBox, required: true);
            _general.Field("Rule_Channel", _picker.ChannelCell, column: 2, required: true);
            _general.Row();
            _inputHint.MaximumSize = new Size(680, 0);
            _general.Full(_inputHint);
        }

        _general.Section("Rule_SecWhen");
        _general.Row();
        var condition = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.CardBackground };
        condition.Controls.AddRange([_whenArmedBox, _alwaysBox]);
        _captions[RuleField.Condition] = _general.Field("RuleField_Condition", condition, span: 3);
        _general.Row();
        _conditionHint.MaximumSize = new Size(680, 0);
        _general.Full(_conditionHint);
        _general.Row();
        _captions[RuleField.ActiveTime] = _general.Field("RuleField_ActiveTime", _active, span: 3);
        _general.Row();
        _captions[RuleField.Rearm] = _general.Field("RuleField_Rearm", Inline(_rearmBox, _rearmUnit), span: 3);
        _general.Section("Dev_SecOther");
        _general.Row();
        _captions[RuleField.Note] = _general.Field("RuleField_Note", _noteBox, span: 3);
        _pages[0].Controls.Add(_general.Panel);
    }

    private void BuildActions()
    {
        _actions.Section("Rule_SecScreen");
        _actions.Row();
        _actions.Full(Centered(_mapBox), column: 1, span: 1);
        _actions.Full(Centered(_soundBox), column: 3, span: 1);
        _actions.Section("Rule_SecCameras");
        _actions.Row();
        _captions[RuleField.Cameras] = _actions.Field("RuleField_Cameras", _cameras, span: 3);
        _actions.Row();
        _actions.Full(Inline(_presetCheck, _presetBox), column: 1, span: 1);
        _actions.Full(Inline(_tourCheck, _tourBox), column: 3, span: 1);
        _captions[RuleField.Preset] = _presetCheck;
        _captions[RuleField.Tour] = _tourCheck;
        _actions.Row();
        _ptzHint.MaximumSize = new Size(680, 0);
        _actions.Full(_ptzHint);
        _actions.Section("Rule_SecOutputs");
        _actions.Row();
        _captions[RuleField.Outputs] = _actions.Field("RuleField_Outputs", _outputs, span: 3);
        _actions.Row();
        _captions[RuleField.OutputTime] = _actions.Field("Rule_OutputTime", Inline(_outputTimeBox, _outputTimeUnit));
        _actions.Full(Centered(_keepOutputBox), column: 3, span: 1);
        _actions.Row();
        _actionsNote.MaximumSize = new Size(760, 0);
        _actionsNote.ForeColor = UiTheme.StatusTrouble;
        _actions.Full(_actionsNote, column: 0, span: 4);
        _pages[1].Controls.Add(_actions.Panel);
    }

    private void BuildRecipients()
    {
        _pages[2].Padding = new Padding(14, 8, 18, 6);
        _recipientsNote.Dock = DockStyle.Bottom;
        _recipientsNote.AutoSize = false;
        _recipientsNote.Height = (Font.Height * 2) + 10;
        _recipientsNote.ForeColor = UiTheme.StatusTrouble;
        _recipientsNote.TextAlign = ContentAlignment.MiddleLeft;
        _pages[2].Controls.AddRange([_recipients, _recipientsNote]);
    }

    private void BuildTabs()
    {
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, BackColor = UiTheme.CardBackground, Padding = new Padding(14, 4, 0, 0) };
        header.Controls.AddRange(_tabs);
        Body.Controls.AddRange([.. _pages]);
        Body.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine });
        Body.Controls.Add(header);
        for (var i = 0; i < _tabs.Length; i++)
        {
            var index = i;
            _tabs[i].Click += (_, _) => SelectTab(index);
        }

        SelectTab(0);
    }

    private void WireEvents()
    {
        OkButton.Click += async (_, _) => await SaveAsync();
        _reloadButton.Click += (_, _) => Reload();
        _picker.Changed += (_, _) => OnInputChanged();
        _picker.FindButton.Click += (_, _) => FindInput();
        _cameras.AddClicked += (_, _) => PickCameras();
        _outputs.AddClicked += (_, _) => PickOutputs();
        _cameras.Changed += (_, _) => OnActionsChanged();
        _outputs.Changed += (_, _) => OnActionsChanged();
        _recipients.Changed += (_, _) => UpdateTabs();
        foreach (var box in new[] { _mapBox, _soundBox, _presetCheck, _tourCheck })
        {
            box.CheckedChanged += (_, _) => OnActionsChanged();
        }

        foreach (var (box, field) in new[]
        {
            (_rearmBox, RuleField.Rearm), (_presetBox, RuleField.Preset), (_tourBox, RuleField.Tour), (_outputTimeBox, RuleField.OutputTime),
        })
        {
            // Đã gõ số ngoài dải rồi rời ô: ô tự đổi về giá trị gần nhất — nói rõ, không đổi âm thầm
            box.Adjusted += (_, _) =>
                ProblemLabel.Text = UiText.Format("Rule_ValueAdjusted", UiText.Get("RuleField_" + field), box.Minimum, box.Maximum, box.Value);
        }

        // Enter trong lưới hay ô nhiều dòng không được lưu cả hộp
        foreach (var grid in new Control[] { _cameras, _outputs, _recipients, _noteBox })
        {
            grid.Enter += (_, _) => AcceptButton = null;
            grid.Leave += (_, _) => AcceptButton = OkButton;
        }
    }

    // ───────────────────────────── Đầu vào

    private void OnInputChanged()
    {
        // Tên tự điền theo kênh khi còn trống hoặc là tên vừa tự điền; tên đã gõ và tên của luật đang sửa thì giữ
        if ((_nameBox.Text.Trim().Length == 0 || _nameBox.Text == _autoName) && _picker.Selected is { } input && _catalog.SuggestName(input) is { } name)
        {
            _autoName = name;
            _nameBox.Text = name;
        }

        UpdateInputHint();
    }

    private void UpdateInputHint()
    {
        if (_inputs.Count > 0)
        {
            var names = _catalog.PreviewNames(_inputs);
            _inputList.Text = string.Join(Environment.NewLine, _inputs.Select((input, i) =>
                $"{RuleFormat.Input(input, _catalog.References.Input(input))}   →   {names[i] ?? UiText.Get("Rule_NameUnknown")}"));
            return;
        }

        if (_picker.Selected is not { } selected)
        {
            (_inputHint.Text, _inputHint.ForeColor) = (UiText.Get(_catalog.Versions.DevicesLoaded ? "Rule_SelectInputHint" : "Rule_DevicesNotLoaded"),
                _catalog.Versions.DevicesLoaded ? UiTheme.TextSecondary : UiTheme.StatusTrouble);
            return;
        }

        var parts = new List<string>();
        var lookup = _catalog.References.Input(selected);
        var warning = lookup switch
        {
            { Value: { DeviceDeleted: true } } => "RuleWarning_InputDeviceDeleted",
            { Value: { DeviceEnabled: false } } => "RuleWarning_InputDeviceDisabled",
            { State: LookupState.Missing } => "RuleWarning_InputMissing",
            _ => null,
        };
        if (warning is not null)
        {
            parts.Add("▲ " + UiText.Get(warning));
        }

        parts.Add(lookup.Value is not { } point ? UiText.Get("Rule_SiteUnknown")
            : point.SiteId is null ? UiText.Get("Rule_NoSiteGroup")
            : UiText.Format("Rule_SiteGroup", SitePicker.NameOf(_services.Devices.GetSites().ToDictionary(s => s.Id), point.SiteId)));
        var others = _catalog.State.RulesOf(selected).Where(r => r.Id != _rule?.Id).Select(r => r.Settings.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (others.Count > 0)
        {
            parts.Add(UiText.Format("Rule_OtherRules", others.Count, string.Join(", ", others.Take(3)) + (others.Count > 3 ? "…" : string.Empty)));
        }

        (_inputHint.Text, _inputHint.ForeColor) = (string.Join("   ·   ", parts), warning is null ? UiTheme.TextSecondary : UiTheme.StatusTrouble);
    }

    private void FindInput()
    {
        if (!_catalog.Versions.DevicesLoaded)
        {
            ProblemLabel.Text = UiText.Get("Rule_DevicesNotLoaded");
            return;
        }

        using var dialog = new PickDialog<PointChoice>(
            "Rule_PickInput", RulePicks.PointColumns, RulePicks.Points(_picker.Points), RulePicks.DeviceGroups(_picker.Points, null), _services.Errors, max: 1);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _picker.Select(dialog.Selected[0].Input);
        }
    }

    // ───────────────────────────── Hành động

    private (string Name, string Review) DescribeCamera(Guid id)
    {
        var camera = _catalog.References.Camera(id);
        return (RuleFormat.Camera(camera), camera switch
        {
            { Value: { Deleted: true } } => "▲ " + UiText.Get("RuleWarning_CameraDeleted"),
            { Value: { Enabled: false } } => "▲ " + UiText.Get("RuleWarning_CameraDisabled"),
            { State: LookupState.Missing } => "▲ " + UiText.Get("RuleWarning_CameraMissing"),
            { State: LookupState.Unknown } => "? " + UiText.Get("Rule_NotFullyChecked"),
            _ => string.Empty,
        });
    }

    private (string Name, string Review) DescribeOutput(OutputRef output)
    {
        var point = _catalog.References.Output(output);
        return (RuleFormat.Output(output, point), point switch
        {
            { Value: { DeviceDeleted: true } } => "▲ " + UiText.Get("RuleWarning_OutputDeviceDeleted"),
            { Value: { DeviceEnabled: false } } => "▲ " + UiText.Get("RuleWarning_OutputDeviceDisabled"),
            { State: LookupState.Missing } => "▲ " + UiText.Get("RuleWarning_OutputMissing"),
            { State: LookupState.Unknown } => "? " + UiText.Get("Rule_NotFullyChecked"),
            _ => string.Empty,
        });
    }

    private void PickCameras()
    {
        if (!_catalog.Versions.CamerasLoaded)
        {
            ProblemLabel.Text = UiText.Get("Rule_CamerasNotLoaded");
            return;
        }

        var room = AlarmRuleDraft.MaxCameras - _cameras.Items.Count;
        if (room <= 0)
        {
            ProblemLabel.Text = UiText.Get("RuleIssue_TooManyCameras");
            return;
        }

        // Còn đúng một chỗ: hộp chọn kiểu một mục
        using var dialog = new PickDialog<Guid>(
            "Rule_PickCameras", RulePicks.CameraColumns, RulePicks.Cameras(_services, _cameras.Items), RulePicks.SiteGroups(_services.Devices), _services.Errors, max: room);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _cameras.Add(dialog.Selected);
        }
    }

    private void PickOutputs()
    {
        if (!_catalog.Versions.DevicesLoaded)
        {
            ProblemLabel.Text = UiText.Get("Rule_DevicesNotLoaded");
            return;
        }

        var points = PointChoice.Load(_services.Devices, ChannelKind.DigitalOutput).Where(p => !_outputs.Items.Contains(p.Output)).ToList();

        // Mở sẵn ở thiết bị của đầu vào (CMS cũ chỉ chọn output cùng thiết bị), đổi sang thiết bị khác bằng ô lọc
        var device = _inputs.Count > 0 ? _inputs[0].DeviceId : _picker.Selected?.DeviceId;
        using var dialog = new PickDialog<PointChoice>(
            "Rule_PickOutputs", RulePicks.PointColumns, RulePicks.Points(points), RulePicks.DeviceGroups(points, points.Any(p => p.DeviceId == device) ? device : null), _services.Errors);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _outputs.Add(dialog.Selected.Select(p => p.Output));
        }
    }

    private void OnActionsChanged()
    {
        UpdatePtzHint();
        UpdateTabs();
    }

    private void UpdatePtzHint()
    {
        var needsCamera = _cameras.Items.Count == 0 && (_presetCheck.Checked || _tourCheck.Checked);
        (_ptzHint.Text, _ptzHint.ForeColor) = (UiText.Get(needsCamera ? "RuleIssue_CameraRequired" : "Rule_PtzHint"), needsCamera ? UiTheme.StatusTrouble : UiTheme.TextSecondary);
        _presetBox.Enabled = _presetCheck.Checked;
        _tourBox.Enabled = _tourCheck.Checked;
    }

    private void UpdateTabs()
    {
        var actions = new[] { _mapBox.Checked, _soundBox.Checked, _cameras.Items.Count > 0, _presetCheck.Checked, _tourCheck.Checked, _outputs.Items.Count > 0 }.Count(on => on);
        string Error(int tab) => _tabHasError[tab] ? "  !" : string.Empty;
        _tabs[0].Text = UiText.Get("Rule_TabGeneral") + Error(0);
        _tabs[1].Text = UiText.Format("Rule_TabActions", actions) + Error(1);
        _tabs[2].Text = UiText.Format("Rule_TabRecipients", _recipients.Items.Count) + Error(2);
    }

    // ───────────────────────────── Lỗi

    private void ShowRejected(CatalogWriteResult<RuleProblem> result)
    {
        var problems = result.Problems.Select(p => p.Problem).ToList();
        if (_inputs.Count == 0)
        {
            ShowProblemLines(problems.Select(RuleFormat.Problem));
        }
        else
        {
            // Lỗi của mẫu lặp ở mọi dòng: nêu một lần; lỗi riêng của đầu vào nêu theo dòng
            static bool IsShared(RuleProblem p) => p.Field is not (null or RuleField.Input or RuleField.Name);
            var rows = new CatalogWriteResult<RuleProblem>(false, [], [.. result.Problems.Where(p => !IsShared(p.Problem))]);
            ShowProblemLines(problems.Where(IsShared).Distinct().Select(RuleFormat.Problem).Concat(
                RuleFormat.ProblemLines(rows, p => p >= 0 && p < _inputs.Count ? RuleFormat.Input(_inputs[p], _catalog.References.Input(_inputs[p])) : string.Empty)));
        }

        if (problems.Any(p => p.Issue == RuleIssue.NotFound))
        {
            ShowGone();
        }
        else if (problems.Any(p => p.Issue == RuleIssue.ModifiedElsewhere))
        {
            OfferReload(true);
        }

        MarkProblems(problems);
    }

    private void OfferReload(bool offer) => ReloadOffered = _reloadButton.Visible = offer;

    /// <summary>Luật đã bị xoá (theo kênh hoặc người khác): không lưu được nữa, chỉ còn Đóng.</summary>
    private void ShowGone()
    {
        _gone = true;
        OfferReload(false);
        OkButton.Visible = false;
        ProblemLabel.Text = UiText.Get("RuleIssue_NotFound");
        CancelButtonControl.Text = UiText.Get("Common_Close");
    }

    private void MarkProblems(IReadOnlyList<RuleProblem> problems)
    {
        var fields = problems.Where(p => p.Field is not null).Select(p => p.Field!.Value).ToHashSet();
        foreach (var (field, caption) in _captions)
        {
            caption.ForeColor = fields.Contains(field) ? UiTheme.StatusAlarm : caption is CheckBox ? UiTheme.TextPrimary : UiTheme.TextSecondary;
        }

        for (var i = 0; i < _tabHasError.Length; i++)
        {
            _tabHasError[i] = fields.Any(f => TabOf(f) == i);
        }

        UpdateTabs();
        if (Array.IndexOf(_tabHasError, true) is var first and >= 0 && !_tabHasError[Math.Max(SelectedTab, 0)])
        {
            SelectTab(first);
        }
    }

    /// <summary>Ô tích đứng giữa chiều cao hàng (thẳng với ô nhập cùng hàng).</summary>
    private static CheckBox Centered(CheckBox box)
    {
        box.Anchor = AnchorStyles.Left;
        return box;
    }

    /// <summary>Hai control trên một hàng, căn trái.</summary>
    private static FlowLayoutPanel Inline(Control left, Control right)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = UiTheme.CardBackground };
        left.Margin = new Padding(0, left is IntBox ? 2 : 4, 6, 0);
        right.Margin = new Padding(0, right is IntBox ? 2 : 6, 0, 0);
        row.Controls.AddRange([left, right]);
        return row;
    }
}
