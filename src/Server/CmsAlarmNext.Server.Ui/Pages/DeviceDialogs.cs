using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Nền chung cho hộp thoại của trang Thiết bị: nền tối, thanh nút dưới, nhãn lỗi. Thao tác ghi đi qua hàm <c>submit</c> do trang truyền vào
/// (trang lo đăng nhập + gọi <see cref="IDeviceCatalog"/>); lỗi kiểm tra hiện ngay trong hộp, hộp vẫn mở để sửa.
/// </summary>
internal abstract class DeviceDialogBase : Form
{
    private const int MaxProblemLines = 15;
    private readonly IUiErrorReporter _errors;

    /// <param name="compact">
    /// Bố cục gọn như hộp Thêm thiết bị (GD-02b): nền thẻ, nội dung dùng <see cref="FormGrid"/>, chân form nền tối có đường kẻ, nút căn phải.
    /// false: bố cục cũ (hộp xoá, xem trước nhập — chủ dự án đã duyệt kiểu này).
    /// </param>
    protected DeviceDialogBase(IUiErrorReporter errors, Size size, bool compact = false)
    {
        _errors = errors;
        Compact = compact;
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = compact ? UiTheme.CardBackground : UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowIcon = false;
        ClientSize = size;
        Padding = compact ? Padding.Empty : new Padding(12);

        Body.Dock = DockStyle.Fill;
        Body.BackColor = BackColor;
        ProblemLabel.Dock = DockStyle.Bottom;
        ProblemLabel.AutoSize = true;
        ProblemLabel.MaximumSize = new Size(size.Width - (compact ? 32 : 24), 0);
        ProblemLabel.ForeColor = UiTheme.StatusAlarm;
        ProblemLabel.Padding = compact ? new Padding(14, 4, 18, 6) : new Padding(0, 6, 0, 6);
        ProblemLabel.UseMnemonic = false;
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = compact ? new Padding(18, 10, 12, 10) : new Padding(0, 10, 0, 0),
            BackColor = UiTheme.PageBackground,
        };
        UiTheme.StylePrimary(OkButton);
        UiTheme.StyleSecondary(CancelButtonControl);
        OkButton.MinimumSize = new Size(90, 0);
        CancelButtonControl.MinimumSize = new Size(90, 0);
        OkButton.Margin = new Padding(6, 0, 0, 0);
        CancelButtonControl.Margin = new Padding(6, 0, 0, 0);
        bar.Controls.AddRange([OkButton, CancelButtonControl]);
        // Icon mặc định (GD-02d); lớp con đổi icon nút chính theo việc của hộp
        UiIcons.Set(OkButton, IconChar.Check);
        UiIcons.Set(CancelButtonControl, IconChar.Xmark);
        ButtonBar = bar;
        CancelButtonControl.DialogResult = DialogResult.Cancel;
        CancelButton = CancelButtonControl;
        // Nút chính bị tắt: WinForms giữ nền màu nhấn ⇒ trông như vẫn bấm được (thấy khi chạy GD-02b) — tắt thì tô kiểu nút phụ
        OkButton.EnabledChanged += (_, _) => ApplyOkStyle();
        if (compact)
        {
            Controls.AddRange([Body, ProblemLabel, new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = UiTheme.GridLine }, bar]);
        }
        else
        {
            Controls.AddRange([Body, ProblemLabel, bar]);
        }
    }

    protected bool Compact { get; }

    protected IUiErrorReporter Errors => _errors;

    /// <summary>Kiểu của nút chính khi bật (mặc định nút chính; hộp xoá: nút đỏ).</summary>
    protected Action<Button> OkStyle { get; set; } = UiTheme.StylePrimary;

    protected void ApplyOkStyle()
    {
        if (OkButton.Enabled)
        {
            OkStyle(OkButton);
            return;
        }

        UiTheme.StyleSecondary(OkButton);
        OkButton.Cursor = Cursors.Default;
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
    protected Task RunAsync(Func<Task<DeviceWriteResult>?> action, Func<int, string> describePosition) =>
        RunAsync(action, r => r.Succeeded, r => ShowProblems(r, describePosition));

    /// <summary>Như trên, cho kết quả ghi kiểu khác (camera — CAM-05).</summary>
    protected async Task RunAsync<TResult>(Func<Task<TResult>?> action, Func<TResult, bool> succeeded, Action<TResult> showProblems)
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
            if (succeeded(result))
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            showProblems(result);
        }
        catch (Exception ex)
        {
            _errors.Report(Text, ex);
            ProblemLabel.Text = DescribeFailure(ex);
        }
        finally
        {
            if (!IsDisposed)
            {
                OkButton.Enabled = true;
            }
        }
    }

    /// <summary>Chữ cho lỗi ném ra lúc ghi.</summary>
    protected virtual string DescribeFailure(Exception ex) => ex.Message;

    protected void ShowProblems(DeviceWriteResult result, Func<int, string> describePosition) =>
        ShowProblemLines(result.Problems
            .GroupBy(p => p.Position)
            .Select(g => $"{describePosition(g.Key)}: {DeviceFormat.Problems(g.Select(p => p.Problem))}"));

    protected void ShowProblemLines(IEnumerable<string> problems)
    {
        var lines = problems.ToList();
        if (lines.Count > MaxProblemLines)
        {
            lines = [.. lines.Take(MaxProblemLines), UiText.Format("Dev_MoreProblems", lines.Count - MaxProblemLines)];
        }

        ProblemLabel.Text = string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Hộp không giãn (sửa hàng loạt, sửa kênh): co chiều cao theo nội dung (mọi control trong <see cref="Body"/> neo trên) — không thừa khoảng
    /// trống trên hàng nút, không bị cắt khi chữ EN dài hơn.
    /// </summary>
    protected void FitHeightToContent()
    {
        // Không lọc theo Control.Visible: lúc OnLoad form chưa hiện nên mọi control con đều báo Visible = false (hộp bị bẹp còn 81 px — thấy khi chụp thử GD-02b)
        var width = Math.Max(1, Body.ClientSize.Width);
        var content = Body.Controls.Cast<Control>().Sum(c => c.GetPreferredSize(new Size(width, 0)).Height + c.Margin.Vertical);
        var chrome = ProblemLabel.Height + ButtonBar.Height + (Compact ? 1 : 0) + Padding.Vertical + Body.Padding.Vertical;
        ClientSize = new Size(ClientSize.Width, content + chrome + LogicalToDeviceUnits(4));
    }

    /// <summary>Dòng chữ phụ đầu hộp (vd "Đổi các trường đã chọn cho 3 thiết bị:"), thẳng lề với form.</summary>
    protected static Label HeaderLabel()
    {
        var label = UiGrid.Label(secondary: false);
        label.Dock = DockStyle.Top;
        label.AutoSize = true;
        label.Padding = new Padding(14, 10, 18, 2);
        label.Margin = Padding.Empty;
        return label;
    }

    /// <summary>Ô số + chữ đơn vị ("ms") trong một ô lưới.</summary>
    protected static TableLayoutPanel WithUnit(IntBox box, Label unit)
    {
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty, BackColor = UiTheme.CardBackground };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        box.Dock = DockStyle.Fill;
        box.Margin = Padding.Empty;
        unit.Margin = new Padding(6, 6, 0, 0);
        panel.Controls.Add(box, 0, 0);
        panel.Controls.Add(unit, 1, 0);
        return panel;
    }
}

