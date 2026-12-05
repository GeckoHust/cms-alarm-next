using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Cameras;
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
/// Trang Camera (kế hoạch camera, CAM-05): tab Camera (một danh sách chung cho camera VMS Pro và camera trực tiếp), Máy chủ VMS Pro, VMS Core. Cùng kiểu trang Thiết bị: thanh
/// lệnh một nút chính, chip trạng thái có số đếm, tìm / lọc / sắp xếp / chọn cột, menu chuột phải, xoá mềm + khôi phục. Trang không chứa luật: đọc / ghi qua
/// <see cref="ICameraCatalog"/>; mọi thao tác cần đăng nhập và quyền <c>cameras.manage</c>. Hỏi số phiên bản mỗi giây trên luồng giao diện; lưới ở chế độ ảo.
/// </summary>
internal sealed class CamerasPage : PageForm
{
    private static readonly string[] ColumnNames = ["index", "name", "type", "address", "channel", "site", "codec", "state", "note"];
    private static readonly HashSet<string> HiddenByDefault = ["note"];

    private enum Tab
    {
        Cameras,
        Servers,
        Core,
    }

    private readonly PageContext _context;
    private readonly SiteScopeBinding _siteBinding;
    private readonly ICameraCatalog _catalog;
    private readonly VmsServerCommands _serverCommands;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly ToolTip _toolTip = new();

    private readonly TabHeader _camerasTab = new();
    private readonly TabHeader _serversTab = new();
    private readonly TabHeader _coreTab = new();
    private readonly Panel _cameraPanel = new() { Dock = DockStyle.Fill };
    private readonly VmsServersPanel _serversPanel;
    private readonly VmsCorePanel _corePanel;

    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _addChannelsButton = UiGrid.Button();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _testButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Button _moreButton = UiGrid.Button();
    private readonly ContextMenuStrip _moreMenu = new();
    private readonly ToolStripMenuItem _bulkEditItem = new();
    private readonly ToolStripMenuItem _restoreItem = new();
    private readonly ToolStripMenuItem _importItem = new();
    private readonly ToolStripMenuItem _exportItem = new();
    private readonly ToolStripMenuItem _columnsItem = new();
    private readonly TextBox _searchBox = UiGrid.Input(240);
    private readonly Label _searchLabel = UiGrid.Label();
    private readonly Label _siteLabel = UiGrid.Label();
    private readonly Label _typeLabel = UiGrid.Label();

    private readonly StatusChip _chipAll = new();
    private readonly StatusChip _chipConnected = new() { DotColor = UiTheme.StatusOk };
    private readonly StatusChip _chipDisconnected = new() { DotColor = UiTheme.StatusAlarm, AlertColor = UiTheme.StatusAlarm };
    private readonly StatusChip _chipUnknown = new() { DotColor = UiTheme.StatusTrouble };
    private readonly StatusChip _chipDisabled = new() { DotColor = UiTheme.StatusOff };
    private readonly ComboBox _siteFilter = UiGrid.Combo(130);
    private readonly ComboBox _typeFilter = UiGrid.Combo(120);
    private readonly CheckBox _showDeletedBox = UiGrid.Check();
    private readonly DataGridView _grid = UiGrid.Create();
    private readonly ContextMenuStrip _rowMenu = new();
    private readonly ToolStripMenuItem _rowEdit = new();
    private readonly ToolStripMenuItem _rowTest = new();
    private readonly ToolStripMenuItem _rowCopyUrl = new();
    private readonly ToolStripMenuItem _rowDelete = new();
    private readonly ToolStripMenuItem _rowRestore = new();
    private readonly Label _statusLabel = UiGrid.Label();

    private IReadOnlyList<Camera> _cameras = [];
    private IReadOnlyDictionary<Guid, CameraStatus> _statuses = new Dictionary<Guid, CameraStatus>();
    private Dictionary<Guid, VmsServer> _serverById = [];
    private IReadOnlyList<DeviceSite> _sites = [];
    private Dictionary<Guid, DeviceSite> _siteById = [];
    private List<Camera> _visible = [];
    private long _configurationVersion = -1;
    private long _liveVersion = -1;
    private long _siteVersion = -1;
    private bool _loaded;
    private string _sortColumn = "name";
    private bool _sortAscending = true;
    private StateFilter _stateFilter = StateFilter.All;
    private Func<(string Text, Color Color)>? _message;
    private Tab _tab;
    private bool _busy;
    private bool _restoringSelection;
    private bool _applyingPreferences;

    internal enum StateFilter
    {
        All,
        Connected,
        Disconnected,
        Unknown,
        Disabled,
    }

    public CamerasPage(PageContext context)
    {
        _context = context;
        _catalog = context.Services.Cameras;
        _siteBinding = new SiteScopeBinding(context.Scope, SiteOf, _siteFilter);
        _serverCommands = new VmsServerCommands(context, RequireActor);
        _serversPanel = new VmsServersPanel(context, RequireActor) { Dock = DockStyle.Fill };
        _corePanel = new VmsCorePanel(context, RequireActor) { Dock = DockStyle.Fill };

        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        tabs.Controls.AddRange([_camerasTab, _serversTab, _coreTab]);
        var tabLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = UiTheme.GridLine };
        _camerasTab.Click += (_, _) => ShowTab(Tab.Cameras);
        _serversTab.Click += (_, _) => ShowTab(Tab.Servers);
        _coreTab.Click += (_, _) => ShowTab(Tab.Core);

        BuildCameraTab();
        ApplyIcons();
        ApplyPreferences();

