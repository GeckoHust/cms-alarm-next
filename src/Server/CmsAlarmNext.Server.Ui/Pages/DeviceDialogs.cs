using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Nền chung cho hộp thoại của trang Thiết bị: nền tối, thanh nút dưới, nhãn lỗi. Thao tác ghi đi qua hàm <c>submit</c> do trang truyền vào
/// (trang lo đăng nhập + gọi <see cref="IDeviceCatalog"/>); lỗi kiểm tra hiện ngay trong hộp, hộp vẫn mở để sửa.
/// </summary>
internal abstract class DeviceDialogBase : Form
{
    private const int MaxProblemLines = 15;
    private readonly IUiErrorReporter _errors;

    protected DeviceDialogBase(IUiErrorReporter errors, Size size)
    {
        _errors = errors;
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowIcon = false;
        ClientSize = size;
        Padding = new Padding(12);

        Body.Dock = DockStyle.Fill;
        Body.BackColor = UiTheme.PageBackground;
        ProblemLabel.Dock = DockStyle.Bottom;
        ProblemLabel.AutoSize = true;
        ProblemLabel.MaximumSize = new Size(size.Width - 24, 0);
        ProblemLabel.ForeColor = UiTheme.StatusAlarm;
        ProblemLabel.Padding = new Padding(0, 6, 0, 6);
        ProblemLabel.UseMnemonic = false;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 10, 0, 0) };
        UiTheme.StylePrimary(OkButton);
        UiTheme.StyleSecondary(CancelButtonControl);
        OkButton.MinimumSize = new Size(90, 0);
        CancelButtonControl.MinimumSize = new Size(90, 0);
        OkButton.Margin = new Padding(6, 0, 0, 0);
        CancelButtonControl.Margin = new Padding(6, 0, 0, 0);
        bar.Controls.AddRange([OkButton, CancelButtonControl]);
        ButtonBar = bar;
        CancelButtonControl.DialogResult = DialogResult.Cancel;
        CancelButton = CancelButtonControl;
        Controls.AddRange([Body, ProblemLabel, bar]);
    }

    protected Panel Body { get; } = new();

    /// <summary>Thanh nút dưới (xếp phải sang trái: nút đầu tiên nằm sát phải).</summary>
    protected FlowLayoutPanel ButtonBar { get; }

    protected Label ProblemLabel { get; } = new();

    protected Button OkButton { get; } = UiGrid.Button();

    protected Button CancelButtonControl { get; } = UiGrid.Button();

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiTheme.UseDarkTitleBar(this);
    }

    /// <summary>Đặt chữ theo ngôn ngữ hiện tại (gọi trong ctor lớp con; test gọi lại).</summary>
    public abstract void Localize();

    protected void LocalizeButtons(string okKey)
    {
        OkButton.Text = UiText.Get(okKey);
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
    }

    /// <summary>Chạy thao tác ghi: thành công ⇒ đóng hộp (OK); lỗi kiểm tra ⇒ hiện lỗi theo dòng, giữ hộp mở.</summary>
    protected async Task RunAsync(Func<Task<DeviceWriteResult>?> action, Func<int, string> describePosition)
    {
        OkButton.Enabled = false;
        ProblemLabel.Text = string.Empty;
        try
        {
            var task = action();
            if (task is null)
            {
                // Huỷ đăng nhập → không làm gì
                return;
            }

            var result = await task;
            if (result.Succeeded)
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            ShowProblems(result, describePosition);
        }
        catch (Exception ex)
        {
            _errors.Report(Text, ex);
            ProblemLabel.Text = ex.Message;
        }
        finally
        {
            if (!IsDisposed)
            {
                OkButton.Enabled = true;
            }
        }
    }

    protected void ShowProblems(DeviceWriteResult result, Func<int, string> describePosition)
    {
        var lines = result.Problems
            .GroupBy(p => p.Position)
            .Select(g => $"{describePosition(g.Key)}: {DeviceFormat.Problems(g.Select(p => p.Problem))}")
            .ToList();
        if (lines.Count > MaxProblemLines)
        {
            lines = [.. lines.Take(MaxProblemLines), UiText.Format("Dev_MoreProblems", lines.Count - MaxProblemLines)];
        }

        ProblemLabel.Text = string.Join(Environment.NewLine, lines);
    }

    protected static TableLayoutPanel Form2Columns()
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    protected static Label AddRow(TableLayoutPanel table, Control input)
    {
        var label = UiGrid.Label();
        label.Margin = new Padding(0, 7, 8, 4);
        input.Margin = new Padding(0, 3, 0, 3);
        table.Controls.Add(label, 0, table.RowCount);
        table.Controls.Add(input, 1, table.RowCount);
        table.RowCount++;
        return label;
    }
}