/// <summary>
/// Thêm hàng loạt: dải IP + mẫu tên + chủng loại / mã hiệu, cổng, địa điểm chung (kế hoạch mục 5.2; GD-02e bỏ mẫu mã). Bố cục gọn như hộp
/// Thêm thiết bị (GD-02b). Xem trước tự cập nhật khi gõ và **kiểm trước** qua <see cref="IDeviceCatalog.ValidateCreate"/> (địa chỉ trùng…) — còn dòng lỗi thì
/// không cho tạo; lúc tạo nơi cài đặt kiểm lại toàn bộ.
/// </summary>
internal sealed class BulkCreateDialog : DeviceDialogBase
{
    private readonly ProfilePicker _profilePicker;
    private readonly Func<IReadOnlyList<DeviceDraft>, IReadOnlyList<(int Position, DeviceProblem Problem)>> _validate;
    private readonly Func<IReadOnlyList<DeviceDraft>, Task<DeviceWriteResult>?> _submit;
    private readonly FormGrid _form = new();
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly IntBox _numberBox = UiGrid.Number(0, 99999);
    private readonly TextBox _startBox = UiGrid.Input(200);
    private readonly TextBox _endBox = UiGrid.Input(200);
    private readonly IntBox _portBox = UiGrid.Number(1, 65535);
    private readonly IntBox _unitBox = UiGrid.Number(0, 247);
    private readonly IntBox _pollBox = UiGrid.Number(100, 60000, increment: 100);
    private readonly Label _msLabel = UiGrid.Label();
    private readonly ComboBox _siteBox = UiGrid.Combo(200);
    private readonly IReadOnlyList<DeviceSite> _sites;
    private readonly Label _hintLabel = UiGrid.Label();
    private readonly Label _summaryLabel = UiGrid.Label();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly System.Windows.Forms.Timer _previewDelay = new() { Interval = 250 };
    private IReadOnlyList<BatchItem> _items = [];
    private ILookup<int, DeviceProblem> _problems = Array.Empty<(int, DeviceProblem)>().ToLookup(p => p.Item1, p => p.Item2);
    private BatchError? _batchError;

