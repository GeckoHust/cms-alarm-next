using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Sao chép luật sang các đầu vào <b>chưa có luật</b> (LCB-05, như "Sao chép cho các đầu vào khác…" của CMS cũ, thêm thiết bị khác). Mở sẵn ở thiết bị nguồn; tên sẽ đặt hiện trước; một
/// dòng lỗi thì không tạo gì.
/// </summary>
internal sealed class CopyRuleDialog : RuleDialogBase
{
    private static readonly IReadOnlyList<(string Key, float Weight)> Columns =
        [("RulePick_Device", 21), ("RulePick_Channel", 20), ("RulePick_Site", 14), ("RulePick_NewName", 32), ("RulePick_Problem", 18)];

    private readonly AlarmRuleRow _source;
    private readonly IRuleCatalog _catalog;
    private readonly Func<IReadOnlyList<InputRef>, Task<CatalogWriteResult<RuleProblem>>?> _copy;
    private readonly Label _headerLabel = HeaderLabel();
    private readonly CheckList<InputRef> _list;
    private Dictionary<InputRef, string> _names = [];
    private Dictionary<InputRef, string> _problems = [];

    /// <param name="copy">null = huỷ đăng nhập.</param>
    public CopyRuleDialog(AlarmRuleRow source, UiServices services, Func<IReadOnlyList<InputRef>, Task<CatalogWriteResult<RuleProblem>>?> copy)
        : base(services.Errors, new Size(820, 560))
    {
        _source = source;
        _catalog = services.Rules;
        _copy = copy;
        FormBorderStyle = FormBorderStyle.Sizable;
        UiIcons.Set(OkButton, IconChar.Clone);

        var loaded = _catalog.Versions.DevicesLoaded;
        var covered = _catalog.State.Rules.Values.Select(r => r.Settings.Input).ToHashSet();
        var points = loaded ? PointChoice.Load(services.Devices, ChannelKind.DigitalInput).Where(p => !covered.Contains(p.Input)).ToList() : [];
        var device = source.Settings.Input.DeviceId;
        _list = new CheckList<InputRef>(
            Columns, null, RulePicks.DeviceGroups(points, points.Any(p => p.DeviceId == device) ? device : null),
            (input, column) => column switch
            {
                "RulePick_NewName" => _names.GetValueOrDefault(input, string.Empty),
                "RulePick_Problem" => _problems.GetValueOrDefault(input, string.Empty),
                _ => null,
            },
            loaded ? "Rule_NoFreeInputs" : "Rule_DevicesNotLoaded");
        _list.SetRows([.. points.Select(p => new CheckRow<InputRef>(p.Input, [p.Device, p.ChannelText, p.Site], p.DeviceId, !p.DeviceEnabled))]);
        _list.CheckedChanged += (_, _) => OnCheckedChanged();
        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 2, 14, 0), BackColor = UiTheme.CardBackground };
        host.Controls.Add(_list);
        _headerLabel.MaximumSize = new Size(800, 0);
        Body.Controls.AddRange([host, _headerLabel]);
        OkButton.Click += async (_, _) => await CopyAsync();
        Localize();
    }

    internal CheckList<InputRef> List => _list;

    internal string HeaderText => _headerLabel.Text;

    internal string ConfirmText => OkButton.Text;

    internal string NameOf(InputRef input) => _names.GetValueOrDefault(input, string.Empty);

    internal string ProblemOf(InputRef input) => _problems.GetValueOrDefault(input, string.Empty);

    public override void Localize()
    {
        Text = UiText.Get("Rule_Copy").TrimEnd('…');
        var settings = _source.Settings;
        _headerLabel.Text = UiText.Format("Rule_CopyHeader", settings.Name, RuleFormat.Input(settings.Input, _catalog.References.Input(settings.Input)))
            + (settings.Enabled ? string.Empty : " " + UiText.Get("Rule_CopyDisabled"));
        _list.Localize();
        LocalizeButtons("Rule_CopyNone");
        UpdateOkText();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        MinimumSize = new Size(LogicalToDeviceUnits(640), LogicalToDeviceUnits(400));
        ActiveControl = _list.SearchBox;
    }

    internal async Task CopyAsync()
    {
        var inputs = _list.Checked;
        if (inputs.Count == 0)
        {
            _list.ShowMessage(() => UiText.Get("Rule_PickAtLeastOne"));
            return;
        }

        await RunRuleAsync(() => _copy(inputs), result =>
        {
            _problems = result.Problems.Where(p => p.Problem.Field is not null && p.Position >= 0 && p.Position < inputs.Count).GroupBy(p => inputs[p.Position])
                .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(p => RuleFormat.Problem(p.Problem))));
            _list.RefreshCells();
            ShowProblemLines([UiText.Get("Rule_NothingCreated"), .. RuleFormat.ProblemLines(result,
                p => p >= 0 && p < inputs.Count && result.Problems.Any(x => x.Position == p && x.Problem.Field is not null)
                    ? RuleFormat.Input(inputs[p], _catalog.References.Input(inputs[p])) : string.Empty)]);
        });
    }

    private void OnCheckedChanged()
    {
        var inputs = _list.Checked;
        var names = _catalog.PreviewNames(inputs);
        _names = inputs.Select((input, i) => (input, Name: names[i] ?? UiText.Get("Rule_NameUnknown"))).ToDictionary(x => x.input, x => x.Name);
        _problems = [];
        _list.RefreshCells();
        UpdateOkText();
    }

    private void UpdateOkText() =>
        OkButton.Text = _list.Checked.Count is var count and > 0 ? UiText.Format("Rule_CopyConfirm", count) : UiText.Get("Rule_CopyNone");
}