/// <summary>Thêm hàng loạt: dải IP + mẫu mã / tên + hồ sơ, địa điểm chung; xem trước rồi mới tạo (kế hoạch mục 5.2).</summary>
internal sealed class BulkCreateDialog : DeviceDialogBase
{
    private readonly IReadOnlyList<DeviceProfile> _profiles;
    private readonly Func<IReadOnlyList<DeviceDraft>, Task<DeviceWriteResult>?> _submit;
    private readonly ComboBox _profileBox = UiGrid.Combo(220);
    private readonly TextBox _startBox = UiGrid.Input(220);
    private readonly TextBox _endBox = UiGrid.Input(220);
    private readonly IntBox _numberBox = UiGrid.Number(0, 99999);
    private readonly TextBox _codeBox = UiGrid.Input(220);
    private readonly TextBox _nameBox = UiGrid.Input(220);
    private readonly ComboBox _siteBox = UiGrid.Combo(220, editable: true);
    private readonly ComboBox _areaBox = UiGrid.Combo(220, editable: true);
    private readonly Label _hintLabel = UiGrid.Label();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly Label[] _labels;
    private IReadOnlyList<BatchItem> _items = [];

    public BulkCreateDialog(
        IReadOnlyList<DeviceProfile> profiles, IReadOnlyList<string> sites, IReadOnlyList<string> areas,
        Func<IReadOnlyList<DeviceDraft>, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(720, 640))
    {
        _profiles = profiles;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.Sizable;
        _profileBox.Items.AddRange([.. profiles.Select(p => p.DisplayName)]);
        _profileBox.SelectedIndex = 0;
        _siteBox.Items.AddRange([.. sites]);
        _areaBox.Items.AddRange([.. areas]);
        _startBox.Text = "192.168.1.10";
        _endBox.Text = "192.168.1.20";
        _numberBox.Value = 1;
        _codeBox.Text = "KHO-{n:00}";
        _nameBox.Text = "ADAM {n:00}";

        var table = Form2Columns();
        _labels =
        [
            AddRow(table, _profileBox), AddRow(table, _startBox), AddRow(table, _endBox), AddRow(table, _numberBox),
            AddRow(table, _codeBox), AddRow(table, _nameBox), AddRow(table, _siteBox), AddRow(table, _areaBox),
        ];
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        _hintLabel.MaximumSize = new Size(560, 0);
        actions.Controls.AddRange([_hintLabel]);
        _grid.Columns.AddRange(UiGrid.Column("code", 30), UiGrid.Column("name", 40), UiGrid.Column("host", 30));
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _items.Count)
            {
                var item = _items[e.RowIndex];
                e.Value = e.ColumnIndex switch { 0 => item.Code, 1 => item.Name, _ => item.Host };
            }
        };
        Body.Controls.AddRange([_grid, actions, table]);

        foreach (var box in new Control[] { _startBox, _endBox, _codeBox, _nameBox })
        {
            box.TextChanged += (_, _) => BuildPreview();
        }

        _numberBox.ValueChanged += (_, _) => BuildPreview();
        OkButton.Click += async (_, _) => await CreateAsync();
        Localize();
        BuildPreview();
    }

    public override void Localize()
    {
        Text = UiText.Get("Bulk_Title");
        var keys = new[] { "Field_Profile", "Bulk_StartIp", "Bulk_EndIp", "Bulk_StartNumber", "Bulk_CodeTemplate", "Bulk_NameTemplate", "Field_Site", "Field_Area" };
        for (var i = 0; i < keys.Length; i++)
        {
            _labels[i].Text = UiText.Get(keys[i]);
        }

        _grid.Columns["code"]!.HeaderText = UiText.Get("Field_Code");
        _grid.Columns["name"]!.HeaderText = UiText.Get("Field_Name");
        _grid.Columns["host"]!.HeaderText = UiText.Get("Field_Host");
        LocalizeButtons("Bulk_Create");
        UpdateHint(null);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_grid, this);
    }

    private void BuildPreview()
    {
        var result = DeviceBatchGenerator.Expand(_startBox.Text, _endBox.Text, (int)_numberBox.Value, _codeBox.Text, _nameBox.Text);
        _items = result.Items;
        _grid.RowCount = _items.Count;
        _grid.Invalidate();
        OkButton.Enabled = result.Error is null && _items.Count > 0;
        ProblemLabel.Text = string.Empty;
        UpdateHint(result.Error);
    }

    private void UpdateHint(BatchError? error)
    {
        _hintLabel.ForeColor = error is null ? UiTheme.TextSecondary : UiTheme.StatusAlarm;
        _hintLabel.Text = error is null
            ? UiText.Format("Bulk_Count", _items.Count, DeviceBatchGenerator.MaxBatch)
            : UiText.Format("BulkError_" + error, DeviceBatchGenerator.MaxBatch);
    }

    private async Task CreateAsync()
    {
        BuildPreview();
        if (_items.Count == 0 || !OkButton.Enabled)
        {
            return;
        }

        var profile = _profiles[Math.Max(_profileBox.SelectedIndex, 0)];
        var drafts = _items.Select(i => new DeviceDraft(i.Code, i.Name, profile.Id, i.Host, profile.DefaultPort, 1,
            _siteBox.Text, _areaBox.Text, true, 500, string.Empty)).ToList();
        var items = _items;
        await RunAsync(() => _submit(drafts), p => p >= 0 && p < items.Count ? $"{items[p].Code} ({items[p].Host})" : string.Empty);
    }
}

