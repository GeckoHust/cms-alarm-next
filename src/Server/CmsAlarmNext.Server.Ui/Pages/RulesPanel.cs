using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Tab Luật (LCB-05): danh sách, lọc, sắp xếp, chọn cột, thêm / sửa / sao chép / bật tắt / sửa hàng loạt / xoá hẳn. "Cần xem lại" tách khỏi bật / tắt; tham chiếu chưa đọc được là
/// "chưa kiểm hết", không phải cảnh báo. Chỉ dựng lại khi một trong bốn danh mục đổi; lưới ở chế độ ảo.
/// </summary>
internal sealed class RulesPanel : UserControl
{
    private static readonly string[] ColumnNames = ["index", "input", "name", "priority", "condition", "active", "actions", "state", "site", "rearm", "note"];
    private static readonly HashSet<string> HiddenByDefault = ["site", "rearm", "note"];

    private readonly PageContext _context;
    private readonly RuleCommands _commands;
    private readonly IRuleCatalog _catalog;
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly ToolTip _toolTip = new();
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _copyButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Button _moreButton = UiGrid.Button();
    private readonly ContextMenuStrip _moreMenu = new();
    private readonly ToolStripMenuItem _enableItem = new();
    private readonly ToolStripMenuItem _disableItem = new();
    private readonly ToolStripMenuItem _bulkItem = new();
    private readonly ToolStripMenuItem _columnsItem = new();
    private readonly TextBox _searchBox = UiGrid.Input(220);
    private readonly StatusChip _chipAll = new();
    private readonly StatusChip _chipOn = new() { DotColor = UiTheme.StatusOk };
    private readonly StatusChip _chipOff = new() { DotColor = UiTheme.StatusOff };
    private readonly StatusChip _chipReview = new() { DotColor = UiTheme.StatusTrouble, AlertColor = UiTheme.StatusTrouble };
    private readonly StatusChip _chipUnchecked = new() { Visible = false };
    private readonly ComboBox _siteFilter = UiGrid.Combo(130);
    private readonly SiteScopeBinding _siteBinding;
    private readonly ComboBox _deviceFilter = UiGrid.Combo(150);
    private readonly ComboBox _priorityFilter = UiGrid.Combo(110);
    private readonly DataGridView _grid = UiGrid.Create();
    private readonly ContextMenuStrip _rowMenu = new();
    private readonly ToolStripMenuItem _rowEdit = new();
    private readonly ToolStripMenuItem _rowCopy = new();
    private readonly ToolStripMenuItem _rowEnable = new();
    private readonly ToolStripMenuItem _rowDisable = new();
    private readonly ToolStripMenuItem _rowDelete = new();
    private readonly Label _statusLabel = UiGrid.Label();
    private readonly Button _detailsButton = UiGrid.Button();
    private readonly TextBox _detailsBox = new();

    private List<RuleView> _rules = [];
    private List<RuleView> _visible = [];
    private Dictionary<Guid, DeviceSite> _siteById = [];
    private RuleVersions? _versions;
    private string _sortColumn = "input";
    private bool _sortAscending = true;
    private StateFilter _stateFilter = StateFilter.All;
    private Func<(string Text, Color Color)>? _message;
    private bool _busy;
    private bool _restoringSelection;
    private bool _refreshingFilters;
    private bool _applyingPreferences;

    internal enum StateFilter
    {
        All,
        On,
        Off,
        Review,
        NotFullyChecked,
    }

    /// <summary>Một dòng: luật kèm phần tra sẵn (tên kênh, cảnh báo, chữ để tìm).</summary>
    internal sealed record RuleView(AlarmRuleRow Row, Lookup<PointInfo> Point, RuleReview Review, string Input, string Actions, string SearchText)
    {
        public Guid Id => Row.Id;

        public AlarmRuleDraft Settings => Row.Settings;
    }