    public BulkCreateDialog(
        IReadOnlyList<DeviceProfile> profiles, IReadOnlyList<DeviceSite> sites, Guid? defaultSiteId,
        Func<IReadOnlyList<DeviceDraft>, IReadOnlyList<(int Position, DeviceProblem Problem)>> validate,
        Func<IReadOnlyList<DeviceDraft>, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(760, 720), compact: true)
    {
        UiIcons.Set(OkButton, IconChar.Plus);
        _profilePicker = new ProfilePicker(profiles);
        _validate = validate;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(640, 560);
        _sites = sites;
        SitePicker.Fill(_siteBox, sites, defaultSiteId);
        _portBox.Value = _profilePicker.Selected?.DefaultPort ?? DeviceAddress.DefaultPort;
        _unitBox.Value = DeviceAddress.DefaultUnitId;
        _pollBox.Value = 500;
        _startBox.Text = "192.168.1.10";
        _endBox.Text = "192.168.1.20";
        _numberBox.Value = 1;
        _nameBox.Text = "ADAM {n:00}";

        // GD-02e: bỏ "Mẫu mã"; Chủng loại → Mã hiệu như khung Thêm thiết bị
        _form.Section("Dev_SecInfo");
        _form.Row();
        _form.Field("Bulk_NameTemplate", _nameBox, required: true);
        _form.Field("Bulk_StartNumber", _numberBox, column: 2);
        _form.Row();
        _form.Field("Field_Category", _profilePicker.CategoryBox, required: true);
        _form.Field("Field_Profile", _profilePicker.ModelBox, column: 2, required: true);
        _form.Section("Dev_SecConnection");
        _form.Row();
        _form.Field("Bulk_StartIp", _startBox, required: true);
        _form.Field("Bulk_EndIp", _endBox, column: 2, required: true);
        _form.Row();
        _form.Field("Dev_PortUnit", FormGrid.Pair(_portBox, _unitBox));
        _form.Field("Dev_PollShort", WithUnit(_pollBox, _msLabel), column: 2);
        _form.Section("Dev_SecLocation");
        _form.Row();
        _form.Field("Field_Site", _siteBox);
        _form.Row();
        _hintLabel.MaximumSize = new Size(660, 0);
        _form.Full(_hintLabel);

        // Xem trước: thẳng lề với form, chiếm phần còn lại của hộp
        _summaryLabel.Dock = DockStyle.Top;
        _summaryLabel.Padding = new Padding(0, 4, 0, 4);
        var previewPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 2, 18, 4), BackColor = UiTheme.CardBackground };
        _grid.Columns.AddRange(UiGrid.Column("name", 30), UiGrid.Column("host", 20), UiGrid.Column("status", 50));
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        previewPanel.Controls.Add(_grid);
        previewPanel.Controls.Add(_summaryLabel);
        Body.Controls.AddRange([previewPanel, _form.Panel]);

        foreach (var box in new Control[] { _startBox, _endBox, _nameBox })
        {
            box.TextChanged += (_, _) => SchedulePreview();
        }

        _siteBox.SelectedIndexChanged += (_, _) => SchedulePreview();

        foreach (var number in new[] { _numberBox, _portBox, _unitBox, _pollBox })
        {
            number.ValueChanged += (_, _) => SchedulePreview();
        }

        _profilePicker.ProfileChanged += (old, current) =>
        {
            // Đổi mã hiệu: cổng đang là mặc định của mã hiệu cũ thì đổi theo mã hiệu mới (như hộp Thêm thiết bị)
            if (old is not null && current is not null && _portBox.Value == old.DefaultPort)
            {
                _portBox.Value = current.DefaultPort;
            }

            SchedulePreview();
        };
        _previewDelay.Tick += (_, _) =>
        {
            _previewDelay.Stop();
            BuildPreview();
        };
        // Không đặt AcceptButton: Enter khi đang gõ IP không được tạo cả loạt thiết bị
        OkButton.Click += async (_, _) => await CreateAsync();
        BuildPreview();
        Localize();
    }

    /// <summary>Số dòng xem trước đang lỗi (test).</summary>
    internal int ErrorRowCount => _problems.Count;

    internal int PreviewRowCount => _items.Count;

    internal bool CanCreate => OkButton.Enabled;

    /// <summary>Dựng lại xem trước ngay (test; giao diện thật đợi 250 ms sau lần gõ cuối).</summary>
    internal void RefreshPreview() => BuildPreview();

    internal void SetRange(string start, string end, string nameTemplate)
    {
        _startBox.Text = start;
        _endBox.Text = end;
        _nameBox.Text = nameTemplate;
        BuildPreview();
    }

    public override void Localize()
    {
        Text = UiText.Get("Bulk_Title");
        _form.Localize();
        SitePicker.Fill(_siteBox, _sites, SitePicker.Selected(_siteBox));
        _msLabel.Text = UiText.Get("Dev_UnitMs");
        _grid.Columns["name"]!.HeaderText = UiText.Get("Field_Name");
        _grid.Columns["host"]!.HeaderText = UiText.Get("Field_Host");
        _grid.Columns["status"]!.HeaderText = UiText.Get("Bulk_ColStatus");
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
        UpdateTexts();
        _grid.Invalidate();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_grid, this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _previewDelay.Dispose();
        }

        base.Dispose(disposing);
    }

    private void SchedulePreview()
    {
        _previewDelay.Stop();
        _previewDelay.Start();
    }

    private List<DeviceDraft> Drafts()
    {
        var profileId = _profilePicker.Selected?.Id ?? string.Empty;
        return [.. _items.Select(i => new DeviceDraft(i.Name, profileId, i.Host, (int)_portBox.Value, (int)_unitBox.Value,
            SitePicker.Selected(_siteBox), true, (int)_pollBox.Value, string.Empty))];
    }

    private void BuildPreview()
    {
        _previewDelay.Stop();
        var result = DeviceBatchGenerator.Expand(_startBox.Text, _endBox.Text, (int)_numberBox.Value, _nameBox.Text);
        _batchError = result.Error;
        _items = result.Items;
        ProblemLabel.Text = string.Empty;
        IReadOnlyList<(int Position, DeviceProblem Problem)> problems = [];
        if (_items.Count > 0 && _batchError is null)
        {
            try
            {
                problems = _validate(Drafts());
            }
            catch (Exception ex)
            {
                // Không kiểm trước được = "chưa rõ", không phải "lỗi": vẫn cho bấm Tạo — lúc tạo nơi cài đặt kiểm lại toàn bộ
                Errors.Report("Kiểm trước thêm hàng loạt", ex);
                ProblemLabel.Text = UiText.Get("Bulk_ValidateUnavailable") + " " + ex.Message;
            }
        }

        _problems = problems.ToLookup(p => p.Position, p => p.Problem);
        _grid.RowCount = _items.Count;
        _grid.Invalidate();
        OkButton.Enabled = _batchError is null && _items.Count > 0 && _problems.Count == 0;
        UpdateTexts();
    }

    private void UpdateTexts()
    {
        var errorRows = _problems.Count;
        OkButton.Text = UiText.Format("Bulk_CreateCount", _items.Count);
        _hintLabel.ForeColor = _batchError is null ? UiTheme.TextSecondary : UiTheme.StatusAlarm;
        _hintLabel.Text = _batchError is null
            ? UiText.Get("Bulk_Hint")
            : UiText.Format("BulkError_" + _batchError, DeviceBatchGenerator.MaxBatch);
        _summaryLabel.ForeColor = errorRows > 0 ? UiTheme.StatusAlarm : UiTheme.TextSecondary;
        _summaryLabel.Text = UiText.Format("Bulk_Summary", _items.Count, DeviceBatchGenerator.MaxBatch)
            + (errorRows > 0 ? "  " + UiText.Format("Bulk_Errors", errorRows) : string.Empty);
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _items.Count)
        {
            return;
        }

        var item = _items[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "name" => item.Name,
            "host" => item.Host,
            _ => _problems.Contains(e.RowIndex)
                ? UiText.Get("Import_Error") + ": " + DeviceFormat.Problems(_problems[e.RowIndex])
                : UiText.Get("Import_Create"),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _items.Count || e.CellStyle is null || _grid.Columns[e.ColumnIndex].Name != "status")
        {
            return;
        }

        e.CellStyle.ForeColor = _problems.Contains(e.RowIndex) ? UiTheme.StatusAlarm : UiTheme.StatusOk;
    }

    private async Task CreateAsync()
    {
        BuildPreview();
        if (_items.Count == 0 || !OkButton.Enabled)
        {
            return;
        }

        var drafts = Drafts();
        var items = _items;
        await RunAsync(() => _submit(drafts), p => p >= 0 && p < items.Count ? $"{items[p].Name} ({items[p].Host})" : string.Empty);
    }
}