/// <summary>Sửa hàng loạt: chọn trường cần đổi (địa điểm, khu vực, chu kỳ đọc, bật / tắt) cho mọi thiết bị đang chọn.</summary>
internal sealed class BulkEditDialog : DeviceDialogBase
{
    private readonly int _count;
    private readonly Func<DevicePatch, Task<DeviceWriteResult>?> _submit;
    private readonly CheckBox _siteCheck = UiGrid.Check();
    private readonly CheckBox _areaCheck = UiGrid.Check();
    private readonly CheckBox _pollCheck = UiGrid.Check();
    private readonly CheckBox _enabledCheck = UiGrid.Check();
    private readonly ComboBox _siteBox = UiGrid.Combo(220, editable: true);
    private readonly ComboBox _areaBox = UiGrid.Combo(220, editable: true);
    private readonly IntBox _pollBox = UiGrid.Number(100, 60000, increment: 100);
    private readonly ComboBox _enabledBox = UiGrid.Combo(220);
    private readonly Label _headerLabel = UiGrid.Label(secondary: false);

    public BulkEditDialog(int count, IReadOnlyList<string> sites, IReadOnlyList<string> areas,
        Func<DevicePatch, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(520, 320))
    {
        _count = count;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _siteBox.Items.AddRange([.. sites]);
        _areaBox.Items.AddRange([.. areas]);
        _pollBox.Value = 500;
        _headerLabel.Dock = DockStyle.Top;
        _headerLabel.Padding = new Padding(0, 0, 0, 8);

        var table = Form2Columns();
        foreach (var (check, input) in new (CheckBox, Control)[] { (_siteCheck, _siteBox), (_areaCheck, _areaBox), (_pollCheck, _pollBox), (_enabledCheck, _enabledBox) })
        {
            input.Enabled = false;
            check.CheckedChanged += (_, _) => input.Enabled = check.Checked;
            table.Controls.Add(check, 0, table.RowCount);
            table.Controls.Add(input, 1, table.RowCount);
            table.RowCount++;
        }

        Body.Controls.AddRange([table, _headerLabel]);
        OkButton.Click += async (_, _) => await ApplyAsync();
        Localize();
    }

    public override void Localize()
    {
        Text = UiText.Get("BulkEdit_Title");
        _headerLabel.Text = UiText.Format("BulkEdit_Header", _count);
        _siteCheck.Text = UiText.Get("Field_Site");
        _areaCheck.Text = UiText.Get("Field_Area");
        _pollCheck.Text = UiText.Get("Field_PollInterval");
        _enabledCheck.Text = UiText.Get("Field_Enabled");
        UiGrid.SetItems(_enabledBox, [UiText.Get("Dev_Enable"), UiText.Get("Dev_Disable")]);
        LocalizeButtons("Common_Apply");
    }

