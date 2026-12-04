using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.VisualStyles;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Một kênh để chọn vào luật (thiết bị chưa xoá).</summary>
internal sealed record PointChoice(
    Guid DeviceId, int Index, string Device, string Address, string Channel, string Name, ContactType Contact, Guid? SiteId, string Site, bool DeviceEnabled)
{
    public InputRef Input => new(DeviceId, Index);

    public OutputRef Output => new(DeviceId, Index);

    /// <summary>"DI0 · Cửa chính".</summary>
    public string ChannelText => Name.Length == 0 || Name == Channel ? Channel : $"{Channel} · {Name}";

    /// <summary>Mọi kênh loại này, xếp theo tên thiết bị rồi số kênh.</summary>
    public static List<PointChoice> Load(IDeviceCatalog catalog, ChannelKind kind)
    {
        var devices = catalog.GetDevices().Where(d => !d.Deleted).ToDictionary(d => d.Id);
        var sites = catalog.GetSites().ToDictionary(s => s.Id);
        return
        [
            .. catalog.GetChannels()
                .Where(c => c.Kind == kind && devices.ContainsKey(c.DeviceId))
                .Select(c => (Channel: c, devices[c.DeviceId].Settings))
                .OrderBy(x => x.Settings.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.Channel.DeviceId).ThenBy(x => x.Channel.Index)
                .Select(x => new PointChoice(
                    x.Channel.DeviceId, x.Channel.Index, x.Settings.Name, DeviceFormat.Address(x.Settings), DeviceFormat.Channel(x.Channel), x.Channel.Name, x.Channel.Contact,
                    x.Settings.SiteId, x.Settings.SiteId is null ? SitePicker.LocalText : SitePicker.NameOf(sites, x.Settings.SiteId), x.Settings.Enabled)),
        ];
    }
}

/// <summary>Ô giờ <c>HH:mm:ss</c> (gõ <c>22:00</c> cũng được). Chữ không phải giờ ⇒ <see cref="Time"/> null — nơi dùng phải coi là sai, không phải "không đặt giờ".</summary>
internal sealed class TimeBox : TextBox
{
    private static readonly string[] Formats = ["HH:mm:ss", "H:mm:ss", "HH:mm", "H:mm"];

    public TimeBox()
    {
        UiTheme.StyleInput(this);
        MaxLength = 8;
        PlaceholderText = "HH:mm:ss";
        Width = 76;
        TextAlign = HorizontalAlignment.Center;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TimeOnly? Time
    {
        get => TimeOnly.TryParseExact(Text.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
        set => Text = value is { } time ? RuleFormat.FullTime(time) : string.Empty;
    }

    protected override void OnLeave(EventArgs e)
    {
        if (Time is { } time)
        {
            Time = time;
        }

        base.OnLeave(e);
    }
}

/// <summary>Cả ngày / Từ–đến (kế hoạch luật cảnh báo mục 3.2). Đang ở Từ–đến mà ô trống, sai hoặc bằng nhau ⇒ giá trị không hợp lệ, không bao giờ rơi về "cả ngày".</summary>
internal sealed class ActiveTimeEditor : FlowLayoutPanel
{
    private static readonly TimeOnly DefaultFrom = new(22, 0, 0);
    private static readonly TimeOnly DefaultTo = new(6, 0, 0);

    private readonly RadioButton _allDay = new() { AutoSize = true, Checked = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 4, 14, 0) };
    private readonly RadioButton _range = new() { AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 4, 6, 0) };
    private readonly TimeBox _from = new() { Enabled = false, Margin = new Padding(0, 3, 6, 3) };
    private readonly TimeBox _to = new() { Enabled = false, Margin = new Padding(0, 3, 10, 3) };
    private readonly Label _toLabel = UiGrid.Label(secondary: false);
    private readonly Label _hint = UiGrid.Label();

    public ActiveTimeEditor()
    {
        AutoSize = true;
        WrapContents = false;
        BackColor = UiTheme.CardBackground;
        _toLabel.Margin = new Padding(0, 7, 6, 0);
        _hint.Margin = new Padding(0, 7, 0, 0);
        Controls.AddRange([_allDay, _range, _from, _toLabel, _to, _hint]);
        _allDay.CheckedChanged += (_, _) =>
        {
            if (_range.Checked && _from.Text.Length == 0 && _to.Text.Length == 0)
            {
                (_from.Time, _to.Time) = (DefaultFrom, DefaultTo);
            }

            _from.Enabled = _to.Enabled = _range.Checked;
            OnValueChanged();
        };
        _from.TextChanged += (_, _) => OnValueChanged();
        _to.TextChanged += (_, _) => OnValueChanged();
    }

    public event EventHandler? ValueChanged;

    /// <summary>Giá trị đang nhập; không hợp lệ thì thiếu một đầu hoặc hai đầu bằng nhau để lõi từ chối (<see cref="ActiveTime.IsValid"/> false).</summary>
    public ActiveTime Value
    {
        get
        {
            if (_allDay.Checked)
            {
                return ActiveTime.AllDay;
            }

            return _from.Time is { } from && _to.Time is { } to ? new ActiveTime(from, to) : new ActiveTime(TimeOnly.MinValue, null);
        }
    }