    public RulesPanel(PageContext context, RuleCommands commands)
    {
        _context = context;
        _commands = commands;
        _catalog = commands.Catalog;
        _siteBinding = new SiteScopeBinding(context.Scope, SiteOf, _siteFilter);
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        Build();
        ApplyPreferences();
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Rebuild();
        };
    }

    // ───────────────────────────── Test

    internal DataGridView Grid => _grid;

    internal IReadOnlyList<RuleView> VisibleRules => _visible;

    internal int RebuildCount { get; private set; }

    internal string StatusText => _statusLabel.Text;

    internal string DetailsText => _detailsBox.Text;

    internal bool DetailsShown => _detailsBox.Tag is true;

    internal (int All, int On, int Off, int Review, int NotFullyChecked) ChipCounts =>
        (_chipAll.Count, _chipOn.Count, _chipOff.Count, _chipReview.Count, _chipUnchecked.Count);

    internal bool IsColumnVisible(string name) => _grid.Columns[name]!.Visible;

    internal void SetColumnVisible(string name, bool visible) =>
        _columnsItem.DropDownItems.Cast<ToolStripMenuItem>().Single(i => (string)i.Tag! == name).Checked = visible;

    internal (string Column, bool Ascending) Sort => (_sortColumn, _sortAscending);

    internal IReadOnlyList<string> DeviceFilterItems => [.. _deviceFilter.Items.Cast<object>().Select(i => i.ToString() ?? string.Empty)];

    internal void FilterDevice(string text) => _deviceFilter.SelectedIndex = DeviceFilterItems.ToList().IndexOf(text);

    internal void FilterSite(string text) => _siteFilter.SelectedIndex = _siteFilter.Items.Cast<object>().Select(i => i.ToString()).ToList().IndexOf(text);

    internal void FilterPriority(int? priority) => _priorityFilter.SelectedIndex = priority is { } p ? p + 1 : 0;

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
            _siteBinding.Dispose();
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
        _addButton.Text = UiText.Get("Rule_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _copyButton.Text = UiText.Get("Rule_Copy");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _moreButton.Text = UiText.Get("Dev_More") + "  ▾";
        _toolTip.SetToolTip(_addButton, UiText.Get("Rule_TipAdd"));
        _toolTip.SetToolTip(_editButton, UiText.Get("Rule_TipEdit"));
        _toolTip.SetToolTip(_copyButton, UiText.Get("Rule_TipCopy"));
        _toolTip.SetToolTip(_deleteButton, UiText.Get("Rule_TipDelete"));
        _enableItem.Text = _rowEnable.Text = UiText.Get("Dev_Enable");
        _disableItem.Text = _rowDisable.Text = UiText.Get("Dev_Disable");
        _bulkItem.Text = UiText.Get("Dev_BulkEdit");
        _columnsItem.Text = UiText.Get("Dev_Columns");
        _rowEdit.Text = UiText.Get("Dev_Edit");
        _rowCopy.Text = UiText.Get("Rule_Copy");
        _rowDelete.Text = UiText.Get("Dev_Delete");
        _searchBox.PlaceholderText = UiText.Get("Rule_SearchPlaceholder");
        foreach (var name in ColumnNames)
        {
            _grid.Columns[name]!.HeaderText = UiText.Get("RuleCol_" + name);
        }

        foreach (ToolStripMenuItem item in _columnsItem.DropDownItems)
        {
            item.Text = UiText.Get("RuleCol_" + (string)item.Tag!);
        }

        UpdateDetailsButton();
        if (_versions is not null)
        {
            BuildViews();   // chữ trong dòng (hành động, "không còn"…) theo ngôn ngữ
            Rebuild();
        }
    }

    /// <summary>Đọc lại khi một trong bốn danh mục đổi (trang gọi mỗi giây).</summary>
    public void Poll()
    {
        var versions = _catalog.Versions;
        if (versions == _versions)
        {
            return;
        }

        _versions = versions;
        BuildViews();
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

        if (keyData == Keys.Enter && _grid.ContainsFocus)
        {
            ShowDetails(!DetailsShown);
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
            case Keys.Control | Keys.Shift | Keys.C:
                CopySelected();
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
        SetSort(column, ascending);
        Rebuild();
        SavePreferences();
    }

    /// <summary>Chọn các luật đang hiện theo id (sau khi lưu; test gọi trực tiếp).</summary>
    internal void SelectRules(IReadOnlyCollection<Guid> ids)
    {
        var index = _visible.FindIndex(v => ids.Contains(v.Id));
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
        SelectionChanged();
    }

    internal void ShowDetails(bool show)
    {
        _detailsBox.Tag = show;
        _detailsBox.Visible = show;
        UpdateDetailsButton();
        UpdateDetails();
    }

    // ───────────────────────────── Dựng giao diện

    private (StatusChip Chip, StateFilter Filter)[] Chips =>
    [
        (_chipAll, StateFilter.All), (_chipOn, StateFilter.On), (_chipOff, StateFilter.Off), (_chipReview, StateFilter.Review),
        (_chipUnchecked, StateFilter.NotFullyChecked),
    ];

    private void Build()
    {
        foreach (var (button, icon) in new (Button, IconChar)[]
        {
            (_addButton, IconChar.Plus), (_editButton, IconChar.PenToSquare), (_copyButton, IconChar.Clone), (_deleteButton, IconChar.TrashCan),
            (_moreButton, IconChar.EllipsisVertical), (_detailsButton, IconChar.CircleInfo),
        })
        {
            UiIcons.Set(button, icon);
        }

        foreach (var (item, icon) in new (ToolStripMenuItem, IconChar)[]
        {
            (_enableItem, IconChar.Check), (_disableItem, IconChar.Ban), (_bulkItem, IconChar.PenToSquare), (_columnsItem, IconChar.TableColumns),
            (_rowEdit, IconChar.PenToSquare), (_rowCopy, IconChar.Clone), (_rowEnable, IconChar.Check), (_rowDisable, IconChar.Ban), (_rowDelete, IconChar.TrashCan),
        })
        {
            UiIcons.Set(item, icon);
        }

        // Hàng 1: lệnh bên trái, ô tìm bên phải (như trang Camera)
        var commandRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 6, 0, 4) };
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_copyButton);
        UiTheme.StyleSecondary(_moreButton);
        commands.Controls.AddRange([_addButton, _editButton, _copyButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteButton, _moreButton]);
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
        _copyButton.Click += (_, _) => CopySelected();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        _moreButton.Click += (_, _) => _moreMenu.Show(_moreButton, new Point(0, _moreButton.Height));
        _enableItem.Click += async (_, _) => await SetEnabledAsync(true);
        _disableItem.Click += async (_, _) => await SetEnabledAsync(false);
        _bulkItem.Click += (_, _) => BulkEdit();
        _moreMenu.Items.AddRange([_enableItem, _disableItem, _bulkItem, new ToolStripSeparator(), _columnsItem]);
        UiMenus.ApplyDark(_moreMenu);

        // Hàng 2: chip trạng thái bên trái, bộ lọc neo bên phải
        var filterRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 2, 0, 6) };
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var chips = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        foreach (var (chip, filter) in Chips)
        {
            chip.Font = Font;
            chip.MinCountDigits = filter is StateFilter.All or StateFilter.On ? 3 : 2;
            chip.Click += (_, _) => SelectState(filter);
            chips.Controls.Add(chip);
        }

        _chipAll.Selected = true;
        var filters = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        foreach (var combo in new[] { _siteFilter, _deviceFilter, _priorityFilter })
        {
            combo.Margin = new Padding(10, 4, 0, 0);
            combo.SelectedIndexChanged += (_, _) =>
            {
                if (!_refreshingFilters)
                {
                    Rebuild();
                }
            };
            filters.Controls.Add(combo);
        }

        filterRow.Controls.Add(chips, 0, 0);
        filterRow.Controls.Add(filters, 1, 0);

        _grid.Columns.AddRange(
            UiGrid.Column("index", 5),
            UiGrid.Column("input", 23, sortable: true),
            UiGrid.Column("name", 15, sortable: true),
            UiGrid.Column("priority", 7.5F, sortable: true),
            UiGrid.Column("condition", 10, sortable: true),
            UiGrid.Column("active", 11, sortable: true),
            UiGrid.Column("actions", 15, sortable: true),
            UiGrid.Column("state", 23.5F, sortable: true),
            UiGrid.Column("site", 10, sortable: true),
            UiGrid.Column("rearm", 8, sortable: true),
            UiGrid.Column("note", 14, sortable: true));
        _grid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _grid.Columns["priority"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        foreach (var name in ColumnNames)
        {
            _grid.Columns[name]!.Visible = !HiddenByDefault.Contains(name);
            var item = new ToolStripMenuItem { Tag = name, CheckOnClick = true, Checked = !HiddenByDefault.Contains(name) };
            item.CheckedChanged += (_, _) =>
            {
                _grid.Columns[(string)item.Tag!]!.Visible = item.Checked;
                SavePreferences();
            };
            _columnsItem.DropDownItems.Add(item);
        }

        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellPainting += Grid_CellPainting;
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            // Lý do dài hơn cột, hoặc nhiều lý do: rê chuột xem đủ (bàn phím: Enter mở chi tiết)
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.ColumnIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "state")
            {
                e.ToolTipText = string.Join(Environment.NewLine, RuleFormat.ReviewLines(_visible[e.RowIndex].Review));
            }
        };
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                _columnsItem.DropDown.Show(Cursor.Position);
            }
            else if (_grid.Columns[e.ColumnIndex] is { SortMode: not DataGridViewColumnSortMode.NotSortable, Name: var name })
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
                SelectionChanged();
            }
        };

        _rowEdit.Click += (_, _) => EditSelected();
        _rowCopy.Click += (_, _) => CopySelected();
        _rowEnable.Click += async (_, _) => await SetEnabledAsync(true);
        _rowDisable.Click += async (_, _) => await SetEnabledAsync(false);
        _rowDelete.Click += async (_, _) => await DeleteSelectedAsync();
        _rowMenu.Items.AddRange([_rowEdit, _rowCopy, _rowEnable, _rowDisable, new ToolStripSeparator(), _rowDelete]);
        UiMenus.ApplyDark(_rowMenu);

        // Chi tiết gập sẵn: danh sách cần chỗ hơn
        _detailsBox.Dock = DockStyle.Bottom;
        _detailsBox.Multiline = true;
        _detailsBox.ReadOnly = true;
        _detailsBox.ScrollBars = ScrollBars.Vertical;
        _detailsBox.BorderStyle = BorderStyle.FixedSingle;
        _detailsBox.BackColor = UiTheme.CardBackground;
        _detailsBox.ForeColor = UiTheme.TextPrimary;
        _detailsBox.Height = Font.Height * 7;
        _detailsBox.Visible = false;
        _detailsBox.Tag = false;
        UiTheme.StyleSecondary(_detailsButton);
        _detailsButton.Dock = DockStyle.Right;
        _detailsButton.Margin = Padding.Empty;
        _detailsButton.Click += (_, _) => ShowDetails(!DetailsShown);
        var statusRow = new Panel { Dock = DockStyle.Bottom, Height = Font.Height + 16, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 3, 0, 0) };
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        statusRow.Controls.AddRange([_statusLabel, _detailsButton]);
        Controls.AddRange([_grid, _detailsBox, statusRow, filterRow, commandRow]);
        SetSort(_sortColumn, _sortAscending);
    }

    private void UpdateDetailsButton() => _detailsButton.Text = UiText.Get(DetailsShown ? "Rule_HideDetails" : "Rule_ShowDetails");

    // ───────────────────────────── Dữ liệu, lọc, sắp xếp

    private void BuildViews()
    {
        var references = _catalog.References;
        _siteById = _context.Services.Devices.GetSites().ToDictionary(s => s.Id);
        _rules = [.. _catalog.State.Rules.Values.Select(row =>
        {
            var s = row.Settings;
            var point = references.Input(s.Input);
            var input = RuleFormat.Input(s.Input, point);
            var names = s.Actions.Cameras.Select(c => references.Camera(c).Value?.Name).Concat(s.Actions.Recipients.Select(r => references.Contact(r.ContactId).Value?.Name));
            return new RuleView(row, point, _catalog.Review(s), input, RuleFormat.Actions(s.Actions), string.Join('\n', names.OfType<string>().Prepend(s.Note).Prepend(input).Prepend(s.Name)));
        })];
        RefreshFilterChoices();
    }

    /// <summary>Mục ô lọc: <see cref="Any"/> = tất cả; id null = chưa có site.</summary>
    private sealed record FilterItem(bool Any, Guid? Id, string Text)
    {
        public override string ToString() => Text;
    }

    /// <summary>Mục ô lọc site ⇒ lựa chọn site (GD-05e).</summary>
    private static SiteSelection? SiteOf(object? item) => item is FilterItem i
        ? i.Any ? SiteSelection.All : i.Id is { } id ? SiteSelection.Of(id) : SiteSelection.Local
        : null;

    /// <summary>Ô lọc site đang khoá theo site đang làm việc (test).</summary>
    internal bool SiteFilterLocked => !_siteFilter.Enabled;

    private void RefreshFilterChoices()
    {
        _refreshingFilters = true;
        try
        {
            Fill(_siteFilter,
            [
                new(true, null, UiText.Get("Rule_AllSites")), new(false, null, SitePicker.LocalTextOf(_context.Services.Devices)),
                .. _siteById.Values.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => new FilterItem(false, s.Id, s.Name)),
            ]);
            Fill(_deviceFilter,
            [
                new(true, null, UiText.Get("Rule_AllDevices")),
                .. _rules.Where(v => v.Point.Value is not null).Select(v => (v.Settings.Input.DeviceId, v.Point.Value!.DeviceName)).Distinct()
                    .OrderBy(d => d.DeviceName, StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.DeviceId).Select(d => new FilterItem(false, d.DeviceId, d.DeviceName)),
            ]);
            UiGrid.SetItems(_priorityFilter, [UiText.Get("Rule_AllPriorities"), .. Enumerable.Range(0, AlarmRuleDraft.MaxPriority + 1).Select(RuleFormat.Priority)]);
            _siteBinding.Apply();
        }
        finally
        {
            _refreshingFilters = false;
        }

        static void Fill(ComboBox combo, List<FilterItem> items)
        {
            var selected = combo.SelectedItem as FilterItem;
            combo.BeginUpdate();
            combo.Items.Clear();
            combo.Items.AddRange([.. items]);
            combo.EndUpdate();
            combo.SelectedIndex = Math.Max(0, items.FindIndex(i => selected is not null && i.Any == selected.Any && i.Id == selected.Id));
        }
    }

    private bool Matches(RuleView v)
    {
        var site = _siteFilter.SelectedItem as FilterItem;
        var device = _deviceFilter.SelectedItem as FilterItem;
        var search = _searchBox.Text.Trim();

        // Chưa biết site của luật (thiết bị chưa đọc được) thì không loại luật khỏi danh sách theo site
        return (site is null || site.Any || v.Point.State == LookupState.Unknown || (v.Point.Value is { } point && point.SiteId == site.Id))
            && (device is null || device.Any || v.Settings.Input.DeviceId == device.Id)
            && (_priorityFilter.SelectedIndex <= 0 || v.Settings.Priority == _priorityFilter.SelectedIndex - 1)
            && MatchesState(v, _stateFilter)
            && (search.Length == 0 || v.SearchText.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    private static bool MatchesState(RuleView v, StateFilter filter) => filter switch
    {
        StateFilter.On => v.Settings.Enabled,
        StateFilter.Off => !v.Settings.Enabled,
        StateFilter.Review => v.Review.NeedsReview,
        StateFilter.NotFullyChecked => !v.Review.Complete,
        _ => true,
    };

    private void Rebuild()
    {
        var selected = SelectedRules().Select(v => v.Id).ToHashSet();
        var currentId = _grid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _visible.Count ? _visible[r].Id : (Guid?)null;
        var firstRow = _grid.FirstDisplayedScrollingRowIndex;

        // Chip "chưa kiểm hết" biến mất khi đã kiểm đủ: không để lại bộ lọc không bấm bỏ được
        if (_stateFilter == StateFilter.NotFullyChecked && _rules.All(v => v.Review.Complete))
        {
            _stateFilter = StateFilter.All;
            foreach (var (chip, filter) in Chips)
            {
                chip.Selected = filter == StateFilter.All;
            }
        }

        _visible = [.. _rules.Where(Matches)];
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
        UpdateChips();
        SelectionChanged();
    }

    private int Compare(RuleView a, RuleView b)
    {
        static int Text(string x, string y) => string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
        var (x, y) = (a.Settings, b.Settings);
        var result = _sortColumn switch
        {
            "name" => Text(x.Name, y.Name),
            "priority" => x.Priority.CompareTo(y.Priority),
            "condition" => x.Condition.CompareTo(y.Condition),
            "active" => Text(RuleFormat.Active(x.Active), RuleFormat.Active(y.Active)),
            "actions" => Text(a.Actions, b.Actions),
            "state" => StateRank(a).CompareTo(StateRank(b)),
            "site" => Text(SiteName(a), SiteName(b)),
            "rearm" => x.RearmSeconds.CompareTo(y.RearmSeconds),
            "note" => Text(x.Note, y.Note),
            _ => CompareInput(a, b),
        };
        if (result != 0)
        {
            return _sortAscending ? result : -result;
        }

        // Cùng giá trị: theo đầu vào, rồi đúng thứ tự chạy của bộ quyết định (ưu tiên lớn trước, tên, id)
        result = CompareInput(a, b);
        if (result == 0)
        {
            result = y.Priority.CompareTo(x.Priority);
        }

        if (result == 0)
        {
            result = string.CompareOrdinal(RuleRules.NameKey(x.Name), RuleRules.NameKey(y.Name));
        }

        return result != 0 ? result : a.Id.CompareTo(b.Id);

        // Kênh không tra được tên nằm cuối; cùng thiết bị xếp theo số kênh (DI2 trước DI10)
        static int CompareInput(RuleView a, RuleView b)
        {
            var known = (a.Point.Value is null).CompareTo(b.Point.Value is null);
            var device = known != 0 ? known : Text(a.Point.Value?.DeviceName ?? string.Empty, b.Point.Value?.DeviceName ?? string.Empty);
            if (device == 0)
            {
                device = a.Settings.Input.DeviceId.CompareTo(b.Settings.Input.DeviceId);
            }

            return device != 0 ? device : a.Settings.Input.Index.CompareTo(b.Settings.Input.Index);
        }
    }

    /// <summary>Cần xem lại lên đầu khi sắp theo trạng thái (cần chú ý trước).</summary>
    private static int StateRank(RuleView v) => v.Review.NeedsReview ? 0 : !v.Review.Complete ? 1 : v.Settings.Enabled ? 2 : 3;

    private string SiteName(RuleView v) => v.Point.State switch
    {
        LookupState.Found when v.Point.Value!.SiteId is null => SitePicker.LocalText,
        LookupState.Found => SitePicker.NameOf(_siteById, v.Point.Value!.SiteId),
        LookupState.Missing => string.Empty,
        _ => UiText.Get("Rule_NotRead"),
    };

    private void RestoreSelection(HashSet<Guid> selected, Guid? currentId, int firstRow)
    {
        if (_visible.Count == 0)
        {
            return;
        }

        var currentIndex = currentId is null ? -1 : _visible.FindIndex(v => v.Id == currentId);
        if (currentIndex >= 0 && _grid.CurrentCell?.RowIndex != currentIndex
            && _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible) is { } firstColumn)
        {
            _grid.CurrentCell = _grid.Rows[currentIndex].Cells[firstColumn.Index];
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

    internal List<RuleView> SelectedRules() =>
        [.. _grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < _visible.Count).OrderBy(r => r.Index).Select(r => _visible[r.Index])];

    private void UpdateChips()
    {
        // Đếm trong site đang làm việc (GD-05e); chưa tra được thiết bị ⇒ vẫn đếm (như bộ lọc site: chưa biết site thì không loại)
        var scope = _siteBinding.Current;
        var rules = _rules.Where(v => v.Point.State == LookupState.Unknown || scope.Includes(v.Point.Value?.SiteId)).ToList();
        int Count(StateFilter filter) => rules.Count(v => MatchesState(v, filter));
        _chipAll.SetContent(UiText.Get("Dev_ChipAll"), rules.Count);
        _chipOn.SetContent(UiText.Get("RuleState_On"), Count(StateFilter.On));
        _chipOff.SetContent(UiText.Get("RuleState_Off"), Count(StateFilter.Off));
        _chipReview.SetContent(UiText.Get("Rule_NeedsReview"), Count(StateFilter.Review));
        _chipUnchecked.SetContent("? " + UiText.Get("Rule_NotFullyChecked"), Count(StateFilter.NotFullyChecked));
        _chipUnchecked.Visible = _chipUnchecked.Count > 0;
    }

    private void SelectionChanged()
    {
        UpdateButtons();
        UpdateStatusLabel();
        UpdateDetails();
    }

    private void UpdateButtons()
    {
        // Chỉ tắt khi đang bận: nút tắt trên nền tối gần như mất chữ — chọn chưa đúng thì bấm vào báo ở dòng trạng thái
        foreach (var button in new[] { _addButton, _editButton, _copyButton, _deleteButton, _moreButton })
        {
            button.Enabled = !_busy;
        }

        var selected = SelectedRules();
        _enableItem.Enabled = !_busy && selected.Any(v => !v.Settings.Enabled);
        _disableItem.Enabled = !_busy && selected.Any(v => v.Settings.Enabled);
        _bulkItem.Enabled = !_busy && selected.Count > 0;
    }

    private void UpdateStatusLabel()
    {
        if (_versions is not { RulesLoaded: true } versions)
        {
            SetStatus(UiText.Get("Rule_NotLoaded"), UiTheme.StatusTrouble);
            return;
        }

        var counts = UiText.Format("Rule_Status", UiFormat.Number(_visible.Count), UiFormat.Number(_rules.Count), UiFormat.Number(_grid.SelectedRows.Count));
        if (_message?.Invoke() is { } message)
        {
            SetStatus($"{counts}   ·   {message.Text}", message.Color);
        }
        else if (!versions.DevicesLoaded)
        {
            SetStatus($"{counts}   ·   {UiText.Get("Rule_DevicesNotLoaded")}", UiTheme.StatusTrouble);
        }
        else
        {
            SetStatus(counts, UiTheme.TextSecondary);
        }
    }

    private void SetStatus(string text, Color color)
    {
        (_statusLabel.Text, _statusLabel.ForeColor) = (text, color);
        _toolTip.SetToolTip(_statusLabel, text);   // dòng dài bị cắt: rê chuột xem đủ
    }

    private void UpdateDetails()
    {
        if (DetailsShown)
        {
            _detailsBox.Text = SelectedRules() is [var only] ? Details(only) : UiText.Get("Rule_SelectOne");
        }
    }

    private string Details(RuleView v)
    {
        var s = v.Settings;
        var references = _catalog.References;
        var lines = new List<string>
        {
            $"{s.Name}   ·   {v.Input}   ·   {UiText.Get(s.Enabled ? "RuleState_On" : "RuleState_Off")}",
            string.Join("   ·   ", UiText.Format("Rule_DetailPriority", s.Priority), RuleFormat.Condition(s.Condition), RuleFormat.Active(s.Active),
                UiText.Format("Rule_DetailRearm", s.RearmSeconds)),
        };
        lines.AddRange(RuleFormat.ReviewLines(v.Review));

        // Cùng đầu vào: đúng thứ tự chạy của bộ quyết định
        var same = _rules.Where(o => o.Settings.Input == s.Input).OrderByDescending(o => o.Settings.Priority)
            .ThenBy(o => RuleRules.NameKey(o.Settings.Name), StringComparer.Ordinal).ThenBy(o => o.Id).Select(o => o.Settings.Name).ToList();
        if (same.Count > 1)
        {
            lines.Add(UiText.Format("Rule_DetailOrder", string.Join(" → ", same)));
        }

        lines.Add(UiText.Get("RuleCol_actions") + ": " + v.Actions);
        void Add(string key, IEnumerable<string> names)
        {
            var list = names.ToList();
            if (list.Count > 0)
            {
                lines.Add($"{UiText.Get(key)}: {string.Join(", ", list)}");
            }
        }

        Add("RuleField_Cameras", s.Actions.Cameras.Select(c => RuleFormat.Camera(references.Camera(c))));
        Add("RuleField_Outputs", s.Actions.Outputs.Select(o => RuleFormat.Output(o, references.Output(o))));
        Add("RuleField_Recipients", s.Actions.Recipients.Select(r => $"{RuleFormat.Contact(references.Contact(r.ContactId))} ({RuleFormatChannels(r)})"));
        if (s.Note.Length > 0)
        {
            lines.Add($"{UiText.Get("RuleField_Note")}: {s.Note}");
        }

        return string.Join(Environment.NewLine, lines);

        static string RuleFormatChannels(RuleRecipient r) =>
            string.Join(", ", new[] { r.Email ? "Email" : null, r.Sms ? "SMS" : null, r.Zalo ? "Zalo" : null }.OfType<string>());
    }

    // ───────────────────────────── Lưới

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var v = _visible[e.RowIndex];
        var s = v.Settings;
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "input" => v.Input,
            "name" => s.Name,
            "priority" => s.Priority.ToString(UiText.Culture),
            "condition" => RuleFormat.Condition(s.Condition),
            "active" => RuleFormat.Active(s.Active),
            "actions" => v.Actions,
            "state" => RuleFormat.State(s, v.Review),
            "site" => SiteName(v),
            "rearm" => UiText.Format("Rule_Seconds", s.RearmSeconds),
            _ => s.Note,
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && !_visible[e.RowIndex].Settings.Enabled)
        {
            e.CellStyle.ForeColor = UiTheme.StatusOff;
        }
    }

    /// <summary>Trạng thái: chấm bật / tắt + chữ một dòng; cần xem lại chữ cam và vạch cam đầu dòng (không chỉ dựa vào màu: có ▲ và lý do).</summary>
    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.ColumnIndex < 0 || e.Graphics is null)
        {
            return;
        }

        var v = _visible[e.RowIndex];
        var column = _grid.Columns[e.ColumnIndex];
        if (column.Name == "state")
        {
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            var size = Math.Max(6, Font.Height / 2);
            var x = e.CellBounds.X + LogicalToDeviceUnits(6);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(v.Settings.Enabled ? UiTheme.StatusOk : UiTheme.StatusOff))
            {
                e.Graphics.FillEllipse(brush, x, e.CellBounds.Y + ((e.CellBounds.Height - size) / 2), size, size);
            }

            var left = x + size + LogicalToDeviceUnits(6);
            var color = v.Review.NeedsReview ? UiTheme.StatusTrouble : v.Settings.Enabled ? UiTheme.TextSecondary : UiTheme.StatusOff;
            TextRenderer.DrawText(e.Graphics, RuleFormat.State(v.Settings, v.Review), e.CellStyle?.Font ?? Font,
                new Rectangle(left, e.CellBounds.Y, Math.Max(0, e.CellBounds.Right - left), e.CellBounds.Height), color,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }
        else if (v.Review.NeedsReview && column.DisplayIndex == _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible)?.DisplayIndex)
        {
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);
            using var bar = new SolidBrush(UiTheme.StatusTrouble);
            e.Graphics.FillRectangle(bar, e.CellBounds.X, e.CellBounds.Y + 1, LogicalToDeviceUnits(3), e.CellBounds.Height - 2);
            e.Handled = true;
        }
    }

    private void SetSort(string column, bool ascending)
    {
        (_sortColumn, _sortAscending) = (column, ascending);
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.HeaderCell.SortGlyphDirection = c.Name != column ? SortOrder.None : ascending ? SortOrder.Ascending : SortOrder.Descending;
        }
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

        var selected = SelectedRules();
        _rowEdit.Visible = _rowCopy.Visible = selected.Count == 1;
        _rowEnable.Visible = selected.Any(v => !v.Settings.Enabled);
        _rowDisable.Visible = selected.Any(v => v.Settings.Enabled);
        _rowMenu.Show(Cursor.Position);
    }

    // ───────────────────────────── Ghi nhớ lựa chọn

    private void ApplyPreferences()
    {
        RulesPagePreferences? saved;
        try
        {
            saved = _context.Services.Preferences.Load().Rules;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Đọc sở thích trang Luật cảnh báo", ex);
            return;
        }

        if (saved is null)
        {
            return;
        }

        _applyingPreferences = true;
        try
        {
            // Cột không có trong tệp (thêm ở bản sau) giữ mặc định; lựa chọn làm ẩn hết mọi cột thì bỏ qua
            if (saved.Columns is { } columns)
            {
                var wanted = ColumnNames.ToDictionary(n => n, n => columns.TryGetValue(n, out var shown) ? shown : !HiddenByDefault.Contains(n));
                if (wanted.Values.Any(shown => shown))
                {
                    foreach (ToolStripMenuItem item in _columnsItem.DropDownItems)
                    {
                        item.Checked = wanted[(string)item.Tag!];
                    }
                }
            }

            if (saved.SortColumn is { } column && _grid.Columns[column] is { SortMode: not DataGridViewColumnSortMode.NotSortable })
            {
                SetSort(column, saved.SortAscending);
            }
        }
        finally
        {
            _applyingPreferences = false;
        }
    }

    private void SavePreferences()
    {
        if (_applyingPreferences)
        {
            return;
        }

        var current = new RulesPagePreferences(ColumnNames.ToDictionary(n => n, n => _grid.Columns[n]!.Visible), _sortColumn, _sortAscending);
        try
        {
            var store = _context.Services.Preferences;
            store.Save(store.Load() with { Rules = current });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Lưu sở thích trang Luật cảnh báo", ex);
        }
    }

    // ───────────────────────────── Thao tác

    private bool RequireLoaded()
    {
        if (_catalog.Versions.RulesLoaded)
        {
            return true;
        }

        UpdateStatusLabel();   // đang báo "chưa đọc được danh mục luật"
        return false;
    }

    private void OpenEditor(AlarmRuleRow? rule)
    {
        if (!RequireLoaded())
        {
            return;
        }

        var saved = _commands.OpenEditor(FindForm(), rule);

        // Kể cả khi huỷ: có thể vừa thêm người nhận, hoặc nơi khác đã sửa
        Poll();
        if (saved is { } id)
        {
            SelectRules([id]);
        }

        _grid.Focus();
    }

    private void EditSelected()
    {
        if (!_busy && SingleSelection() is { } rule)
        {
            OpenEditor(rule.Row);
        }
    }

    private RuleView? SingleSelection()
    {
        if (SelectedRules() is [var only])
        {
            return only;
        }

        ShowMessage(() => (UiText.Get("Rule_SelectOne"), UiTheme.StatusTrouble));
        return null;
    }

    private void CopySelected()
    {
        if (_busy || !RequireLoaded() || SingleSelection() is not { } rule || _commands.RequireActor(UiOperation.RuleAdd) is null)
        {
            return;
        }

        using var dialog = new CopyRuleDialog(rule.Row, _context.Services,
            inputs => _commands.RequireActor(UiOperation.RuleAdd) is { } actor ? _catalog.CopyAsync(rule.Id, inputs, actor, CancellationToken.None) : null);
        var copied = dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.SavedIds : [];
        Poll();
        if (copied.Count > 0)
        {
            SelectRules(copied);
            ShowMessage(() => (UiText.Format("Rule_Copied", copied.Count), UiTheme.StatusOk));
        }
    }

    internal async Task SetEnabledAsync(bool enabled)
    {
        var rules = SelectedRules();
        if (RequireSelection(rules) && _commands.RequireActor(UiOperation.RuleEdit) is { } actor)
        {
            await RunWriteAsync(rules, () => _catalog.UpdateManyAsync([.. rules.Select(v => v.Id)], new AlarmRulePatch(Enabled: enabled), actor, CancellationToken.None));
        }
    }

    private void BulkEdit()
    {
        var rules = SelectedRules();
        if (!RequireSelection(rules) || _commands.RequireActor(UiOperation.RuleEdit) is null)
        {
            return;
        }

        var ids = rules.Select(v => v.Id).ToList();
        using var dialog = new RuleBulkEditDialog([.. rules.Select(v => v.Row)], _context.Services,
            patch => _commands.RequireActor(UiOperation.RuleEdit) is { } actor ? _catalog.UpdateManyAsync(ids, patch, actor, CancellationToken.None) : null);
        dialog.ShowDialog(FindForm());
        Poll();
    }

    private async Task DeleteSelectedAsync()
    {
        var rules = SelectedRules();
        if (!RequireSelection(rules) || _commands.RequireActor(UiOperation.RuleDelete) is null)
        {
            return;
        }

        bool disableInstead;
        using (var dialog = new DeleteRulesDialog([.. rules.Select(v => v.Settings.Name)], InputsLeftWithoutRules(rules), _context.Services.Errors))
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
            {
                return;
            }

            disableInstead = dialog.DisableInstead;
        }

        // Phiên có thể đã hết trong lúc hộp mở
        if (_commands.RequireActor(disableInstead ? UiOperation.RuleEdit : UiOperation.RuleDelete) is { } actor)
        {
            await DeleteAsync(rules, disableInstead, actor);
        }
    }

    /// <summary>Số đầu vào không còn luật nào sau khi xoá — tính từ chính danh mục luật, không cần danh mục thiết bị.</summary>
    internal int InputsLeftWithoutRules(IReadOnlyList<RuleView> rules)
    {
        var deleting = rules.Select(v => v.Id).ToHashSet();
        return rules.Select(v => v.Settings.Input).Distinct().Count(input => _catalog.State.RulesOf(input).All(r => deleting.Contains(r.Id)));
    }

    internal Task DeleteAsync(IReadOnlyList<RuleView> rules, bool disableInstead, AdminUser actor)
    {
        var ids = rules.Select(v => v.Id).ToList();
        return RunWriteAsync(rules, () => disableInstead
            ? _catalog.UpdateManyAsync(ids, new AlarmRulePatch(Enabled: false), actor, CancellationToken.None)
            : _catalog.DeleteAsync(ids, actor, CancellationToken.None));
    }

    private bool RequireSelection(IReadOnlyList<RuleView> rules)
    {
        if (!RequireLoaded())
        {
            return false;
        }

        if (rules.Count == 0)
        {
            ShowMessage(() => (UiText.Get("Rule_SelectAny"), UiTheme.StatusTrouble));
        }

        return rules.Count > 0;
    }

    /// <summary>Thao tác ghi không có hộp thoại riêng: lỗi hiện ở dòng trạng thái.</summary>
    private async Task RunWriteAsync(IReadOnlyList<RuleView> rules, Func<Task<CatalogWriteResult<RuleProblem>>> action)
    {
        SetBusy(true);
        try
        {
            var result = await action();
            _message = null;
            Poll();
            if (!result.Succeeded)
            {
                ShowMessage(() => (string.Join(" · ", RuleFormat.ProblemLines(result, p => p >= 0 && p < rules.Count ? rules[p].Settings.Name : string.Empty)), UiTheme.StatusAlarm));
            }
        }
        catch (Exception ex)
        {
            // Lỗi lúc ghi = chưa biết đã lưu hay chưa; lần ghi sau lõi đọc lại trước
            _context.Services.Errors.Report("Ghi danh mục luật cảnh báo", ex);
            ShowMessage(() => (UiText.Format("Rule_SaveUnknown", ex.Message), UiTheme.StatusAlarm));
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
