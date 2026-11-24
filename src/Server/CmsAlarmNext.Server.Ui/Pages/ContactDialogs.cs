using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Thêm / sửa người nhận (LCB-04). Trang lo đăng nhập trước khi mở; trước khi lưu vẫn kiểm lại. Lỗi kiểm tra hiện ngay, hộp vẫn mở.</summary>
internal sealed class ContactDialog : DeviceDialogBase
{
    private readonly ContactRow? _contact;
    private readonly Func<ContactDraft, Task<CatalogWriteResult<ContactProblem>>?> _save;
    private readonly FormGrid _form = new();
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly TextBox _phoneBox = UiGrid.Input(200);
    private readonly TextBox _emailBox = UiGrid.Input(200);
    private readonly TextBox _zaloBox = UiGrid.Input(200);
    private readonly TextBox _noteBox = UiGrid.Input(200);
    private readonly CheckBox _enabledBox = UiGrid.Check();
    private readonly Label _hintLabel = UiGrid.Label();

    /// <param name="save">null = huỷ đăng nhập, hộp vẫn mở.</param>
    public ContactDialog(ContactRow? contact, Func<ContactDraft, Task<CatalogWriteResult<ContactProblem>>?> save, IUiErrorReporter errors)
        : base(errors, new Size(560, 320), compact: true)
    {
        _contact = contact;
        _save = save;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        // Ô điện thoại cho gõ cả dấu phân cách ("090 123-45.67"), lõi bỏ đi khi lưu
        _nameBox.MaxLength = ContactDraft.MaxNameLength;
        _phoneBox.MaxLength = ContactDraft.MaxPhoneLength * 2;
        _emailBox.MaxLength = ContactDraft.MaxEmailLength;
        _zaloBox.MaxLength = ContactDraft.MaxZaloIdLength;
        _noteBox.MaxLength = ContactDraft.MaxNoteLength;
        var settings = contact?.Settings ?? new ContactDraft(string.Empty, string.Empty, string.Empty, string.Empty, true, string.Empty);
        (_nameBox.Text, _phoneBox.Text, _emailBox.Text, _zaloBox.Text, _noteBox.Text, _enabledBox.Checked) =
            (settings.Name, settings.Phone, settings.Email, settings.ZaloId, settings.Note, settings.Enabled);

        _form.Section("Dev_SecInfo");
        _form.Row();
        _form.Field("ContactField_Name", _nameBox, span: 3, required: true);
        _form.Section("Contact_SecAddresses");
        _form.Row();
        _form.Field("ContactField_Phone", _phoneBox);
        _form.Field("ContactField_ZaloId", _zaloBox, column: 2);
        _form.Row();
        _form.Field("ContactField_Email", _emailBox, span: 3);
        _form.Row();
        _hintLabel.MaximumSize = new Size(430, 0);
        _form.Full(_hintLabel);
        _form.Section("Dev_SecOther");
        _form.Row();
        _form.Field("ContactField_Note", _noteBox, span: 3);
        _form.Row();
        _form.Full(_enabledBox);
        Body.Controls.Add(_form.Panel);

        AcceptButton = OkButton;
        OkButton.Click += async (_, _) => await SaveAsync();
        Localize();
    }

    /// <summary>Người vừa lưu.</summary>
    public Guid? SavedId { get; private set; }

    internal string ProblemText => ProblemLabel.Text;

    public override void Localize()
    {
        Text = _contact is null ? UiText.Get("Contact_Add") : UiText.Format("Contact_EditTitle", _contact.Settings.Name);
        _form.Localize();
        _hintLabel.Text = UiText.Get("Contact_AddressHint");
        _enabledBox.Text = UiText.Get("Contact_EnabledCheck");
        LocalizeButtons("Common_Save");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _nameBox;
    }

    internal void Fill(ContactDraft draft) =>
        (_nameBox.Text, _phoneBox.Text, _emailBox.Text, _zaloBox.Text, _noteBox.Text, _enabledBox.Checked) =
            (draft.Name, draft.Phone, draft.Email, draft.ZaloId, draft.Note, draft.Enabled);

    internal Task SaveAsync() => RunAsync(() => Track(_save(Read())), r => r.Succeeded, r =>
    {
        ShowProblemLines(ContactFormat.ProblemLines(r, _ => string.Empty));
        FitHeightToContent();
    });

    private ContactDraft Read() => new(_nameBox.Text, _phoneBox.Text, _emailBox.Text, _zaloBox.Text, _enabledBox.Checked, _noteBox.Text);

    private Task<CatalogWriteResult<ContactProblem>>? Track(Task<CatalogWriteResult<ContactProblem>>? save) => save is null ? null : TrackAsync(save);

    private async Task<CatalogWriteResult<ContactProblem>> TrackAsync(Task<CatalogWriteResult<ContactProblem>> save)
    {
        var result = await save;
        if (result.Succeeded && result.Ids.Count > 0)
        {
            SavedId = result.Ids[0];
        }

        return result;
    }
}

/// <summary>Xác nhận xoá người nhận (xoá mềm) + "Tắt thay vì xoá". Không đặt AcceptButton: Enter không được xoá.</summary>
internal sealed class DeleteContactsDialog : DeviceDialogBase
{
    private const int MaxNames = 5;
    private readonly IReadOnlyList<string> _names;
    private readonly Label _questionLabel = HeaderLabel();
    private readonly Label _namesLabel = HeaderLabel();
    private readonly Label _noteLabel = HeaderLabel();
    private readonly Button _disableButton = UiGrid.Button();

    public DeleteContactsDialog(IReadOnlyList<string> names, IUiErrorReporter errors)
        : base(errors, new Size(520, 240), compact: true)
    {
        _names = names;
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

    /// <summary>Người dùng chọn "Tắt thay vì xoá".</summary>
    public bool DisableInstead { get; private set; }

    public override void Localize()
    {
        Text = UiText.Get("Op_ContactDelete");
        _questionLabel.Text = UiText.Format("Contact_DeleteQuestion", _names.Count);
        _namesLabel.Text = string.Join(", ", _names.Take(MaxNames))
            + (_names.Count > MaxNames ? " " + UiText.Format("Contact_AndMore", _names.Count - MaxNames) : string.Empty);
        _noteLabel.Text = UiText.Get("Contact_DeleteNote");
        OkButton.Text = UiText.Format("Contact_DeleteConfirm", _names.Count);
        _disableButton.Text = UiText.Get("Delete_DisableInstead");
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }
}