    private async Task ApplyAsync()
    {
        var patch = new DevicePatch(
            _siteCheck.Checked ? _siteBox.Text : null,
            _areaCheck.Checked ? _areaBox.Text : null,
            _pollCheck.Checked ? (int)_pollBox.Value : null,
            _enabledCheck.Checked ? _enabledBox.SelectedIndex == 0 : null);
        if (patch == new DevicePatch())
        {
            ProblemLabel.Text = UiText.Get("BulkEdit_NothingSelected");
            return;
        }

        await RunAsync(() => _submit(patch), _ => UiText.Get("Page_Devices"));
    }
}

/// <summary>Xác nhận xoá: nêu ảnh hưởng (kênh gắn vùng, luật, biểu tượng bản đồ) + lựa chọn "Tắt thay vì xoá" (kế hoạch mục 5.2).</summary>
internal sealed class DeleteDevicesDialog : DeviceDialogBase
{
    private const int MaxNames = 5;
    private readonly DeleteImpact _impact;
    private readonly IReadOnlyList<string> _names;
    private readonly Label _questionLabel = new();
    private readonly Label _namesLabel = new();
    private readonly Label _impactCaption = UiGrid.Label();
    private readonly Label _impactLabel = new();
    private readonly Label _noteLabel = UiGrid.Label();
    private readonly Button _disableButton = UiGrid.Button();
    private readonly FlowLayoutPanel _content = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };

    public DeleteDevicesDialog(DeleteImpact impact, IReadOnlyList<string> names, IUiErrorReporter errors)
        : base(errors, new Size(540, 300))
    {
        _impact = impact;
        _names = names;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _questionLabel.Font = UiTheme.TitleFont;
        foreach (var label in new[] { _questionLabel, _namesLabel, _impactCaption, _impactLabel, _noteLabel })
        {
            label.AutoSize = true;
            label.MaximumSize = new Size(500, 0);
            label.UseMnemonic = false;
            label.Margin = new Padding(0, 0, 0, 6);
        }

        _namesLabel.ForeColor = UiTheme.TextSecondary;
        _namesLabel.Margin = new Padding(0, 0, 0, 12);
        _impactCaption.Margin = new Padding(0, 0, 0, 2);
        _noteLabel.Margin = new Padding(0, 6, 0, 0);
        _content.Controls.AddRange([_questionLabel, _namesLabel, _impactCaption, _impactLabel, _noteLabel]);
        Body.Controls.Add(_content);

        // Thứ tự trái → phải: Huỷ · Tắt thay vì xoá · Xoá n thiết bị (nút đỏ, sát phải). Không đặt AcceptButton: Enter không được xoá.
        UiTheme.StyleDanger(OkButton, filled: true);
        UiTheme.StyleSecondary(_disableButton);
        _disableButton.Margin = new Padding(6, 0, 0, 0);
        ButtonBar.Controls.Add(_disableButton);
        ButtonBar.Controls.SetChildIndex(_disableButton, 1);
        OkButton.DialogResult = DialogResult.OK;
        _disableButton.Click += (_, _) =>
        {
            DisableInstead = true;
            DialogResult = DialogResult.OK;
        };
        AcceptButton = null;
        Localize();
    }

    /// <summary>Người dùng chọn "Tắt thay vì xoá".</summary>
    public bool DisableInstead { get; private set; }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Co chiều cao theo nội dung (tên thiết bị có thể xuống dòng) — không thừa khoảng trống trên hàng nút
        var content = _content.GetPreferredSize(new Size(Body.ClientSize.Width, 0)).Height;
        ClientSize = new Size(ClientSize.Width, Padding.Vertical + content + ProblemLabel.Height + ButtonBar.Height + LogicalToDeviceUnits(8));
    }

    public override void Localize()
    {
        Text = UiText.Get("Delete_Title");
        _questionLabel.Text = UiText.Format("Delete_Question", _impact.Devices);
        _namesLabel.Text = string.Join(", ", _names.Take(MaxNames))
            + (_names.Count > MaxNames ? " " + UiText.Format("Delete_AndMore", _names.Count - MaxNames) : string.Empty);
        _impactCaption.Text = UiText.Get("Delete_ImpactCaption");
        _impactLabel.Text = string.Join(Environment.NewLine,
            "•  " + UiText.Format("Delete_ImpactZones", _impact.ChannelsWithZone),
            "•  " + UiText.Format("Delete_ImpactRules", _impact.Rules),
            "•  " + UiText.Format("Delete_ImpactMap", _impact.MapItems));
        _noteLabel.Text = UiText.Get("Delete_Note");
        OkButton.Text = UiText.Format("Delete_Confirm", _impact.Devices);
        _disableButton.Text = UiText.Get("Delete_DisableInstead");
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
    }
}

