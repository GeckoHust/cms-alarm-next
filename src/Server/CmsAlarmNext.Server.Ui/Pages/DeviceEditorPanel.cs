using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Nội dung form thêm / sửa thiết bị (bản gọn, chủ dự án duyệt 2026-11-21): nhãn bên trái cùng dòng với ô nhập (cột nhãn căn phải),
/// mỗi hàng hai cặp trường khi trường ngắn; 4 nhóm Thông tin / Kết nối / Vị trí / Khác; trường bắt buộc có dấu *; lỗi hiện ngay dưới ô;
/// nút Huỷ / Lưu căn phải (Lưu là nút chính).
/// Chỉ thu dữ liệu nhập và hiện lỗi; lưu / kiểm tra kết nối do nơi chứa gọi qua <see cref="IDeviceCatalog"/>.
/// </summary>
internal sealed class DeviceEditorPanel : UserControl
{
    private readonly IReadOnlyList<DeviceProfile> _profiles;
    private readonly Dictionary<DeviceField, (Label Caption, Label Error)> _fields = [];
    private readonly List<(Label Label, string Key, bool Required)> _captions = [];
    private readonly List<(SectionLine Line, string Key)> _sections = [];
    private readonly Label _msLabel = UiGrid.Label();
    private int _row;
    private readonly TextBox _nameBox = UiGrid.Input(200);
    private readonly TextBox _codeBox = UiGrid.Input(200);
    private readonly ComboBox _profileBox = UiGrid.Combo(200);
    private readonly TextBox _hostBox = UiGrid.Input(200);
    private readonly IntBox _portBox = UiGrid.Number(1, 65535);
    private readonly IntBox _unitBox = UiGrid.Number(0, 247);
    private readonly ComboBox _siteBox = UiGrid.Combo(200, editable: true);
    private readonly ComboBox _areaBox = UiGrid.Combo(200, editable: true);
    private readonly IntBox _pollBox = UiGrid.Number(100, 60000, increment: 100);
    private readonly CheckBox _enabledBox = UiGrid.Check();
    private readonly TextBox _noteBox = UiGrid.Input(200);
    private readonly Label _channelsLabel = UiGrid.Label();
    private readonly Label _generalErrorLabel = new();
    private readonly Label _testLabel = new();
    private readonly Button _testButton = UiGrid.Button();
    private readonly Button _cancelButton = UiGrid.Button();
    private DeviceDraft? _original;
    private int _profileIndex = -1;
    private TableLayoutPanel _body = null!;
    private FlowLayoutPanel _footer = null!;

