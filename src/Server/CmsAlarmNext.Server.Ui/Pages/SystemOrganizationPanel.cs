using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

internal sealed class SystemOrganizationPanel : UserControl
{
    private readonly PageContext _context;
    private readonly FormGrid _form = new();
    private readonly TextBox _name = UiGrid.Input(300);
    private readonly TextBox _address = UiGrid.Input(300);
    private readonly TextBox _phone = UiGrid.Input(140);
    private readonly TextBox _email = UiGrid.Input(180);
    private readonly Label _hint = UiGrid.Label();
    private readonly Label _missing = UiGrid.Label();
    private readonly Label _status = UiGrid.Label();
    private readonly Button _save = UiGrid.Primary();
    private readonly Button _undo = UiGrid.Button();
    private Versioned<OrganizationProfile> _original = SystemSettingsState.Empty.Organization;
    private bool _busy;
    private bool _filling;
    private bool _loaded;
    private Func<string>? _message;
    private int _accessGeneration;

    public SystemOrganizationPanel(PageContext context)
    {
        _context = context;
        BackColor = UiTheme.PageBackground;
        Font = UiTheme.BodyFont;
        AutoScroll = true;
        Padding = new Padding(0, 14, 0, 0);
        _name.MaxLength = OrganizationRules.NameMaxLength;
        _address.MaxLength = OrganizationRules.AddressMaxLength;
        _phone.MaxLength = OrganizationRules.PhoneMaxLength;
        _email.MaxLength = OrganizationRules.EmailMaxLength;
        _form.Section("Org_Section");
        _form.Row();
        _form.Field("Org_Name", _name, span: 3, required: true);
        _form.Row();
        _form.Field("Org_Address", _address, span: 3);
        _form.Row();
        _form.Field("Org_Phone", _phone);
        _form.Field("Org_Email", _email, column: 2);
        foreach (var label in new[] { _hint, _missing, _status })
        {
            label.Dock = DockStyle.Fill;
            label.AutoSize = true;
            _form.Row();
            _form.Full(label, column: 0, span: 4);
        }

        _hint.ForeColor = UiTheme.TextSecondary;
        _missing.ForeColor = UiTheme.StatusTrouble;
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([_save, _undo]);
        _form.Row();
        _form.Full(buttons, column: 0, span: 4);
        Controls.Add(_form.Panel);
        foreach (var box in new[] { _name, _address, _phone, _email })
            box.TextChanged += (_, _) =>
            {
                if (!_filling) _message = null;
                UpdateStatus();
            };
        _save.Click += async (_, _) => await SaveAsync();
        _undo.Click += (_, _) => Undo();
        Localize();
    }

    internal OrganizationProfile Draft => new(_name.Text, _address.Text, _phone.Text, _email.Text);
    internal string ProblemText => _status.Text;
    internal bool SaveEnabled => _save.Enabled;
    private bool Dirty => Draft != _original.Value;

    internal void Fill(string name, string address, string phone, string email)
    {
        (_name.Text, _address.Text, _phone.Text, _email.Text) = (name, address, phone, email);
    }

    internal void Clear()
    {
        _accessGeneration++;
        _loaded = false;
        LoadValue(SystemSettingsState.Empty.Organization);
        _message = null;
        UpdateStatus();
    }

    internal void Synchronize()
    {
        if (_busy || Dirty) return;
        _loaded = _context.Services.Settings.IsLoaded;
        LoadValue(_context.Services.Settings.State.Organization);
        UpdateStatus();
    }

    internal void Undo()
    {
        _loaded = _context.Services.Settings.IsLoaded;
        LoadValue(_context.Services.Settings.State.Organization);
        _message = null;
        UpdateStatus();
    }

    internal void Localize()
    {
        _form.Localize();
        _hint.Text = UiText.Get("Org_Hint");
        _save.Text = UiText.Get("System_Save");
        _undo.Text = UiText.Get("System_Undo");
        UpdateStatus();
    }

    internal async Task SaveAsync()
    {
        if (_busy || !_loaded || !Dirty || !_context.Gate.Require(FindForm(), UiOperation.SystemSettings)
            || _context.Session.CurrentUser is not { } actor) return;
        var generation = _accessGeneration;
        var draft = Draft;
        var revision = _original.Revision;
        _busy = true;
        UpdateStatus();
        try
        {
            var result = await _context.Services.Settings.SaveOrganizationAsync(revision, draft, actor, CancellationToken.None);
            if (!CanApply(generation)) return;
            if (result.Succeeded)
            {
                LoadValue(_context.Services.Settings.State.Organization);
                var savedAt = DateTime.Now;
                _message = () => SystemFormat.SavedAt(savedAt);
            }
            else
            {
                var problems = result.Problems.Select(p => p.Problem).ToArray();
                if (problems.Any(p => p.Issue == SystemSettingsIssue.Conflict))
                {
                    // Xung đột từ bộ nhớ cũng cần đọc lại nguồn, rồi mới thay nội dung form.
                    await _context.Services.Settings.RefreshAsync();
                    if (!CanApply(generation)) return;
                    LoadValue(_context.Services.Settings.State.Organization);
                }

                _message = () => SystemFormat.ProblemLines(problems);
            }
        }
        catch (Exception ex)
        {
            Exception? refreshError = null;
            try
            {
                await _context.Services.Settings.RefreshAsync();
            }
            catch (Exception readError)
            {
                refreshError = readError;
            }

            _context.Services.Errors.Report("Lưu cấu hình đơn vị", refreshError is null ? ex : new AggregateException(ex, refreshError));
            if (!CanApply(generation)) return;
            if (refreshError is null)
            {
                LoadValue(_context.Services.Settings.State.Organization);
                _message = () => UiText.Get("System_WriteFailed");
            }
            else
            {
                _message = () => UiText.Get("System_WriteUnknown");
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _busy = false;
                // Phiên đổi trong lúc chờ: nạp lại cho phiên mới, không dùng kết quả của phiên cũ.
                if (generation != _accessGeneration && _context.Session.Can(UiOperation.SystemSettings)) Synchronize();
                UpdateStatus();
            }
        }
    }

    private bool CanApply(int generation) =>
        !IsDisposed && generation == _accessGeneration && _context.Session.Can(UiOperation.SystemSettings);

    private void LoadValue(Versioned<OrganizationProfile> value)
    {
        _original = value;
        _filling = true;
        try { Fill(value.Value.Name, value.Value.Address, value.Value.Phone, value.Value.Email); }
        finally { _filling = false; }
    }

    private void UpdateStatus()
    {
        _missing.Text = _name.Text.Length == 0 ? UiText.Get("Org_MissingName") : string.Empty;
        _status.Text = _message?.Invoke() ?? string.Empty;
        var canEdit = _loaded && !_busy && _context.Session.Can(UiOperation.SystemSettings);
        _save.Enabled = canEdit && Dirty;
        _undo.Enabled = canEdit && Dirty;
        foreach (var box in new[] { _name, _address, _phone, _email }) box.Enabled = canEdit;
    }
}