/// <summary>Sửa nhiều luật một lúc: chỉ trường được tích mới đổi. Người nhận: bớt trước, thêm sau. Một luật lỗi thì cả lô không lưu.</summary>
internal sealed class RuleBulkEditDialog : RuleDialogBase
{
    private readonly IReadOnlyList<AlarmRuleRow> _rules;
    private readonly IRuleCatalog _catalog;
    private readonly Func<AlarmRulePatch, Task<CatalogWriteResult<RuleProblem>>?> _submit;
    private readonly FormGrid _form = new();
    private readonly Label _headerLabel = HeaderLabel();
    private readonly CheckBox _enabledCheck = UiGrid.Check();
    private readonly ComboBox _enabledBox = UiGrid.Combo(200);
    private readonly CheckBox _priorityCheck = UiGrid.Check();
    private readonly ComboBox _priorityBox = UiGrid.Combo(200);
    private readonly CheckBox _conditionCheck = UiGrid.Check();
    private readonly ComboBox _conditionBox = UiGrid.Combo(200);
    private readonly CheckBox _rearmCheck = UiGrid.Check();
    private readonly IntBox _rearmBox = UiGrid.Number(AlarmRuleDraft.MinRearmSeconds, AlarmRuleDraft.MaxRearmSeconds, 80);
    private readonly CheckBox _activeCheck = UiGrid.Check();
    private readonly ActiveTimeEditor _active = new();
    private readonly CheckBox _removeCheck = UiGrid.Check();
    private readonly RefList<Guid> _remove;
    private readonly CheckBox _addCheck = UiGrid.Check();
    private readonly RecipientsEditor _add;