/// <summary>
/// Xem trước nhập Excel: mỗi dòng Thêm mới / Cập nhật / Không đổi / Lỗi + lý do; còn lỗi thì không cho áp dụng (kế hoạch mục 5.2).
/// Áp dụng nguyên khối — nơi cài đặt kiểm lại toàn bộ lúc áp dụng.
/// </summary>
internal sealed class ImportPreviewDialog : DeviceDialogBase
{
    private readonly ImportPreview _preview;
    private readonly Func<Task<DeviceWriteResult>?> _apply;
    private readonly Label _summaryLabel = UiGrid.Label(secondary: false);
    private readonly CheckBox _errorsOnlyBox = UiGrid.Check();
    private readonly DataGridView _grid = UiGrid.Create();
    private List<ImportPreviewRow> _visible;

    public ImportPreviewDialog(string fileName, ImportPreview preview, Func<Task<DeviceWriteResult>?> apply, IUiErrorReporter errors)
        : base(errors, new Size(900, 620))
    {
        _preview = preview;
        _apply = apply;
        FileName = fileName;
        FormBorderStyle = FormBorderStyle.Sizable;
        _visible = [.. preview.Rows];
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        _summaryLabel.MaximumSize = new Size(860, 0);
        top.Controls.AddRange([_summaryLabel, _errorsOnlyBox]);
        _errorsOnlyBox.CheckedChanged += (_, _) => Filter();
        _grid.Columns.AddRange(
            UiGrid.Column("sheet", 10), UiGrid.Column("row", 6), UiGrid.Column("key", 16), UiGrid.Column("action", 12), UiGrid.Column("detail", 56));
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        Body.Controls.AddRange([_grid, top]);
        OkButton.Click += async (_, _) => await RunAsync(_apply, row => UiText.Format("Import_RowRef", row));
        _errorsOnlyBox.Checked = !preview.CanApply;
        Localize();
    }

    public string FileName { get; }

    public override void Localize()
    {
        Text = UiText.Format("Import_Title", FileName);
        _summaryLabel.Text = UiText.Format("Import_Summary",
            _preview.Count(ImportAction.Create), _preview.Count(ImportAction.Update), _preview.Count(ImportAction.Unchanged), _preview.Count(ImportAction.Error))
            + (_preview.CanApply ? string.Empty : "  " + UiText.Get("Import_CannotApply"));
        _summaryLabel.ForeColor = _preview.CanApply ? UiTheme.TextPrimary : UiTheme.StatusAlarm;
        _errorsOnlyBox.Text = UiText.Get("Import_ErrorsOnly");
        _grid.Columns["sheet"]!.HeaderText = UiText.Get("Import_ColSheet");
        _grid.Columns["row"]!.HeaderText = UiText.Get("Import_ColRow");
        _grid.Columns["key"]!.HeaderText = UiText.Get("Import_ColKey");
        _grid.Columns["action"]!.HeaderText = UiText.Get("Import_ColAction");
        _grid.Columns["detail"]!.HeaderText = UiText.Get("Import_ColDetail");
        LocalizeButtons("Import_Apply");
        OkButton.Enabled = _preview.CanApply;
        _grid.Invalidate();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_grid, this);
        OkButton.Enabled = _preview.CanApply;
    }

    private void Filter()
    {
        _visible = _errorsOnlyBox.Checked ? [.. _preview.Rows.Where(r => r.Action == ImportAction.Error)] : [.. _preview.Rows];
        _grid.RowCount = _visible.Count;
        _grid.Invalidate();
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var row = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "sheet" => UiText.Get(row.Sheet == ImportSheet.Devices ? "Xlsx_SheetDevices" : "Xlsx_SheetChannels"),
            "row" => row.Row.ToString(UiText.Culture),
            "key" => row.Key,
            "action" => DeviceFormat.Action(row.Action),
            _ => row.Problems.Count > 0
                ? DeviceFormat.Problems(row.Problems)
                : string.Join(", ", row.ChangedFields.Select(DeviceFormat.Field)),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.CellStyle is null)
        {
            return;
        }

        e.CellStyle.ForeColor = _visible[e.RowIndex].Action switch
        {
            ImportAction.Error => UiTheme.StatusAlarm,
            ImportAction.Create => UiTheme.StatusOk,
            ImportAction.Update => UiTheme.Accent,
            _ => UiTheme.TextSecondary,
        };
    }
}