/// <summary>
/// Sửa hàng loạt: tích trường cần đổi (site, chu kỳ đọc, bật / tắt) cho mọi thiết bị đang chọn. Bố cục gọn (GD-02b).
/// Site chọn "(Chưa có site)" = bỏ site (GD-02f).
/// </summary>
internal sealed class BulkEditDialog : DeviceDialogBase
{
    private readonly int _count;
    private readonly Func<DevicePatch, Task<DeviceWriteResult>?> _submit;
    private readonly FormGrid _form = new();
    private readonly CheckBox _siteCheck = UiGrid.Check();
    private readonly CheckBox _pollCheck = UiGrid.Check();
    private readonly CheckBox _enabledCheck = UiGrid.Check();
    private readonly ComboBox _siteBox = UiGrid.Combo(200);
    private readonly IReadOnlyList<DeviceSite> _sites;
    private readonly IntBox _pollBox = UiGrid.Number(100, 60000, increment: 100);
    private readonly Label _msLabel = UiGrid.Label();
    private readonly ComboBox _enabledBox = UiGrid.Combo(200);
    private readonly Label _headerLabel = HeaderLabel();

    public BulkEditDialog(int count, IReadOnlyList<DeviceSite> sites,
        Func<DevicePatch, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(560, 300), compact: true)
    {
        UiIcons.Set(OkButton, IconChar.Check);
        _count = count;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _sites = sites;
        SitePicker.Fill(_siteBox, sites, null);
        _pollBox.Value = 500;

        _form.Section("Dev_SecLocation");
        _form.Row();
        _form.CheckField("Field_Site", _siteCheck, _siteBox, span: 3);
        _form.Section("Dev_SecOther");
        _form.Row();
        _form.CheckField("Dev_PollShort", _pollCheck, WithUnit(_pollBox, _msLabel), span: 3);
        _form.Row();
        _form.CheckField("Field_Enabled", _enabledCheck, _enabledBox, span: 3);

        Body.Controls.AddRange([_form.Panel, _headerLabel]);
        OkButton.Click += async (_, _) => await ApplyAsync();
        Localize();
    }