    public DeviceEditorPanel(IReadOnlyList<DeviceProfile> profiles)
    {
        _profiles = profiles;
        BackColor = UiTheme.CardBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;

        _profileBox.Items.AddRange([.. profiles.Select(p => p.DisplayName)]);
        _profileBox.SelectedIndexChanged += ProfileBox_SelectedIndexChanged;
        _noteBox.Multiline = true;
        _noteBox.AcceptsReturn = true;
        _noteBox.Height = 44;
        _enabledBox.ForeColor = UiTheme.TextPrimary;
        UiTheme.StyleSecondary(_testButton);
        UiTheme.StyleSecondary(_cancelButton);
        UiTheme.StylePrimary(SaveButton);
        UiIcons.Set(SaveButton, IconChar.FloppyDisk);
        UiIcons.Set(_cancelButton, IconChar.Xmark);
        UiIcons.Set(_testButton, IconChar.PlugCircleCheck);
        SaveButton.MinimumSize = new Size(90, 0);
        _cancelButton.MinimumSize = new Size(90, 0);

        // Lưới 4 cột: [nhãn][ô nhập][nhãn][ô nhập]; nội dung cuộn được nếu màn hình thấp, chân form cố định ở dưới
        var body = _body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            AutoScroll = true,
            Padding = new Padding(14, 4, 18, 8),
            BackColor = UiTheme.CardBackground,
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        Section("Dev_SecInfo");
        var row = NextRow();
        var nameCaption = Caption(row, 0, "Dev_FieldName", required: true);
        Place(_nameBox, row, 1, 3);
        Errors((1, 3, nameCaption, [DeviceField.Name]));

        row = NextRow();
        var codeCaption = Caption(row, 0, "Field_Code", required: true);
        Place(_codeBox, row, 1);
        var profileCaption = Caption(row, 2, "Field_Profile", required: true);
        Place(_profileBox, row, 3);
        Errors((1, 1, codeCaption, [DeviceField.Code]), (3, 1, profileCaption, [DeviceField.Profile]));

        Section("Dev_SecConnection");
        row = NextRow();
        var hostCaption = Caption(row, 0, "Field_Host", required: true);
        Place(_hostBox, row, 1);
        var portCaption = Caption(row, 2, "Dev_PortUnit", required: false);
        var portUnit = Pair(_portBox, _unitBox);
        Place(portUnit, row, 3);
        Errors((1, 1, hostCaption, [DeviceField.Host]), (3, 1, portCaption, [DeviceField.Port, DeviceField.UnitId]));

        row = NextRow();
        var testRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 1, 0, 2) };
        _testButton.Margin = new Padding(0, 0, 10, 0);
        _testLabel.AutoSize = true;
        _testLabel.Margin = new Padding(0, 6, 0, 0);
        _testLabel.MaximumSize = new Size(300, 0);
        _testLabel.UseMnemonic = false;
        testRow.Controls.AddRange([_testButton, _testLabel]);
        Place(testRow, row, 1, 3, fill: false);

        Section("Dev_SecLocation");
        row = NextRow();
        var siteCaption = Caption(row, 0, "Field_Site", required: false);
        Place(_siteBox, row, 1);
        var areaCaption = Caption(row, 2, "Field_Area", required: false);
        Place(_areaBox, row, 3);
        Errors((1, 1, siteCaption, [DeviceField.Site]), (3, 1, areaCaption, [DeviceField.Area]));

        Section("Dev_SecOther");
        row = NextRow();
        var pollCaption = Caption(row, 0, "Dev_PollShort", required: false);
        _msLabel.Margin = new Padding(6, 6, 0, 0);
        var poll = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        poll.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        poll.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _pollBox.Dock = DockStyle.Fill;
        _pollBox.Margin = Padding.Empty;
        poll.Controls.Add(_pollBox, 0, 0);
        poll.Controls.Add(_msLabel, 1, 0);
        Place(poll, row, 1);
        _enabledBox.Margin = new Padding(12, 5, 0, 0);
        body.Controls.Add(_enabledBox, 2, row);
        body.SetColumnSpan(_enabledBox, 2);
        Errors((1, 1, pollCaption, [DeviceField.PollInterval]));

        row = NextRow();
        var noteCaption = Caption(row, 0, "Field_Note", required: false);
        noteCaption.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        noteCaption.Margin = new Padding(0, 6, 8, 0);
        Place(_noteBox, row, 1, 3);
        Errors((1, 3, noteCaption, [DeviceField.Note]));

        row = NextRow();
        _channelsLabel.Margin = new Padding(0, 2, 0, 2);
        body.Controls.Add(_channelsLabel, 1, row);
        body.SetColumnSpan(_channelsLabel, 3);

        row = NextRow();
        _generalErrorLabel.AutoSize = true;
        _generalErrorLabel.MaximumSize = new Size(460, 0);
        _generalErrorLabel.ForeColor = UiTheme.StatusAlarm;
        _generalErrorLabel.UseMnemonic = false;
        _generalErrorLabel.Visible = false;
        _generalErrorLabel.Margin = new Padding(0, 4, 0, 0);
        body.Controls.Add(_generalErrorLabel, 1, row);
        body.SetColumnSpan(_generalErrorLabel, 3);

        var footer = _footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(18, 10, 12, 10),
            BackColor = UiTheme.PageBackground,
        };
        SaveButton.Margin = new Padding(6, 0, 0, 0);
        _cancelButton.Margin = new Padding(6, 0, 0, 0);
        footer.Controls.AddRange([SaveButton, _cancelButton]);
        var footerLine = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = UiTheme.GridLine };

        SaveButton.Click += (_, _) => SaveRequested?.Invoke(this, EventArgs.Empty);
        _cancelButton.Click += (_, _) => CancelRequested?.Invoke(this, EventArgs.Empty);
        _testButton.Click += (_, _) => TestRequested?.Invoke(this, EventArgs.Empty);

        Controls.Add(body);
        Controls.Add(footerLine);
        Controls.Add(footer);
    }

    public event EventHandler? SaveRequested;

    public event EventHandler? CancelRequested;

    public event EventHandler? TestRequested;

    /// <summary>Nội dung cao lên / thấp xuống (hiện lỗi, kết quả kiểm tra) — form tự đổi chiều cao, không để thanh cuộn.</summary>
    public event EventHandler? ContentHeightChanged;

    /// <summary>Bỏ bôi đen chữ trong ô chọn gõ được (WinForms tự chọn hết chữ khi điền / khi form hiện).</summary>
    public void ClearComboSelection()
    {
        foreach (var combo in new[] { _siteBox, _areaBox })
        {
            combo.SelectionStart = combo.Text.Length;
            combo.SelectionLength = 0;
        }
    }

    /// <summary>Chiều cao vừa đủ nội dung (form tự co theo, không thừa khoảng trống dưới).</summary>
    internal int PreferredContentHeight =>
        _body.GetPreferredSize(new Size(Math.Max(1, ClientSize.Width), 0)).Height + _footer.Height + 1;

    /// <summary>Nút Lưu (nơi chứa đặt làm AcceptButton).</summary>
    internal Button SaveButton { get; } = UiGrid.Button();

    /// <summary>Thiết bị đang sửa (null = đang thêm mới).</summary>
    public Guid? EditingId { get; private set; }

    public long EditingRevision { get; private set; }

    public bool IsDirty => Visible && _original is not null && Read() != _original;

    /// <summary>Mã thiết bị lúc mở (tiêu đề "Sửa thiết bị …" không đổi theo chữ đang gõ).</summary>
    public string OriginalCode => _original?.Code ?? string.Empty;

    public void SetChoices(IReadOnlyList<string> sites, IReadOnlyList<string> areas)
    {
        ReplaceItems(_siteBox, sites);
        ReplaceItems(_areaBox, areas);
    }

    /// <summary>Mở để thêm mới, điền sẵn theo <paramref name="template"/> (nhân bản) hoặc mặc định của hồ sơ đầu tiên.</summary>
    public void BeginAdd(DeviceDraft? template)
    {
        EditingId = null;
        EditingRevision = 0;
        var profile = _profiles[0];
        Fill(template ?? new DeviceDraft(string.Empty, string.Empty, profile.Id, string.Empty, profile.DefaultPort, 1,
            string.Empty, string.Empty, true, 500, string.Empty));
        ActiveControl = _nameBox;
    }

    public void BeginEdit(DeviceRecord device)
    {
        EditingId = device.Id;
        EditingRevision = device.Revision;
        Fill(device.Settings);
        ActiveControl = _nameBox;
    }

    public DeviceDraft Read() => new(
        _codeBox.Text,
        _nameBox.Text,
        _profileBox.SelectedIndex >= 0 ? _profiles[_profileBox.SelectedIndex].Id : string.Empty,
        _hostBox.Text,
        (int)_portBox.Value,
        (int)_unitBox.Value,
        _siteBox.Text,
        _areaBox.Text,
        _enabledBox.Checked,
        (int)_pollBox.Value,
        _noteBox.Text);

    /// <summary>Lỗi có trường ⇒ hiện ngay dưới ô đó (nhãn đỏ); lỗi không gắn trường ⇒ dòng chung cuối form.</summary>
    public void ShowProblems(IEnumerable<DeviceProblem> problems)
    {
        var list = problems.ToList();
        foreach (var group in _fields.GroupBy(kv => kv.Value.Error))
        {
            var fields = group.Select(kv => kv.Key).ToHashSet();
            var messages = list.Where(p => p.Field is { } f && fields.Contains(f)).Select(p => UiText.Get("DevIssue_" + p.Issue)).Distinct().ToList();
            group.Key.Text = string.Join("; ", messages);
            group.Key.Visible = messages.Count > 0;
            group.First().Value.Caption.ForeColor = messages.Count > 0 ? UiTheme.StatusAlarm : UiTheme.TextSecondary;
        }

        var general = list.Where(p => p.Field is null || !_fields.ContainsKey(p.Field.Value)).Select(DeviceFormat.Problem).ToList();
        _generalErrorLabel.Text = string.Join(Environment.NewLine, general);
        _generalErrorLabel.Visible = general.Count > 0;
        ContentHeightChanged?.Invoke(this, EventArgs.Empty);
        var first = list.FirstOrDefault(p => p.Field is { } f && _fields.ContainsKey(f))?.Field;
        if (first is { } focus)
        {
            FocusField(focus);
        }
    }

    public void ShowTestResult(string text, Color color)
    {
        _testLabel.ForeColor = color;
        _testLabel.Text = text;
        ContentHeightChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetBusy(bool busy)
    {
        SaveButton.Enabled = !busy;
        _testButton.Enabled = !busy;
    }

    public void Localize()
    {
        foreach (var (line, key) in _sections)
        {
            line.Text = UiText.Get(key);
        }

        foreach (var (label, key, required) in _captions)
        {
            label.Text = UiText.Get(key) + (required ? " *" : string.Empty);
        }

        _msLabel.Text = UiText.Get("Dev_UnitMs");

        _enabledBox.Text = UiText.Get("Dev_EnabledHint");
        SaveButton.Text = UiText.Get("Common_Save");
        _cancelButton.Text = UiText.Get("Common_Cancel");
        _testButton.Text = UiText.Get("Dev_TestConnection");
        UpdateChannelsLabel();
    }

    private void Fill(DeviceDraft draft)
    {
        var index = _profiles.ToList().FindIndex(p => string.Equals(p.Id, draft.ProfileId, StringComparison.OrdinalIgnoreCase));
        _profileIndex = -1;
        _profileBox.SelectedIndex = Math.Max(index, 0);
        _profileIndex = _profileBox.SelectedIndex;
        _codeBox.Text = draft.Code;
        _nameBox.Text = draft.Name;
        _hostBox.Text = draft.Host;
        _portBox.Value = Math.Clamp(draft.Port, (int)_portBox.Minimum, (int)_portBox.Maximum);
        _unitBox.Value = Math.Clamp(draft.UnitId, (int)_unitBox.Minimum, (int)_unitBox.Maximum);
        _siteBox.Text = draft.Site;
        _areaBox.Text = draft.Area;
        _pollBox.Value = Math.Clamp(draft.PollIntervalMs, (int)_pollBox.Minimum, (int)_pollBox.Maximum);
        _enabledBox.Checked = draft.Enabled;
        _noteBox.Text = draft.Note;
        _original = Read();
        ShowProblems([]);
        ShowTestResult(string.Empty, UiTheme.TextSecondary);
        SetBusy(false);
        Visible = true;
        Localize();
        ClearComboSelection();
    }

    private int NextRow()
    {
        _body.RowCount = ++_row;
        return _row - 1;
    }

    /// <summary>Tiêu đề nhóm: chữ nhỏ màu nhấn + đường kẻ, chiếm cả 4 cột.</summary>
    private void Section(string key)
    {
        var row = NextRow();
        var line = new SectionLine { Dock = DockStyle.Fill, Margin = new Padding(0, row == 0 ? 2 : 10, 0, 2) };
        _sections.Add((line, key));
        _body.Controls.Add(line, 0, row);
        _body.SetColumnSpan(line, 4);
    }

    /// <summary>Nhãn căn phải, cùng dòng với ô nhập. Cột 2 (cặp thứ hai) có lề trái để tách với ô bên trái.</summary>
    private Label Caption(int row, int column, string key, bool required)
    {
        var label = UiGrid.Label();
        label.Anchor = AnchorStyles.Right;
        label.TextAlign = ContentAlignment.MiddleRight;
        label.Margin = new Padding(column == 0 ? 0 : 14, 3, 8, 3);
        _captions.Add((label, key, required));
        _body.Controls.Add(label, column, row);
        return label;
    }

    private void Place(Control input, int row, int column, int span = 1, bool fill = true)
    {
        if (fill)
        {
            input.Dock = DockStyle.Fill;
            input.Margin = new Padding(0, 3, 0, 3);
        }

        _body.Controls.Add(input, column, row);
        if (span > 1)
        {
            _body.SetColumnSpan(input, span);
        }
    }

    /// <summary>Hai ô nhỏ cạnh nhau trong một ô lưới (Port / Unit).</summary>
    private static TableLayoutPanel Pair(Control left, Control right)
    {
        var pair = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        left.Dock = DockStyle.Fill;
        right.Dock = DockStyle.Fill;
        left.Margin = new Padding(0, 0, 4, 0);
        right.Margin = new Padding(4, 0, 0, 0);
        pair.Controls.Add(left, 0, 0);
        pair.Controls.Add(right, 1, 0);
        return pair;
    }

    /// <summary>Hàng lỗi ngay dưới hàng ô nhập (ẩn khi không có lỗi nên không chiếm chỗ); thụt thẳng cột ô nhập.</summary>
    private void Errors(params (int Column, int Span, Label Caption, DeviceField[] Fields)[] cells)
    {
        var row = NextRow();
        foreach (var (column, span, caption, fields) in cells)
        {
            var error = new Label
            {
                AutoSize = true,
                ForeColor = UiTheme.StatusAlarm,
                Visible = false,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, 2),
                MaximumSize = new Size(span > 1 ? 440 : 200, 0),
            };
            _body.Controls.Add(error, column, row);
            if (span > 1)
            {
                _body.SetColumnSpan(error, span);
            }

            foreach (var field in fields)
            {
                _fields[field] = (caption, error);
            }
        }

    }

    private void FocusField(DeviceField field)
    {
        Control? target = field switch
        {
            DeviceField.Name => _nameBox,
            DeviceField.Code => _codeBox,
            DeviceField.Profile => _profileBox,
            DeviceField.Host => _hostBox,
            DeviceField.Port => _portBox,
            DeviceField.UnitId => _unitBox,
            DeviceField.Site => _siteBox,
            DeviceField.Area => _areaBox,
            DeviceField.PollInterval => _pollBox,
            DeviceField.Note => _noteBox,
            _ => null,
        };
        target?.Focus();
    }

    private void ProfileBox_SelectedIndexChanged(object? sender, EventArgs e)
    {
        // Đổi hồ sơ: cổng đang là mặc định của hồ sơ cũ thì đổi theo hồ sơ mới
        if (_profileIndex >= 0 && _profileBox.SelectedIndex >= 0 && _portBox.Value == _profiles[_profileIndex].DefaultPort)
        {
            _portBox.Value = _profiles[_profileBox.SelectedIndex].DefaultPort;
        }

        _profileIndex = _profileBox.SelectedIndex;
        UpdateChannelsLabel();
    }

    private void UpdateChannelsLabel()
    {
        var profile = _profileBox.SelectedIndex >= 0 ? _profiles[_profileBox.SelectedIndex] : null;
        _channelsLabel.Text = profile is null ? string.Empty : UiText.Format("Dev_ChannelsByProfile", profile.DigitalInputs, profile.DigitalOutputs);
    }

    private static void ReplaceItems(ComboBox combo, IReadOnlyList<string> items)
    {
        var text = combo.Text;
        combo.BeginUpdate();
        combo.Items.Clear();
        combo.Items.AddRange([.. items]);
        combo.EndUpdate();
        combo.Text = text;
    }
}
