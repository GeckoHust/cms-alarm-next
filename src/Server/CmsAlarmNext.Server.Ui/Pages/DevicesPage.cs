using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Thiết bị (kế hoạch mục 5, đợt GD-02; thiết kế lại 2026-11-21): danh sách phẳng, bỏ Line. Tab Thiết bị: thanh lệnh (một nút chính,
/// Xoá màu đỏ, lệnh ít dùng trong menu Thêm), chip trạng thái có số đếm, tìm / lọc / sắp xếp / chọn cột, menu chuột phải, khung kênh của
/// thiết bị đang chọn,
/// thêm / sửa / nhân bản mở hộp thoại riêng, thêm hàng loạt / sửa hàng loạt, xoá mềm + khôi phục, nhập / xuất Excel có xem trước. Tab Kênh: lưới phẳng mọi kênh,
/// sửa hàng loạt, đổi tên theo mẫu, walk test.
/// Trang không chứa luật nghiệp vụ: đọc / ghi qua <see cref="IDeviceCatalog"/>; mọi thao tác ghi cần đăng nhập quản trị.
/// Hỏi số phiên bản danh mục mỗi giây trên luồng giao diện; lưới ở chế độ ảo.
/// </summary>
internal sealed class DevicesPage : PageForm
{
    // Thứ tự cột theo chủ dự án (2026-11-21): STT, Tên thiết bị, Địa chỉ IP, Port, Loại, Địa điểm, Khu vực, Trạng thái, rồi các cột phụ (bỏ Mã, Unit, Lần đọc cuối)
    private static readonly string[] DeviceColumnNames =
        ["index", "name", "host", "port", "profile", "site", "area", "state", "poll", "note"];
    private static readonly HashSet<string> HiddenByDefault = ["poll", "note"];

    private readonly PageContext _context;
    private readonly IDeviceCatalog _catalog;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly ToolTip _toolTip = new();

    // Tab
    private readonly TabHeader _devicesTab = new();
    private readonly TabHeader _channelsTab = new();
    private readonly Panel _devicePanel = new() { Dock = DockStyle.Fill };
    private readonly Panel _channelPanel = new() { Dock = DockStyle.Fill };

    // Tab Thiết bị — thanh lệnh: một nút chính, Xoá tách màu đỏ, lệnh ít dùng gom vào menu "Thêm"
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _cloneButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Button _moreButton = UiGrid.Button();
    private readonly ContextMenuStrip _moreMenu = new();
    private readonly ToolStripMenuItem _bulkAddItem = new();
    private readonly ToolStripMenuItem _bulkEditItem = new();
    private readonly ToolStripMenuItem _restoreItem = new();
    private readonly ToolStripMenuItem _importItem = new();
    private readonly ToolStripMenuItem _exportItem = new();
    private readonly ToolStripMenuItem _columnsItem = new();
    private readonly TextBox _searchBox = UiGrid.Input(240);

    // Bộ lọc: chip trạng thái có số đếm + địa điểm, loại, hiện đã xoá
    private readonly StatusChip _chipAll = new();
    private readonly StatusChip _chipConnected = new() { DotColor = UiTheme.StatusOk };
    private readonly StatusChip _chipDisconnected = new() { DotColor = UiTheme.StatusAlarm, AlertColor = UiTheme.StatusAlarm };
    private readonly StatusChip _chipDisabled = new() { DotColor = UiTheme.StatusOff };
    private readonly StatusChip _chipUnknown = new() { DotColor = UiTheme.StatusTrouble };
    private readonly ComboBox _siteFilter = UiGrid.Combo(160);
    private readonly ComboBox _profileFilter = UiGrid.Combo(130);
    private readonly CheckBox _showDeletedBox = UiGrid.Check();
    private readonly DataGridView _deviceGrid = UiGrid.Create();
    private readonly ContextMenuStrip _rowMenu = new();
    private readonly ToolStripMenuItem _rowEdit = new();
    private readonly ToolStripMenuItem _rowClone = new();
    private readonly ToolStripMenuItem _rowDelete = new();
    private readonly ToolStripMenuItem _rowRestore = new();
    private readonly ToolStripMenuItem _rowChannels = new();

    // Khung kênh của thiết bị đang chọn + thanh đáy
    private readonly Panel _detailPanel = new() { Dock = DockStyle.Bottom, AutoSize = true, BackColor = UiTheme.PageBackground };
    private readonly Label _detailTitle = UiGrid.Label();
    private readonly Button _detailToggle = UiGrid.Button();
    private readonly FlowLayoutPanel _detailChips = new() { Dock = DockStyle.Top, AutoSize = false, WrapContents = true, BackColor = UiTheme.PageBackground };
    private readonly Label _statusLabel = UiGrid.Label();
    private bool _detailCollapsed;
    private Guid? _detailDeviceId;

    // Tab Kênh
    private readonly TextBox _channelSearchBox = UiGrid.Input(240);
    private readonly ComboBox _kindFilter = UiGrid.Combo(110);
    private readonly Button _editChannelsButton = UiGrid.Button();
    private readonly CheckBox _walkTestBox = UiGrid.Check();
    private readonly Label _walkTestLabel = UiGrid.Label();
    private readonly Button _walkResetButton = UiGrid.Button();
    private readonly Label _channelCountLabel = UiGrid.Label();
    private readonly DataGridView _channelGrid = UiGrid.Create();

    private IReadOnlyList<DeviceRecord> _devices = [];
    private Dictionary<Guid, DeviceRecord> _byId = [];
    private List<DeviceRecord> _visible = [];
    private IReadOnlyList<ChannelRecord> _channels = [];
    private List<ChannelRecord> _visibleChannels = [];
    private long _configurationVersion = -1;
    private long _liveVersion = -1;
    private string _sortColumn = "name";
    private bool _sortAscending = true;
    private DeviceConnectionState? _stateChoice;
    private DateTimeOffset? _walkStart;
    private bool _busy;
    private bool _channelsShown;
    private bool _restoringSelection;
    private string _detailLanguage = string.Empty;
    private bool _detailCollapsedShown;

    /// <summary>Số lần dựng lại danh sách thiết bị (test chống nhấp nháy).</summary>
    internal int DeviceRebuildCount { get; private set; }

    /// <summary>Số lần tạo lại các chip kênh (test chống nhấp nháy).</summary>
    internal int DetailRebuildCount { get; private set; }

    public DevicesPage(PageContext context)
    {
        _context = context;
        _catalog = context.Services.Devices;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        tabs.Controls.AddRange([_devicesTab, _channelsTab]);
        var tabLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine };
        _devicesTab.Click += (_, _) => ShowChannels(false);
        _channelsTab.Click += (_, _) => ShowChannels(true);

        BuildDeviceTab();
        BuildChannelTab();

        Controls.Add(_channelPanel);
        Controls.Add(_devicePanel);
        Controls.Add(tabLine);
        Controls.Add(tabs);

        _pollTimer.Tick += (_, _) => Poll();
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            RebuildDevices();
            RebuildChannels();
        };
        ResumeLayout(false);
        PerformLayout();

        ShowChannels(false);
        Poll();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_deviceGrid, this);
        UiGrid.FitRowHeight(_channelGrid, this);
        _deviceGrid.RowTemplate.Height += LogicalToDeviceUnits(4);
        _pollTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
            _searchDelay.Dispose();
            _moreMenu.Dispose();
            _rowMenu.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F))
        {
            (_channelsShown ? _channelSearchBox : _searchBox).Focus();
            return true;
        }

        if (!_channelsShown && !_busy)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.N:
                    BeginAdd(null);
                    return true;
                case Keys.F2:
                    BeginEditSelected();
                    return true;
                case Keys.Control | Keys.D:
                    CloneSelected();
                    return true;
                case Keys.Delete when _deviceGrid.ContainsFocus:
                    _ = DeleteSelectedAsync();
                    return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void ApplyLocalization()
    {
        _devicesTab.Text = UiText.Get("Dev_TabDevices");
        _channelsTab.Text = UiText.Get("Dev_TabChannels");
        _addButton.Text = "+  " + UiText.Get("Dev_AddDevice");
        _editButton.Text = UiText.Get("Dev_Edit");
        _cloneButton.Text = UiText.Get("Dev_Clone");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _moreButton.Text = UiText.Get("Dev_More") + "  ▾";
        _toolTip.SetToolTip(_addButton, UiText.Get("Dev_TipAdd"));
        _toolTip.SetToolTip(_editButton, UiText.Get("Dev_TipEdit"));
        _toolTip.SetToolTip(_cloneButton, UiText.Get("Dev_TipClone"));
        _toolTip.SetToolTip(_deleteButton, UiText.Get("Dev_TipDelete"));
        _bulkAddItem.Text = UiText.Get("Dev_BulkAdd");
        _bulkEditItem.Text = UiText.Get("Dev_BulkEdit");
        _restoreItem.Text = UiText.Get("Dev_Restore");
        _importItem.Text = UiText.Get("Dev_Import");
        _exportItem.Text = UiText.Get("Dev_Export");
        _columnsItem.Text = UiText.Get("Dev_Columns");
        _rowEdit.Text = UiText.Get("Dev_Edit");
        _rowClone.Text = UiText.Get("Dev_Clone");
        _rowDelete.Text = UiText.Get("Dev_Delete");
        _rowRestore.Text = UiText.Get("Dev_Restore");
        _rowChannels.Text = UiText.Get("Dev_ViewChannels");
        _searchBox.PlaceholderText = UiText.Get("Dev_SearchPlaceholder");
        _channelSearchBox.PlaceholderText = UiText.Get("Dev_ChannelSearchPlaceholder");
        _showDeletedBox.Text = UiText.Get("Dev_ShowDeleted");
        _editChannelsButton.Text = UiText.Get("Dev_EditChannels");
        _walkTestBox.Text = UiText.Get("Dev_WalkTest");
        _walkResetButton.Text = UiText.Get("Dev_WalkReset");

        UiGrid.SetItems(_kindFilter, [UiText.Get("Dev_AllKinds"), "DI", "DO"]);
        RefreshFilterChoices();

        foreach (var name in DeviceColumnNames)
        {
            _deviceGrid.Columns[name]!.HeaderText = UiText.Get("DevCol_" + name);
        }

        foreach (DataGridViewColumn column in _channelGrid.Columns)
        {
            column.HeaderText = UiText.Get("ChanCol_" + column.Name);
        }

        foreach (ToolStripMenuItem item in _columnsItem.DropDownItems)
        {
            item.Text = UiText.Get("DevCol_" + (string)item.Tag!);
        }

        _detailLanguage = string.Empty;
        UpdateCounts();
        UpdateDetail();
        _deviceGrid.Invalidate();
        _channelGrid.Invalidate();
    }

    internal DataGridView DeviceGrid => _deviceGrid;

    internal int VisibleDeviceCount => _visible.Count;

    internal int VisibleChannelCount => _visibleChannels.Count;

    /// <summary>Đọc lại danh mục nếu số phiên bản đổi (bộ hẹn giờ gọi mỗi giây; test gọi trực tiếp).</summary>
    internal void Poll()
    {
        var configuration = _catalog.ConfigurationVersion;
        var live = _catalog.LiveVersion;
        if (configuration == _configurationVersion && live == _liveVersion)
        {
            return;
        }

        var configurationChanged = configuration != _configurationVersion;
        _configurationVersion = configuration;
        _liveVersion = live;
        _devices = _catalog.GetDevices();
        _byId = _devices.ToDictionary(d => d.Id);
        _channels = _catalog.GetChannels();
        if (configurationChanged)
        {
            RefreshFilterChoices();
        }

        // Chỉ trạng thái sống đổi (vài giây một lần khi có thiết bị chạy): danh sách và thứ tự không đổi — trừ khi đang lọc / sắp theo
        // trạng thái — nên chỉ thay bản ghi theo id rồi vẽ lại. Dựng lại cả danh sách mỗi nhịp làm trang nhấp nháy (lỗi đã gặp 2026-11-21).
        if (!configurationChanged && _stateChoice is null && _sortColumn != "state")
        {
            RefreshLiveDevices();
        }
        else
        {
            RebuildDevices();
        }

        if (configurationChanged)
        {
            RebuildChannels();
        }
        else
        {
            RefreshLiveChannels();
        }
    }

    private void RefreshLiveDevices()
    {
        for (var i = 0; i < _visible.Count; i++)
        {
            if (_byId.TryGetValue(_visible[i].Id, out var fresh))
            {
                _visible[i] = fresh;
            }
        }

        _deviceGrid.Invalidate();
        UpdateChips();
        UpdateCounts();
        UpdateButtons();
        UpdateDetail();
    }

    private void RefreshLiveChannels()
    {
        var byKey = _channels.ToDictionary(Key);
        for (var i = 0; i < _visibleChannels.Count; i++)
        {
            if (byKey.TryGetValue(Key(_visibleChannels[i]), out var fresh))
            {
                _visibleChannels[i] = fresh;
            }
        }

        _channelGrid.Invalidate();
        UpdateCounts();
    }

    // ───────────────────────────── Dựng giao diện

    private void BuildDeviceTab()
    {
        // Hàng 1: lệnh bên trái, ô tìm bên phải
        var commandRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 4) };
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        var gap = new Panel { Width = 14, Height = 1, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_cloneButton);
        UiTheme.StyleSecondary(_moreButton);
        commands.Controls.AddRange([_addButton, _editButton, _cloneButton, gap, _deleteButton, _moreButton]);
        _searchBox.Anchor = AnchorStyles.Right;
        _searchBox.Margin = new Padding(0, 4, 0, 0);
        commandRow.Controls.Add(commands, 0, 0);
        commandRow.Controls.Add(_searchBox, 1, 0);
        _searchBox.TextChanged += (_, _) => RestartSearchDelay();

        _addButton.Click += (_, _) => BeginAdd(null);
        _editButton.Click += (_, _) => BeginEditSelected();
        _cloneButton.Click += (_, _) => CloneSelected();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        _moreButton.Click += (_, _) => _moreMenu.Show(_moreButton, new Point(0, _moreButton.Height));

        _bulkAddItem.Click += (_, _) => BulkAdd();
        _bulkEditItem.Click += (_, _) => BulkEdit();
        _restoreItem.Click += async (_, _) => await RestoreSelectedAsync();
        _importItem.Click += async (_, _) => await ImportAsync();
        _exportItem.Click += async (_, _) => await ExportAsync();
        _moreMenu.Items.AddRange([_bulkAddItem, _bulkEditItem, _restoreItem, new ToolStripSeparator(), _importItem, _exportItem,
            new ToolStripSeparator(), _columnsItem]);
        UiMenus.ApplyDark(_moreMenu);

        // Hàng 2: chip trạng thái + lọc
        var filterRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 2, 0, 6) };
        foreach (var (chip, state) in new (StatusChip, DeviceConnectionState?)[]
            { (_chipAll, null), (_chipConnected, DeviceConnectionState.Connected), (_chipDisconnected, DeviceConnectionState.Disconnected),
              (_chipDisabled, DeviceConnectionState.Disabled), (_chipUnknown, DeviceConnectionState.Unknown) })
        {
            chip.Font = Font;
            chip.Click += (_, _) => SelectState(state);
            filterRow.Controls.Add(chip);
        }

        _chipAll.Selected = true;
        foreach (var combo in new[] { _siteFilter, _profileFilter })
        {
            combo.Margin = new Padding(10, 4, 0, 0);
            combo.SelectedIndexChanged += (_, _) => RebuildDevices();
            filterRow.Controls.Add(combo);
        }

        _showDeletedBox.Margin = new Padding(14, 7, 4, 0);
        _showDeletedBox.ForeColor = UiTheme.TextSecondary;
        _showDeletedBox.CheckedChanged += (_, _) => RebuildDevices();
        filterRow.Controls.Add(_showDeletedBox);

        // Lưới
        _deviceGrid.Columns.AddRange(
            UiGrid.Column("index", 4),
            UiGrid.Column("name", 18, sortable: true),
            UiGrid.Column("host", 11, sortable: true),
            UiGrid.Column("port", 5, sortable: true),
            UiGrid.Column("profile", 9, sortable: true),
            UiGrid.Column("site", 12, sortable: true),
            UiGrid.Column("area", 10, sortable: true),
            UiGrid.Column("state", 11, sortable: true),
            UiGrid.Column("poll", 7, sortable: true),
            UiGrid.Column("note", 14, sortable: true));
        _deviceGrid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _deviceGrid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _deviceGrid.Columns["port"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _deviceGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _deviceGrid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        foreach (var name in DeviceColumnNames)
        {
            _deviceGrid.Columns[name]!.Visible = !HiddenByDefault.Contains(name);
            var item = new ToolStripMenuItem { Tag = name, CheckOnClick = true, Checked = !HiddenByDefault.Contains(name) };
            item.CheckedChanged += (_, _) => _deviceGrid.Columns[(string)item.Tag!]!.Visible = item.Checked;
            _columnsItem.DropDownItems.Add(item);
        }

        _deviceGrid.CellValueNeeded += DeviceGrid_CellValueNeeded;
        _deviceGrid.CellFormatting += DeviceGrid_CellFormatting;
        _deviceGrid.CellPainting += DeviceGrid_CellPainting;
        _deviceGrid.ColumnHeaderMouseClick += DeviceGrid_ColumnHeaderMouseClick;
        _deviceGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                BeginEditSelected();
            }
        };
        _deviceGrid.CellMouseDown += DeviceGrid_CellMouseDown;
        _deviceGrid.SelectionChanged += (_, _) =>
        {
            if (_restoringSelection)
            {
                return;   // đang khôi phục vùng chọn sau khi dựng lại — cập nhật một lần ở cuối
            }

            UpdateButtons();
            UpdateCounts();
            UpdateDetail();
        };

        // Menu chuột phải trên dòng
        _rowEdit.Click += (_, _) => BeginEditSelected();
        _rowClone.Click += (_, _) => CloneSelected();
        _rowDelete.Click += async (_, _) => await DeleteSelectedAsync();
        _rowRestore.Click += async (_, _) => await RestoreSelectedAsync();
        _rowChannels.Click += (_, _) => ShowChannelsOfSelected();
        _rowMenu.Items.AddRange([_rowEdit, _rowClone, _rowDelete, _rowRestore, new ToolStripSeparator(), _rowChannels]);
        UiMenus.ApplyDark(_rowMenu);

        // Khung kênh của thiết bị đang chọn
        var detailHeader = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 8, 0, 2) };
        detailHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        detailHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _detailTitle.Margin = new Padding(0, 6, 0, 0);
        UiTheme.StyleSecondary(_detailToggle);
        _detailToggle.Margin = Padding.Empty;
        _detailToggle.Click += (_, _) =>
        {
            _detailCollapsed = !_detailCollapsed;
            UpdateDetail();
        };
        detailHeader.Controls.Add(_detailTitle, 0, 0);
        detailHeader.Controls.Add(_detailToggle, 1, 0);
        _detailChips.Padding = new Padding(0, 2, 0, 4);
        _detailChips.Resize += (_, _) => FitDetailHeight();
        _detailPanel.Controls.Add(_detailChips);
        _detailPanel.Controls.Add(detailHeader);
        _detailPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine });

        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;

        _devicePanel.Controls.Add(_deviceGrid);
        _devicePanel.Controls.Add(_detailPanel);
        _devicePanel.Controls.Add(_statusLabel);
        _devicePanel.Controls.Add(filterRow);
        _devicePanel.Controls.Add(commandRow);
    }

    private void BuildChannelTab()
    {
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 6) };
        _channelSearchBox.TextChanged += (_, _) => RestartSearchDelay();
        _channelSearchBox.Margin = new Padding(0, 4, 0, 0);
        _kindFilter.Margin = new Padding(10, 4, 0, 0);
        _kindFilter.SelectedIndexChanged += (_, _) => RebuildChannels();
        UiTheme.StyleSecondary(_editChannelsButton);
        _editChannelsButton.Margin = new Padding(12, 2, 6, 4);
        _editChannelsButton.Click += (_, _) => EditChannels();
        _walkTestBox.Margin = new Padding(14, 7, 4, 0);
        _walkTestBox.CheckedChanged += (_, _) =>
        {
            _walkStart = _walkTestBox.Checked ? DateTimeOffset.UtcNow : null;
            UpdateCounts();
            _channelGrid.Invalidate();
        };
        UiTheme.StyleSecondary(_walkResetButton);
        _walkResetButton.Click += (_, _) =>
        {
            if (_walkTestBox.Checked)
            {
                _walkStart = DateTimeOffset.UtcNow;
                UpdateCounts();
                _channelGrid.Invalidate();
            }
        };
        _walkTestLabel.ForeColor = UiTheme.Accent;
        _walkTestLabel.Margin = new Padding(4, 7, 4, 0);
        toolbar.Controls.AddRange([_channelSearchBox, _kindFilter, _editChannelsButton, _walkTestBox, _walkTestLabel, _walkResetButton]);

        _channelGrid.Columns.AddRange(
            UiGrid.Column("deviceName", 18),
            UiGrid.Column("channel", 6),
            UiGrid.Column("name", 18),
            UiGrid.Column("contact", 6),
            UiGrid.Column("zone", 20),
            UiGrid.Column("value", 9),
            UiGrid.Column("changedAt", 13));
        _channelGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _channelGrid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _channelGrid.CellValueNeeded += ChannelGrid_CellValueNeeded;
        _channelGrid.CellFormatting += ChannelGrid_CellFormatting;
        _channelGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditChannels();
            }
        };

        _channelCountLabel.Dock = DockStyle.Bottom;
        _channelCountLabel.AutoSize = false;
        _channelCountLabel.Height = Font.Height + 10;
        _channelCountLabel.TextAlign = ContentAlignment.MiddleLeft;

        _channelPanel.Controls.Add(_channelGrid);
        _channelPanel.Controls.Add(_channelCountLabel);
        _channelPanel.Controls.Add(toolbar);
    }

    private void ShowChannels(bool channels)
    {
        _channelsShown = channels;
        _devicePanel.Visible = !channels;
        _channelPanel.Visible = channels;
        _devicesTab.Selected = !channels;
        _channelsTab.Selected = channels;
    }

    /// <summary>Menu chuột phải: chọn dòng dưới chuột trước (nếu chưa nằm trong vùng chọn).</summary>
    private void DeviceGrid_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        if (!_deviceGrid.Rows[e.RowIndex].Selected)
        {
            _deviceGrid.ClearSelection();
            _deviceGrid.CurrentCell = _deviceGrid.Rows[e.RowIndex].Cells[Math.Max(e.ColumnIndex, 0)];
            _deviceGrid.Rows[e.RowIndex].Selected = true;
        }

        var selected = SelectedDevices();
        var active = selected.Count(d => !d.Deleted);
        _rowEdit.Visible = _rowClone.Visible = selected.Count == 1 && active == 1;
        _rowDelete.Visible = active > 0;
        _rowRestore.Visible = selected.Count > active;
        _rowChannels.Visible = selected.Count == 1 && active == 1;
        _rowMenu.Show(Cursor.Position);
    }

    private void ShowChannelsOfSelected()
    {
        var selected = SelectedDevices();
        if (selected.Count != 1)
        {
            return;
        }

        ShowChannels(true);
        _channelSearchBox.Text = selected[0].Settings.Name;
        RebuildChannels();
    }

    private void SelectState(DeviceConnectionState? state)
    {
        _stateChoice = state;
        _chipAll.Selected = state is null;
        _chipConnected.Selected = state == DeviceConnectionState.Connected;
        _chipDisconnected.Selected = state == DeviceConnectionState.Disconnected;
        _chipDisabled.Selected = state == DeviceConnectionState.Disabled;
        _chipUnknown.Selected = state == DeviceConnectionState.Unknown;
        RebuildDevices();
    }

    private void UpdateChips()
    {
        var live = _devices.Where(d => !d.Deleted).ToList();
        _chipAll.SetContent(UiText.Get("Dev_ChipAll"), live.Count);
        _chipConnected.SetContent(UiText.Get("DevState_Connected"), live.Count(d => d.State == DeviceConnectionState.Connected));
        _chipDisconnected.SetContent(UiText.Get("DevState_Disconnected"), live.Count(d => d.State == DeviceConnectionState.Disconnected));
        _chipDisabled.SetContent(UiText.Get("DevState_Disabled"), live.Count(d => d.State == DeviceConnectionState.Disabled));
        var unknown = live.Count(d => d.State == DeviceConnectionState.Unknown);
        _chipUnknown.SetContent(UiText.Get("DevState_Unknown"), unknown);
        // Không có thiết bị "chưa rõ" thì ẩn chip đó cho gọn (trừ khi đang lọc theo nó)
        _chipUnknown.Visible = unknown > 0 || _stateChoice == DeviceConnectionState.Unknown;
    }

    /// <summary>
    /// Khung kênh: mỗi kênh một chip (chấm theo mức tín hiệu thô — không suy ra báo động; đó là việc của rule engine).
    /// Giá trị kênh đổi ⇒ chỉ đổi chữ / màu chấm của chip có sẵn (không tạo lại, không đổi chiều cao — tránh nhấp nháy);
    /// chỉ tạo lại khi đổi thiết bị, số kênh, ẩn / hiện hoặc đổi ngôn ngữ.
    /// </summary>
    private void UpdateDetail()
    {
        var selected = SelectedDevices();
        var device = selected.Count == 1 && !selected[0].Deleted ? selected[0] : null;
        var channels = device is null ? [] : _channels.Where(c => c.DeviceId == device.Id).ToList();
        var sameLayout = device?.Id == _detailDeviceId
            && _detailCollapsed == _detailCollapsedShown
            && _detailLanguage == UiText.LanguageCode
            && (_detailCollapsed || _detailChips.Controls.Count == channels.Count);
        if (sameLayout)
        {
            if (!_detailCollapsed)
            {
                for (var i = 0; i < channels.Count; i++)
                {
                    ApplyChannelChip((StatusChip)_detailChips.Controls[i], channels[i]);
                }
            }

            return;
        }

        DetailRebuildCount++;
        _detailDeviceId = device?.Id;
        _detailCollapsedShown = _detailCollapsed;
        _detailLanguage = UiText.LanguageCode;
        _detailToggle.Text = UiText.Get(_detailCollapsed ? "Dev_DetailShow" : "Dev_DetailHide");
        _detailTitle.Text = device is null ? UiText.Get("Dev_DetailNone") : UiText.Format("Dev_ChannelsOf", device.Settings.Name, channels.Count);
        _detailChips.SuspendLayout();
        foreach (Control old in _detailChips.Controls)
        {
            old.Dispose();
        }

        _detailChips.Controls.Clear();
        _detailChips.Visible = !_detailCollapsed && channels.Count > 0;
        if (_detailChips.Visible)
        {
            foreach (var c in channels)
            {
                var chip = new StatusChip { Font = Font, Cursor = Cursors.Default, TabStop = false };
                ApplyChannelChip(chip, c);
                _detailChips.Controls.Add(chip);
            }
        }

        _detailChips.ResumeLayout(true);
        FitDetailHeight();
    }

    private static void ApplyChannelChip(StatusChip chip, ChannelRecord c)
    {
        chip.DotColor = c.Value switch { true => UiTheme.Accent, false => UiTheme.TextSecondary, null => UiTheme.StatusOff };
        chip.SetText($"{DeviceFormat.Channel(c)} {c.Name} · {DeviceFormat.Level(c.Value)}");
    }

    private void FitDetailHeight()
    {
        if (!_detailChips.Visible || _detailChips.Controls.Count == 0)
        {
            return;
        }

        var height = _detailChips.GetPreferredSize(new Size(Math.Max(1, _detailChips.ClientSize.Width), 0)).Height;
        if (_detailChips.Height != height)
        {
            _detailChips.Height = height;
        }
    }

    private void RestartSearchDelay()
    {
        _searchDelay.Stop();
        _searchDelay.Start();
    }

    private List<string> Choices(IReadOnlyList<string> catalog, Func<DeviceDraft, string> select) =>
        catalog.Concat(_devices.Select(d => select(d.Settings)))
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private void RefreshFilterChoices()
    {
        UiGrid.SetItems(_siteFilter, [UiText.Get("Dev_AllSites"), .. Choices(_catalog.GetSites(), d => d.Site)]);
        UiGrid.SetItems(_profileFilter, [UiText.Get("Dev_AllProfiles"), .. _catalog.Profiles.Select(p => p.DisplayName)]);
    }

    // ───────────────────────────── Danh sách thiết bị

    private void RebuildDevices()
    {
        var selected = SelectedDevices().Select(d => d.Id).ToHashSet();
        var currentId = _deviceGrid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _visible.Count ? _visible[r].Id : (Guid?)null;
        var firstRow = _deviceGrid.FirstDisplayedScrollingRowIndex;

        var search = _searchBox.Text.Trim();
        var site = _siteFilter.SelectedIndex > 0 ? (string)_siteFilter.SelectedItem! : null;
        var profile = _profileFilter.SelectedIndex > 0 ? _catalog.Profiles[_profileFilter.SelectedIndex - 1].Id : null;
        var state = _stateChoice;
        var showDeleted = _showDeletedBox.Checked;

        var query = _devices.Where(d =>
            (showDeleted || !d.Deleted)
            && (site is null || string.Equals(d.Settings.Site, site, StringComparison.CurrentCultureIgnoreCase))
            && (profile is null || string.Equals(d.Settings.ProfileId, profile, StringComparison.OrdinalIgnoreCase))
            && (state is null || (!d.Deleted && d.State == state))
            && (search.Length == 0
                || d.Settings.Code.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || d.Settings.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || d.Settings.Host.Contains(search, StringComparison.OrdinalIgnoreCase)));
        _visible = [.. query];
        _visible.Sort(CompareDevices);
        DeviceRebuildCount++;

        _restoringSelection = true;
        try
        {
            if (_deviceGrid.RowCount != _visible.Count)
            {
                _deviceGrid.RowCount = _visible.Count;
            }

            RestoreSelection(_deviceGrid, _visible.Select(d => d.Id).ToList(), selected, currentId, firstRow);
        }
        finally
        {
            _restoringSelection = false;
        }

        _deviceGrid.Invalidate();
        UpdateChips();
        UpdateCounts();
        UpdateButtons();
        UpdateDetail();
    }

    private int CompareDevices(DeviceRecord a, DeviceRecord b)
    {
        var result = _sortColumn switch
        {
            "state" => StateRank(a).CompareTo(StateRank(b)),
            "name" => string.Compare(a.Settings.Name, b.Settings.Name, StringComparison.CurrentCultureIgnoreCase),
            "host" => CompareAddress(a.Settings, b.Settings),
            "port" => a.Settings.Port.CompareTo(b.Settings.Port),
            "profile" => string.Compare(a.Settings.ProfileId, b.Settings.ProfileId, StringComparison.OrdinalIgnoreCase),
            "site" => string.Compare(a.Settings.Site, b.Settings.Site, StringComparison.CurrentCultureIgnoreCase),
            "area" => string.Compare(a.Settings.Area, b.Settings.Area, StringComparison.CurrentCultureIgnoreCase),
            "poll" => a.Settings.PollIntervalMs.CompareTo(b.Settings.PollIntervalMs),
            "note" => string.Compare(a.Settings.Note, b.Settings.Note, StringComparison.CurrentCultureIgnoreCase),
            _ => 0,
        };
        if (result == 0)
        {
            result = string.Compare(a.Settings.Code, b.Settings.Code, StringComparison.OrdinalIgnoreCase);
        }

        return _sortAscending ? result : -result;
    }

    /// <summary>Mất kết nối lên đầu khi sắp theo trạng thái (cần chú ý trước).</summary>
    private static int StateRank(DeviceRecord d) => d.Deleted ? 5 : d.State switch
    {
        DeviceConnectionState.Disconnected => 0,
        DeviceConnectionState.Unknown => 1,
        DeviceConnectionState.Connected => 2,
        _ => 3,
    };

    private static int CompareAddress(DeviceDraft a, DeviceDraft b)
    {
        var okA = DeviceBatchGenerator.TryParseIPv4(a.Host, out var ipA);
        var okB = DeviceBatchGenerator.TryParseIPv4(b.Host, out var ipB);
        var result = okA && okB ? ipA.CompareTo(ipB) : string.Compare(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);
        return result != 0 ? result : a.Port != b.Port ? a.Port.CompareTo(b.Port) : a.UnitId.CompareTo(b.UnitId);
    }

    /// <summary>
    /// Giữ dòng đang chọn và vị trí cuộn khi danh sách dựng lại. Chỉ đổi những dòng khác đi (không xoá hết rồi chọn lại — gây nháy và phát
    /// sự kiện đổi dòng chọn thừa); dòng hiện hành và vị trí cuộn chỉ đặt khi khác.
    /// </summary>
    private static void RestoreSelection(DataGridView grid, List<Guid> ids, HashSet<Guid> selected, Guid? currentId, int firstRow)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var currentIndex = currentId is null ? -1 : ids.IndexOf(currentId.Value);
        if (currentIndex >= 0 && grid.CurrentCell?.RowIndex != currentIndex
            && grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible) is { } firstColumn)
        {
            grid.CurrentCell = grid.Rows[currentIndex].Cells[firstColumn.Index];
        }

        var wanted = new HashSet<int>();
        if (selected.Count == 0 && currentIndex >= 0)
        {
            wanted.Add(currentIndex);
        }
        else
        {
            for (var i = 0; i < ids.Count; i++)
            {
                if (selected.Contains(ids[i]))
                {
                    wanted.Add(i);
                }
            }
        }

        foreach (DataGridViewRow row in grid.SelectedRows)
        {
            if (!wanted.Contains(row.Index))
            {
                row.Selected = false;
            }
        }

        foreach (var index in wanted)
        {
            if (!grid.Rows[index].Selected)
            {
                grid.Rows[index].Selected = true;
            }
        }

        // Lưới đang ẩn (tab chưa mở) không đặt được vị trí cuộn
        if (firstRow >= 0 && grid.RowCount > 0 && grid.Visible && grid.IsHandleCreated)
        {
            var target = Math.Min(firstRow, grid.RowCount - 1);
            if (grid.FirstDisplayedScrollingRowIndex != target)
            {
                grid.FirstDisplayedScrollingRowIndex = target;
            }
        }
    }

    private List<DeviceRecord> SelectedDevices()
    {
        var list = new List<DeviceRecord>();
        foreach (DataGridViewRow row in _deviceGrid.SelectedRows)
        {
            if (row.Index >= 0 && row.Index < _visible.Count)
            {
                list.Add(_visible[row.Index]);
            }
        }

        return list;
    }

    private void UpdateButtons()
    {
        var selected = SelectedDevices();
        var active = selected.Count(d => !d.Deleted);
        _editButton.Enabled = !_busy && selected.Count == 1 && active == 1;
        _cloneButton.Enabled = !_busy && selected.Count == 1 && active == 1;
        _deleteButton.Enabled = !_busy && active > 0;
        _bulkEditItem.Enabled = !_busy && active > 0;
        _restoreItem.Enabled = !_busy && selected.Count > active;
        _addButton.Enabled = !_busy;
        _moreButton.Enabled = !_busy;
    }

    private void UpdateCounts()
    {
        _statusLabel.Text = UiText.Format("Dev_Status", UiFormat.Number(_visible.Count), UiFormat.Number(_devices.Count(d => !d.Deleted)),
            UiFormat.Number(_deviceGrid.SelectedRows.Count));
        _channelCountLabel.Text = UiText.Format("Dev_ChannelStatus", UiFormat.Number(_visibleChannels.Count), UiFormat.Number(_channels.Count));
        _walkTestLabel.Text = _walkStart is { } start
            ? UiText.Format("Dev_WalkChanged", _channels.Count(c => c.ChangedAt >= start))
            : string.Empty;
        _walkResetButton.Visible = _walkStart is not null;
    }

    private void DeviceGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var d = _visible[e.RowIndex];
        var s = d.Settings;
        e.Value = _deviceGrid.Columns[e.ColumnIndex].Name switch
        {
            "state" => DeviceFormat.State(d),
            "name" => s.Name,
            // STT theo thứ tự đang hiện (sau lọc / sắp xếp)
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "host" => s.Host,
            "port" => s.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "profile" => s.ProfileId,
            "site" => s.Site,
            "area" => s.Area,
            "poll" => s.PollIntervalMs.ToString(UiText.Culture),
            _ => s.Note,
        };
    }

    private void DeviceGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.CellStyle is null)
        {
            return;
        }

        if (_visible[e.RowIndex].Deleted)
        {
            e.CellStyle.ForeColor = UiTheme.StatusOff;
        }
    }

    /// <summary>
    /// Trạng thái: thiết bị bình thường chữ nhạt (không tranh chú ý); mất kết nối chữ đỏ + vạch đỏ đầu dòng — thứ cần thấy ngay.
    /// </summary>
    private void DeviceGrid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.Graphics is null)
        {
            return;
        }

        var device = _visible[e.RowIndex];
        var column = _deviceGrid.Columns[e.ColumnIndex];
        var alarm = !device.Deleted && device.State == DeviceConnectionState.Disconnected;
        if (column.Name == "state")
        {
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            var color = DeviceFormat.StateColor(device);
            var size = Math.Max(6, Font.Height / 2);
            var x = e.CellBounds.X + LogicalToDeviceUnits(6);
            var y = e.CellBounds.Y + (e.CellBounds.Height - size) / 2;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(color))
            {
                e.Graphics.FillEllipse(brush, x, y, size, size);
            }

            var textColor = alarm ? UiTheme.StatusAlarm
                : device.Deleted || device.State == DeviceConnectionState.Disabled ? UiTheme.StatusOff
                : device.State == DeviceConnectionState.Unknown ? UiTheme.StatusTrouble
                : UiTheme.TextSecondary;
            var textRect = new Rectangle(x + size + LogicalToDeviceUnits(6), e.CellBounds.Y, e.CellBounds.Right - x - size, e.CellBounds.Height);
            TextRenderer.DrawText(e.Graphics, DeviceFormat.State(device), e.CellStyle?.Font ?? Font, textRect, textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }
        else if (alarm && column.DisplayIndex == _deviceGrid.Columns.GetFirstColumn(DataGridViewElementStates.Visible)?.DisplayIndex)
        {
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);
            using var bar = new SolidBrush(UiTheme.StatusAlarm);
            e.Graphics.FillRectangle(bar, e.CellBounds.X, e.CellBounds.Y + 1, LogicalToDeviceUnits(3), e.CellBounds.Height - 2);
            e.Handled = true;
        }
    }

    private void DeviceGrid_ColumnHeaderMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            _columnsItem.DropDown.Show(Cursor.Position);
            return;
        }

        if (_deviceGrid.Columns[e.ColumnIndex].SortMode == DataGridViewColumnSortMode.NotSortable)
        {
            return;   // STT không sắp xếp (luôn đánh số theo thứ tự đang hiện)
        }

        var name = _deviceGrid.Columns[e.ColumnIndex].Name;
        _sortAscending = name != _sortColumn || !_sortAscending;
        _sortColumn = name;
        foreach (DataGridViewColumn column in _deviceGrid.Columns)
        {
            column.HeaderCell.SortGlyphDirection = column.Name != name ? SortOrder.None
                : _sortAscending ? SortOrder.Ascending : SortOrder.Descending;
        }

        RebuildDevices();
    }

    // ───────────────────────────── Thao tác thiết bị

    /// <summary>Thao tác ghi: đăng nhập quản trị (fail-closed) → người thực hiện; null = từ chối / huỷ.</summary>
    private AdminUser? RequireActor(string operationKey) =>
        _context.Gate.Require(FindForm(), UiText.Get(operationKey)) ? _context.Session.CurrentUser : null;

    /// <summary>Thêm / sửa thiết bị bằng hộp thoại riêng (chủ dự án chốt 2026-11-21). Lưu xong ⇒ đọc lại danh mục, chọn dòng vừa lưu.</summary>
    private void OpenEditor(Action<DeviceEditorDialog> begin)
    {
        using var dialog = new DeviceEditorDialog(
            _catalog.Profiles,
            Choices(_catalog.GetSites(), d => d.Site),
            Choices(_catalog.GetAreas(), d => d.Area),
            (id, revision, draft) => RequireActor(id is null ? "Op_DeviceAdd" : "Op_DeviceEdit") is { } actor
                ? _catalog.SaveAsync(id, revision, draft, actor, CancellationToken.None)
                : null,
            draft => _catalog.TestConnectionAsync(draft, CancellationToken.None),
            _context.Services.Errors);
        begin(dialog);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
            SelectDevices(dialog.SavedIds);
        }

        _deviceGrid.Focus();
    }

    private void BeginAdd(DeviceDraft? template) => OpenEditor(d => d.BeginAdd(template));

    private void BeginEditSelected()
    {
        var selected = SelectedDevices();
        if (selected.Count != 1 || selected[0].Deleted)
        {
            return;
        }

        var device = selected[0];
        OpenEditor(d => d.BeginEdit(device));
    }

    private void CloneSelected()
    {
        var selected = SelectedDevices();
        if (selected.Count != 1 || selected[0].Deleted)
        {
            return;
        }

        var source = selected[0].Settings;
        var codes = _devices.Select(d => d.Settings.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        BeginAdd(source with
        {
            Code = DeviceBatchGenerator.NextCode(source.Code, codes),
            Host = DeviceBatchGenerator.NextHost(source.Host) ?? source.Host,
        });
    }

    private void BulkAdd()
    {
        if (RequireActor("Op_DeviceAdd") is null)
        {
            return;
        }

        using var dialog = new BulkCreateDialog(_catalog.Profiles, Choices(_catalog.GetSites(), d => d.Site), Choices(_catalog.GetAreas(), d => d.Area),
            drafts => RequireActor("Op_DeviceAdd") is { } actor ? _catalog.CreateManyAsync(drafts, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    private void BulkEdit()
    {
        var ids = SelectedDevices().Where(d => !d.Deleted).Select(d => d.Id).ToList();
        if (ids.Count == 0 || RequireActor("Op_DeviceEdit") is null)
        {
            return;
        }

        using var dialog = new BulkEditDialog(ids.Count, Choices(_catalog.GetSites(), d => d.Site), Choices(_catalog.GetAreas(), d => d.Area),
            patch => RequireActor("Op_DeviceEdit") is { } actor ? _catalog.UpdateManyAsync(ids, patch, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    private async Task DeleteSelectedAsync()
    {
        var ids = SelectedDevices().Where(d => !d.Deleted).Select(d => d.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var actor = RequireActor("Op_DeviceDelete");
        if (actor is null)
        {
            return;
        }

        bool disableInstead;
        var names = ids.Select(id => _byId.TryGetValue(id, out var d) ? d.Settings.Name : id.ToString()).ToList();
        using (var dialog = new DeleteDevicesDialog(_catalog.PreviewDelete(ids), names, _context.Services.Errors))
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
            {
                return;
            }

            disableInstead = dialog.DisableInstead;
        }

        // Phiên có thể đã hết trong lúc hộp mở
        actor = RequireActor("Op_DeviceDelete");
        if (actor is null)
        {
            return;
        }

        await RunWriteAsync(() => disableInstead
            ? _catalog.UpdateManyAsync(ids, new DevicePatch(Enabled: false), actor, CancellationToken.None)
            : _catalog.DeleteAsync(ids, actor, CancellationToken.None));
    }

    private async Task RestoreSelectedAsync()
    {
        var ids = SelectedDevices().Where(d => d.Deleted).Select(d => d.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var actor = RequireActor("Op_DeviceRestore");
        if (actor is not null)
        {
            await RunWriteAsync(() => _catalog.RestoreAsync(ids, actor, CancellationToken.None), ids);
        }
    }

    /// <summary>Thao tác ghi không có hộp thoại riêng: lỗi kiểm tra hiện bằng hộp thông báo (theo mã thiết bị).</summary>
    private async Task RunWriteAsync(Func<Task<DeviceWriteResult>> action, IReadOnlyList<Guid>? positions = null)
    {
        SetBusy(true);
        try
        {
            var result = await action();
            Poll();
            if (!result.Succeeded)
            {
                var lines = result.Problems.Select(p =>
                {
                    var code = positions is not null && p.Position < positions.Count && _byId.TryGetValue(positions[p.Position], out var d)
                        ? d.Settings.Code + ": "
                        : string.Empty;
                    return code + DeviceFormat.Problem(p.Problem);
                });
                MessageBox.Show(this, string.Join(Environment.NewLine, lines.Take(15)), UiText.Get("Page_Devices"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            ReportError("Ghi danh mục thiết bị", ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ImportAsync()
    {
        if (RequireActor("Op_DeviceImport") is null)
        {
            return;
        }

        using var open = new OpenFileDialog { Filter = UiText.Get("Dev_ExcelFilter"), Title = UiText.Get("Dev_Import") };
        if (open.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        WorkbookReadResult read;
        SetBusy(true);
        try
        {
            var path = open.FileName;
            // FileShare.ReadWrite: đọc được cả khi tệp đang mở trong Excel
            read = await Task.Run(() =>
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return DeviceWorkbook.Read(stream);
            });
        }
        catch (Exception ex)
        {
            ReportError($"Đọc tệp nhập thiết bị {open.FileName}", ex, UiText.Get("Dev_ImportUnreadable"));
            return;
        }
        finally
        {
            SetBusy(false);
        }

        if (!read.Succeeded)
        {
            var lines = read.Problems.Select(p => UiText.Format("Xlsx_Issue_" + p.Issue, p.Detail));
            MessageBox.Show(this, string.Join(Environment.NewLine, lines), UiText.Get("Dev_Import"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var preview = _catalog.PreviewImport(read.Set);
        using var dialog = new ImportPreviewDialog(Path.GetFileName(open.FileName), preview,
            () => RequireActor("Op_DeviceImport") is { } actor ? _catalog.ApplyImportAsync(read.Set, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    private async Task ExportAsync()
    {
        if (RequireActor("Op_DeviceExport") is null)
        {
            return;
        }

        using var save = new SaveFileDialog
        {
            Filter = UiText.Get("Dev_ExcelFilter"),
            Title = UiText.Get("Dev_Export"),
            FileName = $"thiet-bi-{DateTime.Now:yyyyMMdd-HHmm}.xlsx",
        };
        if (save.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        // Xuất đúng các dòng đang hiện (theo bộ lọc), cùng mẫu với tệp nhập
        var devices = _visible.Where(d => !d.Deleted).ToList();
        var ids = devices.Select(d => d.Id).ToHashSet();
        var channels = _channels.Where(c => ids.Contains(c.DeviceId)).ToList();
        var culture = UiText.Culture;
        var path = save.FileName;
        SetBusy(true);
        try
        {
            await Task.Run(() =>
            {
                using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                DeviceWorkbook.Write(stream, devices, channels, culture);
            });
            MessageBox.Show(this, UiText.Format("Dev_Exported", devices.Count, path), UiText.Get("Dev_Export"), MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ReportError($"Xuất tệp thiết bị {path}", ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SelectDevices(IReadOnlyList<Guid> ids)
    {
        var set = ids.ToHashSet();
        var index = _visible.FindIndex(d => set.Contains(d.Id));
        if (index < 0)
        {
            return;
        }

        _restoringSelection = true;
        try
        {
            RestoreSelection(_deviceGrid, _visible.Select(d => d.Id).ToList(), set, _visible[index].Id, -1);
        }
        finally
        {
            _restoringSelection = false;
        }

        UpdateButtons();
        UpdateCounts();
        UpdateDetail();
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UseWaitCursor = busy;
        UpdateButtons();
    }

    private void ReportError(string context, Exception ex, string? userText = null)
    {
        _context.Services.Errors.Report(context, ex);
        MessageBox.Show(this, (userText is null ? string.Empty : userText + Environment.NewLine) + ex.Message, UiText.Get("Common_Error"),
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // ───────────────────────────── Tab Kênh

    private void RebuildChannels()
    {
        var selected = SelectedChannels().Select(Key).ToHashSet();
        var firstRow = _channelGrid.FirstDisplayedScrollingRowIndex;
        var search = _channelSearchBox.Text.Trim();
        ChannelKind? kind = _kindFilter.SelectedIndex > 0 ? (ChannelKind)(_kindFilter.SelectedIndex - 1) : null;

        _visibleChannels = [.. _channels.Where(c =>
        {
            if (!_byId.TryGetValue(c.DeviceId, out var device) || device.Deleted || (kind is not null && c.Kind != kind))
            {
                return false;
            }

            return search.Length == 0
                || device.Settings.Code.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || device.Settings.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || c.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || c.Zone.Contains(search, StringComparison.CurrentCultureIgnoreCase);
        })];

        _channelGrid.RowCount = _visibleChannels.Count;
        if (selected.Count > 0)
        {
            _channelGrid.ClearSelection();
            for (var i = 0; i < _visibleChannels.Count; i++)
            {
                if (selected.Contains(Key(_visibleChannels[i])))
                {
                    _channelGrid.Rows[i].Selected = true;
                }
            }
        }

        if (firstRow >= 0 && _channelGrid.RowCount > 0 && _channelGrid.Visible && _channelGrid.IsHandleCreated)
        {
            _channelGrid.FirstDisplayedScrollingRowIndex = Math.Min(firstRow, _channelGrid.RowCount - 1);
        }

        _channelGrid.Invalidate();
        UpdateCounts();
    }

    private static (Guid, ChannelKind, int) Key(ChannelRecord c) => (c.DeviceId, c.Kind, c.Index);

    private List<ChannelRecord> SelectedChannels()
    {
        var list = new List<ChannelRecord>();
        foreach (DataGridViewRow row in _channelGrid.SelectedRows)
        {
            if (row.Index >= 0 && row.Index < _visibleChannels.Count)
            {
                list.Add(_visibleChannels[row.Index]);
            }
        }

        return list;
    }

    private void EditChannels()
    {
        var selected = SelectedChannels();
        if (selected.Count == 0 || RequireActor("Op_ChannelEdit") is null)
        {
            return;
        }

        using var dialog = new ChannelEditDialog(selected.Count, selected.Count == 1 ? selected[0] : null, request =>
        {
            if (RequireActor("Op_ChannelEdit") is not { } actor)
            {
                return null;
            }

            var updates = selected.Select(c =>
            {
                var device = _byId[c.DeviceId].Settings;
                var name = request.NameTemplate is null
                    ? null
                    : DeviceBatchGenerator.ApplyChannelTemplate(request.NameTemplate, device.Code, device.Name, DeviceWorkbook.KindText(c.Kind), c.Index);
                return new ChannelUpdate(c.DeviceId, c.Kind, c.Index, name, request.Contact, request.Zone);
            }).ToList();
            return _catalog.UpdateChannelsAsync(updates, actor, CancellationToken.None);
        }, _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    private void ChannelGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visibleChannels.Count)
        {
            return;
        }

        var c = _visibleChannels[e.RowIndex];
        var device = _byId.TryGetValue(c.DeviceId, out var d) ? d.Settings : null;
        e.Value = _channelGrid.Columns[e.ColumnIndex].Name switch
        {
            "deviceName" => device?.Name,
            "channel" => DeviceFormat.Channel(c),
            "name" => c.Name,
            "contact" => DeviceFormat.Contact(c.Contact),
            "zone" => c.Zone,
            "value" => DeviceFormat.Level(c.Value),
            _ => DeviceFormat.LastRead(c.ChangedAt),
        };
    }

    private void ChannelGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visibleChannels.Count || e.CellStyle is null)
        {
            return;
        }

        var c = _visibleChannels[e.RowIndex];
        if (_walkStart is { } start && c.ChangedAt >= start)
        {
            // Walk test: kênh đã đổi kể từ lúc bật được tô sáng
            e.CellStyle.BackColor = UiTheme.ChipBackground;
            e.CellStyle.ForeColor = UiTheme.Accent;
            return;
        }

        if (_channelGrid.Columns[e.ColumnIndex].Name == "value")
        {
            e.CellStyle.ForeColor = c.Value switch
            {
                true => UiTheme.Accent,
                false => UiTheme.TextSecondary,
                null => UiTheme.StatusOff,
            };
        }
    }
}