    internal string HintText => _hint.Text;

    /// <summary>Đặt giá trị; giờ đã nhập được giữ khi chuyển về Cả ngày.</summary>
    public void Set(ActiveTime value)
    {
        if (value.IsAllDay)
        {
            _allDay.Checked = true;
        }
        else
        {
            (_from.Time, _to.Time) = (value.From, value.To);
            _range.Checked = true;
        }

        OnValueChanged();
    }

    /// <summary>Nhập như người dùng gõ (test).</summary>
    internal void Type(string from, string to)
    {
        _range.Checked = true;
        (_from.Text, _to.Text) = (from, to);
    }

    internal void SelectRange() => _range.Checked = true;

    internal (string From, string To) Texts => (_from.Text, _to.Text);

    public void Localize()
    {
        _allDay.Text = UiText.Get("Rule_AllDay");
        _range.Text = UiText.Get("Rule_TimeFrom");
        _toLabel.Text = UiText.Get("Rule_TimeTo");
        UpdateHint();
    }

    private void OnValueChanged()
    {
        UpdateHint();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateHint()
    {
        var value = Value;
        (_hint.Text, _hint.ForeColor) = !value.IsValid ? (UiText.Get("RuleIssue_ActiveTimeInvalid"), UiTheme.StatusAlarm)
            : value is { From: { } from, To: { } to } && from > to ? (UiText.Format("Rule_OverMidnight", RuleFormat.FullTime(to)), UiTheme.TextSecondary)
            : (string.Empty, UiTheme.TextSecondary);
    }
}

/// <summary>
/// Chọn đầu vào bằng hai ô Thiết bị → Kênh DI (gõ chữ đầu để nhảy tới) và nút Tìm… (tìm theo mọi chữ). Không tự chọn kênh đầu tiên. Chưa đọc được danh mục thiết bị ⇒ giữ nguyên đầu
/// vào cũ, không đổi được.
/// </summary>
internal sealed class InputPicker
{
    private readonly List<PointChoice> _points = [];
    private bool _filling;

    private sealed record DeviceItem(Guid Id, string Text)
    {
        public override string ToString() => Text;
    }

    private sealed record ChannelItem(int Index, string Text)
    {
        public override string ToString() => Text;
    }