        Controls.Add(_corePanel);
        Controls.Add(_serversPanel);
        Controls.Add(_cameraPanel);
        Controls.Add(tabLine);
        Controls.Add(tabs);

        _pollTimer.Tick += (_, _) => Poll();
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Rebuild();
        };
        ResumeLayout(false);
        PerformLayout();
        ShowTab(Tab.Cameras);
        Poll();
    }

    // ───────────────────────────── Test

    internal DataGridView Grid => _grid;

    internal int VisibleCount => _visible.Count;

    internal int RebuildCount { get; private set; }

    internal VmsServersPanel ServersPanel => _serversPanel;

    internal VmsCorePanel CorePanel => _corePanel;

    internal string StatusText => _statusLabel.Text;

    internal IReadOnlyList<Camera> VisibleCameras => _visible;

    internal bool IsColumnVisible(string name) => _grid.Columns[name]!.Visible;

    internal void SetColumnVisible(string name, bool visible) =>
        _columnsItem.DropDownItems.Cast<ToolStripMenuItem>().Single(i => (string)i.Tag! == name).Checked = visible;

    internal (string Column, bool Ascending) Sort => (_sortColumn, _sortAscending);

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowTemplate.Height += LogicalToDeviceUnits(4);
        _serversPanel.FitRows();
        _pollTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _siteBinding.Dispose();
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
        if (_tab == Tab.Cameras)
        {
            if (keyData == (Keys.Control | Keys.F))
            {
                _searchBox.Focus();
                return true;
            }

            if (!_busy)
            {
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
                }
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void ApplyLocalization()
    {
        _camerasTab.Text = UiText.Get("Cam_TabCameras");
        _serversTab.Text = UiText.Get("Cam_TabServers");
        _coreTab.Text = UiText.Get("Cam_TabCore");
        _addButton.Text = UiText.Get("Cam_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _testButton.Text = UiText.Get("Dev_TestConnection");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _moreButton.Text = UiText.Get("Dev_More") + "  ▾";
        _toolTip.SetToolTip(_addButton, UiText.Get("Cam_TipAdd"));
        _toolTip.SetToolTip(_editButton, UiText.Get("Cam_TipEdit"));
        _toolTip.SetToolTip(_testButton, UiText.Get("Cam_TipTest"));
        _toolTip.SetToolTip(_deleteButton, UiText.Get("Cam_TipDelete"));
        _addChannelsButton.Text = UiText.Get("Cam_AddChannelsButton");
        // Đo cả icon và chữ, không để nút trong hàng lệnh bị cắt tên khi đổi VI/EN.
        _addChannelsButton.Size = _addChannelsButton.GetPreferredSize(Size.Empty);
        _toolTip.SetToolTip(_addChannelsButton, UiText.Get("Cam_TipAddChannels"));
        _bulkEditItem.Text = UiText.Get("Dev_BulkEdit");
        _restoreItem.Text = UiText.Get("Dev_Restore");
        _importItem.Text = UiText.Get("Dev_Import");
        _exportItem.Text = UiText.Get("Dev_Export");
        _columnsItem.Text = UiText.Get("Dev_Columns");
        _rowEdit.Text = UiText.Get("Dev_Edit");
        _rowTest.Text = UiText.Get("Dev_TestConnection");
        _rowCopyUrl.Text = UiText.Get("Cam_CopyUrl");
        _rowDelete.Text = UiText.Get("Dev_Delete");
        _rowRestore.Text = UiText.Get("Dev_Restore");
        _searchBox.PlaceholderText = UiText.Get("Cam_SearchPlaceholder");
        _searchLabel.Text = UiText.Get("Cam_FilterSearch");
        _siteLabel.Text = UiText.Get("CamCol_site");
        _typeLabel.Text = UiText.Get("Cam_FilterType");
        _showDeletedBox.Text = UiText.Get("Dev_ShowDeleted");
        RefreshFilterChoices();

        foreach (var name in ColumnNames)
        {
            _grid.Columns[name]!.HeaderText = UiText.Get("CamCol_" + name);
        }

        foreach (ToolStripMenuItem item in _columnsItem.DropDownItems)
        {
            item.Text = UiText.Get("CamCol_" + (string)item.Tag!);
        }

        _serversPanel.Localize();
        _corePanel.Localize();
        UpdateChips();
        UpdateStatusLabel();
        _grid.Invalidate();
    }

    /// <summary>Đọc lại danh mục nếu số phiên bản đổi (bộ hẹn giờ gọi mỗi giây; test gọi trực tiếp).</summary>
    internal void Poll()
    {
        if (_tab == Tab.Core)
        {
            _corePanel.RefreshView();
        }

        var configuration = _catalog.ConfigurationVersion;
        var live = _catalog.LiveVersion;
        var siteVersion = _context.Services.Devices.ConfigurationVersion;
        var loaded = _catalog.IsLoaded;
        if (configuration == _configurationVersion && live == _liveVersion && siteVersion == _siteVersion && loaded == _loaded)
        {
            return;
        }

        var listChanged = configuration != _configurationVersion || siteVersion != _siteVersion;
        if (siteVersion != _siteVersion)
        {
            _sites = _context.Services.Devices.GetSites();
            _siteById = _sites.ToDictionary(s => s.Id);
            RefreshFilterChoices();
        }

        if (configuration != _configurationVersion)
        {
            _cameras = _catalog.GetCameras();
            _serverById = _catalog.GetVmsServers().ToDictionary(s => s.Id);
            _serversPanel.Reload(_cameras);
        }

        _statuses = _catalog.GetStatuses();
        (_configurationVersion, _liveVersion, _siteVersion, _loaded) = (configuration, live, siteVersion, loaded);

        // Chỉ trạng thái đổi: thứ tự không đổi (trừ khi đang lọc / sắp theo dữ liệu sống) ⇒ chỉ vẽ lại, không dựng lại danh sách (tránh nhấp nháy)
        if (listChanged || _stateFilter != StateFilter.All || _sortColumn is "state" or "codec" or "channel")
        {
            Rebuild();
            return;
        }

        _grid.Invalidate();
        UpdateChips();
        UpdateStatusLabel();
    }

    // ───────────────────────────── Dựng giao diện

    private void ApplyIcons()
    {
        foreach (var (button, icon) in new (Button, IconChar)[]
        {
            (_addButton, IconChar.Plus), (_addChannelsButton, IconChar.LayerGroup), (_editButton, IconChar.PenToSquare), (_testButton, IconChar.PlugCircleCheck),
            (_deleteButton, IconChar.TrashCan), (_moreButton, IconChar.EllipsisVertical),
        })
        {
            UiIcons.Set(button, icon);
        }

        foreach (var (item, icon) in new (ToolStripMenuItem, IconChar)[]
        {
            (_bulkEditItem, IconChar.PenToSquare), (_restoreItem, IconChar.TrashArrowUp),
            (_importItem, IconChar.FileImport), (_exportItem, IconChar.FileExport), (_columnsItem, IconChar.TableColumns),
            (_rowEdit, IconChar.PenToSquare), (_rowTest, IconChar.PlugCircleCheck), (_rowCopyUrl, IconChar.Link),
            (_rowDelete, IconChar.TrashCan), (_rowRestore, IconChar.TrashArrowUp),
        })
        {
            UiIcons.Set(item, icon);
        }
    }

    private void BuildCameraTab()
    {
        // Hàng thao tác tự xuống dòng ở cửa sổ hẹp; tìm kiếm ở cùng hàng bộ lọc phía dưới.
        var commandRow = new FlowLayoutPanel { Name = "cameraCommands", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 4) };
        _addChannelsButton.AutoSize = false;
        UiTheme.StyleSecondary(_addChannelsButton);
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_testButton);
        UiTheme.StyleSecondary(_moreButton);
        UiTheme.StyleSecondary(_deleteButton);
        commandRow.Controls.AddRange([_addButton, _addChannelsButton, _editButton, _testButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteButton, _moreButton]);
        _searchBox.TextChanged += (_, _) =>
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        _addButton.Click += (_, _) => OpenEditor(null);
        _editButton.Click += (_, _) => EditSelected();
        _testButton.Click += async (_, _) => await TestSelectedAsync();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        _moreButton.Click += (_, _) => _moreMenu.Show(_moreButton, new Point(0, _moreButton.Height));
        _addChannelsButton.Click += (_, _) => AddVmsChannels();
        _bulkEditItem.Click += (_, _) => BulkEdit();
        _restoreItem.Click += async (_, _) => await RestoreSelectedAsync();
        _importItem.Click += async (_, _) => await ImportAsync();
        _exportItem.Click += async (_, _) => await ExportAsync();
        _moreMenu.Items.AddRange([_bulkEditItem, _restoreItem, new ToolStripSeparator(), _importItem, _exportItem, new ToolStripSeparator(), _columnsItem]);
        UiMenus.ApplyDark(_moreMenu);

        // Bộ lọc có nhãn riêng; chip không đẩy ô tìm / lọc khi số đếm đổi.
        var filterRow = new FlowLayoutPanel { Name = "cameraFilters", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 2, 0, 6) };
        var chips = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 6) };
        foreach (var (chip, filter) in Chips)
        {
            chip.Font = Font;
            chip.MinCountDigits = filter is StateFilter.All or StateFilter.Connected ? 3 : 2;
            chip.Click += (_, _) => SelectState(filter);
            chips.Controls.Add(chip);
        }

        _chipAll.Selected = true;
        _siteFilter.Width = 180;
        _typeFilter.Width = 180;
        foreach (var (label, input) in new (Label, Control)[] { (_searchLabel, _searchBox), (_siteLabel, _siteFilter), (_typeLabel, _typeFilter) })
        {
            var field = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 12, 0) };
            label.Margin = new Padding(0, 0, 0, 4);
            input.Margin = Padding.Empty;
            field.Controls.AddRange([label, input]);
            filterRow.Controls.Add(field);
        }
        foreach (var combo in new[] { _siteFilter, _typeFilter })
        {
            combo.SelectedIndexChanged += (_, _) => Rebuild();
        }

        _showDeletedBox.Margin = new Padding(0, Font.Height + 6, 0, 0);
        _showDeletedBox.ForeColor = UiTheme.TextSecondary;
        _showDeletedBox.CheckedChanged += (_, _) => Rebuild();
        filterRow.Controls.Add(_showDeletedBox);

        _grid.Columns.AddRange(
            UiGrid.Column("index", 5),
            UiGrid.Column("name", 17, sortable: true),
            UiGrid.Column("type", 13, sortable: true),
            UiGrid.Column("address", 14, sortable: true),
            UiGrid.Column("channel", 11, sortable: true),
            UiGrid.Column("site", 9, sortable: true),
            UiGrid.Column("codec", 13, sortable: true),
            UiGrid.Column("state", 28, sortable: true),
            UiGrid.Column("note", 14, sortable: true));
        _grid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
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
        _grid.ColumnHeaderMouseClick += Grid_ColumnHeaderMouseClick;
        _grid.CellMouseDown += Grid_CellMouseDown;
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            // Lý do trạng thái dài hơn cột: rê chuột xem đủ
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.ColumnIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "state")
            {
                e.ToolTipText = CameraFormat.Status(_visible[e.RowIndex], StatusOf(_visible[e.RowIndex]));
            }
        };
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
        _rowTest.Click += async (_, _) => await TestSelectedAsync();
        _rowCopyUrl.Click += (_, _) => CopyViewUrl();
        _rowDelete.Click += async (_, _) => await DeleteSelectedAsync();
        _rowRestore.Click += async (_, _) => await RestoreSelectedAsync();
        _rowMenu.Items.AddRange([_rowEdit, _rowTest, _rowCopyUrl, new ToolStripSeparator(), _rowDelete, _rowRestore]);
        UiMenus.ApplyDark(_rowMenu);

        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _cameraPanel.Controls.Add(_grid);
        _cameraPanel.Controls.Add(_statusLabel);
        _cameraPanel.Controls.Add(chips);
        _cameraPanel.Controls.Add(filterRow);
        _cameraPanel.Controls.Add(commandRow);
        UpdateButtons();
    }

    private (StatusChip Chip, StateFilter Filter)[] Chips =>
    [
        (_chipAll, StateFilter.All), (_chipConnected, StateFilter.Connected), (_chipDisconnected, StateFilter.Disconnected),
        (_chipUnknown, StateFilter.Unknown), (_chipDisabled, StateFilter.Disabled),
    ];

    private void ShowTab(Tab tab)
    {
        _tab = tab;
        _cameraPanel.Visible = tab == Tab.Cameras;
        _serversPanel.Visible = tab == Tab.Servers;
        _corePanel.Visible = tab == Tab.Core;
        _camerasTab.Selected = tab == Tab.Cameras;
        _serversTab.Selected = tab == Tab.Servers;
        _coreTab.Selected = tab == Tab.Core;
        if (tab == Tab.Core)
        {
            _corePanel.RefreshView();
        }
    }

    internal void ShowCoreTab() => ShowTab(Tab.Core);

    internal void ShowServersTab() => ShowTab(Tab.Servers);

    // ───────────────────────────── Lọc, sắp xếp

    private CameraStatus StatusOf(Camera camera) =>
        _statuses.TryGetValue(camera.Id, out var status) ? status
        : camera.Settings.Enabled ? CameraStatus.NotChecked : CameraStatus.Disabled;

    private static StateFilter FilterOf(CameraStatus status) => status.State switch
    {
        CameraConnectionState.Connected => StateFilter.Connected,
        CameraConnectionState.Disconnected => StateFilter.Disconnected,
        CameraConnectionState.Disabled or CameraConnectionState.DisabledOnVms => StateFilter.Disabled,
        _ => StateFilter.Unknown,
    };

    internal void SelectState(StateFilter filter)
    {
        _stateFilter = filter;
        foreach (var (chip, chipFilter) in Chips)
        {
            chip.Selected = chipFilter == filter;
        }

        Rebuild();
    }

    internal void Search(string text)
    {
        _searchBox.Text = text;
        _searchDelay.Stop();
        Rebuild();
    }

    /// <summary>Mục ô lọc Site: <see cref="Any"/> = tất cả; id null = chưa có site.</summary>
    private sealed record SiteFilterItem(bool Any, Guid? SiteId, string Text)
    {
        public override string ToString() => Text;
    }

    private void RefreshFilterChoices()
    {
        var selected = _siteFilter.SelectedItem as SiteFilterItem;
        List<SiteFilterItem> items =
        [
            new(true, null, UiText.Get("Dev_AllSites")), new(false, null, SitePicker.LocalTextOf(_context.Services.Devices)),
            .. _sites.Select(s => new SiteFilterItem(false, s.Id, s.Name)),
        ];
        _siteFilter.BeginUpdate();
        _siteFilter.Items.Clear();
        _siteFilter.Items.AddRange([.. items]);
        _siteFilter.EndUpdate();
        _siteFilter.SelectedIndex = Math.Max(0, items.FindIndex(i => selected is not null && i.Any == selected.Any && i.SiteId == selected.SiteId));
        _siteBinding.Apply();
        UiGrid.SetItems(_typeFilter, [UiText.Get("Cam_AllTypes"), .. Enum.GetValues<CameraType>().Select(CameraFormat.Type)]);
    }

    private Guid? DefaultSiteId => (_siteFilter.SelectedItem as SiteFilterItem)?.SiteId;

    /// <summary>Mục ô lọc ⇒ lựa chọn site (GD-05e).</summary>
    private static SiteSelection? SiteOf(object? item) => item is SiteFilterItem i
        ? i.Any ? SiteSelection.All : i.SiteId is { } id ? SiteSelection.Of(id) : SiteSelection.Local
        : null;

    /// <summary>Ô lọc site đang khoá theo site đang làm việc (test).</summary>
    internal bool SiteFilterLocked => !_siteFilter.Enabled;

    /// <summary>Số trên chip Tất cả — test.</summary>
    internal int ChipAllCount => _chipAll.Count;

    private string SiteName(Camera camera) => SitePicker.NameOf(_siteById, camera.Settings.SiteId);

    private string Address(Camera camera) => CameraFormat.Address(camera.Settings, _serverById);

    private void Rebuild()
    {
        var selected = SelectedCameras().Select(c => c.Id).ToHashSet();
        var currentId = _grid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _visible.Count ? _visible[r].Id : (Guid?)null;
        var firstRow = _grid.FirstDisplayedScrollingRowIndex;
        var search = _searchBox.Text.Trim();
        var site = _siteFilter.SelectedItem as SiteFilterItem;
        CameraType? type = _typeFilter.SelectedIndex > 0 ? (CameraType)(_typeFilter.SelectedIndex - 1) : null;
        _visible = [.. _cameras.Where(c =>
            (_showDeletedBox.Checked || !c.Deleted)
            && (site is null || site.Any || c.Settings.SiteId == site.SiteId)
            && (type is null || c.Settings.Type == type)
            && (_stateFilter == StateFilter.All || (!c.Deleted && FilterOf(StatusOf(c)) == _stateFilter))
            && (search.Length == 0
                || c.Settings.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || Address(c).Contains(search, StringComparison.CurrentCultureIgnoreCase)))];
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
        UpdateButtons();
        UpdateStatusLabel();
    }

    private int Compare(Camera a, Camera b)
    {
        static int Text(string x, string y) => string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
        var result = _sortColumn switch
        {
            "type" => a.Settings.Type.CompareTo(b.Settings.Type),
            "address" => Text(Address(a), Address(b)),
            "channel" => Text(CameraFormat.Channel(a.Settings, StatusOf(a)), CameraFormat.Channel(b.Settings, StatusOf(b))),
            "site" => Text(SiteName(a), SiteName(b)),
            "codec" => Text(CodecText(a), CodecText(b)),
            "state" => StateRank(a).CompareTo(StateRank(b)),
            "note" => Text(a.Settings.Note, b.Settings.Note),
            _ => Text(a.Settings.Name, b.Settings.Name),
        };
        if (result == 0)
        {
            result = Text(a.Settings.Name, b.Settings.Name);
        }

        if (result == 0)
        {
            result = a.Id.CompareTo(b.Id);   // thứ tự ổn định
        }

        return _sortAscending ? result : -result;
    }

    /// <summary>Mất kết nối lên đầu khi sắp theo trạng thái (cần chú ý trước).</summary>
    private int StateRank(Camera camera) => camera.Deleted ? 5 : StatusOf(camera).State switch
    {
        CameraConnectionState.Disconnected => 0,
        CameraConnectionState.Unknown => 1,
        CameraConnectionState.Connected => 2,
        CameraConnectionState.DisabledOnVms => 3,
        _ => 4,
    };

    private string CodecText(Camera camera)
    {
        var status = StatusOf(camera);
        return CameraFormat.Codec(status.Codec, status.Width, status.Height);
    }

    private void RestoreSelection(HashSet<Guid> selected, Guid? currentId, int firstRow)
    {
        if (_visible.Count == 0)
        {
            return;
        }

        var currentIndex = currentId is null ? -1 : _visible.FindIndex(c => c.Id == currentId);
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

    private List<Camera> SelectedCameras()
    {
        var list = new List<Camera>();
        foreach (DataGridViewRow row in _grid.SelectedRows)
        {
            if (row.Index >= 0 && row.Index < _visible.Count)
            {
                list.Add(_visible[row.Index]);
            }
        }

        return list;
    }

    /// <summary>Chọn các camera đang hiện theo id (sau khi lưu; test gọi trực tiếp).</summary>
    internal void SelectCameras(IReadOnlyCollection<Guid> ids)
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

        UpdateButtons();
        UpdateStatusLabel();
    }

    private void UpdateChips()
    {
        // Đếm trong site đang làm việc (GD-05e)
        var scope = _siteBinding.Current;
        var counts = _cameras.Where(c => !c.Deleted && scope.Includes(c.Settings.SiteId)).GroupBy(c => FilterOf(StatusOf(c))).ToDictionary(g => g.Key, g => g.Count());
        int Count(StateFilter filter) => counts.TryGetValue(filter, out var count) ? count : 0;
        _chipAll.SetContent(UiText.Get("Dev_ChipAll"), counts.Values.Sum());
        _chipConnected.SetContent(CameraFormat.State(CameraConnectionState.Connected), Count(StateFilter.Connected));
        _chipDisconnected.SetContent(CameraFormat.State(CameraConnectionState.Disconnected), Count(StateFilter.Disconnected));
        _chipUnknown.SetContent(CameraFormat.State(CameraConnectionState.Unknown), Count(StateFilter.Unknown));
        _chipDisabled.SetContent(CameraFormat.State(CameraConnectionState.Disabled), Count(StateFilter.Disabled));
    }

    private void UpdateButtons()
    {
        var selected = SelectedCameras();
        var active = selected.Count(c => !c.Deleted);
        // Chỉ tắt khi đang bận: nút tắt trên nền tối gần như mất chữ — chọn chưa đúng thì bấm vào báo ở dòng trạng thái
        foreach (var button in new[] { _addButton, _addChannelsButton, _editButton, _testButton, _deleteButton, _moreButton })
        {
            button.Enabled = !_busy;
        }

        _bulkEditItem.Enabled = !_busy && active > 0;
        _restoreItem.Enabled = !_busy && selected.Count > active;
    }

    private void UpdateStatusLabel()
    {
        if (!_catalog.IsLoaded)
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = (UiText.Get("Cam_NotLoaded"), UiTheme.StatusTrouble);
            return;
        }

        var counts = UiText.Format("Cam_Status", UiFormat.Number(_visible.Count), UiFormat.Number(_cameras.Count(c => !c.Deleted)), UiFormat.Number(_grid.SelectedRows.Count));
        if (_message?.Invoke() is { } message)
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = ($"{counts}   ·   {message.Text}", message.Color);
            return;
        }

        (_statusLabel.Text, _statusLabel.ForeColor) = (counts, UiTheme.TextSecondary);
    }

    // ───────────────────────────── Lưới

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var camera = _visible[e.RowIndex];
        var settings = camera.Settings;
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "name" => settings.Name,
            "type" => CameraFormat.Type(settings.Type),
            "address" => Address(camera),
            "channel" => ChannelDisplay(camera),
            "site" => SiteName(camera),
            "codec" => DisplayMetadata(CodecText(camera)),
            "state" => CameraFormat.Status(camera, StatusOf(camera)),
            _ => settings.Note,
        };
    }

    private string ChannelDisplay(Camera camera)
    {
        var channel = CameraFormat.Channel(camera.Settings, StatusOf(camera));
        // Kênh VMS chưa đọc được khác với loại camera không dùng cột Kênh.
        return camera.Settings.Connection is VmsProConnection ? DisplayMetadata(channel)
            : string.IsNullOrWhiteSpace(channel) ? UiText.Get("Cam_NotApplicable") : channel;
    }

    private static string DisplayMetadata(string value) =>
        string.IsNullOrWhiteSpace(value) ? UiText.Get("Cam_MetadataUnavailable") : value;

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && _visible[e.RowIndex].Deleted)
        {
            e.CellStyle.ForeColor = UiTheme.StatusOff;
        }
    }

    /// <summary>Trạng thái: chấm màu + chữ; mất kết nối chữ đỏ và vạch đỏ đầu dòng — thứ cần thấy ngay (như trang Thiết bị).</summary>
    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.ColumnIndex < 0 || e.Graphics is null)
        {
            return;
        }

        var camera = _visible[e.RowIndex];
        var status = StatusOf(camera);
        var column = _grid.Columns[e.ColumnIndex];
        var alarm = !camera.Deleted && status.State == CameraConnectionState.Disconnected;
        if (column.Name == "state")
        {
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            var color = CameraFormat.StateColor(camera, status);
            var size = Math.Max(6, Font.Height / 2);
            var x = e.CellBounds.X + LogicalToDeviceUnits(6);
            var y = e.CellBounds.Y + (e.CellBounds.Height - size) / 2;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(color))
            {
                e.Graphics.FillEllipse(brush, x, y, size, size);
            }

            var textColor = !camera.Deleted && status.State == CameraConnectionState.Connected ? UiTheme.TextSecondary : color;
            var left = x + size + LogicalToDeviceUnits(6);
            TextRenderer.DrawText(e.Graphics, CameraFormat.Status(camera, status), e.CellStyle?.Font ?? Font,
                new Rectangle(left, e.CellBounds.Y, Math.Max(0, e.CellBounds.Right - left), e.CellBounds.Height), textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }
        else if (alarm && column.DisplayIndex == _grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible)?.DisplayIndex)
        {
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);
            using var bar = new SolidBrush(UiTheme.StatusAlarm);
            e.Graphics.FillRectangle(bar, e.CellBounds.X, e.CellBounds.Y + 1, LogicalToDeviceUnits(3), e.CellBounds.Height - 2);
            e.Handled = true;
        }
    }

    private void Grid_ColumnHeaderMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            _columnsItem.DropDown.Show(Cursor.Position);
            return;
        }

        if (_grid.Columns[e.ColumnIndex].SortMode != DataGridViewColumnSortMode.NotSortable)
        {
            var name = _grid.Columns[e.ColumnIndex].Name;
            SortBy(name, name != _sortColumn || !_sortAscending);
        }
    }

    internal void SortBy(string column, bool ascending)
    {
        SetSort(column, ascending);
        Rebuild();
        SavePreferences();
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

        var selected = SelectedCameras();
        var active = selected.Count(c => !c.Deleted);
        var one = selected.Count == 1 && active == 1;
        _rowEdit.Visible = _rowTest.Visible = one;
        _rowCopyUrl.Visible = one && CameraRules.IsDirect(selected[0].Settings.Type);
        _rowCopyUrl.Enabled = _rowCopyUrl.Visible && _catalog.GetViewUrl(selected[0].Id) is not null;
        _rowDelete.Visible = active > 0;
        _rowRestore.Visible = selected.Count > active;
        _rowMenu.Show(Cursor.Position);
    }

    // ───────────────────────────── Ghi nhớ lựa chọn

    private void ApplyPreferences()
    {
        CamerasPagePreferences? saved;
        try
        {
            saved = _context.Services.Preferences.Load().Cameras;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Đọc sở thích trang Camera", ex);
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

        var current = new CamerasPagePreferences(ColumnNames.ToDictionary(n => n, n => _grid.Columns[n]!.Visible), _sortColumn, _sortAscending);
        try
        {
            var store = _context.Services.Preferences;
            store.Save(store.Load() with { Cameras = current });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Lưu sở thích trang Camera", ex);
        }
    }

    // ───────────────────────────── Thao tác

    /// <summary>Thao tác ghi: đăng nhập quản trị (fail-closed) → người thực hiện; null = từ chối / huỷ.</summary>
    private AdminUser? RequireActor(UiOperation operation) =>
        _context.Gate.Require(FindForm(), operation) ? _context.Session.CurrentUser : null;

    /// <summary>Đăng nhập hỏi ngay khi mở; trước khi lưu vẫn kiểm lại vì phiên có thể hết khi hộp đang mở.</summary>
    private void OpenEditor(Camera? camera)
    {
        var operation = camera is null ? UiOperation.CameraAdd : UiOperation.CameraEdit;
        if (RequireActor(operation) is null)
        {
            return;
        }

        var actions = new CameraEditorActions(
            (id, revision, draft, secret) => RequireActor(operation) is { } actor
                ? _catalog.SaveCameraAsync(id, revision, draft, secret, actor, CancellationToken.None)
                : null,
            (id, draft, secret, token) => RequireActor(UiOperation.CameraTest) is { } actor ? _catalog.TestCameraAsync(id, draft, secret, actor, token) : null,
            _catalog.GetVmsServers,
            (server, refresh, token) => RequireActor(operation) is { } actor ? _catalog.GetVmsChannelsAsync(server, refresh, actor, token) : null,
            owner => _serverCommands.Open(owner, null));
        using var dialog = new CameraEditorDialog(camera, DefaultSiteId, _context.Services.Devices.GetSites(), actions, _context.Services.Errors,
            _catalog.GetVmsServers().Count > 0 ? CameraType.VmsPro : CameraType.Hikvision);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            _message = null;
            Poll();
            SelectCameras(dialog.SavedIds);
        }
        else
        {
            Poll();   // có thể vừa thêm máy chủ VMS bằng nút [+]
        }

        _grid.Focus();
    }

    private void EditSelected()
    {
        if (!_busy && SingleSelection() is { } camera)
        {
            OpenEditor(camera);
        }
    }

    /// <summary>Đúng một camera chưa xoá đang chọn; không thì báo ở dòng trạng thái.</summary>
    private Camera? SingleSelection()
    {
        var selected = SelectedCameras();
        if (selected.Count == 1 && !selected[0].Deleted)
        {
            return selected[0];
        }

        ShowMessage(() => (UiText.Get("Cam_SelectOne"), UiTheme.StatusTrouble));
        return null;
    }

    private void AddVmsChannels()
    {
        if (RequireActor(UiOperation.CameraAdd) is null)
        {
            return;
        }

        var servers = _catalog.GetVmsServers();
        if (servers.Count == 0)
        {
            // Chưa có máy chủ nào: mở luôn hộp thêm máy chủ
            if (_serverCommands.Open(FindForm(), null) is null)
            {
                return;
            }

            servers = _catalog.GetVmsServers();
        }

        using var dialog = new AddVmsChannelsDialog(servers, servers.Count == 1 ? servers[0].Id : null, _context.Services.Devices.GetSites(), DefaultSiteId,
            (server, refresh, token) => RequireActor(UiOperation.CameraAdd) is { } actor ? _catalog.GetVmsChannelsAsync(server, refresh, actor, token) : null,
            drafts => RequireActor(UiOperation.CameraAdd) is { } actor ? _catalog.AddCamerasAsync(drafts, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        var succeeded = dialog.ShowDialog(FindForm()) == DialogResult.OK;
        Poll();
        if (!succeeded)
        {
            return;
        }

        var added = dialog.SavedIds;
        SelectCameras(added);
        ShowMessage(() => (UiText.Format("Cam_ChannelsAdded", added.Count), UiTheme.StatusOk));
    }

    private void BulkEdit()
    {
        var cameras = SelectedCameras().Where(c => !c.Deleted).ToList();
        if (cameras.Count == 0 || RequireActor(UiOperation.CameraEdit) is null)
        {
            return;
        }

        var ids = cameras.Select(c => c.Id).ToList();
        using var dialog = new CameraBulkEditDialog(
            cameras.Count, cameras.Count(c => c.Settings.Type == CameraType.VmsPro), _context.Services.Devices.GetSites(),
            position => position >= 0 && position < cameras.Count ? cameras[position].Settings.Name : string.Empty,
            patch => RequireActor(UiOperation.CameraEdit) is { } actor ? _catalog.UpdateCamerasAsync(ids, patch, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    private async Task DeleteSelectedAsync()
    {
        var cameras = SelectedCameras().Where(c => !c.Deleted).ToList();
        if (cameras.Count == 0)
        {
            ShowMessage(() => (UiText.Get("Cam_SelectAny"), UiTheme.StatusTrouble));
            return;
        }

        if (RequireActor(UiOperation.CameraDelete) is null)
        {
            return;
        }

        bool disableInstead;
        using (var dialog = new DeleteCamerasDialog(
            [.. cameras.Select(c => c.Settings.Name)], CountRulesUsing(cameras), _context.Services.Maps.CountItems([.. cameras.Select(c => MapObject.Camera(c.Id))]), _context.Services.Errors))
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
            {
                return;
            }

            disableInstead = dialog.DisableInstead;
        }

        // Phiên có thể đã hết trong lúc hộp mở
        if (RequireActor(UiOperation.CameraDelete) is not { } actor)
        {
            return;
        }

        var ids = cameras.Select(c => c.Id).ToList();
        await RunWriteAsync(cameras, () => disableInstead
            ? _catalog.UpdateCamerasAsync(ids, new CameraPatch(Enabled: false), actor, CancellationToken.None)
            : _catalog.DeleteCamerasAsync(ids, actor, CancellationToken.None));
    }

    /// <summary>Số luật cảnh báo dùng ít nhất một camera trong danh sách; null = chưa đọc được danh mục luật.</summary>
    internal int? CountRulesUsing(IReadOnlyList<Camera> cameras)
    {
        var rules = _context.Services.Rules;
        if (!rules.Versions.RulesLoaded)
        {
            return null;
        }

        var ids = cameras.Select(c => c.Id).ToHashSet();
        return rules.State.Rules.Values.Count(r => r.Settings.Actions.Cameras.Any(ids.Contains));
    }

    private async Task RestoreSelectedAsync()
    {
        var cameras = SelectedCameras().Where(c => c.Deleted).ToList();
        if (cameras.Count > 0 && RequireActor(UiOperation.CameraRestore) is { } actor)
        {
            await RunWriteAsync(cameras, () => _catalog.RestoreCamerasAsync([.. cameras.Select(c => c.Id)], actor, CancellationToken.None));
        }
    }

    private async Task ImportAsync()
    {
        if (RequireActor(UiOperation.CameraImport) is null)
        {
            return;
        }

        if (!_catalog.IsLoaded)
        {
            UpdateStatusLabel();   // đang báo "chưa đọc được danh mục": xem trước trên danh mục rỗng sẽ sai
            return;
        }

        using var open = new OpenFileDialog { Filter = UiText.Get("Dev_ExcelFilter"), Title = UiText.Get("Dev_Import") };
        if (open.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        CameraWorkbookResult read;
        var path = open.FileName;
        var sites = _context.Services.Devices.GetSites();
        var localName = _context.Services.Devices.LocalSite.Name;
        SetBusy(true);
        try
        {
            // FileShare.ReadWrite: đọc được cả khi tệp đang mở trong Excel
            read = await Task.Run(() =>
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return CameraWorkbook.Read(stream, sites, localName);
            });
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report($"Đọc tệp nhập camera {path}", ex);
            MessageBox.Show(this, UiText.Get("Dev_ImportUnreadable") + Environment.NewLine + ex.Message, UiText.Get("Common_Error"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        finally
        {
            SetBusy(false);
        }

        if (!read.Succeeded)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, read.Problems.Select(p => UiText.Format("XlsxCam_Issue_" + p.Issue, p.Detail))),
                UiText.Get("Dev_Import"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dialog = new CameraImportDialog(Path.GetFileName(path), _catalog.PreviewImport(read.Rows),
            () => RequireActor(UiOperation.CameraImport) is { } actor ? _catalog.ApplyImportAsync(read.Rows, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
            ShowMessage(() => (UiText.Get("CamImport_Done"), UiTheme.StatusOk));
        }
    }

    /// <summary>Xuất đúng các dòng đang hiện (theo bộ lọc, không gồm camera đã xoá), cùng mẫu với tệp nhập. Không có mật khẩu.</summary>
    private async Task ExportAsync()
    {
        if (RequireActor(UiOperation.CameraExport) is null)
        {
            return;
        }

        using var save = new SaveFileDialog
        {
            Filter = UiText.Get("Dev_ExcelFilter"),
            Title = UiText.Get("Dev_Export"),
            FileName = $"camera-{DateTime.Now:yyyyMMdd-HHmm}.xlsx",
        };
        if (save.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        var cameras = _visible.Where(c => !c.Deleted).ToList();
        var servers = _serverById;
        var sites = _sites;
        var culture = UiText.Culture;
        var path = save.FileName;
        SetBusy(true);
        try
        {
            await Task.Run(() =>
            {
                using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                CameraWorkbook.Write(stream, cameras, servers, sites, culture);
            });
            ShowMessage(() => (UiText.Format("Cam_Exported", cameras.Count, path), UiTheme.StatusOk));
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report($"Xuất tệp camera {path}", ex);
            MessageBox.Show(this, ex.Message, UiText.Get("Common_Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>Kiểm tra camera đang chọn bằng cấu hình đã lưu; kết quả hiện ở dòng trạng thái.</summary>
    internal async Task TestSelectedAsync()
    {
        if (SingleSelection() is not { } camera || RequireActor(UiOperation.CameraTest) is not { } actor)
        {
            return;
        }

        var name = camera.Settings.Name;
        SetBusy(true);
        ShowMessage(() => ($"{name}: {UiText.Get("Cam_Testing")}", UiTheme.TextSecondary));
        try
        {
            var result = await _catalog.TestCameraAsync(camera.Id, camera.Settings, SecretChange.Keep, actor, CancellationToken.None);
            ShowMessage(() => ($"{name}: {CameraFormat.Test(result)}", CameraFormat.TestColor(result)));
        }
        catch (Exception ex)
        {
            // Lỗi giữa chừng = chưa rõ, không phải "thất bại"
            _context.Services.Errors.Report($"Kiểm tra kết nối camera {name}", ex);
            ShowMessage(() => ($"{name}: {UiText.Get("DevTest_Unknown")} — {ex.Message}", UiTheme.StatusTrouble));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void CopyViewUrl()
    {
        var selected = SelectedCameras();
        if (selected.Count != 1 || _catalog.GetViewUrl(selected[0].Id) is not { } url)
        {
            return;
        }

        try
        {
            Clipboard.SetText(url);
            ShowMessage(() => (UiText.Format("Cam_UrlCopied", url), UiTheme.StatusOk));
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            // Chương trình khác đang giữ clipboard
            _context.Services.Errors.Report("Sao chép link xem camera", ex);
            ShowMessage(() => (url, UiTheme.TextSecondary));
        }
    }

    /// <summary>Thao tác ghi không có hộp thoại riêng: lỗi kiểm tra hiện bằng hộp thông báo (theo tên camera).</summary>
    private async Task RunWriteAsync(IReadOnlyList<Camera> cameras, Func<Task<CameraWriteResult>> action)
    {
        SetBusy(true);
        try
        {
            var result = await action();
            _message = null;
            Poll();
            if (!result.Succeeded)
            {
                var lines = CameraFormat.ProblemLines(result, p => p >= 0 && p < cameras.Count ? cameras[p].Settings.Name : string.Empty);
                MessageBox.Show(this, string.Join(Environment.NewLine, lines.Take(15)), UiText.Get("Page_Cameras"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report("Ghi danh mục camera", ex);
            MessageBox.Show(this, ex.Message, UiText.Get("Common_Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        if (IsDisposed)
        {
            return;
        }

        _busy = busy;
        UseWaitCursor = busy;
        UpdateButtons();
    }
}