    /// <param name="submit">null = huỷ đăng nhập.</param>
    public RuleBulkEditDialog(IReadOnlyList<AlarmRuleRow> rules, UiServices services, Func<AlarmRulePatch, Task<CatalogWriteResult<RuleProblem>>?> submit)
        : base(services.Errors, new Size(800, 560))
    {
        _rules = rules;
        _catalog = services.Rules;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _rearmBox.Value = AlarmRuleDraft.DefaultRearmSeconds;
        _remove = new RefList<Guid>(id => (RuleFormat.Contact(_catalog.References.Contact(id)), string.Empty), 84);
        _add = new RecipientsEditor(_catalog, services.Errors, null, 130);

        _form.Section("Rule_SecChange");
        _form.Row();
        _form.CheckField("RuleField_Enabled", _enabledCheck, _enabledBox);
        _form.CheckField("RuleField_Priority", _priorityCheck, _priorityBox, column: 2);
        _form.Row();
        _form.CheckField("RuleField_Condition", _conditionCheck, _conditionBox);
        _form.CheckField("Rule_BulkRearm", _rearmCheck, _rearmBox, column: 2);
        _form.Row();
        _form.CheckField("RuleField_ActiveTime", _activeCheck, _active, span: 3);
        _form.Section("RuleField_Recipients");
        _form.Row();
        _form.Full(_removeCheck, column: 0, span: 1);
        _form.Full(_remove, column: 1, span: 3);
        _form.Row();
        _form.Full(_addCheck, column: 0, span: 1);
        _form.Full(_add, column: 1, span: 3);
        Body.Controls.AddRange([_form.Panel, _headerLabel]);

        // Không tắt hai danh sách khi chưa tích (nút tắt trên nền tối gần như mất chữ): chọn người thì tự tích
        _remove.Changed += (_, _) => _removeCheck.Checked |= _remove.Items.Count > 0;
        _add.Changed += (_, _) => _addCheck.Checked |= _add.Items.Count > 0;
        _remove.AddClicked += (_, _) => PickRemoved();
        OkButton.Click += async (_, _) => await ApplyAsync();
        Localize();
    }

    internal CheckBox EnabledCheck => _enabledCheck;

    internal ComboBox EnabledBox => _enabledBox;

    internal CheckBox PriorityCheck => _priorityCheck;

    internal ComboBox PriorityBox => _priorityBox;

    internal CheckBox ConditionCheck => _conditionCheck;

    internal ComboBox ConditionBox => _conditionBox;

    internal CheckBox RearmCheck => _rearmCheck;

    internal IntBox RearmBox => _rearmBox;

    internal CheckBox ActiveCheck => _activeCheck;

    internal ActiveTimeEditor Active => _active;

    internal CheckBox RemoveCheck => _removeCheck;

    internal RefList<Guid> Removed => _remove;

    internal CheckBox AddCheck => _addCheck;

    internal RecipientsEditor Added => _add;

    /// <summary>Người nhận đang có trong ít nhất một luật được chọn.</summary>
    internal IReadOnlyList<Guid> UsedContacts => [.. _rules.SelectMany(r => r.Settings.Actions.Recipients).Select(r => r.ContactId).Distinct()];

    public override void Localize()
    {
        Text = UiText.Get("Rule_BulkTitle");
        _headerLabel.Text = UiText.Format("Rule_BulkHeader", _rules.Count);
        _form.Localize();
        UiGrid.SetItems(_enabledBox, [UiText.Get("Dev_Enable"), UiText.Get("Dev_Disable")]);
        UiGrid.SetItems(_priorityBox, Enumerable.Range(0, AlarmRuleDraft.MaxPriority + 1).Select(RuleFormat.Priority));
        UiGrid.SetItems(_conditionBox, [RuleFormat.Condition(ArmCondition.WhenArmed), RuleFormat.Condition(ArmCondition.Always)]);
        _active.Localize();
        _removeCheck.Text = UiText.Get("Rule_BulkRemove");
        _addCheck.Text = UiText.Get("Rule_BulkAdd");
        _remove.Localize("Rule_PickShort");
        _add.Localize();
        LocalizeButtons("Common_Apply");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }

    internal async Task ApplyAsync()
    {
        if (ReadPatch() is not { } patch)
        {
            return;
        }

        await RunRuleAsync(() => _submit(patch), result =>
        {
            ShowProblemLines(RuleFormat.ProblemLines(result, p => p >= 0 && p < _rules.Count ? _rules[p].Settings.Name : string.Empty));
            FitHeightToContent();
        });
    }

