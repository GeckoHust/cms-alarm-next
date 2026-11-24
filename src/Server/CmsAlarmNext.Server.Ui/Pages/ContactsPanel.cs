using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Tab Danh bạ (LCB-04): danh sách người nhận, thêm / sửa / bật / tắt / xoá mềm / khôi phục. Không chứa luật: đọc / ghi qua <see cref="IContactCatalog"/>.
/// Dữ liệu cá nhân (L7): người xem chưa đăng nhập hoặc không có quyền quản lý thông báo chỉ thấy số / email / Zalo ID đã che, và ô tìm không tìm trong phần bị che —
/// nếu không thì dò được từng số.
/// </summary>
internal sealed class ContactsPanel : UserControl
{
    private static readonly string[] SortableColumns = ["name", "rules", "state"];

    private readonly PageContext _context;
    private readonly IContactCatalog _catalog;
    private readonly Func<UiOperation, AdminUser?> _requireActor;
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly ToolTip _toolTip = new();
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Button _moreButton = UiGrid.Button();
    private readonly ContextMenuStrip _moreMenu = new();
    private readonly ToolStripMenuItem _enableItem = new();
    private readonly ToolStripMenuItem _disableItem = new();
    private readonly ToolStripMenuItem _restoreItem = new();
    private readonly TextBox _searchBox = UiGrid.Input(240);
    private readonly StatusChip _chipAll = new();
    private readonly StatusChip _chipOn = new() { DotColor = UiTheme.StatusOk };
    private readonly StatusChip _chipOff = new() { DotColor = UiTheme.StatusOff };
    private readonly CheckBox _showDeletedBox = UiGrid.Check();
    private readonly DataGridView _grid = UiGrid.Create();
    private readonly ContextMenuStrip _rowMenu = new();
    private readonly ToolStripMenuItem _rowEdit = new();
    private readonly ToolStripMenuItem _rowEnable = new();
    private readonly ToolStripMenuItem _rowDisable = new();
    private readonly ToolStripMenuItem _rowDelete = new();
    private readonly ToolStripMenuItem _rowRestore = new();
    private readonly Label _statusLabel = UiGrid.Label();

    private IReadOnlyList<ContactRow> _contacts = [];
    private IReadOnlyDictionary<Guid, int>? _ruleCounts;
    private List<ContactRow> _visible = [];
    private long _configurationVersion = -1;
    private long _usageVersion = -1;
    private bool _loaded;
    private bool _showsPersonalData;
    private string _sortColumn = "name";
    private bool _sortAscending = true;
    private StateFilter _stateFilter = StateFilter.All;
    private Func<(string Text, Color Color)>? _message;
    private bool _busy;
    private bool _restoringSelection;

    internal enum StateFilter
    {
        All,
        On,
        Off,
    }