    public override void Localize()
    {
        Text = UiText.Get("BulkEdit_Title");
        _headerLabel.Text = UiText.Format("BulkEdit_Header", _count);
        _form.Localize();
        SitePicker.Fill(_siteBox, _sites, SitePicker.Selected(_siteBox));
        _msLabel.Text = UiText.Get("Dev_UnitMs");
        UiGrid.SetItems(_enabledBox, [UiText.Get("Dev_Enable"), UiText.Get("Dev_Disable")]);
        LocalizeButtons("Common_Apply");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }

    private async Task ApplyAsync()
    {
        var patch = new DevicePatch(
            _siteCheck.Checked ? new SiteChange(SitePicker.Selected(_siteBox)) : null,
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
        UiIcons.Set(OkButton, IconChar.TrashCan);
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
            // Chưa biết số luật (danh mục luật chưa nạp) ⇒ "?", không phải 0
            "•  " + UiText.Format("Delete_ImpactRules", (object?)_impact.Rules ?? "?"),
            "•  " + UiText.Format("Delete_ImpactMap", (object?)_impact.MapItems ?? "?"));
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
        UiIcons.Set(OkButton, IconChar.FileImport);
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
        // Không có dòng lỗi thì Checked không đổi ⇒ CheckedChanged không chạy: phải tự dựng lưới (trước đây lưới trống khi tệp không lỗi)
        Filter();
        Localize();
    }

    public string FileName { get; }

    /// <summary>Số dòng lưới đang hiện (test).</summary>
    internal int GridRowCount => _grid.RowCount;

