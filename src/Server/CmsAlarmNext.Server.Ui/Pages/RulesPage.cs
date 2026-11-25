using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Luật cảnh báo (LCB-05, kế hoạch luật cảnh báo mục 3.7): tab Luật và tab Đầu vào chưa có luật. Trang không chứa luật nghiệp vụ: đọc / ghi qua <see cref="IRuleCatalog"/>;
/// mọi thao tác ghi cần đăng nhập và quyền <c>rules.manage</c>. Đợt này chỉ lưu cấu hình — không xử lý tín hiệu, không gửi, không điều khiển gì.
/// </summary>
internal sealed class RulesPage : PageForm
{
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly TabHeader _rulesTab = new();
    private readonly TabHeader _inputsTab = new();
    private readonly Label _noticeLabel = new();
    private readonly RulesPanel _rules;
    private readonly RuleInputsPanel _inputs;
    private bool _showsInputs;

    public RulesPage(PageContext context)
    {
        var commands = new RuleCommands(context, operation => context.Gate.Require(FindForm(), operation) ? context.Session.CurrentUser : null);
        _rules = new RulesPanel(context, commands) { Dock = DockStyle.Fill };
        _inputs = new RuleInputsPanel(context, commands) { Dock = DockStyle.Fill };
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        tabs.Controls.AddRange([_rulesTab, _inputsTab]);
        _rulesTab.Click += (_, _) => ShowInputs(false);
        _inputsTab.Click += (_, _) => ShowInputs(true);
        _noticeLabel.Dock = DockStyle.Top;
        _noticeLabel.AutoSize = false;
        _noticeLabel.AutoEllipsis = true;
        _noticeLabel.Height = Font.Height + 8;
        _noticeLabel.TextAlign = ContentAlignment.MiddleLeft;
        _noticeLabel.ForeColor = UiTheme.StatusTrouble;
        _noticeLabel.UseMnemonic = false;
        Controls.Add(_inputs);
        Controls.Add(_rules);
        Controls.Add(_noticeLabel);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine });
        Controls.Add(tabs);
        _inputs.CountChanged += (_, _) => UpdateTabText();
        _inputs.RulesCreated += (_, ids) =>
        {
            ShowInputs(false);
            _rules.Poll();
            _rules.SelectRules(ids);
        };
        _pollTimer.Tick += (_, _) => Poll();
        ResumeLayout(false);
        PerformLayout();
        ShowInputs(false);
        Poll();
    }

    internal RulesPanel Rules => _rules;

    internal RuleInputsPanel Inputs => _inputs;

    internal string InputsTabText => _inputsTab.Text;

    internal string NoticeText => _noticeLabel.Text;

    internal void Poll()
    {
        _rules.Poll();
        _inputs.Poll();
    }

    internal void ShowInputs(bool show)
    {
        _showsInputs = show;
        _rules.Visible = !show;
        _inputs.Visible = show;
        _rulesTab.Selected = !show;
        _inputsTab.Selected = show;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _rules.FitRows();
        _inputs.FitRows();
        _pollTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        (_showsInputs ? _inputs.HandleKey(keyData) : _rules.HandleKey(keyData)) || base.ProcessCmdKey(ref msg, keyData);

    protected override void ApplyLocalization()
    {
        _rulesTab.Text = UiText.Get("Rule_TabRules");
        _noticeLabel.Text = UiText.Get("Rule_Notice");
        _rules.Localize();
        _inputs.Localize();
        UpdateTabText();
    }

    /// <summary>Chưa đọc được danh mục ⇒ "(?)", không phải 0.</summary>
    private void UpdateTabText() =>
        _inputsTab.Text = UiText.Format("Rule_TabInputs", _inputs.Count is { } count ? UiFormat.Number(count) : "?");
}

/// <summary>Thao tác dùng chung của hai tab: mở hộp luật, tạo cho nhiều đầu vào. Đăng nhập hỏi ngay khi mở; trước khi lưu kiểm lại vì phiên có thể hết khi hộp đang mở.</summary>
internal sealed class RuleCommands(PageContext context, Func<UiOperation, AdminUser?> requireActor)
{
    public IRuleCatalog Catalog => context.Services.Rules;

    public PageContext Context => context;

    public AdminUser? RequireActor(UiOperation operation) => requireActor(operation);

    /// <summary>Thêm (<paramref name="rule"/> null) hoặc sửa; trả id vừa lưu, null = không lưu.</summary>
    public Guid? OpenEditor(IWin32Window? owner, AlarmRuleRow? rule)
    {
        var operation = rule is null ? UiOperation.RuleAdd : UiOperation.RuleEdit;
        if (RequireActor(operation) is null)
        {
            return null;
        }

        using var dialog = new RuleEditorDialog(context.Services, rule, [],
            (id, revision, draft) => RequireActor(operation) is { } actor ? Catalog.SaveAsync(id, revision, draft, actor, CancellationToken.None) : null,
            AddContact);
        return dialog.ShowDialog(owner) == DialogResult.OK && dialog.SavedIds.Count > 0 ? dialog.SavedIds[0] : null;
    }

    /// <summary>Mỗi đầu vào một luật cùng nội dung; trả các id vừa tạo.</summary>
    public IReadOnlyList<Guid> OpenCreateForInputs(IWin32Window? owner, IReadOnlyList<InputRef> inputs)
    {
        if (inputs.Count == 0 || RequireActor(UiOperation.RuleAdd) is null)
        {
            return [];
        }

        using var dialog = new RuleEditorDialog(context.Services, null, inputs,
            (_, _, draft) => RequireActor(UiOperation.RuleAdd) is { } actor ? Catalog.CreateForInputsAsync(draft, inputs, actor, CancellationToken.None) : null,
            AddContact);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SavedIds : [];
    }

    /// <summary>Thêm nhanh người nhận từ hộp luật: cần quyền riêng <c>notifications.manage</c>. Lưu người không đồng nghĩa đã lưu luật.</summary>
    private Guid? AddContact(IWin32Window owner)
    {
        if (RequireActor(UiOperation.ContactAdd) is null)
        {
            return null;
        }

        using var dialog = new ContactDialog(null,
            draft => RequireActor(UiOperation.ContactAdd) is { } actor ? context.Services.Contacts.SaveAsync(null, 0, draft, actor, CancellationToken.None) : null,
            context.Services.Errors);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SavedId : null;
    }
}