    public InputPicker()
    {
        UiTheme.StyleSecondary(FindButton);
        UiIcons.Set(FindButton, IconChar.MagnifyingGlass);
        FindButton.Margin = new Padding(6, 0, 0, 0);
        ChannelBox.Dock = DockStyle.Fill;
        ChannelBox.Margin = new Padding(0, 1, 0, 0);
        ChannelCell = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty, BackColor = UiTheme.CardBackground };
        ChannelCell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ChannelCell.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ChannelCell.Controls.Add(ChannelBox, 0, 0);
        ChannelCell.Controls.Add(FindButton, 1, 0);
        DeviceBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling)
            {
                FillChannels(null);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
        ChannelBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public event EventHandler? Changed;

    public ComboBox DeviceBox { get; } = UiGrid.Combo(200);

    public ComboBox ChannelBox { get; } = UiGrid.Combo(200);

    public Button FindButton { get; } = UiGrid.Button();

    public TableLayoutPanel ChannelCell { get; }

    public IReadOnlyList<PointChoice> Points => _points;

    /// <summary>Đầu vào đang chọn; null = chưa chọn đủ thiết bị và kênh.</summary>
    public InputRef? Selected =>
        DeviceBox.SelectedItem is DeviceItem device && ChannelBox.SelectedItem is ChannelItem channel ? new InputRef(device.Id, channel.Index) : null;

    /// <summary>Nạp danh mục, chọn <paramref name="current"/>. Thiết bị / kênh đang dùng mà đã xoá hoặc không còn vẫn giữ trong danh sách để không âm thầm đổi đầu vào.</summary>
    public void Load(IDeviceCatalog catalog, bool loaded, InputRef? current, Func<InputRef, Lookup<PointInfo>> find)
    {
        _filling = true;
        try
        {
            _points.Clear();
            DeviceBox.BeginUpdate();
            DeviceBox.Items.Clear();
            ChannelBox.Items.Clear();
            DeviceBox.Enabled = ChannelBox.Enabled = loaded;
            if (!loaded)
            {
                // Không đọc được thì chỉ hiện đầu vào cũ
                if (current is { } input)
                {
                    DeviceBox.Items.Add(new DeviceItem(input.DeviceId, UiText.Get("Rule_DeviceNotRead")));
                    ChannelBox.Items.Add(new ChannelItem(input.Index, $"DI{input.Index}"));
                    DeviceBox.SelectedIndex = ChannelBox.SelectedIndex = 0;
                }

                DeviceBox.EndUpdate();
                return;
            }

            _points.AddRange(PointChoice.Load(catalog, ChannelKind.DigitalInput));
            var devices = catalog.GetDevices().Where(d => !d.Deleted).OrderBy(d => d.Settings.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.Id).ToList();
            var duplicated = devices.GroupBy(d => d.Settings.Name, StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key)
                .ToHashSet(StringComparer.CurrentCultureIgnoreCase);
            DeviceBox.Items.AddRange([.. devices.Select(d =>
                new DeviceItem(d.Id, duplicated.Contains(d.Settings.Name) ? $"{d.Settings.Name} — {DeviceFormat.Address(d.Settings)}" : d.Settings.Name))]);
            if (current is { } used)
            {
                if (devices.All(d => d.Id != used.DeviceId))
                {
                    var name = find(used).Value is { } point ? $"{point.DeviceName} ({UiText.Get("Rule_Deleted")})" : UiText.Get("Rule_Gone");
                    DeviceBox.Items.Add(new DeviceItem(used.DeviceId, name));
                }

                DeviceBox.SelectedItem = DeviceBox.Items.OfType<DeviceItem>().First(d => d.Id == used.DeviceId);
                FillChannels(used);
            }

            DeviceBox.EndUpdate();
        }
        finally
        {
            _filling = false;
        }
    }

    /// <summary>Chọn một kênh có trong danh mục (hộp Tìm, test).</summary>
    public void Select(InputRef input)
    {
        if (DeviceBox.Items.OfType<DeviceItem>().FirstOrDefault(d => d.Id == input.DeviceId) is not { } device)
        {
            return;
        }

        _filling = true;
        try
        {
            DeviceBox.SelectedItem = device;
            FillChannels(null);
            ChannelBox.SelectedItem = ChannelBox.Items.OfType<ChannelItem>().FirstOrDefault(c => c.Index == input.Index);
        }
        finally
        {
            _filling = false;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Chỉ chọn thiết bị (test).</summary>
    internal void SelectDevice(Guid deviceId) => DeviceBox.SelectedItem = DeviceBox.Items.OfType<DeviceItem>().First(d => d.Id == deviceId);

    private void FillChannels(InputRef? selected)
    {
        var filling = _filling;
        _filling = true;
        try
        {
            ChannelBox.BeginUpdate();
            ChannelBox.Items.Clear();
            if (DeviceBox.SelectedItem is DeviceItem device)
            {
                ChannelBox.Items.AddRange([.. _points.Where(p => p.DeviceId == device.Id)
                    .Select(p => new ChannelItem(p.Index, $"{p.ChannelText} ({DeviceFormat.Contact(p.Contact)})"))]);
            }

            if (selected is { } input)
            {
                var item = ChannelBox.Items.OfType<ChannelItem>().FirstOrDefault(c => c.Index == input.Index);
                if (item is null)
                {
                    item = new ChannelItem(input.Index, $"DI{input.Index} ({UiText.Get("Rule_Gone")})");
                    ChannelBox.Items.Add(item);
                }

                ChannelBox.SelectedItem = item;
            }

            ChannelBox.EndUpdate();
        }
        finally
        {
            _filling = filling;
        }
    }
}

/// <summary>Vẽ ô tích + chữ trong lưới chỉ đọc (lưới ảo không dùng cột ô tích sửa được).</summary>
internal static class CheckCell
{
    public static void Paint(DataGridViewCellPaintingEventArgs e, bool isChecked, string text, Font font, Color color, int gap)
    {
        if (e.Graphics is null)
        {
            return;
        }

        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var state = isChecked ? CheckBoxState.CheckedNormal : CheckBoxState.UncheckedNormal;
        var glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
        var left = text.Length == 0 ? e.CellBounds.X + ((e.CellBounds.Width - glyph.Width) / 2) : e.CellBounds.X + gap;
        CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(left, e.CellBounds.Y + ((e.CellBounds.Height - glyph.Height) / 2)), state);
        if (text.Length > 0)
        {
            var textLeft = left + glyph.Width + gap;
            TextRenderer.DrawText(e.Graphics, text, font, new Rectangle(textLeft, e.CellBounds.Y, Math.Max(0, e.CellBounds.Right - textLeft), e.CellBounds.Height), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        e.Handled = true;
    }
}

/// <summary>Danh sách ngắn các mục đã chọn (camera, output, người nhận cần bớt) với nút Thêm / Bỏ; cột phải là lý do cần xem lại.</summary>
internal sealed class RefList<T> : UserControl
    where T : notnull
{
    private readonly Func<T, (string Name, string Review)> _describe;
    private readonly Func<int, string>? _countText;
    private readonly List<T> _items = [];
    private readonly DataGridView _grid = UiGrid.Create();
    private readonly Button _addButton = UiGrid.Button();
    private readonly Button _removeButton = UiGrid.Button();
    private readonly Label _countLabel = UiGrid.Label();

    /// <param name="countText">Chữ đếm dưới nút ("2 / 4"); null = không hiện.</param>
    public RefList(Func<T, (string Name, string Review)> describe, int height, Func<int, string>? countText = null)
    {
        _describe = describe;
        _countText = countText;
        BackColor = UiTheme.CardBackground;
        MinimumSize = new Size(0, height);
        Height = height;
        Dock = DockStyle.Fill;
        _grid.ColumnHeadersVisible = false;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.Columns.AddRange(UiGrid.Column("name", 60), UiGrid.Column("review", 40));
        _grid.Columns["review"]!.DefaultCellStyle.ForeColor = UiTheme.StatusTrouble;
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _items.Count)
            {
                var (name, review) = _describe(_items[e.RowIndex]);
                e.Value = e.ColumnIndex == 0 ? name : review;
            }
        };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                RemoveSelected();
            }
        };
        UiTheme.StyleSecondary(_addButton);
        UiTheme.StyleSecondary(_removeButton);
        UiIcons.Set(_addButton, IconChar.Plus);
        UiIcons.Set(_removeButton, IconChar.Minus);
        var side = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = UiTheme.CardBackground, Padding = new Padding(8, 0, 0, 0),
        };
        side.Controls.AddRange([_addButton, _removeButton, _countLabel]);
        Controls.AddRange([_grid, side]);
        _addButton.Click += (_, _) => AddClicked?.Invoke(this, EventArgs.Empty);
        _removeButton.Click += (_, _) => RemoveSelected();
    }

    public event EventHandler? AddClicked;

    public event EventHandler? Changed;

    public IReadOnlyList<T> Items => _items;

    internal DataGridView Grid => _grid;

    internal string NameAt(int row) => _describe(_items[row]).Name;

    internal string ReviewAt(int row) => _describe(_items[row]).Review;

    public void Set(IEnumerable<T> items)
    {
        _items.Clear();
        _items.AddRange(items);
        Update(notify: false);
    }

    public void Add(IEnumerable<T> items)
    {
        _items.AddRange(items.Distinct().Where(i => !_items.Contains(i)).ToList());
        Update(notify: true);
    }

    public void Localize(string addKey)
    {
        _addButton.Text = UiText.Get(addKey);
        _removeButton.Text = UiText.Get("Rule_RemoveItem");
        Update(notify: false);
    }

    internal void RemoveSelected()
    {
        var rows = _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Where(i => i >= 0 && i < _items.Count).OrderDescending().ToList();
        if (rows.Count == 0)
        {
            return;
        }

        rows.ForEach(_items.RemoveAt);
        Update(notify: true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowCount = 0;
        Update(notify: false);
    }

    private void Update(bool notify)
    {
        _grid.RowCount = _items.Count;
        _grid.Invalidate();
        _countLabel.Text = _countText?.Invoke(_items.Count) ?? string.Empty;
        if (notify)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>
/// Người nhận của luật: mỗi người tích Email / SMS / Zalo (bấm ô hoặc Space). Chỉ hiện <b>có / chưa có</b> địa chỉ, không hiện số / email / Zalo ID và ghi chú danh bạ. Thiếu địa chỉ
/// vẫn tích được (luật hiện "Cần xem lại"); chưa đọc được danh bạ thì không biết, giữ nguyên tích cũ.
/// </summary>
internal sealed class RecipientsEditor : UserControl
{
    private readonly IRuleCatalog _catalog;
    private readonly IUiErrorReporter _errors;
    private readonly Func<IWin32Window, Guid?>? _addContact;
    private readonly List<RuleRecipient> _items = [];
    private readonly DataGridView _grid = UiGrid.Create();
    private readonly Button _addButton = UiGrid.Button();
    private readonly Button _removeButton = UiGrid.Button();
    private readonly Button _newButton = UiGrid.Button();
    private readonly Label _statusLabel = UiGrid.Label();
    private Func<string>? _message;

    /// <param name="addContact">Mở hộp thêm người (trang lo quyền); null = không có nút Người mới.</param>
    public RecipientsEditor(IRuleCatalog catalog, IUiErrorReporter errors, Func<IWin32Window, Guid?>? addContact, int height)
    {
        _catalog = catalog;
        _errors = errors;
        _addContact = addContact;
        BackColor = UiTheme.CardBackground;
        Dock = DockStyle.Fill;
        MinimumSize = new Size(0, height);
        Height = height;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.Columns.AddRange(UiGrid.Column("name", 32), UiGrid.Column("email", 15), UiGrid.Column("sms", 15), UiGrid.Column("zalo", 15), UiGrid.Column("review", 23));
        _grid.Columns["review"]!.DefaultCellStyle.ForeColor = UiTheme.StatusTrouble;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _items.Count)
            {
                e.Value = CellText(_items[e.RowIndex], _grid.Columns[e.ColumnIndex].Name);
            }
        };
        _grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _items.Count && e.ColumnIndex >= 0 && IsChannel(_grid.Columns[e.ColumnIndex].Name, out var channel))
            {
                var item = _items[e.RowIndex];
                var missing = IsMissing(item, channel);
                CheckCell.Paint(e, IsOn(item, channel), CellText(item, channel), e.CellStyle?.Font ?? Font,
                    missing && IsOn(item, channel) ? UiTheme.StatusTrouble : UiTheme.TextSecondary, LogicalToDeviceUnits(6));
            }
        };
        _grid.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
            {
                Toggle(e.RowIndex, _grid.Columns[e.ColumnIndex].Name);
            }
        };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space && _grid.CurrentCell is { } cell)
            {
                e.Handled = true;
                Toggle(cell.RowIndex, _grid.Columns[cell.ColumnIndex].Name);
            }
            else if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                RemoveSelected();
            }
        };
        foreach (var (button, icon) in new (Button, IconChar)[] { (_addButton, IconChar.Plus), (_removeButton, IconChar.Minus), (_newButton, IconChar.UserPlus) })
        {
            UiTheme.StyleSecondary(button);
            UiIcons.Set(button, icon);
        }

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        bar.Controls.AddRange([_addButton, _removeButton]);
        if (addContact is not null)
        {
            bar.Controls.Add(_newButton);
        }

        _statusLabel.Margin = new Padding(8, 8, 0, 0);
        bar.Controls.Add(_statusLabel);
        Controls.AddRange([_grid, bar]);
        _addButton.Click += (_, _) => PickContacts();
        _removeButton.Click += (_, _) => RemoveSelected();
        _newButton.Click += (_, _) => AddNewContact();
    }

    public event EventHandler? Changed;

    public IReadOnlyList<RuleRecipient> Items => _items;

    internal DataGridView Grid => _grid;

    internal string StatusText => _statusLabel.Text;

    public void Set(IEnumerable<RuleRecipient> recipients)
    {
        _items.Clear();
        _items.AddRange(recipients);
        Update(notify: false);
    }

    /// <summary>Thêm người: tích sẵn mọi kênh người đó có địa chỉ; chưa đọc được danh bạ thì không tích gì.</summary>
    public void Add(IEnumerable<Guid> contactIds)
    {
        foreach (var id in contactIds.Distinct().Where(id => _items.All(r => r.ContactId != id)).ToList())
        {
            var info = _catalog.References.Contact(id).Value;
            _items.Add(new RuleRecipient(id, info is { HasEmail: true }, info is { HasPhone: true }, info is { HasZalo: true }));
        }

        _message = null;
        Update(notify: true);
    }

    public void Localize()
    {
        _addButton.Text = UiText.Get("Rule_AddRecipients");
        _removeButton.Text = UiText.Get("Rule_RemoveItem");
        _newButton.Text = UiText.Get("Rule_NewContact");
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.HeaderText = UiText.Get("RuleRecipientCol_" + column.Name);
        }

        Update(notify: false);
    }

    internal void Toggle(int row, string column)
    {
        if (row < 0 || row >= _items.Count || !IsChannel(column, out var channel))
        {
            return;
        }

        var item = _items[row];
        _items[row] = channel switch
        {
            "email" => item with { Email = !item.Email },
            "sms" => item with { Sms = !item.Sms },
            _ => item with { Zalo = !item.Zalo },
        };
        _message = null;
        Update(notify: true);
    }

    internal string CellText(RuleRecipient recipient, string column)
    {
        var contact = _catalog.References.Contact(recipient.ContactId);
        if (IsChannel(column, out var channel))
        {
            return contact.Value is not { } info ? "?" : UiText.Get(Has(info, channel) ? "Rule_HasAddress" : "Rule_NoAddress");
        }

        if (column == "name")
        {
            return RuleFormat.Contact(contact);
        }

        return contact switch
        {
            { Value: { Deleted: true } } => "▲ " + UiText.Get("RuleWarning_ContactDeleted"),
            { Value: { Enabled: false } } => "▲ " + UiText.Get("RuleWarning_ContactDisabled"),
            { State: LookupState.Missing } => "▲ " + UiText.Get("RuleWarning_ContactMissing"),
            _ => string.Empty,
        };
    }

    internal void RemoveSelected()
    {
        var rows = _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Where(i => i >= 0 && i < _items.Count).OrderDescending().ToList();
        if (rows.Count == 0)
        {
            Show(() => UiText.Get("Rule_SelectToRemove"));
            return;
        }

        rows.ForEach(_items.RemoveAt);
        _message = null;
        Update(notify: true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowCount = 0;
        Update(notify: false);
    }

    private static bool IsChannel(string column, out string channel)
    {
        channel = column;
        return column is "email" or "sms" or "zalo";
    }

    private static bool IsOn(RuleRecipient r, string channel) => channel switch { "email" => r.Email, "sms" => r.Sms, _ => r.Zalo };

    private static bool Has(ContactInfo info, string channel) => channel switch { "email" => info.HasEmail, "sms" => info.HasPhone, _ => info.HasZalo };

    /// <summary>Biết chắc là chưa có địa chỉ (chưa đọc được danh bạ thì không phải "chưa có").</summary>
    private bool IsMissing(RuleRecipient r, string channel) => _catalog.References.Contact(r.ContactId).Value is { } info && !Has(info, channel);

    private void PickContacts()
    {
        if (!_catalog.Versions.ContactsLoaded)
        {
            Show(() => UiText.Get("Rule_ContactsNotLoaded"));
            return;
        }

        using var dialog = new PickDialog<Guid>("Rule_PickContacts", RulePicks.ContactColumns, RulePicks.Contacts(_catalog, _items.Select(r => r.ContactId)), null, _errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Add(dialog.Selected);
        }
    }

    private void AddNewContact()
    {
        if (FindForm() is { } form && _addContact?.Invoke(form) is { } id)
        {
            Add([id]);
        }
    }

    private void Show(Func<string> message)
    {
        _message = message;
        UpdateStatus();
    }

    private void Update(bool notify)
    {
        _grid.RowCount = _items.Count;
        _grid.Invalidate();
        UpdateStatus();
        if (notify)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateStatus()
    {
        (_statusLabel.Text, _statusLabel.ForeColor) = _message is not null ? (_message(), UiTheme.StatusTrouble)
            : !_catalog.Versions.ContactsLoaded ? (UiText.Get("Rule_ContactsNotLoaded"), UiTheme.StatusTrouble)
            : _items.Count == 0 ? (UiText.Get("Rule_NoRecipients"), UiTheme.TextSecondary)
            : (UiText.Format("Rule_RecipientCount", _items.Count), UiTheme.TextSecondary);
    }
}

/// <summary>Một dòng chọn được. <paramref name="GroupId"/>: nhóm để lọc (thiết bị, site); <see cref="Guid.Empty"/> = không thuộc nhóm nào.</summary>
internal sealed record CheckRow<T>(T Key, IReadOnlyList<string> Cells, Guid GroupId, bool Dimmed = false)
    where T : notnull;

/// <summary>Lọc theo nhóm ở <see cref="CheckList{T}"/>; <paramref name="Initial"/> null = tất cả.</summary>
internal sealed record CheckGroups(string AllKey, IReadOnlyList<(Guid Id, string Text)> Groups, Guid? Initial = null);

/// <summary>
/// Lưới tích chọn nhiều: tìm theo mọi cột, lọc theo nhóm, "Chọn tất cả đang hiện", "Chỉ hiện đã chọn"; mục đã tích nằm ngoài bộ lọc vẫn giữ và được đếm riêng. Vượt số tối đa thì từ
/// chối và nói rõ, không tự bỏ mục nào.
/// </summary>
internal sealed class CheckList<T> : UserControl
    where T : notnull
{
    private readonly IReadOnlyList<(string Key, float Weight)> _columns;
    private readonly int? _max;
    private readonly CheckGroups? _groups;
    private readonly Func<T, string, string?>? _cellOverride;
    private readonly string _emptyKey;
    private readonly HashSet<T> _checked = [];
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly TextBox _searchBox = UiGrid.Input(190);
    private readonly ComboBox _groupBox = UiGrid.Combo(180);
    private readonly Button _allButton = UiGrid.Button();
    private readonly Button _noneButton = UiGrid.Button();
    private readonly CheckBox _onlyCheckedBox = UiGrid.Check();
    private readonly Label _statusLabel = UiGrid.Label();
    private IReadOnlyList<CheckRow<T>> _rows = [];
    private List<CheckRow<T>> _visible = [];
    private Func<string>? _message;
    private bool _filling;

    private sealed record GroupItem(Guid? Id, string Text)
    {
        public override string ToString() => Text;
    }

    /// <param name="max">Số mục tối đa; null = không giới hạn; 1 = chọn mục khác thay mục cũ.</param>
    /// <param name="cellOverride">Chữ thay cho ô của dòng (tên sẽ đặt, lỗi của dòng); null = giữ chữ của dòng.</param>
    /// <param name="emptyKey">Chữ khi không có dòng nào để chọn.</param>
    public CheckList(
        IReadOnlyList<(string Key, float Weight)> columns, int? max, CheckGroups? groups, Func<T, string, string?>? cellOverride = null, string emptyKey = "Rule_NothingToPick")
    {
        _columns = columns;
        _cellOverride = cellOverride;
        _emptyKey = emptyKey;
        _max = max;
        _groups = groups;
        Dock = DockStyle.Fill;
        BackColor = UiTheme.CardBackground;
        Font = UiTheme.BodyFont;
        _grid.Columns.Add(UiGrid.Column("check", 5));
        foreach (var (key, weight) in columns)
        {
            _grid.Columns.Add(UiGrid.Column(key, weight));
        }

        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.ColumnIndex > 0)
            {
                e.Value = CellText(_visible[e.RowIndex], e.ColumnIndex - 1);
            }
        };
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && _visible[e.RowIndex].Dimmed)
            {
                e.CellStyle.ForeColor = UiTheme.StatusOff;
            }
        };
        _grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.ColumnIndex == 0)
            {
                CheckCell.Paint(e, _checked.Contains(_visible[e.RowIndex].Key), string.Empty, Font, ForeColor, LogicalToDeviceUnits(6));
            }
        };
        _grid.CellClick += (_, e) => Toggle(e.RowIndex);
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space && _grid.CurrentCell is { RowIndex: var row })
            {
                e.Handled = true;
                Toggle(row);
            }
        };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.CardBackground, Padding = new Padding(0, 4, 0, 4) };
        _searchBox.Margin = new Padding(0, 4, 8, 0);
        _groupBox.Margin = new Padding(0, 4, 8, 0);
        UiTheme.StyleSecondary(_allButton);
        UiTheme.StyleSecondary(_noneButton);
        bar.Controls.Add(_searchBox);
        if (groups is not null)
        {
            bar.Controls.Add(_groupBox);
        }

        if (max != 1)
        {
            bar.Controls.AddRange([_allButton, _noneButton, _onlyCheckedBox]);
        }

        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _statusLabel, bar]);
        _searchBox.TextChanged += (_, _) => Rebuild();
        _groupBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_filling)
            {
                Rebuild();
            }
        };
        _onlyCheckedBox.CheckedChanged += (_, _) => Rebuild();
        _allButton.Click += (_, _) => CheckAllVisible();
        _noneButton.Click += (_, _) =>
        {
            _checked.Clear();
            OnCheckedChanged();
        };
    }

    public event EventHandler? CheckedChanged;

    /// <summary>Mục đã tích, theo thứ tự danh sách.</summary>
    public IReadOnlyList<T> Checked => [.. _rows.Where(r => _checked.Contains(r.Key)).Select(r => r.Key)];

    public TextBox SearchBox => _searchBox;

    internal int VisibleCount => _visible.Count;

    internal IReadOnlyList<CheckRow<T>> VisibleRows => _visible;

    internal string StatusText => _statusLabel.Text;

    internal DataGridView Grid => _grid;

    public void SetRows(IReadOnlyList<CheckRow<T>> rows)
    {
        _rows = rows;
        var keys = rows.Select(r => r.Key).ToHashSet();
        _checked.RemoveWhere(k => !keys.Contains(k));
        Rebuild();
    }

    public void Localize()
    {
        _searchBox.PlaceholderText = UiText.Get("Rule_Search");
        _allButton.Text = UiText.Get("Rule_CheckAll");
        _noneButton.Text = UiText.Get("Rule_CheckNone");
        _onlyCheckedBox.Text = UiText.Get("Rule_OnlyChecked");
        _grid.Columns[0].HeaderText = string.Empty;
        foreach (var (key, _) in _columns)
        {
            _grid.Columns[key]!.HeaderText = UiText.Get(key);
        }

        if (_groups is not null)
        {
            _filling = true;
            try
            {
                var selected = _groupBox.Items.Count == 0 ? _groups.Initial : (_groupBox.SelectedItem as GroupItem)?.Id;
                List<GroupItem> items = [new(null, UiText.Get(_groups.AllKey)), .. _groups.Groups.Select(g => new GroupItem(g.Id, g.Text))];
                _groupBox.Items.Clear();
                _groupBox.Items.AddRange([.. items]);
                _groupBox.SelectedIndex = Math.Max(0, items.FindIndex(i => i.Id == selected));
            }
            finally
            {
                _filling = false;
            }
        }

        Rebuild();
    }

    internal void Search(string text) => _searchBox.Text = text;

    /// <summary>Lọc theo nhóm; null = tất cả (test).</summary>
    internal void SelectGroup(Guid? id) => _groupBox.SelectedItem = _groupBox.Items.OfType<GroupItem>().First(i => i.Id == id);

    internal void Toggle(int row)
    {
        if (row < 0 || row >= _visible.Count)
        {
            return;
        }

        var key = _visible[row].Key;
        if (_checked.Remove(key))
        {
            OnCheckedChanged();
            return;
        }

        if (_max == 1)
        {
            _checked.Clear();
        }
        else if (_max is { } max && _checked.Count >= max)
        {
            ShowMessage(() => UiText.Format("Rule_PickMax", max));
            return;
        }

        _checked.Add(key);
        OnCheckedChanged();
    }

    internal void CheckAllVisible()
    {
        var all = _checked.Union(_visible.Select(r => r.Key)).ToList();
        if (_max is { } max && all.Count > max)
        {
            // Không tự chọn bừa vài mục đầu
            ShowMessage(() => UiText.Format("Rule_PickMax", max));
            return;
        }

        _checked.UnionWith(all);
        OnCheckedChanged();
    }

    public void ShowMessage(Func<string> message)
    {
        _message = message;
        UpdateStatus();
    }

    /// <summary>Chữ ở cột phụ đổi (tên sẽ đặt, lỗi).</summary>
    public void RefreshCells() => _grid.Invalidate();

    internal string CellText(CheckRow<T> row, int column) => _cellOverride?.Invoke(row.Key, _columns[column].Key) ?? (column < row.Cells.Count ? row.Cells[column] : string.Empty);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowCount = 0;
        Rebuild();
    }

    private void OnCheckedChanged()
    {
        _message = null;
        if (_onlyCheckedBox.Checked)
        {
            Rebuild();
        }

        _grid.Invalidate();
        UpdateStatus();
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Rebuild()
    {
        var search = _searchBox.Text.Trim();
        var group = _groups is null ? null : (_groupBox.SelectedItem as GroupItem)?.Id;
        _visible = [.. _rows.Where(r =>
            (group is null || r.GroupId == group)
            && (!_onlyCheckedBox.Checked || _checked.Contains(r.Key))
            && (search.Length == 0 || r.Cells.Any(c => c.Contains(search, StringComparison.CurrentCultureIgnoreCase))))];
        _grid.RowCount = _visible.Count;
        _grid.Invalidate();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_message is not null)
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = (_message(), UiTheme.StatusTrouble);
            return;
        }

        var outside = _checked.Count - _visible.Count(r => _checked.Contains(r.Key));
        var text = _visible.Count == 0 ? UiText.Get(_rows.Count == 0 ? _emptyKey : "Rule_NoMatch") + "   ·   " : string.Empty;
        text += UiText.Format("Rule_CheckedCount", UiFormat.Number(_checked.Count));
        (_statusLabel.Text, _statusLabel.ForeColor) = (outside > 0 ? $"{text} {UiText.Format("Rule_CheckedOutside", UiFormat.Number(outside))}" : text, UiTheme.TextSecondary);
    }
}