    public override void Localize()
    {
        Text = UiText.Format("Import_Title", FileName);
        _summaryLabel.Text = UiText.Format("Import_Summary",
            _preview.Count(ImportAction.Create), _preview.Count(ImportAction.Update), _preview.Count(ImportAction.Unchanged), _preview.Count(ImportAction.Error))
            + NewSitesText()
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

    /// <summary>Site sẽ tạo khi áp dụng (GD-02f) — nêu tối đa 5 tên.</summary>
    private string NewSitesText()
    {
        const int MaxNames = 5;
        var sites = _preview.SitesToCreate;
        if (sites.Count == 0)
        {
            return string.Empty;
        }

        var names = string.Join(", ", sites.Take(MaxNames)) + (sites.Count > MaxNames ? ", …" : string.Empty);
        return Environment.NewLine + UiText.Format("Import_NewSites", sites.Count, names);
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

/// <summary>Yêu cầu sửa kênh: trường null = giữ nguyên. Tên là mẫu (<c>{name}</c>, <c>{kind}</c>, <c>{n}</c>).</summary>
internal sealed record ChannelEditRequest(string? NameTemplate, ContactType? Contact);

/// <summary>Sửa kênh (một hoặc nhiều): đổi tên theo mẫu, NO / NC. Không có vùng (GD-02g — gắn vùng ở tab Vùng, GD-03).</summary>
internal sealed class ChannelEditDialog : DeviceDialogBase
{
    private readonly int _count;
    private readonly Func<ChannelEditRequest, Task<DeviceWriteResult>?> _submit;
    private readonly FormGrid _form = new();
    private readonly CheckBox _nameCheck = UiGrid.Check();
    private readonly CheckBox _contactCheck = UiGrid.Check();
    private readonly TextBox _nameBox = UiGrid.Input(260);
    private readonly ComboBox _contactBox = UiGrid.Combo(260);
    private readonly Label _headerLabel = HeaderLabel();
    private readonly Label _hintLabel = UiGrid.Label();

    public ChannelEditDialog(int count, ChannelRecord? single, Func<ChannelEditRequest, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(600, 300), compact: true)
    {
        UiIcons.Set(OkButton, IconChar.Check);
        _count = count;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _contactBox.Items.AddRange(["NO", "NC"]);
        _contactBox.SelectedIndex = single?.Contact == ContactType.NormallyClosed ? 1 : 0;
        _nameBox.Text = single?.Name ?? "{name} {kind}{n}";
        _hintLabel.MaximumSize = new Size(420, 0);

        _form.Section("Dev_SecInfo");
        _form.Row();
        _form.CheckField("ChanEdit_Name", _nameCheck, _nameBox, span: 3);
        _form.Row();
        _form.Full(_hintLabel);
        _form.Row();
        _form.CheckField("Field_Contact", _contactCheck, _contactBox, span: 3);

        if (single is not null)
        {
            _nameCheck.Checked = true;
        }

        Body.Controls.AddRange([_form.Panel, _headerLabel]);
        OkButton.Click += async (_, _) => await ApplyAsync();
        Localize();
    }

    public override void Localize()
    {
        Text = UiText.Get("ChanEdit_Title");
        _headerLabel.Text = UiText.Format("ChanEdit_Header", _count);
        _form.Localize();
        _hintLabel.Text = UiText.Get("ChanEdit_Hint");
        LocalizeButtons("Common_Apply");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }

    private async Task ApplyAsync()
    {
        var request = new ChannelEditRequest(
            _nameCheck.Checked ? _nameBox.Text : null,
            _contactCheck.Checked ? (_contactBox.SelectedIndex == 1 ? ContactType.NormallyClosed : ContactType.NormallyOpen) : null);
        if (request == new ChannelEditRequest(null, null))
        {
            ProblemLabel.Text = UiText.Get("BulkEdit_NothingSelected");
            return;
        }

        await RunAsync(() => _submit(request), _ => UiText.Get("Dev_TabChannels"));
    }
}

/// <summary>Thiết bị để chọn trong hộp Thêm kênh: hồ sơ (dải số kênh) và kênh đang có (gợi ý số trống).</summary>
internal sealed record ChannelDeviceChoice(Guid Id, string Name, string Label, DeviceProfile? Profile, IReadOnlyList<ChannelRecord> Channels);

/// <summary>
/// Thêm kênh (GD-02c): chọn thiết bị, DI / DO, dải số "Từ – Đến" (một hoặc nhiều kênh), tên theo mẫu, NO / NC. Số kênh đếm từ 0.
/// Hộp chỉ gợi ý dải hợp lệ theo hồ sơ; luật (ngoài dải, trùng) do <see cref="IDeviceCatalog.AddChannelsAsync"/> kiểm — lỗi hiện theo từng kênh, hộp vẫn mở.
/// </summary>
internal sealed class ChannelAddDialog : DeviceDialogBase
{
    internal const int MaxChannels = 256;
    private readonly IReadOnlyList<ChannelDeviceChoice> _devices;
    private readonly Func<IReadOnlyList<ChannelDraft>, Task<DeviceWriteResult>?> _submit;
    private readonly FormGrid _form = new();
    private readonly ComboBox _deviceBox = UiGrid.Combo(260);
    private readonly ComboBox _kindBox = UiGrid.Combo(120);
    private readonly ComboBox _contactBox = UiGrid.Combo(120);
    private readonly IntBox _fromBox = UiGrid.Number(0, 999);
    private readonly IntBox _toBox = UiGrid.Number(0, 999);
    private readonly TextBox _nameBox = UiGrid.Input(260);
    private readonly Label _rangeLabel = UiGrid.Label();
    private readonly Label _hintLabel = UiGrid.Label();

    public ChannelAddDialog(IReadOnlyList<ChannelDeviceChoice> devices, Guid? initialDevice,
        Func<IReadOnlyList<ChannelDraft>, Task<DeviceWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(600, 360), compact: true)
    {
        UiIcons.Set(OkButton, IconChar.Plus);
        _devices = devices;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        _deviceBox.Items.AddRange([.. devices.Select(d => d.Label)]);
        _kindBox.Items.AddRange(["DI", "DO"]);
        _contactBox.Items.AddRange(["NO", "NC"]);
        _kindBox.SelectedIndex = 0;
        _contactBox.SelectedIndex = 0;
        _nameBox.Text = "{kind}{n}";
        _rangeLabel.MaximumSize = new Size(440, 0);
        _hintLabel.MaximumSize = new Size(440, 0);

        _form.Section("Dev_SecInfo");
        _form.Row();
        _form.Field("Field_Device", _deviceBox, span: 3, required: true);
        _form.Row();
        _form.Field("Field_ChannelKind", _kindBox, required: true);
        _form.Field("Field_Contact", _contactBox, column: 2);
        _form.Row();
        _form.Field("ChanAdd_From", _fromBox, required: true);
        _form.Field("ChanAdd_To", _toBox, column: 2, required: true);
        _form.Row();
        _form.Full(_rangeLabel);
        _form.Row();
        _form.Field("ChanEdit_Name", _nameBox, span: 3);
        _form.Row();
        _form.Full(_hintLabel);
        Body.Controls.Add(_form.Panel);

        var initial = devices.ToList().FindIndex(d => d.Id == initialDevice);
        _deviceBox.SelectedIndex = devices.Count == 0 ? -1 : Math.Max(initial, 0);
        _deviceBox.SelectedIndexChanged += (_, _) => SuggestRange();
        _kindBox.SelectedIndexChanged += (_, _) => SuggestRange();
        _fromBox.ValueChanged += (_, _) => UpdateSummary();
        _toBox.ValueChanged += (_, _) => UpdateSummary();
        OkButton.Click += async (_, _) => await AddAsync();
        SuggestRange();
        Localize();
    }

    internal ChannelKind Kind => _kindBox.SelectedIndex == 1 ? ChannelKind.DigitalOutput : ChannelKind.DigitalInput;

    internal int From => (int)_fromBox.Value;

    internal int To => (int)_toBox.Value;

    internal bool CanAdd => OkButton.Enabled;

    /// <summary>Đặt dải (test).</summary>
    internal void SetRange(ChannelKind kind, int from, int to)
    {
        _kindBox.SelectedIndex = kind == ChannelKind.DigitalOutput ? 1 : 0;
        _fromBox.Value = from;
        _toBox.Value = to;
        UpdateSummary();
    }

    /// <summary>Kênh sẽ gửi đi (test xem tên theo mẫu, số kênh).</summary>
    internal IReadOnlyList<ChannelDraft> Drafts()
    {
        if (Selected is not { } device || From > To || To - From + 1 > MaxChannels)
        {
            return [];
        }

        var kind = Kind;
        var contact = _contactBox.SelectedIndex == 1 ? ContactType.NormallyClosed : ContactType.NormallyOpen;
        return [.. Enumerable.Range(From, To - From + 1).Select(n => new ChannelDraft(device.Id, kind, n,
            DeviceBatchGenerator.ApplyChannelTemplate(_nameBox.Text, device.Name, DeviceWorkbook.KindText(kind), n),
            contact))];
    }

    public override void Localize()
    {
        Text = UiText.Get("ChanAdd_Title");
        _form.Localize();
        _hintLabel.Text = UiText.Get("ChanEdit_Hint");
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
        UpdateSummary();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
    }

    private ChannelDeviceChoice? Selected => _deviceBox.SelectedIndex >= 0 && _deviceBox.SelectedIndex < _devices.Count ? _devices[_deviceBox.SelectedIndex] : null;

    /// <summary>Gợi ý số trống nhỏ nhất của loại kênh đang chọn (chỉ gợi ý — luật ở danh mục).</summary>
    private void SuggestRange()
    {
        var device = Selected;
        var used = device?.Channels.Where(c => c.Kind == Kind).Select(c => c.Index).ToHashSet() ?? [];
        var free = 0;
        while (used.Contains(free))
        {
            free++;
        }

        _fromBox.Value = free;
        _toBox.Value = free;
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var device = Selected;
        var kind = DeviceWorkbook.KindText(Kind);
        var count = device?.Profile is { } profile ? (Kind == ChannelKind.DigitalInput ? profile.DigitalInputs : profile.DigitalOutputs) : 0;
        var existing = device?.Channels.Where(c => c.Kind == Kind).Select(DeviceFormat.Channel).ToList() ?? [];
        _rangeLabel.ForeColor = UiTheme.TextSecondary;
        _rangeLabel.Text = device?.Profile is null || count == 0
            ? UiText.Get("ChanAdd_RangeUnknown")
            : UiText.Format("ChanAdd_Range", device.Profile.DisplayName, kind, count - 1,
                existing.Count == 0 ? UiText.Get("ChanAdd_None") : string.Join(", ", existing));

        var total = To - From + 1;
        string? error = device is null ? null
            : From > To ? UiText.Get("ChanAdd_Reversed")
            : total > MaxChannels ? UiText.Format("ChanAdd_TooMany", MaxChannels)
            : null;
        if (error is not null)
        {
            _rangeLabel.ForeColor = UiTheme.StatusAlarm;
            _rangeLabel.Text = error;
        }

        OkButton.Text = UiText.Format("ChanAdd_Create", Math.Max(total, 0));
        OkButton.Enabled = device is not null && error is null;
        ProblemLabel.Text = string.Empty;
    }

    private async Task AddAsync()
    {
        var drafts = Drafts();
        if (drafts.Count == 0 || !OkButton.Enabled)
        {
            return;
        }

        await RunAsync(() => _submit(drafts), p => p >= 0 && p < drafts.Count ? $"{DeviceWorkbook.KindText(drafts[p].Kind)}{drafts[p].Index}" : string.Empty);
    }
}

/// <summary>Xác nhận xoá kênh (GD-02c): xoá HẲN — nêu số kênh đang gắn vùng / luật; Enter không xoá.</summary>
internal sealed class DeleteChannelsDialog : DeviceDialogBase
{
    private const int MaxNames = 5;
    private readonly ChannelDeleteImpact _impact;
    private readonly IReadOnlyList<string> _names;
    private readonly IReadOnlyList<string> _rules;
    private readonly Label _questionLabel = new();
    private readonly Label _namesLabel = new();
    private readonly Label _impactCaption = UiGrid.Label();
    private readonly Label _impactLabel = new();
    private readonly Label _noteLabel = UiGrid.Label();
    private readonly FlowLayoutPanel _content = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };

    /// <param name="rules">Tên các luật bị xoá theo.</param>
    public DeleteChannelsDialog(ChannelDeleteImpact impact, IReadOnlyList<string> names, IReadOnlyList<string> rules, IUiErrorReporter errors)
        : base(errors, new Size(540, 280))
    {
        UiIcons.Set(OkButton, IconChar.TrashCan);
        _impact = impact;
        _names = names;
        _rules = rules;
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
        _noteLabel.ForeColor = UiTheme.StatusTrouble;
        _noteLabel.Margin = new Padding(0, 6, 0, 0);
        _content.Controls.AddRange([_questionLabel, _namesLabel, _impactCaption, _impactLabel, _noteLabel]);
        Body.Controls.Add(_content);

        // Nút đỏ "Xoá n kênh" sát phải; không đặt AcceptButton: Enter không được xoá
        OkStyle = b => UiTheme.StyleDanger(b, filled: true);
        ApplyOkStyle();
        OkButton.DialogResult = DialogResult.OK;
        AcceptButton = null;

        // Chưa biết luật nào mất theo thì chưa cho xoá (LCB-03); lõi cũng từ chối
        OkButton.Enabled = !impact.IsUnknown;
        _impactLabel.ForeColor = impact.IsUnknown ? UiTheme.StatusTrouble : UiTheme.TextPrimary;
        Localize();
    }

    internal string ImpactText => _impactLabel.Text;

    internal bool CanDelete => OkButton.Enabled;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var content = _content.GetPreferredSize(new Size(Body.ClientSize.Width, 0)).Height;
        ClientSize = new Size(ClientSize.Width, Padding.Vertical + content + ProblemLabel.Height + ButtonBar.Height + LogicalToDeviceUnits(8));
    }

    public override void Localize()
    {
        Text = UiText.Get("ChanDel_Title");
        _questionLabel.Text = UiText.Format("ChanDel_Question", _impact.Channels);
        _namesLabel.Text = string.Join(", ", _names.Take(MaxNames))
            + (_names.Count > MaxNames ? " " + UiText.Format("ChanDel_AndMore", _names.Count - MaxNames) : string.Empty);
        _impactCaption.Text = UiText.Get("Delete_ImpactCaption");
        var rules = string.Join(", ", _rules.Take(MaxNames)) + (_rules.Count > MaxNames ? " " + UiText.Format("Rule_AndMore", _rules.Count - MaxNames) : string.Empty);
        _impactLabel.Text = (_impact is { RulesDeleted: { } deleted, RulesLosingOutputs: { } losing }
            ? $"•  {UiText.Format("ChanDel_RulesDeleted", deleted)}{(rules.Length > 0 ? ": " + rules : string.Empty)}{Environment.NewLine}•  {UiText.Format("ChanDel_RulesLosingOutputs", losing)}"
            : "•  " + UiText.Get("ChanDel_RulesUnknown"))
            // Chưa biết số mục bản đồ ⇒ "?", không chặn xoá
            + $"{Environment.NewLine}•  {UiText.Format("ChanDel_MapItems", (object?)_impact.MapItems ?? "?")}";
        _noteLabel.Text = UiText.Get("ChanDel_Note");
        OkButton.Text = UiText.Format("ChanDel_Confirm", _impact.Channels);
        CancelButtonControl.Text = UiText.Get("Common_Cancel");
    }
}