/// <summary>Yêu cầu sửa kênh: trường null = giữ nguyên. Tên là mẫu (<c>{device}</c>, <c>{name}</c>, <c>{kind}</c>, <c>{n}</c>).</summary>
internal sealed record ChannelEditRequest(string? NameTemplate, ContactType? Contact, string? Zone);

/// <summary>Sửa kênh (một hoặc nhiều): đổi tên theo mẫu, NO / NC, vùng.</summary>
internal sealed class ChannelEditDialog : DeviceDialogBase
{
    private readonly int _count;
    private readonly Func<ChannelEditRequest, Task<DeviceWriteResult>?> _submit;
    private readonly CheckBox _nameCheck = UiGrid.Check();
    private readonly CheckBox _contactCheck = UiGrid.Check();
    private readonly CheckBox _zoneCheck = UiGrid.Check();
    private readonly TextBox _nameBox = UiGrid.Input(260);
    private readonly ComboBox _contactBox = UiGrid.Combo(260);
    private readonly TextBox _zoneBox = UiGrid.Input(260);
    private readonly Label _headerLabel = UiGrid.Label(secondary: false);
    private readonly Label _hintLabel = UiGrid.Label();

    public ChannelEditDialog(int count, ChannelRecord? single, Func<ChannelEditRequest, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(560, 330))
    {
        _count = count;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _contactBox.Items.AddRange(["NO", "NC"]);
        _contactBox.SelectedIndex = single?.Contact == ContactType.NormallyClosed ? 1 : 0;
        _nameBox.Text = single?.Name ?? "{device} {kind}{n}";
        _zoneBox.Text = single?.Zone ?? string.Empty;
        _headerLabel.Dock = DockStyle.Top;
        _headerLabel.Padding = new Padding(0, 0, 0, 8);
        _hintLabel.Dock = DockStyle.Top;
        _hintLabel.MaximumSize = new Size(520, 0);
        _hintLabel.Padding = new Padding(0, 8, 0, 0);

        var table = Form2Columns();
        foreach (var (check, input) in new (CheckBox, Control)[] { (_nameCheck, _nameBox), (_contactCheck, _contactBox), (_zoneCheck, _zoneBox) })
        {
            input.Enabled = false;
            check.CheckedChanged += (_, _) => input.Enabled = check.Checked;
            table.Controls.Add(check, 0, table.RowCount);
            table.Controls.Add(input, 1, table.RowCount);
            table.RowCount++;
        }

        if (single is not null)
        {
            _nameCheck.Checked = true;
        }

        Body.Controls.AddRange([_hintLabel, table, _headerLabel]);
        OkButton.Click += async (_, _) => await ApplyAsync();
        Localize();
    }

    public override void Localize()
    {
        Text = UiText.Get("ChanEdit_Title");
        _headerLabel.Text = UiText.Format("ChanEdit_Header", _count);
        _nameCheck.Text = UiText.Get("ChanEdit_Name");
        _contactCheck.Text = UiText.Get("Field_Contact");
        _zoneCheck.Text = UiText.Get("Field_Zone");
        _hintLabel.Text = UiText.Get("ChanEdit_Hint");
        LocalizeButtons("Common_Apply");
    }

    private async Task ApplyAsync()
    {
        var request = new ChannelEditRequest(
            _nameCheck.Checked ? _nameBox.Text : null,
            _contactCheck.Checked ? (_contactBox.SelectedIndex == 1 ? ContactType.NormallyClosed : ContactType.NormallyOpen) : null,
            _zoneCheck.Checked ? _zoneBox.Text : null);
        if (request == new ChannelEditRequest(null, null, null))
        {
            ProblemLabel.Text = UiText.Get("BulkEdit_NothingSelected");
            return;
        }

        await RunAsync(() => _submit(request), _ => UiText.Get("Dev_TabChannels"));
    }
}