    public ContactsPanel(PageContext context, Func<UiOperation, AdminUser?> requireActor)
    {
        _context = context;
        _catalog = context.Services.Contacts;
        _requireActor = requireActor;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        Build();
        context.Session.Changed += Session_Changed;
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Rebuild();
        };
    }

    // ───────────────────────────── Test

    internal DataGridView Grid => _grid;

    internal IReadOnlyList<ContactRow> VisibleContacts => _visible;

    internal int RebuildCount { get; private set; }

    internal string StatusText => _statusLabel.Text;

    internal string SearchPlaceholder => _searchBox.PlaceholderText;

    internal (int All, int On, int Off) ChipCounts => (_chipAll.Count, _chipOn.Count, _chipOff.Count);

    internal void ShowDeleted(bool show) => _showDeletedBox.Checked = show;

    internal void Search(string text)
    {
        _searchBox.Text = text;
        _searchDelay.Stop();
        Rebuild();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _context.Session.Changed -= Session_Changed;
            _searchDelay.Dispose();
            _moreMenu.Dispose();
            _rowMenu.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    public void FitRows()
    {
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowTemplate.Height += LogicalToDeviceUnits(4);

        // Dòng tạo trước đó giữ chiều cao cũ: dựng lại để mọi dòng bằng nhau
        _grid.RowCount = 0;
        Rebuild();
    }

    public void Localize()
    {
        _addButton.Text = UiText.Get("Contact_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _moreButton.Text = UiText.Get("Dev_More") + "  ▾";
        _toolTip.SetToolTip(_addButton, UiText.Get("Contact_TipAdd"));
        _toolTip.SetToolTip(_editButton, UiText.Get("Contact_TipEdit"));
        _toolTip.SetToolTip(_deleteButton, UiText.Get("Contact_TipDelete"));
        _enableItem.Text = _rowEnable.Text = UiText.Get("Dev_Enable");
        _disableItem.Text = _rowDisable.Text = UiText.Get("Dev_Disable");
        _restoreItem.Text = _rowRestore.Text = UiText.Get("Dev_Restore");
        _rowEdit.Text = UiText.Get("Dev_Edit");
        _rowDelete.Text = UiText.Get("Dev_Delete");
        _showDeletedBox.Text = UiText.Get("Dev_ShowDeleted");
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.HeaderText = UiText.Get("ContactCol_" + column.Name);
        }

        UpdateSearchPlaceholder();
        UpdateChips();
        UpdateStatusLabel();
        _grid.Invalidate();
    }

    /// <summary>Đọc lại khi số phiên bản đổi (trang gọi mỗi giây).</summary>
    public void Poll()
    {
        var (configuration, usage, loaded) = (_catalog.ConfigurationVersion, _catalog.UsageVersion, _catalog.IsLoaded);
        if (configuration == _configurationVersion && usage == _usageVersion && loaded == _loaded)
        {
            return;
        }

        _contacts = _catalog.GetContacts();
        _ruleCounts = _catalog.GetRuleCounts();
        (_configurationVersion, _usageVersion, _loaded) = (configuration, usage, loaded);
        Rebuild();
    }

    /// <summary>Phím tắt của tab (trang chuyển vào khi tab đang mở).</summary>
    public bool HandleKey(Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            _searchBox.Focus();
            return true;
        }

        if (_busy)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.N:
                OpenEditor(null);
                return true;
            case Keys.F2:
                EditSelected();
                return true;
            case Keys.Delete when _grid.ContainsFocus:
                _ = DeleteSelectedAsync();
                return true;
            default:
                return false;
        }
    }

    internal void SelectState(StateFilter filter)
    {
        _stateFilter = filter;
        foreach (var (chip, chipFilter) in Chips)
        {
            chip.Selected = chipFilter == filter;
        }

        Rebuild();
    }

    internal void SortBy(string column, bool ascending)
    {
        (_sortColumn, _sortAscending) = (column, ascending);
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.HeaderCell.SortGlyphDirection = c.Name != column ? SortOrder.None : ascending ? SortOrder.Ascending : SortOrder.Descending;
        }

        Rebuild();
    }

    /// <summary>Chọn các người đang hiện theo id (sau khi lưu; test gọi trực tiếp).</summary>
    internal void SelectContacts(IReadOnlyCollection<Guid> ids)
    {
        var index = _visible.FindIndex(c => ids.Contains(c.Id));
        if (index < 0)
        {
            return;
        }

        _restoringSelection = true;
        try
        {
            RestoreSelection([.. ids], _visible[index].Id, -1);
        }
        finally
        {
            _restoringSelection = false;
        }

        _message = null;
        UpdateButtons();
        UpdateStatusLabel();
    }

    // ───────────────────────────── Dựng giao diện

    private (StatusChip Chip, StateFilter Filter)[] Chips => [(_chipAll, StateFilter.All), (_chipOn, StateFilter.On), (_chipOff, StateFilter.Off)];

    private void Build()
    {
        foreach (var (button, icon) in new (Button, IconChar)[]
        {
            (_addButton, IconChar.Plus), (_editButton, IconChar.PenToSquare), (_deleteButton, IconChar.TrashCan), (_moreButton, IconChar.EllipsisVertical),
        })
        {
            UiIcons.Set(button, icon);
        }

        foreach (var (item, icon) in new (ToolStripMenuItem, IconChar)[]
        {
            (_enableItem, IconChar.Check), (_disableItem, IconChar.Ban), (_restoreItem, IconChar.TrashArrowUp), (_rowEdit, IconChar.PenToSquare),
            (_rowEnable, IconChar.Check), (_rowDisable, IconChar.Ban), (_rowDelete, IconChar.TrashCan), (_rowRestore, IconChar.TrashArrowUp),
        })
        {
            UiIcons.Set(item, icon);
        }

        // Hàng 1: lệnh bên trái, ô tìm bên phải
        var commandRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 4) };
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_moreButton);
        commands.Controls.AddRange([_addButton, _editButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteButton, _moreButton]);
        _searchBox.Anchor = AnchorStyles.Right;
        _searchBox.Margin = new Padding(0, 4, 0, 0);
        commandRow.Controls.Add(commands, 0, 0);
        commandRow.Controls.Add(_searchBox, 1, 0);
        _searchBox.TextChanged += (_, _) =>
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        _addButton.Click += (_, _) => OpenEditor(null);
        _editButton.Click += (_, _) => EditSelected();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        _moreButton.Click += (_, _) => _moreMenu.Show(_moreButton, new Point(0, _moreButton.Height));
        _enableItem.Click += async (_, _) => await SetEnabledAsync(true);
        _disableItem.Click += async (_, _) => await SetEnabledAsync(false);
        _restoreItem.Click += async (_, _) => await RestoreSelectedAsync();
        _moreMenu.Items.AddRange([_enableItem, _disableItem, new ToolStripSeparator(), _restoreItem]);
        UiMenus.ApplyDark(_moreMenu);

        // Hàng 2: chip trạng thái bên trái, "Hiện đã xoá" bên phải
        var filterRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 2, 0, 6) };
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var chips = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        foreach (var (chip, filter) in Chips)
        {
            chip.Font = Font;
            chip.MinCountDigits = 2;
            chip.Click += (_, _) => SelectState(filter);
            chips.Controls.Add(chip);
        }

        _chipAll.Selected = true;
        _showDeletedBox.Margin = new Padding(14, 7, 0, 0);
        _showDeletedBox.ForeColor = UiTheme.TextSecondary;
        _showDeletedBox.CheckedChanged += (_, _) => Rebuild();
        filterRow.Controls.Add(chips, 0, 0);
        filterRow.Controls.Add(_showDeletedBox, 1, 0);

        // Cột dữ liệu cá nhân không sắp xếp được: thứ tự cũng làm lộ phần bị che
        _grid.Columns.AddRange(
            UiGrid.Column("index", 5), UiGrid.Column("name", 22), UiGrid.Column("phone", 14), UiGrid.Column("email", 22), UiGrid.Column("zalo", 14),
            UiGrid.Column("rules", 9), UiGrid.Column("state", 11), UiGrid.Column("note", 22));
        foreach (var name in SortableColumns)
        {
            _grid.Columns[name]!.SortMode = DataGridViewColumnSortMode.Programmatic;
        }

        _grid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _grid.Columns["rules"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellPainting += Grid_CellPainting;
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (_grid.Columns[e.ColumnIndex] is { SortMode: not DataGridViewColumnSortMode.NotSortable, Name: var name } && e.Button == MouseButtons.Left)
            {
                SortBy(name, name != _sortColumn || !_sortAscending);
            }
        };
        _grid.CellMouseDown += Grid_CellMouseDown;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditSelected();
            }
        };
        _grid.SelectionChanged += (_, _) =>
        {
            if (!_restoringSelection)
            {
                _message = null;
                UpdateButtons();
                UpdateStatusLabel();
            }
        };

        _rowEdit.Click += (_, _) => EditSelected();
        _rowEnable.Click += async (_, _) => await SetEnabledAsync(true);
        _rowDisable.Click += async (_, _) => await SetEnabledAsync(false);
        _rowDelete.Click += async (_, _) => await DeleteSelectedAsync();
        _rowRestore.Click += async (_, _) => await RestoreSelectedAsync();
        _rowMenu.Items.AddRange([_rowEdit, _rowEnable, _rowDisable, new ToolStripSeparator(), _rowDelete, _rowRestore]);
        UiMenus.ApplyDark(_rowMenu);

        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _statusLabel, filterRow, commandRow]);
        SortBy(_sortColumn, _sortAscending);
    }

    // ───────────────────────────── Lọc, sắp xếp

    private bool CanSeePersonalData => _context.Session.Can(UiOperation.ContactEdit);

    private void Session_Changed(object? sender, EventArgs e)
    {
        if (!IsDisposed && CanSeePersonalData != _showsPersonalData)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        var selected = SelectedContacts().Select(c => c.Id).ToHashSet();
        var currentId = _grid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _visible.Count ? _visible[r].Id : (Guid?)null;
        var firstRow = _grid.FirstDisplayedScrollingRowIndex;
        var search = _searchBox.Text.Trim();
        _showsPersonalData = CanSeePersonalData;
        _visible = [.. _contacts.Where(c =>
            (_showDeletedBox.Checked || !c.Deleted)
            && (_stateFilter == StateFilter.All || (!c.Deleted && c.Settings.Enabled == (_stateFilter == StateFilter.On)))
            && (search.Length == 0 || SearchTexts(c.Settings).Any(t => t.Contains(search, StringComparison.CurrentCultureIgnoreCase))))];
        _visible.Sort(Compare);
        RebuildCount++;

        _restoringSelection = true;
        try
        {
            if (_grid.RowCount != _visible.Count)
            {
                _grid.RowCount = _visible.Count;
            }

            RestoreSelection(selected, currentId, firstRow);
        }
        finally
        {
            _restoringSelection = false;
        }

        _grid.Invalidate();
        UpdateSearchPlaceholder();
        UpdateChips();
        UpdateButtons();
        UpdateStatusLabel();
    }

    /// <summary>Chỗ được tìm: phần bị che thì không.</summary>
    private IEnumerable<string> SearchTexts(ContactDraft settings) =>
        _showsPersonalData ? [settings.Name, settings.Note, settings.Phone, settings.Email, settings.ZaloId] : [settings.Name, settings.Note];

    private int Compare(ContactRow a, ContactRow b)
    {
        var result = _sortColumn switch
        {
            "rules" => Rules(a).CompareTo(Rules(b)),
            "state" => StateRank(a).CompareTo(StateRank(b)),
            _ => 0,
        };
        if (result == 0)
        {
            result = string.Compare(a.Settings.Name, b.Settings.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        if (result == 0)
        {
            result = a.Id.CompareTo(b.Id);   // thứ tự ổn định
        }

        return _sortAscending ? result : -result;

        int Rules(ContactRow c) => _ruleCounts?.GetValueOrDefault(c.Id) ?? 0;

        static int StateRank(ContactRow c) => c.Deleted ? 2 : c.Settings.Enabled ? 0 : 1;
    }

    private void RestoreSelection(HashSet<Guid> selected, Guid? currentId, int firstRow)
    {
        if (_visible.Count == 0)
        {
            return;
        }

        var currentIndex = currentId is null ? -1 : _visible.FindIndex(c => c.Id == currentId);
        if (currentIndex >= 0 && _grid.CurrentCell?.RowIndex != currentIndex)
        {
            _grid.CurrentCell = _grid.Rows[currentIndex].Cells[0];
        }

        for (var i = 0; i < _visible.Count; i++)
        {
            var wanted = selected.Contains(_visible[i].Id) || (selected.Count == 0 && i == currentIndex);
            if (_grid.Rows[i].Selected != wanted)
            {
                _grid.Rows[i].Selected = wanted;
            }
        }

        // Lưới đang ẩn (tab chưa mở) không đặt được vị trí cuộn
        if (firstRow >= 0 && _grid.RowCount > 0 && _grid.Visible && _grid.IsHandleCreated)
        {
            var target = Math.Min(firstRow, _grid.RowCount - 1);
            if (_grid.FirstDisplayedScrollingRowIndex != target)
            {
                _grid.FirstDisplayedScrollingRowIndex = target;
            }
        }
    }

    private List<ContactRow> SelectedContacts() =>
        [.. _grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < _visible.Count).Select(r => _visible[r.Index])];

    private void UpdateSearchPlaceholder() =>
        _searchBox.PlaceholderText = UiText.Get(_showsPersonalData ? "Contact_SearchPlaceholder" : "Contact_SearchPlaceholderMasked");

    private void UpdateChips()
    {
        var active = _contacts.Where(c => !c.Deleted).ToList();
        _chipAll.SetContent(UiText.Get("Dev_ChipAll"), active.Count);
        _chipOn.SetContent(UiText.Get("ContactState_On"), active.Count(c => c.Settings.Enabled));
        _chipOff.SetContent(UiText.Get("ContactState_Off"), active.Count(c => !c.Settings.Enabled));
    }

    private void UpdateButtons()
    {
        // Chỉ tắt khi đang bận: nút tắt trên nền tối gần như mất chữ — chọn chưa đúng thì bấm vào báo ở dòng trạng thái
        foreach (var button in new[] { _addButton, _editButton, _deleteButton, _moreButton })
        {
            button.Enabled = !_busy;
        }

        var selected = SelectedContacts();
        _enableItem.Enabled = !_busy && selected.Any(c => !c.Deleted && !c.Settings.Enabled);
        _disableItem.Enabled = !_busy && selected.Any(c => !c.Deleted && c.Settings.Enabled);
        _restoreItem.Enabled = !_busy && selected.Any(c => c.Deleted);
    }

    private void UpdateStatusLabel()
    {
        if (!_loaded)
        {
            SetStatus(UiText.Get("Contact_NotLoaded"), UiTheme.StatusTrouble);
            return;
        }

        var total = _contacts.Count(c => _showDeletedBox.Checked || !c.Deleted);
        var counts = UiText.Format("Contact_Status", UiFormat.Number(_visible.Count), UiFormat.Number(total), UiFormat.Number(_grid.SelectedRows.Count));
        if (_message?.Invoke() is { } message)
        {
            SetStatus($"{counts}   ·   {message.Text}", message.Color);
            return;
        }

        SetStatus(_showsPersonalData ? counts : $"{counts}   ·   {UiText.Get("Contact_Masked")}", UiTheme.TextSecondary);
    }

    private void SetStatus(string text, Color color)
    {
        (_statusLabel.Text, _statusLabel.ForeColor) = (text, color);
        _toolTip.SetToolTip(_statusLabel, text);   // dòng dài bị cắt: rê chuột xem đủ
    }

    // ───────────────────────────── Lưới

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var contact = _visible[e.RowIndex];
        var s = contact.Settings;
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "name" => s.Name,
            "phone" => _showsPersonalData ? s.Phone : ContactFormat.MaskPhone(s.Phone),
            "email" => _showsPersonalData ? s.Email : ContactFormat.MaskEmail(s.Email),
            "zalo" => _showsPersonalData ? s.ZaloId : ContactFormat.MaskZaloId(s.ZaloId),
            "rules" => ContactFormat.RuleCount(_ruleCounts, contact.Id),
            "state" => ContactFormat.State(contact),
            _ => s.Note,
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && (_visible[e.RowIndex].Deleted || !_visible[e.RowIndex].Settings.Enabled))
        {
            e.CellStyle.ForeColor = UiTheme.StatusOff;
        }
    }

    /// <summary>Trạng thái: chấm màu + chữ (như trang Camera).</summary>
    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.ColumnIndex < 0 || e.Graphics is null || _grid.Columns[e.ColumnIndex].Name != "state")
        {
            return;
        }

        var contact = _visible[e.RowIndex];
        var color = ContactFormat.StateColor(contact);
        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var size = Math.Max(6, Font.Height / 2);
        var x = e.CellBounds.X + LogicalToDeviceUnits(6);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(color))
        {
            e.Graphics.FillEllipse(brush, x, e.CellBounds.Y + ((e.CellBounds.Height - size) / 2), size, size);
        }

        var left = x + size + LogicalToDeviceUnits(6);
        TextRenderer.DrawText(e.Graphics, ContactFormat.State(contact), e.CellStyle?.Font ?? Font,
            new Rectangle(left, e.CellBounds.Y, Math.Max(0, e.CellBounds.Right - left), e.CellBounds.Height),
            color == UiTheme.StatusOk ? UiTheme.TextSecondary : color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    /// <summary>Menu chuột phải: chọn dòng dưới chuột trước (nếu chưa nằm trong vùng chọn).</summary>
    private void Grid_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        if (!_grid.Rows[e.RowIndex].Selected)
        {
            _grid.ClearSelection();
            _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells[Math.Max(e.ColumnIndex, 0)];
            _grid.Rows[e.RowIndex].Selected = true;
        }

        var selected = SelectedContacts();
        var active = selected.Where(c => !c.Deleted).ToList();
        _rowEdit.Visible = selected.Count == 1 && active.Count == 1;
        _rowEnable.Visible = active.Any(c => !c.Settings.Enabled);
        _rowDisable.Visible = active.Any(c => c.Settings.Enabled);
        _rowDelete.Visible = active.Count > 0;
        _rowRestore.Visible = selected.Count > active.Count;
        _rowMenu.Show(Cursor.Position);
    }

    // ───────────────────────────── Thao tác

    /// <summary>Đăng nhập hỏi ngay khi mở; trước khi lưu vẫn kiểm lại vì phiên có thể hết khi hộp đang mở.</summary>
    private void OpenEditor(ContactRow? contact)
    {
        var operation = contact is null ? UiOperation.ContactAdd : UiOperation.ContactEdit;
        if (_requireActor(operation) is null)
        {
            return;
        }

        using var dialog = new ContactDialog(contact,
            draft => _requireActor(operation) is { } actor ? _catalog.SaveAsync(contact?.Id, contact?.Revision ?? 0, draft, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        var saved = dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.SavedId : null;

        // Kể cả khi lỗi "nơi khác đã sửa" rồi huỷ: đọc lại để lấy bản mới
        Poll();
        if (saved is { } id)
        {
            SelectContacts([id]);
        }

        _grid.Focus();
    }

    private void EditSelected()
    {
        if (_busy)
        {
            return;
        }

        var selected = SelectedContacts();
        if (selected.Count != 1 || selected[0].Deleted)
        {
            ShowMessage(() => (UiText.Get("Contact_SelectOne"), UiTheme.StatusTrouble));
            return;
        }

        OpenEditor(selected[0]);
    }

    internal async Task SetEnabledAsync(bool enabled)
    {
        var contacts = SelectedContacts().Where(c => !c.Deleted).ToList();
        if (RequireSelection(contacts) && _requireActor(UiOperation.ContactEdit) is { } actor)
        {
            await RunWriteAsync(contacts, () => _catalog.SetEnabledAsync([.. contacts.Select(c => c.Id)], enabled, actor, CancellationToken.None));
        }
    }

    internal async Task RestoreSelectedAsync()
    {
        var contacts = SelectedContacts().Where(c => c.Deleted).ToList();
        if (contacts.Count > 0 && _requireActor(UiOperation.ContactRestore) is { } actor)
        {
            await RunWriteAsync(contacts, () => _catalog.RestoreAsync([.. contacts.Select(c => c.Id)], actor, CancellationToken.None));
        }
    }

    private async Task DeleteSelectedAsync()
    {
        var contacts = SelectedContacts().Where(c => !c.Deleted).ToList();
        if (!CanAskToDelete(contacts) || _requireActor(UiOperation.ContactDelete) is null)
        {
            return;
        }

        bool disableInstead;
        using (var dialog = new DeleteContactsDialog([.. contacts.Select(c => c.Settings.Name)], _context.Services.Errors))
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
            {
                return;
            }

            disableInstead = dialog.DisableInstead;
        }

        // Phiên có thể đã hết trong lúc hộp mở
        if (_requireActor(UiOperation.ContactDelete) is { } actor)
        {
            await DeleteAsync(contacts, disableInstead, actor);
        }
    }

    /// <summary>Báo trước, không mở hộp xoá, khi lõi chắc chắn từ chối: đang dùng trong luật, hoặc chưa biết có dùng hay không.</summary>
    internal bool CanAskToDelete(IReadOnlyList<ContactRow> contacts)
    {
        if (!RequireSelection(contacts))
        {
            return false;
        }

        if (_ruleCounts is not { } counts)
        {
            ShowMessage(() => (UiText.Get("ContactIssue_UsageUnknown"), UiTheme.StatusTrouble));
            return false;
        }

        var used = contacts.Where(c => counts.GetValueOrDefault(c.Id) > 0).ToList();
        if (used.Count > 0)
        {
            ShowMessage(() => (UiText.Format("Contact_InUse", string.Join(", ", used.Take(3).Select(c => $"{c.Settings.Name} ({UiFormat.Number(counts[c.Id])})"))
                + (used.Count > 3 ? " …" : string.Empty)), UiTheme.StatusTrouble));
            return false;
        }

        return true;
    }

    internal Task DeleteAsync(IReadOnlyList<ContactRow> contacts, bool disableInstead, AdminUser actor)
    {
        var ids = contacts.Select(c => c.Id).ToList();
        return RunWriteAsync(contacts, () => disableInstead
            ? _catalog.SetEnabledAsync(ids, false, actor, CancellationToken.None)
            : _catalog.DeleteAsync(ids, actor, CancellationToken.None));
    }

    private bool RequireSelection(IReadOnlyList<ContactRow> contacts)
    {
        if (contacts.Count == 0)
        {
            ShowMessage(() => (UiText.Get("Contact_SelectAny"), UiTheme.StatusTrouble));
        }

        return contacts.Count > 0;
    }

    /// <summary>Thao tác ghi không có hộp thoại riêng: lỗi hiện ở dòng trạng thái.</summary>
    private async Task RunWriteAsync(IReadOnlyList<ContactRow> contacts, Func<Task<CatalogWriteResult<ContactProblem>>> action)
    {
        SetBusy(true);
        try
        {
            var result = await action();
            _message = null;
            Poll();
            if (!result.Succeeded)
            {
                ShowMessage(() => (string.Join(" · ", ContactFormat.ProblemLines(result, p => p >= 0 && p < contacts.Count ? contacts[p].Settings.Name : string.Empty)),
                    UiTheme.StatusAlarm));
            }
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report("Ghi danh bạ", ex);
            ShowMessage(() => (ex.Message, UiTheme.StatusAlarm));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowMessage(Func<(string Text, Color Color)> message)
    {
        _message = message;
        if (!IsDisposed)
        {
            UpdateStatusLabel();
        }
    }

    private void SetBusy(bool busy)
    {
        if (!IsDisposed)
        {
            _busy = busy;
            UseWaitCursor = busy;
            UpdateButtons();
        }
    }
}