/// <summary>Hộp chọn nhiều mục (camera, output, người nhận, đầu vào). Chỉ chuyển vào bản nháp của hộp luật, chưa lưu gì.</summary>
internal sealed class PickDialog<T> : DeviceDialogBase
    where T : notnull
{
    private readonly string _titleKey;
    private readonly CheckList<T> _list;

    public PickDialog(
        string titleKey, IReadOnlyList<(string Key, float Weight)> columns, IReadOnlyList<CheckRow<T>> rows, CheckGroups? groups, IUiErrorReporter errors, int? max = null)
        : base(errors, new Size(820, 520), compact: true)
    {
        _titleKey = titleKey;
        FormBorderStyle = FormBorderStyle.Sizable;
        _list = new CheckList<T>(columns, max, groups);
        Body.Padding = new Padding(14, 8, 14, 0);
        Body.Controls.Add(_list);
        _list.SetRows(rows);
        OkButton.Click += (_, _) => Accept();
        Localize();
    }

    public IReadOnlyList<T> Selected => _list.Checked;

    internal CheckList<T> List => _list;

    public override void Localize()
    {
        Text = UiText.Get(_titleKey);
        _list.Localize();
        LocalizeButtons("Rule_PickOk");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ActiveControl = _list.SearchBox;
    }

    internal void Accept()
    {
        if (_list.Checked.Count == 0)
        {
            _list.ShowMessage(() => UiText.Get("Rule_PickAtLeastOne"));
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>Dòng cho các hộp chọn của luật. Không mang số điện thoại, email, Zalo ID.</summary>
internal static class RulePicks
{
    public static readonly IReadOnlyList<(string Key, float Weight)> PointColumns =
        [("RulePick_Device", 26), ("RulePick_Channel", 24), ("RulePick_Site", 18), ("RulePick_Address", 20), ("RulePick_State", 12)];

    public static readonly IReadOnlyList<(string Key, float Weight)> CameraColumns =
        [("RulePick_Name", 36), ("RulePick_Type", 22), ("RulePick_Site", 24), ("RulePick_State", 13)];

    public static readonly IReadOnlyList<(string Key, float Weight)> ContactColumns =
        [("RulePick_Name", 36), ("RuleRecipientCol_email", 15), ("RuleRecipientCol_sms", 15), ("RuleRecipientCol_zalo", 15), ("RulePick_State", 14)];

    public static List<CheckRow<PointChoice>> Points(IEnumerable<PointChoice> points) =>
        [.. points.Select(p => new CheckRow<PointChoice>(p, [p.Device, p.ChannelText, p.Site, p.Address, State(p.DeviceEnabled)], p.DeviceId, !p.DeviceEnabled))];

    public static CheckGroups DeviceGroups(IEnumerable<PointChoice> points, Guid? initial) =>
        new("Rule_AllDevices", [.. points.Select(p => (p.DeviceId, p.Device)).Distinct()], initial);

    public static List<CheckRow<Guid>> Cameras(UiServices services, IEnumerable<Guid> except)
    {
        var skip = except.ToHashSet();
        var sites = services.Devices.GetSites().ToDictionary(s => s.Id);
        return
        [
            .. services.Cameras.GetCameras().Where(c => !c.Deleted && !skip.Contains(c.Id))
                .OrderBy(c => c.Settings.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Id)
                .Select(c => new CheckRow<Guid>(c.Id,
                    [c.Settings.Name, CameraFormat.Type(c.Settings.Type), c.Settings.SiteId is null ? SitePicker.LocalText : SitePicker.NameOf(sites, c.Settings.SiteId), State(c.Settings.Enabled)],
                    c.Settings.SiteId ?? Guid.Empty, !c.Settings.Enabled)),
        ];
    }

    public static CheckGroups SiteGroups(IDeviceCatalog devices) =>
        new("Rule_AllSites", [(Guid.Empty, SitePicker.LocalTextOf(devices)), .. devices.GetSites().Select(s => (s.Id, s.Name))]);

    public static List<CheckRow<Guid>> Contacts(IRuleCatalog catalog, IEnumerable<Guid> except)
    {
        var skip = except.ToHashSet();
        static string Has(bool has) => UiText.Get(has ? "Rule_HasAddress" : "Rule_NoAddress");
        return
        [
            .. catalog.GetContacts().Where(c => !skip.Contains(c.Id))
                .Select(c => new CheckRow<Guid>(
                    c.Id, [c.Info.Name, Has(c.Info.HasEmail), Has(c.Info.HasPhone), Has(c.Info.HasZalo), State(c.Info.Enabled)], Guid.Empty, !c.Info.Enabled)),
        ];
    }

    private static string State(bool enabled) => UiText.Get(enabled ? "RuleState_On" : "RuleState_Off");
}
