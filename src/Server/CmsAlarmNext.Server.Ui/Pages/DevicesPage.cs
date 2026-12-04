using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Thiết bị (kế hoạch mục 5, đợt GD-02; thiết kế lại 2026-11-21): danh sách phẳng, bỏ Line. Tab Thiết bị: thanh lệnh (một nút chính,
/// Xoá là nút phụ, lệnh ít dùng trong menu Khác), chip trạng thái có số đếm, tìm / lọc / sắp xếp / chọn cột, menu chuột phải, khung kênh của
/// thiết bị đang chọn,
/// thêm / sửa / nhân bản mở hộp thoại riêng, thêm hàng loạt / sửa hàng loạt, xoá mềm + khôi phục, nhập / xuất Excel có xem trước. Tab Kênh: lưới phẳng mọi kênh,
/// thêm (theo dải số trong hồ sơ, đếm từ 0) / sửa hàng loạt, đổi tên theo mẫu / xoá hẳn kênh, lọc theo thiết bị, walk test (GD-02c).
/// Trang không chứa luật nghiệp vụ: đọc / ghi qua <see cref="IDeviceCatalog"/>; mọi thao tác ghi cần đăng nhập quản trị.
/// Hỏi số phiên bản danh mục mỗi giây trên luồng giao diện; lưới ở chế độ ảo.
/// </summary>
internal sealed class DevicesPage : PageForm
{
    // Thứ tự cột theo chủ dự án (2026-11-21): STT, Tên thiết bị, Địa chỉ IP, Port, Loại, Địa điểm, Khu vực, Trạng thái, rồi các cột phụ (bỏ Mã, Unit, Lần đọc cuối)
    // Số DI, Số DO sau cột Loại (chủ dự án yêu cầu 2026-11-21, bổ sung GD-02b)
    // GD-02e (2026-11-22): thêm Chủng loại ngay trước Mã hiệu (cột "profile", trước là "Loại")
    // GD-02f (2026-11-22): một cột Site (danh mục) thay hai cột Địa điểm / Khu vực
    private static readonly string[] DeviceColumnNames =
        ["index", "name", "host", "port", "category", "profile", "di", "do", "site", "state", "poll", "note"];
    private static readonly HashSet<string> HiddenByDefault = ["poll", "note"];

    private readonly PageContext _context;
    private readonly SiteScopeBinding _siteBinding;
    private readonly IDeviceCatalog _catalog;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly ToolTip _toolTip = new();

    // Tab
    private readonly TabHeader _devicesTab = new();
    private readonly TabHeader _channelsTab = new();
    private readonly Panel _devicePanel = new() { Dock = DockStyle.Fill };
    private readonly Panel _channelPanel = new() { Dock = DockStyle.Fill };

    // Tab Thiết bị — một nút chính; Xoá là nút phụ, lệnh ít dùng gom vào menu "Khác".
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
    private readonly ToolStripMenuItem _sitesItem = new();
    private readonly ToolStripMenuItem _columnsItem = new();
    private readonly TextBox _searchBox = UiGrid.Input(240);
    private readonly Label _searchLabel = UiGrid.Label();
    private readonly Label _siteLabel = UiGrid.Label();
    private readonly Label _profileLabel = UiGrid.Label();

    // Bộ lọc: chip trạng thái có số đếm + địa điểm, loại, hiện đã xoá
    private readonly StatusChip _chipAll = new();
    private readonly StatusChip _chipConnected = new() { DotColor = UiTheme.StatusOk };
    private readonly StatusChip _chipDisconnected = new() { DotColor = UiTheme.StatusAlarm, AlertColor = UiTheme.StatusAlarm };
    private readonly StatusChip _chipDisabled = new() { DotColor = UiTheme.StatusOff };
    private readonly StatusChip _chipUnknown = new() { DotColor = UiTheme.StatusTrouble };
    // Ô lọc có nhãn ở hàng riêng, không chia chiều ngang với chip trạng thái.
    private readonly ComboBox _siteFilter = UiGrid.Combo(130);
    private readonly ComboBox _profileFilter = UiGrid.Combo(100);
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
    private readonly FlowLayoutPanel _detailChips = new() { Dock = DockStyle.Top, AutoSize = false, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = UiTheme.PageBackground };
    private readonly List<StatusChip> _detailChannelChips = [];
    private readonly StatusChip _chipProbe = new() { DotColor = UiTheme.StatusOff };   // chỉ để đo bề rộng chữ, không hiện
    private IReadOnlyList<ChannelRecord> _detailChannels = [];
    private readonly Label _statusLabel = UiGrid.Label();
    private bool _detailCollapsed;
    private Guid? _detailDeviceId;

    // Tab Kênh — thanh lệnh Thêm / Sửa / Xoá (GD-02c), lọc theo thiết bị / địa điểm / loại
    private readonly TextBox _channelSearchBox = UiGrid.Input(240);
    private readonly ComboBox _channelDeviceFilter = UiGrid.Combo(220);
    private readonly ComboBox _channelSiteFilter = UiGrid.Combo(160);
    private readonly ComboBox _kindFilter = UiGrid.Combo(110);
    private readonly ContextMenuStrip _channelMenu = new();
    private readonly ToolStripMenuItem _channelAddItem = new();
    private readonly ToolStripMenuItem _channelEditItem = new();
    private readonly ToolStripMenuItem _channelDeleteItem = new();
    private readonly ToolStripMenuItem _channelGoToDeviceItem = new();
    private string? _channelSortColumn;
    private bool _channelSortAscending = true;
    private List<Guid?> _deviceFilterIds = [null];
    private bool _updatingDeviceFilter;
    private readonly Button _addChannelButton = UiGrid.Primary();
    private readonly Button _editChannelsButton = UiGrid.Button();
    private readonly Button _deleteChannelsButton = UiGrid.Danger();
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
    private int _activeChannelCount;

    // Số kênh DI / DO thật của từng thiết bị (đếm theo danh sách kênh, không theo hồ sơ — dữ liệu CMS cũ có thể ít kênh hơn hồ sơ)
    private Dictionary<Guid, (int Inputs, int Outputs)> _channelCounts = [];
    private IReadOnlyList<DeviceSite> _sites = [];
    private Dictionary<Guid, DeviceSite> _siteById = [];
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
    private bool _applyingPreferences;
    private bool _detailEmptyShown;

    /// <summary>Số lần dựng lại danh sách thiết bị (test chống nhấp nháy).</summary>
    internal int DeviceRebuildCount { get; private set; }

    /// <summary>Số lần tạo lại các chip kênh (test chống nhấp nháy).</summary>
    internal int DetailRebuildCount { get; private set; }

    public DevicesPage(PageContext context)
    {
        _context = context;
        _catalog = context.Services.Devices;
        _siteBinding = new SiteScopeBinding(context.Scope, SiteOf, _siteFilter, _channelSiteFilter);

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
        ApplyIcons();
        ApplyDevicePreferences();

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
            _siteBinding.Dispose();
            _pollTimer.Dispose();
            _searchDelay.Dispose();
            _moreMenu.Dispose();
            _rowMenu.Dispose();
            _channelMenu.Dispose();
            _toolTip.Dispose();
            _chipProbe.Dispose();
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
        else if (_channelsShown && !_busy)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.N:
                    AddChannels();
                    return true;
                case Keys.F2:
                    EditChannels();
                    return true;
                case Keys.Delete when _channelGrid.ContainsFocus:
                    _ = DeleteChannelsAsync();
                    return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void ApplyLocalization()
    {
        _devicesTab.Text = UiText.Get("Dev_TabDevices");
        _channelsTab.Text = UiText.Get("Dev_TabChannels");
        _addButton.Text = UiText.Get("Dev_AddDevice");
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
        _sitesItem.Text = UiText.Get("Dev_ManageSites");
        _columnsItem.Text = UiText.Get("Dev_Columns");
        _rowEdit.Text = UiText.Get("Dev_Edit");
        _rowClone.Text = UiText.Get("Dev_Clone");
        _rowDelete.Text = UiText.Get("Dev_Delete");
        _rowRestore.Text = UiText.Get("Dev_Restore");
        _rowChannels.Text = UiText.Get("Dev_ViewChannels");
        _searchBox.PlaceholderText = UiText.Get("Dev_SearchPlaceholder");
        _searchLabel.Text = UiText.Get("Dev_FilterSearch");
        _siteLabel.Text = UiText.Get("DevCol_site");
        _profileLabel.Text = UiText.Get("DevCol_profile");
        _channelSearchBox.PlaceholderText = UiText.Get("Dev_ChannelSearchPlaceholder");
        _showDeletedBox.Text = UiText.Get("Dev_ShowDeleted");
        _addChannelButton.Text = UiText.Get("Dev_AddChannel");
        _editChannelsButton.Text = UiText.Get("Dev_Edit");
        _deleteChannelsButton.Text = UiText.Get("Dev_Delete");
        _toolTip.SetToolTip(_addChannelButton, UiText.Get("Dev_TipAddChannel"));
        _toolTip.SetToolTip(_editChannelsButton, UiText.Get("Dev_TipEditChannel"));
        _toolTip.SetToolTip(_deleteChannelsButton, UiText.Get("Dev_TipDeleteChannel"));
        _channelAddItem.Text = UiText.Get("Dev_AddChannel");
        _channelEditItem.Text = UiText.Get("Dev_EditChannels");
        _channelDeleteItem.Text = UiText.Get("Op_ChannelDelete");
        _channelGoToDeviceItem.Text = UiText.Get("Dev_GoToDevice");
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
            _sites = _catalog.GetSites();
            _siteById = _sites.ToDictionary(s => s.Id);
            // Mẫu số tab Kênh không tính kênh của thiết bị đã xoá (tab không bao giờ hiện chúng — trước đây "1.428 / 1.440" dù không lọc gì)
            _activeChannelCount = _channels.Count(c => _byId.TryGetValue(c.DeviceId, out var d) && !d.Deleted);
            _channelCounts = _channels.GroupBy(c => c.DeviceId).ToDictionary(
                g => g.Key,
                g => (g.Count(c => c.Kind == ChannelKind.DigitalInput), g.Count(c => c.Kind == ChannelKind.DigitalOutput)));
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

        // Tab Kênh đang sắp theo dữ liệu sống (mức tín hiệu, đổi lúc) ⇒ phải sắp lại; còn lại chỉ thay giá trị tại chỗ
        if (configurationChanged || (_channelsShown && ChannelsSortedByLiveValue))
        {
            RebuildChannels();
        }
        else
        {
            RefreshLiveChannels();
        }
    }

    private bool ChannelsSortedByLiveValue => _channelSortColumn is "value" or "changedAt";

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

    /// <summary>Icon Font Awesome cho nút / menu (GD-02d); chữ đặt ở ApplyLocalization.</summary>
    private void ApplyIcons()
    {
        foreach (var (button, icon) in new (Button, IconChar)[]
        {
            (_addButton, IconChar.Plus), (_editButton, IconChar.PenToSquare), (_cloneButton, IconChar.Clone),
            (_deleteButton, IconChar.TrashCan), (_moreButton, IconChar.EllipsisVertical),
            (_addChannelButton, IconChar.Plus), (_editChannelsButton, IconChar.PenToSquare),
            (_deleteChannelsButton, IconChar.TrashCan), (_walkResetButton, IconChar.RotateLeft),
            (_detailToggle, IconChar.ChevronDown),
        })
        {
            UiIcons.Set(button, icon);
        }

        foreach (var (item, icon) in new (ToolStripMenuItem, IconChar)[]
        {
            (_bulkAddItem, IconChar.LayerGroup), (_bulkEditItem, IconChar.PenToSquare), (_restoreItem, IconChar.TrashArrowUp),
            (_importItem, IconChar.FileImport), (_exportItem, IconChar.FileExport), (_sitesItem, IconChar.Sitemap),
            (_columnsItem, IconChar.TableColumns),
            (_rowEdit, IconChar.PenToSquare), (_rowClone, IconChar.Clone), (_rowDelete, IconChar.TrashCan),
            (_rowRestore, IconChar.TrashArrowUp), (_rowChannels, IconChar.ListUl),
            (_channelAddItem, IconChar.Plus), (_channelEditItem, IconChar.PenToSquare), (_channelDeleteItem, IconChar.TrashCan),
            (_channelGoToDeviceItem, IconChar.Microchip),
        })
        {
            UiIcons.Set(item, icon);
        }
    }

    private void BuildDeviceTab()
    {
        // Hàng 1 chỉ chứa thao tác; tìm kiếm được gom cùng bộ lọc ở hàng dưới.
        var commandRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 4) };
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        var gap = new Panel { Width = 14, Height = 1, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_cloneButton);
        UiTheme.StyleSecondary(_moreButton);
        UiTheme.StyleSecondary(_deleteButton);
        commands.Controls.AddRange([_addButton, _editButton, _cloneButton, gap, _deleteButton, _moreButton]);
        commandRow.Controls.Add(commands, 0, 0);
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
        _sitesItem.Click += (_, _) => ManageSites();
        _moreMenu.Items.AddRange([_bulkAddItem, _bulkEditItem, _restoreItem, new ToolStripSeparator(), _importItem, _exportItem,
            new ToolStripSeparator(), _sitesItem, _columnsItem]);
        UiMenus.ApplyDark(_moreMenu);

        // Bộ lọc có nhãn, tự xuống hàng khi cửa sổ hẹp; chip ở hàng riêng nên số đếm không đẩy ô lọc.
        var filterRow = new FlowLayoutPanel { Name = "deviceFilters", Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 2, 0, 6) };
        var chips = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty, Padding = new Padding(0, 0, 0, 6) };
        foreach (var (chip, state) in new (StatusChip, DeviceConnectionState?)[]
            { (_chipAll, null), (_chipConnected, DeviceConnectionState.Connected), (_chipDisconnected, DeviceConnectionState.Disconnected),
              (_chipDisabled, DeviceConnectionState.Disabled), (_chipUnknown, DeviceConnectionState.Unknown) })
        {
            chip.Font = Font;
            // Giữ chỗ cho số đếm: Tất cả / Đang kết nối thường hàng trăm, các chip còn lại ít khi quá 2 chữ số
            chip.MinCountDigits = state is null or DeviceConnectionState.Connected ? 3 : 2;
            chip.Click += (_, _) => SelectState(state);
            chips.Controls.Add(chip);
        }

        _chipAll.Selected = true;
        _siteFilter.Width = 180;
        _profileFilter.Width = 180;
        foreach (var (label, input) in new (Label, Control)[] { (_searchLabel, _searchBox), (_siteLabel, _siteFilter), (_profileLabel, _profileFilter) })
        {
            var field = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 12, 0) };
            label.Margin = new Padding(0, 0, 0, 4);
            input.Margin = Padding.Empty;
            field.Controls.AddRange([label, input]);
            filterRow.Controls.Add(field);
        }
        foreach (var combo in new[] { _siteFilter, _profileFilter })
        {
            combo.SelectedIndexChanged += (_, _) => RebuildDevices();
        }

        _showDeletedBox.Margin = new Padding(0, Font.Height + 6, 0, 0);
        _showDeletedBox.ForeColor = UiTheme.TextSecondary;
        _showDeletedBox.CheckedChanged += (_, _) => RebuildDevices();
        filterRow.Controls.Add(_showDeletedBox);

        // Lưới. GD-02e thêm cột Chủng loại (10): STT 4 → 5, Tên 18 → 17, Số DI / Số DO 7 → 6 — ở 1280 px "STT" và "ADAM60XX" không bị cắt
        _deviceGrid.Columns.AddRange(
            UiGrid.Column("index", 5),
            UiGrid.Column("name", 17, sortable: true),
            UiGrid.Column("host", 11, sortable: true),
            UiGrid.Column("port", 5, sortable: true),
            UiGrid.Column("category", 10, sortable: true),
            UiGrid.Column("profile", 9, sortable: true),
            UiGrid.Column("di", 6, sortable: true),
            UiGrid.Column("do", 6, sortable: true),
            UiGrid.Column("site", 22, sortable: true),
            UiGrid.Column("state", 11, sortable: true),
            UiGrid.Column("poll", 7, sortable: true),
            UiGrid.Column("note", 14, sortable: true));
        _deviceGrid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _deviceGrid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _deviceGrid.Columns["port"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        foreach (var count in new[] { "di", "do" })
        {
            // Số kênh nhỏ (vd 6): canh giữa cả tiêu đề lẫn giá trị cho thẳng cột
            _deviceGrid.Columns[count]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _deviceGrid.Columns[count]!.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }

        // Tiêu đề không xuống dòng ("Số DI" bị tách hai dòng khi cột hẹp)
        _deviceGrid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _deviceGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _deviceGrid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        foreach (var name in DeviceColumnNames)
        {
            _deviceGrid.Columns[name]!.Visible = !HiddenByDefault.Contains(name);
            var item = new ToolStripMenuItem { Tag = name, CheckOnClick = true, Checked = !HiddenByDefault.Contains(name) };
            item.CheckedChanged += (_, _) =>
            {
                _deviceGrid.Columns[(string)item.Tag!]!.Visible = item.Checked;
                SaveDevicePreferences();
            };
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
        _detailToggle.Click += (_, _) => ToggleDetail();
        detailHeader.Controls.Add(_detailTitle, 0, 0);
        // Nút có icon trong ô AutoSize của bảng: tự đặt cỡ (xem bẫy ở UiIcons), không để bảng đo lại làm cụt chữ
        _detailToggle.AutoSize = false;
        detailHeader.Controls.Add(_detailToggle, 1, 0);
        _detailChips.Padding = new Padding(0, 2, 0, 4);
        _detailChips.Resize += (_, _) => FitDetailHeight();
        _devicePanel.SizeChanged += (_, _) => FitDetailHeight();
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
        _devicePanel.Controls.Add(chips);
        _devicePanel.Controls.Add(filterRow);
        _devicePanel.Controls.Add(commandRow);
    }

    private void BuildChannelTab()
    {
        // Hàng 1 (như tab Thiết bị): Thêm kênh là nút chính, Sửa, Xoá đỏ tách riêng; ô tìm bên phải
        var commandRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 4) };
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        commandRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var commands = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editChannelsButton);
        commands.Controls.AddRange([_addChannelButton, _editChannelsButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteChannelsButton]);
        _addChannelButton.Click += (_, _) => AddChannels();
        _editChannelsButton.Click += (_, _) => EditChannels();
        _deleteChannelsButton.Click += async (_, _) => await DeleteChannelsAsync();
        _channelSearchBox.TextChanged += (_, _) => RestartSearchDelay();
        _channelSearchBox.Anchor = AnchorStyles.Right;
        _channelSearchBox.Margin = new Padding(0, 4, 0, 0);
        commandRow.Controls.Add(commands, 0, 0);
        commandRow.Controls.Add(_channelSearchBox, 1, 0);

        // Hàng 2: lọc thiết bị, địa điểm, loại + walk test
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 2, 0, 6) };
        _channelDeviceFilter.Margin = new Padding(0, 4, 0, 0);
        _channelDeviceFilter.DropDownHeight = 400;
        _channelDeviceFilter.SelectedIndexChanged += (_, _) =>
        {
            if (!_updatingDeviceFilter)
            {
                RebuildChannels();
            }
        };
        _channelSiteFilter.Margin = new Padding(10, 4, 0, 0);
        _channelSiteFilter.SelectedIndexChanged += (_, _) => RebuildChannels();
        _kindFilter.Margin = new Padding(10, 4, 0, 0);
        _kindFilter.SelectedIndexChanged += (_, _) => RebuildChannels();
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
        toolbar.Controls.AddRange([_channelDeviceFilter, _channelSiteFilter, _kindFilter, _walkTestBox, _walkTestLabel, _walkResetButton]);

        _channelGrid.Columns.AddRange(
            UiGrid.Column("deviceName", 18, sortable: true),
            UiGrid.Column("channel", 6, sortable: true),
            UiGrid.Column("name", 28, sortable: true),
            UiGrid.Column("contact", 7, sortable: true),
            UiGrid.Column("value", 9, sortable: true),
            UiGrid.Column("changedAt", 13, sortable: true));
        _channelGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        // Tiêu đề không xuống dòng ("NO / NC" bị tách hai dòng khi cột hẹp)
        _channelGrid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _channelGrid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _channelGrid.CellValueNeeded += ChannelGrid_CellValueNeeded;
        _channelGrid.CellFormatting += ChannelGrid_CellFormatting;
        _channelGrid.ColumnHeaderMouseClick += ChannelGrid_ColumnHeaderMouseClick;
        _channelGrid.CellMouseDown += ChannelGrid_CellMouseDown;
        _channelGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditChannels();
            }
        };

        _channelGrid.SelectionChanged += (_, _) => UpdateChannelButtons();
        _channelAddItem.Click += (_, _) => AddChannels();
        _channelEditItem.Click += (_, _) => EditChannels();
        _channelDeleteItem.Click += async (_, _) => await DeleteChannelsAsync();
        _channelGoToDeviceItem.Click += (_, _) => GoToDeviceOfSelectedChannel();
        _channelMenu.Items.AddRange([_channelAddItem, _channelEditItem, _channelDeleteItem, new ToolStripSeparator(), _channelGoToDeviceItem]);
        UiMenus.ApplyDark(_channelMenu);

        _channelCountLabel.Dock = DockStyle.Bottom;
        _channelCountLabel.AutoSize = false;
        _channelCountLabel.Height = Font.Height + 10;
        _channelCountLabel.TextAlign = ContentAlignment.MiddleLeft;

        _channelPanel.Controls.Add(_channelGrid);
        _channelPanel.Controls.Add(_channelCountLabel);
        _channelPanel.Controls.Add(toolbar);
        _channelPanel.Controls.Add(commandRow);
        UpdateChannelButtons();
    }

    private void ShowChannels(bool channels)
    {
        _channelsShown = channels;
        _devicePanel.Visible = !channels;
        _channelPanel.Visible = channels;
        _devicesTab.Selected = !channels;
        _channelsTab.Selected = channels;
        if (channels && ChannelsSortedByLiveValue)
        {
            RebuildChannels();   // thứ tự theo dữ liệu sống có thể đã cũ khi tab bị ẩn
        }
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
        if (selected.Count == 1)
        {
            ShowChannelsOfDevice(selected[0].Id);
        }
    }

    /// <summary>
    /// "Xem kênh": sang tab Kênh, chọn đúng thiết bị đó trong ô lọc thiết bị (GD-02c), bỏ các lọc khác — không tìm theo tên
    /// (tìm "Kho 1" lẫn cả "Kho 10").
    /// </summary>
    internal void ShowChannelsOfDevice(Guid id)
    {
        if (!_byId.TryGetValue(id, out var device) || device.Deleted)
        {
            return;
        }

        ShowChannels(true);
        _siteBinding.Reset(_channelSiteFilter);
        SelectFirst(_kindFilter);
        _channelSearchBox.Text = string.Empty;
        _searchDelay.Stop();
        FilterChannelsByDevice(id);
        RebuildChannels();
    }

    /// <summary>Bỏ lọc: chọn mục đầu ("Mọi địa điểm", "DI và DO"…) nếu danh sách đã có mục.</summary>
    private static void SelectFirst(ComboBox combo)
    {
        if (combo.Items.Count > 0 && combo.SelectedIndex != 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    internal IReadOnlyList<ChannelRecord> VisibleChannels => _visibleChannels;

    internal int ChannelTotal => _activeChannelCount;

    /// <summary>Menu chuột phải tab Kênh → sang tab Thiết bị, chọn thiết bị của kênh (bỏ bộ lọc đang che nó).</summary>
    private void GoToDeviceOfSelectedChannel()
    {
        var channel = SelectedChannels().FirstOrDefault();
        if (channel is null || !_byId.ContainsKey(channel.DeviceId))
        {
            return;
        }

        ShowChannels(false);
        if (!_visible.Any(d => d.Id == channel.DeviceId))
        {
            _searchBox.Text = string.Empty;
            _searchDelay.Stop();
            _siteBinding.Reset(_siteFilter);
            SelectFirst(_profileFilter);
            SelectState(null);
        }

        SelectDevices([channel.DeviceId]);
        var index = _visible.FindIndex(d => d.Id == channel.DeviceId);
        if (index >= 0 && _deviceGrid.IsHandleCreated && _deviceGrid.Visible)
        {
            _deviceGrid.FirstDisplayedScrollingRowIndex = Math.Max(0, index - 3);
        }

        _deviceGrid.Focus();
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
        // Đếm trong site đang làm việc (GD-05e); "Tất cả site" ⇒ mọi thiết bị như trước
        var scope = _siteBinding.Current;
        var live = _devices.Where(d => !d.Deleted && scope.Includes(d.Settings.SiteId)).ToList();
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
        var channels = device is null ? [] : _channels.Where(c => c.DeviceId == device.Id).OrderBy(c => c.Kind).ThenBy(c => c.Index).ToList();
        // Thiết bị chưa có kênh (GD-02c): khung hiện dòng nhắc + nút "Thêm kênh" thay cho chip — so riêng để không dựng lại mỗi nhịp
        var empty = device is not null && channels.Count == 0;
        var sameLayout = device?.Id == _detailDeviceId
            && _detailCollapsed == _detailCollapsedShown
            && _detailLanguage == UiText.LanguageCode
            && (_detailCollapsed || (empty ? _detailEmptyShown : !_detailEmptyShown
                && _detailChannelChips.Select(c => c.Tag).SequenceEqual(channels.Select(c => (object)(Key(c), c.Name)))));
        _detailChannels = channels;
        if (sameLayout)
        {
            if (!_detailCollapsed && !_detailEmptyShown)
            {
                for (var i = 0; i < channels.Count; i++)
                {
                    ApplyChannelChip(_detailChannelChips[i], channels[i]);
                }
            }

            return;
        }

        DetailRebuildCount++;
        _detailDeviceId = device?.Id;
        _detailCollapsedShown = _detailCollapsed;
        _detailLanguage = UiText.LanguageCode;
        UiIcons.Set(_detailToggle, _detailCollapsed ? IconChar.ChevronUp : IconChar.ChevronDown);
        _detailToggle.Text = UiText.Get(_detailCollapsed ? "Dev_DetailShow" : "Dev_DetailHide");
        _detailToggle.Size = _detailToggle.GetPreferredSize(Size.Empty);
        _detailTitle.Text = device is null ? UiText.Get("Dev_DetailNone") : UiText.Format("Dev_ChannelsOf", device.Settings.Name, channels.Count);
        _detailChips.SuspendLayout();
        foreach (var chip in _detailChannelChips)
        {
            _toolTip.SetToolTip(chip, null);   // ToolTip giữ tham chiếu control đã bỏ ⇒ phải gỡ, không thì chip cũ sống mãi
        }

        foreach (var old in _detailChips.Controls.Cast<Control>().ToList())
        {
            old.Dispose();   // tự gỡ khỏi danh sách con nên phải duyệt bản chép — duyệt thẳng là bỏ sót, rò cửa sổ con
        }

        _detailChannelChips.Clear();
        _detailEmptyShown = !_detailCollapsed && empty;
        _detailChips.Visible = !_detailCollapsed && (channels.Count > 0 || empty);
        if (_detailEmptyShown)
        {
            var hint = UiGrid.Label();
            hint.Text = UiText.Get("Dev_DetailNoChannels");
            hint.Margin = new Padding(0, 7, 10, 0);
            var add = UiGrid.Primary();
            UiIcons.Set(add, IconChar.Plus);
            add.Text = UiText.Get("Dev_AddChannel");
            var id = device!.Id;
            add.Click += (_, _) => AddChannels(id);
            _detailChips.Controls.AddRange([hint, add]);
        }
        else if (_detailChips.Visible)
        {
            foreach (var group in channels.GroupBy(c => c.Kind))
            {
                var panel = new FlowLayoutPanel { Name = "detail" + group.Key, WrapContents = true, Margin = new Padding(0, 0, 0, 4), BackColor = UiTheme.PageBackground };
                var title = UiGrid.Label();
                title.Text = UiText.Get(group.Key == ChannelKind.DigitalInput ? "Dev_DetailInputs" : "Dev_DetailOutputs");
                title.ForeColor = UiTheme.Accent;
                title.Margin = new Padding(0, 2, 0, 4);
                panel.Controls.Add(title);
                panel.SetFlowBreak(title, true);
                foreach (var c in group)
                {
                    var chip = new StatusChip { Font = Font, Cursor = Cursors.Default, TabStop = false, Tag = (Key(c), c.Name) };
                    ApplyChannelChip(chip, c);
                    panel.Controls.Add(chip);
                    _detailChannelChips.Add(chip);
                }

                // Rộng bằng nhau, đủ cho tên dài nhất với mọi mức tín hiệu: giá trị đổi không làm ô nhảy
                panel.Tag = group.SelectMany(c => AnyLevel(c)).Max(ChipWidth);
                _detailChips.Controls.Add(panel);
            }
        }

        _detailChips.ResumeLayout(true);
        FitDetailHeight();
    }

    private void ApplyChannelChip(StatusChip chip, ChannelRecord c)
    {
        var full = ChannelChipText(c);
        chip.DotColor = c.Value switch { true => UiTheme.Accent, false => UiTheme.TextSecondary, null => UiTheme.StatusOff };
        chip.SetText(FitChannelText(c, full, chip.MaximumSize.Width));
        if (_toolTip.GetToolTip(chip) != full)
        {
            _toolTip.SetToolTip(chip, full);
        }
    }

    private static IEnumerable<string> AnyLevel(ChannelRecord c) => new bool?[] { false, true, null }.Select(value => ChannelChipText(c with { Value = value }));

    private int ChipWidth(string text)
    {
        _chipProbe.Font = Font;
        _chipProbe.SetText(string.Empty);   // buộc đo lại: phông có thể vừa đổi
        _chipProbe.SetText(text);
        return _chipProbe.Width;
    }

    /// <summary>Tên dài hơn cả bề ngang nhóm: cắt tên, giữ mức tín hiệu — thứ cần thấy (không chỉ màu chấm). Tên đầy đủ ở tooltip.</summary>
    /// <param name="width">0 = chưa xếp, chưa giới hạn.</param>
    private string FitChannelText(ChannelRecord c, string full, int width)
    {
        if (width == 0 || ChipWidth(full) <= width)
        {
            return full;
        }

        var name = c.Name.Trim();
        var (fits, tooLong) = (0, name.Length);
        while (tooLong - fits > 1)
        {
            var length = (fits + tooLong) / 2;
            (fits, tooLong) = ChipWidth(Shortened(length)) <= width ? (length, tooLong) : (fits, length);
        }

        return Shortened(fits);

        string Shortened(int length) => ChannelChipText(c with { Name = name[..length].TrimEnd() + "\u2026" });
    }

    /// <summary>"DI1 Cửa chính · Mức 0"; tên rỗng hoặc trùng mã kênh (tên mặc định "DO4") ⇒ "DO4 · Mức 0", không lặp "DO4 DO4".</summary>
    internal static string ChannelChipText(ChannelRecord c)
    {
        var code = DeviceFormat.Channel(c);
        var name = c.Name.Trim();
        return name.Length == 0 || string.Equals(name, code, StringComparison.OrdinalIgnoreCase)
            ? $"{code} · {DeviceFormat.Level(c.Value)}"
            : $"{code} {name} · {DeviceFormat.Level(c.Value)}";
    }

    private void FitDetailHeight()
    {
        if (!_detailChips.Visible || _detailChips.Controls.Count == 0)
        {
            return;
        }

        foreach (var group in _detailChips.Controls.OfType<FlowLayoutPanel>())
        {
            group.Width = Math.Max(1, _detailChips.ClientSize.Width - _detailChips.Padding.Horizontal);
            FitChips(group);
            group.Height = group.GetPreferredSize(new Size(group.Width, 0)).Height;
        }
        var height = _detailChips.GetPreferredSize(new Size(Math.Max(1, _detailChips.ClientSize.Width), 0)).Height;
        // Nhiều kênh / cửa sổ thấp: cuộn trong phần chi tiết, giữ không gian cho danh sách thiết bị.
        height = Math.Min(height, Math.Max(LogicalToDeviceUnits(80), _devicePanel.ClientSize.Height / 3 - LogicalToDeviceUnits(40)));
        if (_detailChips.Height != height)
        {
            _detailChips.Height = height;
        }
    }

    private void FitChips(FlowLayoutPanel group)
    {
        var chips = group.Controls.OfType<StatusChip>().ToList();
        if (chips.Count == 0 || group.Tag is not int wanted)
        {
            return;
        }

        var width = Math.Clamp(wanted, LogicalToDeviceUnits(220), Math.Max(LogicalToDeviceUnits(220), group.ClientSize.Width - chips[0].Margin.Horizontal));
        ChipWidth(string.Empty);
        var size = new Size(width, _chipProbe.Height);
        if (chips[0].MaximumSize == size)
        {
            return;
        }

        group.SuspendLayout();
        foreach (var chip in chips)
        {
            // Cố định cả rộng lẫn cao: đổi chữ không làm ô co giãn. Không để cao 0 — với MaximumSize đó là "cao tối đa 0", ô biến mất
            chip.MinimumSize = Size.Empty;
            chip.MaximumSize = size;
            chip.MinimumSize = size;
            ApplyChannelChip(chip, _detailChannels[_detailChannelChips.IndexOf(chip)]);
        }

        group.ResumeLayout(true);
    }

    private void RestartSearchDelay()
    {
        _searchDelay.Stop();
        _searchDelay.Start();
    }

    /// <summary>Mục ô lọc Site: <see cref="Filter"/> null = tất cả; <c>SiteFilter(null)</c> = chưa có site (GD-02f).</summary>
    private sealed record SiteFilterItem(SiteFilter? Filter, string Text)
    {
        public override string ToString() => Text;
    }

    private readonly record struct SiteFilter(Guid? SiteId)
    {
        public bool Matches(DeviceDraft device) => device.SiteId == SiteId;
    }

    /// <summary>Điền ô lọc Site, giữ lựa chọn theo id (danh mục đổi thứ tự khi thêm / đổi tên site); site đang chọn bị xoá ⇒ về "Tất cả".</summary>
    private void FillSiteFilter(ComboBox combo)
    {
        var selected = SelectedSiteFilter(combo);
        List<SiteFilterItem> items =
        [
            new(null, UiText.Get("Dev_AllSites")),
            new(new SiteFilter(null), SitePicker.LocalTextOf(_catalog)),
            .. _sites.Select(s => new SiteFilterItem(new SiteFilter(s.Id), s.Name)),
        ];
        combo.BeginUpdate();
        combo.Items.Clear();
        combo.Items.AddRange([.. items]);
        combo.EndUpdate();
        var index = items.FindIndex(i => i.Filter == selected);
        combo.SelectedIndex = index >= 0 ? index : 0;
    }

    private static SiteFilter? SelectedSiteFilter(ComboBox combo) => (combo.SelectedItem as SiteFilterItem)?.Filter;

    /// <summary>Mục ô lọc ⇒ lựa chọn site (GD-05e).</summary>
    private static SiteSelection? SiteOf(object? item) => item is SiteFilterItem { Filter: var filter }
        ? filter is not { } f ? SiteSelection.All : f.SiteId is { } id ? SiteSelection.Of(id) : SiteSelection.Local
        : null;

    /// <summary>Ô lọc site đang khoá theo site đang làm việc (test).</summary>
    internal bool SiteFilterLocked => !_siteFilter.Enabled;

    /// <summary>Số trên chip (Tất cả, Mất kết nối) — test.</summary>
    internal (int All, int Disconnected) ChipCounts => (_chipAll.Count, _chipDisconnected.Count);

    /// <summary>Site mặc định cho thiết bị thêm mới: site đang lọc ở tab Thiết bị (không lọc / lọc "Chưa có site" ⇒ không có).</summary>
    private Guid? DefaultSiteId => SelectedSiteFilter(_siteFilter)?.SiteId;

    private string SiteName(DeviceDraft device) => SitePicker.NameOf(_siteById, device.SiteId);

    private void RefreshFilterChoices()
    {
        FillSiteFilter(_siteFilter);
        FillSiteFilter(_channelSiteFilter);
        _siteBinding.Apply();
        UiGrid.SetItems(_profileFilter, [UiText.Get("Dev_AllProfiles"), .. _catalog.Profiles.Select(p => p.DisplayName)]);
        RefreshChannelDeviceFilter();
    }

    /// <summary>
    /// Ô chọn thiết bị tab Kênh (GD-02c): "Tất cả" + thiết bị chưa xoá theo tên (tên trùng thì kèm địa chỉ). Danh mục đổi ⇒ dựng lại, giữ thiết bị đang chọn.
    /// </summary>
    private void RefreshChannelDeviceFilter()
    {
        var selected = SelectedFilterDevice;
        var devices = ActiveDevicesByName();
        var duplicateNames = devices.GroupBy(d => d.Settings.Name, StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        _deviceFilterIds = [null, .. devices.Select(d => (Guid?)d.Id)];
        _updatingDeviceFilter = true;
        try
        {
            _channelDeviceFilter.BeginUpdate();
            _channelDeviceFilter.Items.Clear();
            _channelDeviceFilter.Items.Add(UiText.Get("Dev_AllDevices"));
            _channelDeviceFilter.Items.AddRange([.. devices.Select(d => DeviceLabel(d, duplicateNames))]);
            _channelDeviceFilter.SelectedIndex = Math.Max(0, _deviceFilterIds.IndexOf(selected));
            _channelDeviceFilter.EndUpdate();
        }
        finally
        {
            _updatingDeviceFilter = false;
        }
    }

    private Guid? SelectedFilterDevice =>
        _channelDeviceFilter.SelectedIndex > 0 && _channelDeviceFilter.SelectedIndex < _deviceFilterIds.Count ? _deviceFilterIds[_channelDeviceFilter.SelectedIndex] : null;

    private List<DeviceRecord> ActiveDevicesByName()
    {
        var list = _devices.Where(d => !d.Deleted).ToList();
        list.Sort((a, b) =>
        {
            var byName = string.Compare(a.Settings.Name, b.Settings.Name, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : CompareAddress(a.Settings, b.Settings);
        });
        return list;
    }

    /// <summary>Tên trùng nhau ⇒ kèm địa chỉ để phân biệt (không còn mã — GD-02e).</summary>
    private static string DeviceLabel(DeviceRecord device, HashSet<string> duplicateNames) =>
        duplicateNames.Contains(device.Settings.Name) ? $"{device.Settings.Name} ({DeviceFormat.Address(device.Settings)})" : device.Settings.Name;

    /// <summary>Mã hiệu của thiết bị (null nếu danh mục không khai báo).</summary>
    private DeviceProfile? ProfileOf(DeviceDraft settings) =>
        _catalog.Profiles.FirstOrDefault(p => string.Equals(p.Id, settings.ProfileId, StringComparison.OrdinalIgnoreCase));

    /// <summary>Chủng loại suy ra từ mã hiệu (GD-02e); mã hiệu lạ ⇒ trống.</summary>
    private string CategoryOf(DeviceDraft settings) => ProfileOf(settings)?.Category ?? string.Empty;

    /// <summary>Chọn thiết bị trong ô lọc tab Kênh (null = Tất cả).</summary>
    internal void FilterChannelsByDevice(Guid? id)
    {
        var index = id is null ? 0 : _deviceFilterIds.IndexOf(id);
        if (index >= 0 && index < _channelDeviceFilter.Items.Count)
        {
            _channelDeviceFilter.SelectedIndex = index;   // SelectedIndexChanged ⇒ RebuildChannels
        }
    }

    // ───────────────────────────── Danh sách thiết bị

    private void RebuildDevices()
    {
        var selected = SelectedDevices().Select(d => d.Id).ToHashSet();
        var currentId = _deviceGrid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _visible.Count ? _visible[r].Id : (Guid?)null;
        var firstRow = _deviceGrid.FirstDisplayedScrollingRowIndex;

        var search = _searchBox.Text.Trim();
        var site = SelectedSiteFilter(_siteFilter);
        var profile = _profileFilter.SelectedIndex > 0 ? _catalog.Profiles[_profileFilter.SelectedIndex - 1].Id : null;
        var state = _stateChoice;
        var showDeleted = _showDeletedBox.Checked;

        var query = _devices.Where(d =>
            (showDeleted || !d.Deleted)
            && (site is not { } siteFilter || siteFilter.Matches(d.Settings))
            && (profile is null || string.Equals(d.Settings.ProfileId, profile, StringComparison.OrdinalIgnoreCase))
            && (state is null || (!d.Deleted && d.State == state))
            && (search.Length == 0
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
            "category" => string.Compare(CategoryOf(a.Settings), CategoryOf(b.Settings), StringComparison.OrdinalIgnoreCase),
            "profile" => string.Compare(a.Settings.ProfileId, b.Settings.ProfileId, StringComparison.OrdinalIgnoreCase),
            "di" => ChannelCounts(a).Inputs.CompareTo(ChannelCounts(b).Inputs),
            "do" => ChannelCounts(a).Outputs.CompareTo(ChannelCounts(b).Outputs),
            "site" => string.Compare(SiteName(a.Settings), SiteName(b.Settings), StringComparison.CurrentCultureIgnoreCase),
            "poll" => a.Settings.PollIntervalMs.CompareTo(b.Settings.PollIntervalMs),
            "note" => string.Compare(a.Settings.Note, b.Settings.Note, StringComparison.CurrentCultureIgnoreCase),
            _ => 0,
        };
        if (result == 0)
        {
            // Thứ tự ổn định khi bằng nhau: theo địa chỉ (khoá thiết bị — GD-02e)
            result = CompareAddress(a.Settings, b.Settings);
        }

        return _sortAscending ? result : -result;
    }

    private (int Inputs, int Outputs) ChannelCounts(DeviceRecord device) =>
        _channelCounts.TryGetValue(device.Id, out var counts) ? counts : (0, 0);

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
        _channelCountLabel.Text = UiText.Format("Dev_ChannelStatus", UiFormat.Number(_visibleChannels.Count), UiFormat.Number(_activeChannelCount));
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
            "category" => CategoryOf(s),
            "profile" => s.ProfileId,
            "di" => ChannelCounts(d).Inputs.ToString(UiText.Culture),
            "do" => ChannelCounts(d).Outputs.ToString(UiText.Culture),
            "site" => SiteName(s),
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
        SortDevicesBy(name, name != _sortColumn || !_sortAscending);
    }

    /// <summary>Sắp danh sách thiết bị theo cột (bấm tiêu đề; test gọi trực tiếp) và ghi nhớ lựa chọn.</summary>
    internal void SortDevicesBy(string column, bool ascending)
    {
        SetDeviceSort(column, ascending);
        RebuildDevices();
        SaveDevicePreferences();
    }

    private void SetDeviceSort(string column, bool ascending)
    {
        _sortAscending = ascending;
        _sortColumn = column;
        foreach (DataGridViewColumn c in _deviceGrid.Columns)
        {
            c.HeaderCell.SortGlyphDirection = c.Name != column ? SortOrder.None
                : _sortAscending ? SortOrder.Ascending : SortOrder.Descending;
        }
    }

    // ───────────────────────────── Ghi nhớ lựa chọn của trang (GD-02b L8)

    internal string DeviceSortColumn => _sortColumn;

    internal bool DeviceSortAscending => _sortAscending;

    internal bool DetailCollapsed => _detailCollapsed;

    internal bool IsDeviceColumnVisible(string name) => _deviceGrid.Columns[name]!.Visible;

    /// <summary>Bật / tắt cột qua menu Chọn cột (test gọi trực tiếp).</summary>
    internal void SetDeviceColumnVisible(string name, bool visible) =>
        _columnsItem.DropDownItems.Cast<ToolStripMenuItem>().Single(i => (string)i.Tag! == name).Checked = visible;

    internal void ToggleDetail()
    {
        _detailCollapsed = !_detailCollapsed;
        UpdateDetail();
        SaveDevicePreferences();
    }

    /// <summary>Áp lựa chọn đã lưu. Giá trị lạ bỏ qua (tệp từ bản khác); không còn cột nào hiện ⇒ dùng mặc định.</summary>
    private void ApplyDevicePreferences()
    {
        DevicesPagePreferences? saved;
        try
        {
            saved = _context.Services.Preferences.Load().Devices;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Đọc sở thích trang Thiết bị", ex);
            return;
        }

        if (saved is null)
        {
            return;
        }

        _applyingPreferences = true;
        try
        {
            // Cột không có trong tệp (thêm ở bản sau) giữ mặc định; lựa chọn làm ẩn hết mọi cột thì bỏ qua (dùng mặc định)
            if (saved.Columns is { } columns)
            {
                var wanted = DeviceColumnNames.ToDictionary(n => n, n => columns.TryGetValue(n, out var shown) ? shown : !HiddenByDefault.Contains(n));
                if (wanted.Values.Any(shown => shown))
                {
                    foreach (ToolStripMenuItem item in _columnsItem.DropDownItems)
                    {
                        item.Checked = wanted[(string)item.Tag!];
                    }
                }
            }

            if (saved.SortColumn is { } column && _deviceGrid.Columns[column] is { SortMode: not DataGridViewColumnSortMode.NotSortable })
            {
                SetDeviceSort(column, saved.SortAscending);
            }

            _detailCollapsed = saved.ChannelsPanelCollapsed;
        }
        finally
        {
            _applyingPreferences = false;
        }
    }

    /// <summary>Ghi lựa chọn hiện tại. Lỗi ghi tệp chỉ ghi log — sở thích không được chặn thao tác.</summary>
    private void SaveDevicePreferences()
    {
        if (_applyingPreferences)
        {
            return;
        }

        var current = new DevicesPagePreferences(
            DeviceColumnNames.ToDictionary(n => n, n => _deviceGrid.Columns[n]!.Visible),
            _sortColumn,
            _sortAscending,
            _detailCollapsed);
        try
        {
            var store = _context.Services.Preferences;
            store.Save(store.Load() with { Devices = current });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Lưu sở thích trang Thiết bị", ex);
        }
    }

    // ───────────────────────────── Thao tác thiết bị

    /// <summary>Thao tác ghi: đăng nhập quản trị (fail-closed) → người thực hiện; null = từ chối / huỷ.</summary>
    private AdminUser? RequireActor(UiOperation operation) =>
        _context.Gate.Require(FindForm(), operation) ? _context.Session.CurrentUser : null;

    /// <summary>
    /// Thêm / sửa thiết bị bằng hộp thoại riêng (chủ dự án chốt 2026-11-21). Lưu xong ⇒ đọc lại danh mục, chọn dòng vừa lưu.
    /// Đăng nhập hỏi ngay khi mở như mọi thao tác ghi khác (GD-02b L5: không để điền xong form mới bị từ chối); trước khi lưu vẫn kiểm lại
    /// vì phiên có thể hết khi hộp đang mở.
    /// </summary>
    private void OpenEditor(UiOperation operation, Action<DeviceEditorDialog> begin)
    {
        if (RequireActor(operation) is null)
        {
            return;
        }

        using var dialog = new DeviceEditorDialog(
            _catalog.Profiles,
            _catalog.GetSites(),
            (id, revision, draft) => RequireActor(id is null ? UiOperation.DeviceAdd : UiOperation.DeviceEdit) is { } actor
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

    private void BeginAdd(DeviceDraft? template) => OpenEditor(UiOperation.DeviceAdd, d => d.BeginAdd(template, DefaultSiteId));

    private void BeginEditSelected()
    {
        var selected = SelectedDevices();
        if (selected.Count != 1 || selected[0].Deleted)
        {
            return;
        }

        var device = selected[0];
        OpenEditor(UiOperation.DeviceEdit, d => d.BeginEdit(device));
    }

    private void CloneSelected()
    {
        var selected = SelectedDevices();
        if (selected.Count != 1 || selected[0].Deleted)
        {
            return;
        }

        // Không còn mã (GD-02e): chỉ IP tự tăng một; trùng địa chỉ vẫn do danh mục kiểm khi lưu
        var source = selected[0].Settings;
        BeginAdd(source with { Host = DeviceBatchGenerator.NextHost(source.Host) ?? source.Host });
    }

    private void BulkAdd()
    {
        if (RequireActor(UiOperation.DeviceAdd) is null)
        {
            return;
        }

        using var dialog = new BulkCreateDialog(_catalog.Profiles, _catalog.GetSites(), DefaultSiteId,
            _catalog.ValidateCreate,
            drafts => RequireActor(UiOperation.DeviceAdd) is { } actor ? _catalog.CreateManyAsync(drafts, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    private void BulkEdit()
    {
        var ids = SelectedDevices().Where(d => !d.Deleted).Select(d => d.Id).ToList();
        if (ids.Count == 0 || RequireActor(UiOperation.DeviceEdit) is null)
        {
            return;
        }

        using var dialog = new BulkEditDialog(ids.Count, _catalog.GetSites(),
            patch => RequireActor(UiOperation.DeviceEdit) is { } actor ? _catalog.UpdateManyAsync(ids, patch, actor, CancellationToken.None) : null,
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

        var actor = RequireActor(UiOperation.DeviceDelete);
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
        actor = RequireActor(UiOperation.DeviceDelete);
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

        var actor = RequireActor(UiOperation.DeviceRestore);
        if (actor is not null)
        {
            await RunWriteAsync(() => _catalog.RestoreAsync(ids, actor, CancellationToken.None), ids);
        }
    }

    /// <summary>Thao tác ghi không có hộp thoại riêng: lỗi kiểm tra hiện bằng hộp thông báo (theo tên thiết bị).</summary>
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
                    var device = positions is not null && p.Position < positions.Count && _byId.TryGetValue(positions[p.Position], out var d)
                        ? d.Settings.Name + ": "
                        : string.Empty;
                    return device + DeviceFormat.Problem(p.Problem);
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
        if (RequireActor(UiOperation.DeviceImport) is null)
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
            () => RequireActor(UiOperation.DeviceImport) is { } actor ? _catalog.ApplyImportAsync(read.Set, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    /// <summary>Hộp Quản lý site (GD-02f). Mỗi thao tác ghi hỏi đăng nhập như thao tác thiết bị.</summary>
    private void ManageSites()
    {
        if (RequireActor(UiOperation.SiteManage) is null)
        {
            return;
        }

        // GD-05g: site Local đứng đầu (id rỗng) — sửa tên / mô tả được, không xoá được; thiết bị / camera không gắn site đếm vào Local
        using var dialog = new SiteManagerDialog(
            () => [_catalog.LocalSite, .. _catalog.GetSites()],
            () => _catalog.GetDevices().GroupBy(d => d.Settings.SiteId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Count()),
            () => _context.Services.Cameras.GetCameras().GroupBy(c => c.Settings.SiteId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Count()),
            (name, description) => RequireActor(UiOperation.SiteManage) is { } actor
                ? _catalog.CreateSiteAsync(name, description, actor, CancellationToken.None)
                : null,
            (site, name, description) => RequireActor(UiOperation.SiteManage) is { } actor
                ? site.IsLocal
                    ? _catalog.UpdateLocalSiteAsync(site.Revision, name, description, actor, CancellationToken.None)
                    : _catalog.UpdateSiteAsync(site.Id, site.Revision, name, description, actor, CancellationToken.None)
                : null,
            site => RequireActor(UiOperation.SiteManage) is { } actor
                ? _catalog.DeleteSiteAsync(site.Id, actor, CancellationToken.None)
                : null,
            _context.Services.Errors);
        dialog.ShowDialog(FindForm());
        Poll();
    }

    private async Task ExportAsync()
    {
        if (RequireActor(UiOperation.DeviceExport) is null)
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
        var sites = _sites;
        var culture = UiText.Culture;
        var path = save.FileName;
        SetBusy(true);
        try
        {
            await Task.Run(() =>
            {
                using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                DeviceWorkbook.Write(stream, devices, channels, sites, culture);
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

    /// <summary>Khung kênh đang hiện dòng "Thiết bị chưa có kênh" + nút Thêm kênh (test).</summary>
    internal bool DetailShowsNoChannels => _detailEmptyShown;

    /// <summary>Chọn các thiết bị đang hiện theo id (sau khi lưu; test gọi trực tiếp).</summary>
    internal void SelectDevices(IReadOnlyList<Guid> ids)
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
        UpdateChannelButtons();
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
        var site = SelectedSiteFilter(_channelSiteFilter);
        var deviceFilter = SelectedFilterDevice;
        // Gõ đúng IP một thiết bị ⇒ chỉ kênh của thiết bị đó ("10.0.0.3" không lẫn "10.0.0.33"; trước GD-02e là theo mã)
        var exactDevices = search.Length == 0 ? null
            : _devices.Where(d => !d.Deleted && string.Equals(d.Settings.Host, search, StringComparison.OrdinalIgnoreCase)).Select(d => d.Id).ToHashSet();
        if (exactDevices is { Count: 0 })
        {
            exactDevices = null;
        }

        _visibleChannels = [.. _channels.Where(c =>
        {
            if (!_byId.TryGetValue(c.DeviceId, out var device) || device.Deleted || (kind is not null && c.Kind != kind)
                || (deviceFilter is not null && c.DeviceId != deviceFilter)
                || (site is { } siteFilter && !siteFilter.Matches(device.Settings)))
            {
                return false;
            }

            if (exactDevices is not null)
            {
                return exactDevices.Contains(c.DeviceId);
            }

            return search.Length == 0
                || device.Settings.Host.Contains(search, StringComparison.OrdinalIgnoreCase)
                || device.Settings.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || c.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase);
        })];
        if (_channelSortColumn is not null)
        {
            _visibleChannels.Sort(CompareChannels);
        }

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

    /// <summary>Thứ tự tab Kênh theo cột đã bấm; bằng nhau thì theo thiết bị → DI trước DO → số kênh (ổn định khi dữ liệu sống đổi).</summary>
    private int CompareChannels(ChannelRecord a, ChannelRecord b)
    {
        string DeviceName(ChannelRecord c) => _byId.TryGetValue(c.DeviceId, out var d) ? d.Settings.Name : string.Empty;
        var result = _channelSortColumn switch
        {
            "deviceName" => string.Compare(DeviceName(a), DeviceName(b), StringComparison.CurrentCultureIgnoreCase),
            "channel" => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Index.CompareTo(b.Index),
            "name" => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase),
            "contact" => a.Contact.CompareTo(b.Contact),
            // Mức 1 trước Mức 0, chưa rõ cuối
            "value" => LevelRank(a.Value).CompareTo(LevelRank(b.Value)),
            // Chưa đổi lần nào xếp đầu khi tăng dần (bấm lần nữa: đổi gần nhất lên đầu — tiện khi walk test)
            "changedAt" => (a.ChangedAt ?? DateTimeOffset.MinValue).CompareTo(b.ChangedAt ?? DateTimeOffset.MinValue),
            _ => 0,
        };
        if (result == 0)
        {
            result = string.Compare(DeviceName(a), DeviceName(b), StringComparison.CurrentCultureIgnoreCase);
        }

        if (result == 0)
        {
            result = a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Index.CompareTo(b.Index);
        }

        return _channelSortAscending ? result : -result;
    }

    private static int LevelRank(bool? value) => value switch { true => 0, false => 1, null => 2 };

    private void ChannelGrid_ColumnHeaderMouseClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        SortChannelsBy(_channelGrid.Columns[e.ColumnIndex].Name);
    }

    /// <summary>Bấm tiêu đề cột tab Kênh: lần đầu tăng dần, bấm lại đảo chiều (test gọi trực tiếp).</summary>
    internal void SortChannelsBy(string column)
    {
        _channelSortAscending = column != _channelSortColumn || !_channelSortAscending;
        _channelSortColumn = column;
        foreach (DataGridViewColumn c in _channelGrid.Columns)
        {
            c.HeaderCell.SortGlyphDirection = c.Name != column ? SortOrder.None
                : _channelSortAscending ? SortOrder.Ascending : SortOrder.Descending;
        }

        RebuildChannels();
    }

    /// <summary>Menu chuột phải tab Kênh: chọn dòng dưới chuột trước (nếu chưa nằm trong vùng chọn).</summary>
    private void ChannelGrid_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.RowIndex >= _visibleChannels.Count)
        {
            return;
        }

        if (!_channelGrid.Rows[e.RowIndex].Selected)
        {
            _channelGrid.ClearSelection();
            _channelGrid.CurrentCell = _channelGrid.Rows[e.RowIndex].Cells[Math.Max(e.ColumnIndex, 0)];
            _channelGrid.Rows[e.RowIndex].Selected = true;
        }

        _channelGoToDeviceItem.Visible = SelectedChannels().Select(c => c.DeviceId).Distinct().Count() == 1;
        _channelAddItem.Enabled = _channelEditItem.Enabled = _channelDeleteItem.Enabled = !_busy;
        _channelMenu.Show(Cursor.Position);
    }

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

    private void UpdateChannelButtons()
    {
        var selected = _channelGrid.SelectedRows.Count;
        _addChannelButton.Enabled = !_busy;
        _editChannelsButton.Enabled = !_busy && selected > 0;
        _deleteChannelsButton.Enabled = !_busy && selected > 0;
    }

    /// <summary>
    /// Thêm kênh (GD-02c). Thiết bị gợi ý: <paramref name="deviceId"/> (nút ở khung kênh) → thiết bị đang lọc → thiết bị của kênh đang chọn.
    /// Đăng nhập hỏi khi mở; luật (dải số, trùng) ở danh mục.
    /// </summary>
    internal void AddChannels(Guid? deviceId = null)
    {
        if (RequireActor(UiOperation.ChannelAdd) is null)
        {
            return;
        }

        var byDevice = _channels.ToLookup(c => c.DeviceId);
        var devices = ActiveDevicesByName();
        var duplicateNames = devices.GroupBy(d => d.Settings.Name, StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var choices = devices.Select(d => new ChannelDeviceChoice(d.Id, d.Settings.Name, DeviceLabel(d, duplicateNames), ProfileOf(d.Settings),
            [.. byDevice[d.Id]])).ToList();
        if (choices.Count == 0)
        {
            return;
        }

        var initial = deviceId ?? SelectedFilterDevice ?? SelectedChannels().FirstOrDefault()?.DeviceId;
        using var dialog = new ChannelAddDialog(choices, initial,
            drafts => RequireActor(UiOperation.ChannelAdd) is { } actor ? _catalog.AddChannelsAsync(drafts, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            Poll();
        }
    }

    /// <summary>Tên các luật cảnh báo của những kênh vào này — bị xoá theo kênh.</summary>
    internal IReadOnlyList<string> RulesDeletedWith(IReadOnlyList<ChannelKey> keys)
    {
        var inputs = keys.Where(k => k.Kind == ChannelKind.DigitalInput).Select(k => new InputRef(k.DeviceId, k.Index)).ToHashSet();
        return [.. _context.Services.Rules.State.Rules.Values.Where(r => inputs.Contains(r.Settings.Input)).Select(r => r.Settings.Name).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Xoá HẲN kênh đang chọn (GD-02c) — hộp xác nhận nêu ảnh hưởng; phiên có thể hết khi hộp mở ⇒ kiểm lại trước khi xoá.</summary>
    private async Task DeleteChannelsAsync()
    {
        var selected = SelectedChannels();
        if (selected.Count == 0 || RequireActor(UiOperation.ChannelDelete) is null)
        {
            return;
        }

        var keys = selected.Select(ChannelKey.Of).ToList();
        var names = selected.Select(c => (_byId.TryGetValue(c.DeviceId, out var d) ? d.Settings.Name + " " : string.Empty) + DeviceFormat.Channel(c)).ToList();
        using (var dialog = new DeleteChannelsDialog(_catalog.PreviewDeleteChannels(keys), names, RulesDeletedWith(keys), _context.Services.Errors))
        {
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
            {
                return;
            }
        }

        if (RequireActor(UiOperation.ChannelDelete) is not { } actor)
        {
            return;
        }

        await RunWriteAsync(() => _catalog.DeleteChannelsAsync(keys, actor, CancellationToken.None));
    }

    private void EditChannels()
    {
        var selected = SelectedChannels();
        if (selected.Count == 0 || RequireActor(UiOperation.ChannelEdit) is null)
        {
            return;
        }

        using var dialog = new ChannelEditDialog(selected.Count, selected.Count == 1 ? selected[0] : null, request =>
        {
            if (RequireActor(UiOperation.ChannelEdit) is not { } actor)
            {
                return null;
            }

            var updates = selected.Select(c =>
            {
                var device = _byId[c.DeviceId].Settings;
                var name = request.NameTemplate is null
                    ? null
                    : DeviceBatchGenerator.ApplyChannelTemplate(request.NameTemplate, device.Name, DeviceWorkbook.KindText(c.Kind), c.Index);
                return new ChannelUpdate(c.DeviceId, c.Kind, c.Index, name, request.Contact);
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