    /// <summary>Phần cần đổi; null = chưa hợp lệ (đã báo).</summary>
    private AlarmRulePatch? ReadPatch()
    {
        var patch = new AlarmRulePatch(
            _enabledCheck.Checked ? _enabledBox.SelectedIndex == 0 : null,
            _priorityCheck.Checked ? _priorityBox.SelectedIndex : null,
            _conditionCheck.Checked ? (_conditionBox.SelectedIndex == 1 ? ArmCondition.Always : ArmCondition.WhenArmed) : null,
            _rearmCheck.Checked ? (_rearmBox.IsTextAccepted ? (int)_rearmBox.Value : 0) : null,
            _activeCheck.Checked ? _active.Value : null,
            _removeCheck.Checked ? _remove.Items.ToValueList() : null,
            _addCheck.Checked ? _add.Items.ToValueList() : null);
        if (patch == new AlarmRulePatch())
        {
            return Reject("BulkEdit_NothingSelected");
        }

        // Tích mà danh sách trống: người dùng tưởng đã đổi, thật ra không đổi gì
        return patch.RemoveRecipients is { Count: 0 } || patch.AddRecipients is { Count: 0 } ? Reject("Rule_BulkNoRecipients") : patch;
    }

    private AlarmRulePatch? Reject(string key)
    {
        ProblemLabel.Text = UiText.Get(key);
        FitHeightToContent();
        return null;
    }

    private void PickRemoved()
    {
        var rows = UsedContacts.Except(_remove.Items)
            .Select(id => new CheckRow<Guid>(id, [RuleFormat.Contact(_catalog.References.Contact(id)), UiText.Format("Rule_UsedByRules", _rules.Count(r => Uses(r, id)))], Guid.Empty))
            .OrderBy(r => r.Cells[0], StringComparer.CurrentCultureIgnoreCase).ToList();
        using var dialog = new PickDialog<Guid>("Rule_PickRemoved", [("RulePick_Name", 70), ("RulePick_Used", 30)], rows, null, Errors);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _remove.Add(dialog.Selected);
        }

        static bool Uses(AlarmRuleRow rule, Guid contact) => rule.Settings.Actions.Recipients.Any(r => r.ContactId == contact);
    }
}

/// <summary>Xác nhận xoá hẳn luật + "Tắt thay vì xoá". Không đặt AcceptButton: Enter không được xoá.</summary>
internal sealed class DeleteRulesDialog : DeviceDialogBase
{
    private const int MaxNames = 5;
    private readonly IReadOnlyList<string> _names;
    private readonly int _inputsLeft;
    private readonly Label _questionLabel = HeaderLabel();
    private readonly Label _namesLabel = HeaderLabel();
    private readonly Label _impactLabel = HeaderLabel();
    private readonly Button _disableButton = UiGrid.Button();

    /// <param name="inputsLeft">Số đầu vào sẽ không còn luật nào.</param>
    public DeleteRulesDialog(IReadOnlyList<string> names, int inputsLeft, IUiErrorReporter errors)
        : base(errors, new Size(520, 240), compact: true)
    {
        _names = names;
        _inputsLeft = inputsLeft;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.TrashCan);
        _questionLabel.Font = UiTheme.TitleFont;
        _namesLabel.ForeColor = UiTheme.TextSecondary;
        _impactLabel.ForeColor = inputsLeft > 0 ? UiTheme.StatusTrouble : UiTheme.TextSecondary;
        foreach (var label in new[] { _questionLabel, _namesLabel, _impactLabel })
        {
            label.MaximumSize = new Size(500, 0);
        }

        // Dock.Top: thêm sau nằm trên
        Body.Controls.AddRange([_impactLabel, _namesLabel, _questionLabel]);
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

    /// <summary>Người dùng chọn "Tắt thay vì xoá".</summary>
    public bool DisableInstead { get; private set; }

    internal string ImpactText => _impactLabel.Text;

    public override void Localize()
    {
        Text = UiText.Get("Op_RuleDelete");
        _questionLabel.Text = UiText.Format("Rule_DeleteQuestion", _names.Count);
        _namesLabel.Text = string.Join(", ", _names.Take(MaxNames)) + (_names.Count > MaxNames ? " " + UiText.Format("Rule_AndMore", _names.Count - MaxNames) : string.Empty);
        _impactLabel.Text = UiText.Get("Rule_DeleteNote") + (_inputsLeft > 0 ? " " + UiText.Format("Rule_DeleteInputsLeft", _inputsLeft) : string.Empty);
        OkButton.Text = UiText.Format("Rule_DeleteConfirm", _names.Count);
        _disableButton.Text = UiText.Get("Delete_DisableInstead");
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = CancelButtonControl;
    }
}
