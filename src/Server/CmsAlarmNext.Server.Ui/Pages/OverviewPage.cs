using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Sites;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Tổng quan hệ thống (GD-05c, như web admin VMS Pro): hàng ô số toàn hệ thống, lưới thẻ từng site (bấm "Mở bảng điều khiển" ⇒ đặt site đang làm việc
/// rồi mở trang của site), cuối trang là phần máy chủ CMS (dịch vụ, tài nguyên, CSDL; thông tin máy thu gọn được).
/// Chỉ hiển thị: số liệu site đọc từ danh mục trong bộ nhớ, máy chủ từ ảnh chụp trạng thái MainForm đưa vào mỗi giây.
/// </summary>
internal sealed class OverviewPage : PageForm
{
    /// <summary>Trang mở khi bấm "Mở bảng điều khiển" của một site. Tạm là trang Thiết bị cho tới khi có Bảng điều khiển site (GD-05d).</summary>
    internal const string SiteHomePage = PageCatalog.Devices;

    private readonly PageContext _context;
    private readonly List<InfoCard> _cards = [];
    private readonly Button _machineToggle;
    private bool _machineExpanded;

    private readonly Label _title;
    private readonly Label _subtitle;
    private readonly Label _serverTitle;
    private readonly ToolTip _toolTip = new();
    private readonly List<StatTile> _tiles = [];
    private readonly StatTile _sitesTile;
    private readonly StatTile _devicesTile;
    private readonly StatTile _devicesLostTile;
    private readonly StatTile _camerasTile;
    private readonly StatTile _alarmsTile;
    private readonly StatTile _troublesTile;
    private readonly SiteCardPanel _siteCards = new() { Dock = DockStyle.Top, Padding = new Padding(6, 4, 6, 4) };

    private readonly Label _machineName;
    private readonly Label _machineOs;
    private readonly Label _machineCpu;
    private readonly Label _machineMemory;
    private readonly Label _machineIp;

    private readonly Label _cpu;
    private readonly MeterBar _cpuMeter;
    private readonly Label _memory;
    private readonly MeterBar _memoryMeter;
    private readonly Label _uptime;

    private readonly Dictionary<ServerRole, Label> _roleValues = [];

    private readonly Label _dbServer;
    private readonly Label _dbName;
    private readonly Label _desktopClients;
    private readonly Label _webClients;

    private ServerStatusSnapshot? _last;
    private SiteVersions? _siteVersions;
    private SystemOverview? _overview;

    public OverviewPage(PageContext context)
    {
        _context = context;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(8);
        // Giữ chiều cao nội dung khi thu nhỏ; trang cuộn thay vì ép chữ trong thẻ.
        AutoScroll = true;

        // ── Đầu trang
        _title = new Label
        {
            Name = "overviewTitle", AutoSize = true, Font = UiTheme.PageTitleFont, ForeColor = UiTheme.TextPrimary, Location = new Point(6, 4), UseMnemonic = false,
        };
        _subtitle = new Label { AutoSize = true, ForeColor = UiTheme.TextSecondary, Location = new Point(8, 34), UseMnemonic = false };
        var header = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = UiTheme.PageBackground };
        header.Controls.Add(_title);
        header.Controls.Add(_subtitle);

        // ── Hàng ô số
        var tiles = new TableLayoutPanel
        {
            Name = "overviewTiles", Dock = DockStyle.Top, Height = 98, ColumnCount = 6, RowCount = 1, BackColor = UiTheme.PageBackground,
            MinimumSize = new Size(740, 0),
        };
        _sitesTile = AddTile(tiles, "tileSites", "Tile_Sites");
        _devicesTile = AddTile(tiles, "tileDevices", "Tile_DevicesOnline");
        _devicesLostTile = AddTile(tiles, "tileDevicesLost", "Tile_DevicesLost");
        _camerasTile = AddTile(tiles, "tileCameras", "Tile_CamerasOnline");
        _alarmsTile = AddTile(tiles, "tileAlarms", "Tile_Alarms");
        _troublesTile = AddTile(tiles, "tileTroubles", "Tile_Troubles");
        foreach (var _ in _tiles)
        {
            tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 6));
        }

        // ── Máy chủ CMS
        _serverTitle = new Label
        {
            Name = "serverSectionTitle", Dock = DockStyle.Top, Height = 40, Font = UiTheme.TitleFont, ForeColor = UiTheme.Accent,
            TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(6, 0, 0, 4), UseMnemonic = false,
        };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 6,
            RowCount = 4,
            BackColor = UiTheme.PageBackground,
            MinimumSize = new Size(740, 0),
            Height = 218 + 164 + 42,
        };
        for (var i = 0; i < 6; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 6));
        }

        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 218F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 164F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));

        var machine = AddCard(grid, "Card_Machine", IconChar.Server, null, context, 0, 3, 6, columnPairs: 2);
        _machineName = machine.AddRow("Machine_Name");
        _machineOs = machine.AddRow("Machine_Os");
        _machineCpu = machine.AddRow("Machine_Cpu");
        _machineMemory = machine.AddRow("Machine_Memory");
        _machineIp = machine.AddRow("Machine_Ip");

        machine.Visible = false;
        _machineToggle = new Button
        {
            Name = "machineToggle",
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(6),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        UiTheme.StyleSecondary(_machineToggle);
        _machineToggle.Click += (_, _) =>
        {
            _machineExpanded = !_machineExpanded;
            grid.SuspendLayout();
            var detailsHeight = LogicalToDeviceUnits(164);
            grid.RowStyles[3].Height = _machineExpanded ? detailsHeight : 0;
            grid.Height += _machineExpanded ? detailsHeight : -detailsHeight;
            machine.Visible = _machineExpanded;
            UpdateMachineToggle();
            grid.ResumeLayout(true);
        };
        grid.Controls.Add(_machineToggle, 0, 2);
        grid.SetColumnSpan(_machineToggle, 6);

        // Mỗi dịch vụ một dòng, đủ chỗ cho tên tiếng Việt và trạng thái.
        var roles = AddCard(grid, "Card_Roles", IconChar.LayerGroup, PageCatalog.System, context, 0, 0, 3);
        foreach (var role in Enum.GetValues<ServerRole>())
        {
            _roleValues[role] = roles.AddRow(() => UiFormat.Role(role));
        }

        // DB-01: có cấu hình CSDL ⇒ bấm thẻ mở hộp Cấu hình CSDL (như bấm nhãn CSDL của VMS.Server); không thì sang trang Hệ thống như cũ
        var database = context.Services.DatabaseSetup is { } setup
            ? AddCard(grid, "Card_Database", IconChar.Database, null, context, 3, 0, 3, activate: () => OpenDatabaseConfig(context, setup))
            : AddCard(grid, "Card_Database", IconChar.Database, PageCatalog.System, context, 3, 0, 3);
        _dbServer = database.AddRow("Database_Server");
        _dbName = database.AddRow("Database_Name");
        _desktopClients = database.AddRow("Clients_Desktop");
        _webClients = database.AddRow("Clients_Web");

        var resources = AddCard(grid, "Card_Resources", IconChar.ChartLine, null, context, 0, 1, 6);
        _cpu = resources.AddRow("Resource_Cpu");
        _cpuMeter = resources.AddMeter();
        _memory = resources.AddRow("Resource_Memory");
        _memoryMeter = resources.AddMeter();
        _uptime = resources.AddRow("Resource_Uptime");

        // Dock Top: thêm sau nằm trên
        Controls.Add(grid);
        Controls.Add(_serverTitle);
        Controls.Add(_siteCards);
        Controls.Add(tiles);
        Controls.Add(header);
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Số liệu site đang hiện (test).</summary>
    internal SystemOverview? Overview => _overview;

    internal IReadOnlyList<SiteCard> SiteCards => _siteCards.Cards.ToArray();

    public override void OnStatusSnapshot(ServerStatusSnapshot snapshot)
    {
        _last = snapshot;

        var m = snapshot.Machine;
        _machineName.Text = m.MachineName;
        _machineOs.Text = m.OperatingSystem;
        _machineCpu.Text = m.Processor;
        _machineMemory.Text = UiFormat.Bytes(m.MemoryBytes);
        _machineIp.Text = m.IpAddress;

        var r = snapshot.Resources;
        _cpu.Text = UiFormat.Percent(r.CpuPercent);
        _cpuMeter.SetPercent(r.CpuPercent);
        _memory.Text = UiFormat.Percent(r.MemoryPercent);
        _memoryMeter.SetPercent(r.MemoryPercent);
        _uptime.Text = UiFormat.Duration(r.Uptime);

        foreach (var status in snapshot.Roles)
        {
            if (_roleValues.TryGetValue(status.Role, out var value))
            {
                value.Text = "● " + UiFormat.Health(status.State);
                value.ForeColor = UiTheme.ForHealth(status.State);
            }
        }

        ShowDatabase(snapshot.Database);
        _desktopClients.Text = UiFormat.Number(snapshot.Clients.DesktopClients);
        _webClients.Text = UiFormat.Number(snapshot.Clients.WebClients);

        SetCount(_troublesTile.Value, snapshot.Troubles.Unacknowledged, UiTheme.StatusTrouble);
        RefreshSites();
    }

    /// <summary>Đọc lại danh mục và tính số liệu site khi số phiên bản dữ liệu đổi (gọi mỗi giây khi trang đang mở).</summary>
    internal void RefreshSites(bool force = false)
    {
        var services = _context.Services;
        var versions = ReadVersions(services);
        if (!force && versions == _siteVersions)
        {
            return;
        }

        _siteVersions = versions;
        var input = new SiteOverviewInput(
            TryRead(services.Devices.GetSites),
            TryRead(services.Devices.GetDevices),
            services.Cameras.IsLoaded ? services.Cameras.GetCameras() : null,
            services.Cameras.IsLoaded ? services.Cameras.GetStatuses() : null,
            services.Maps.Versions.MapsLoaded ? [.. services.Maps.State.Maps.Values] : null,
            services.Rules.Versions.RulesLoaded ? [.. services.Rules.State.Rules.Values] : null,
            services.Maps.Alarms.GetActive(),
            services.Arms.IsLoaded ? services.Arms.States : null);
        // Site Local: tên đã đặt (GD-05g); chưa có mô tả ⇒ "Máy chủ này"
        var localText = SitePicker.LocalTextOf(services.Devices);
        var local = SitePicker.Local;
        Show(SiteOverviewBuilder.Build(input, localText, local.Description.Length > 0 ? local.Description : UiText.Get("Site_LocalDescription")));
    }

    protected override void ApplyLocalization()
    {
        _title.Text = UiText.Get("Page_Overview");
        _subtitle.Text = UiText.Get("Overview_Subtitle");
        _serverTitle.Text = UiText.Get("Overview_ServerSection");
        _toolTip.SetToolTip(_alarmsTile.Value, UiText.Get("Overview_AlarmNote"));
        UpdateMachineToggle();
        foreach (var tile in _tiles)
        {
            tile.Localize();
        }

        foreach (var card in _cards)
        {
            card.ApplyLocalization();
        }

        foreach (var card in _siteCards.Cards)
        {
            card.Localize();
        }

        if (_last is not null)
        {
            // Chữ trong giá trị (trạng thái, thời gian chạy…) cũng theo ngôn ngữ
            OnStatusSnapshot(_last);
        }

        // Tên, mô tả thẻ Local theo ngôn ngữ
        RefreshSites(force: true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Show(SystemOverview overview)
    {
        _overview = overview;
        _sitesTile.Value.Text = overview.SitesLoaded ? UiFormat.Number(overview.SiteCount) : "—";
        _devicesTile.Value.Text = Ratio(overview.Devices);
        _devicesLostTile.Value.Text = overview.Devices is { } d ? UiFormat.Number(d.Disconnected) : "—";
        _devicesLostTile.Value.ForeColor = overview.Devices?.Disconnected > 0 ? UiTheme.StatusAlarm : UiTheme.TextPrimary;
        _camerasTile.Value.Text = Ratio(overview.Cameras);
        SetCount(_alarmsTile.Value, overview.Alarms, UiTheme.StatusAlarm);

        var cards = _siteCards.Cards.ToList();
        if (cards.Select(c => c.Summary.Selection).SequenceEqual(overview.Sites.Select(s => s.Selection)))
        {
            // Cùng danh sách site: chỉ cập nhật số, không dựng lại (tránh nháy)
            for (var i = 0; i < cards.Count; i++)
            {
                cards[i].Show(overview.Sites[i]);
            }
        }
        else
        {
            _siteCards.SuspendLayout();
            foreach (var card in cards)
            {
                _siteCards.Controls.Remove(card);
                card.Dispose();
            }

            foreach (var summary in overview.Sites)
            {
                var card = new SiteCard(summary) { Name = "siteCard" };
                card.OpenRequested += (_, _) => OpenSite(card.Summary.Selection);
                _siteCards.Controls.Add(card);
            }

            _siteCards.ResumeLayout(true);
        }

        _siteCards.ShowEmpty(
            !overview.SitesLoaded ? UiText.Get("Overview_Loading")
            : null);
    }

    private void OpenSite(SiteSelection selection)
    {
        _context.Scope.Select(selection);
        _context.Navigate(SiteHomePage);
    }

    private static SiteVersions ReadVersions(UiServices services)
    {
        long devices, live;
        try
        {
            devices = services.Devices.ConfigurationVersion;
            live = services.Devices.LiveVersion;
        }
        catch (InvalidOperationException)
        {
            devices = live = -1;
        }

        return new SiteVersions(
            devices, live, services.Cameras.IsLoaded, services.Cameras.ConfigurationVersion, services.Cameras.LiveVersion,
            services.Maps.Versions, services.Rules.Versions.Rules, services.Rules.Versions.RulesLoaded, services.Maps.Alarms.Version,
            services.Arms.IsLoaded, services.Arms.Version);
    }

    /// <summary>Danh mục thiết bị chưa nạp ném <see cref="InvalidOperationException"/> ⇒ null (chưa rõ), không phải danh sách rỗng.</summary>
    private static IReadOnlyList<T>? TryRead<T>(Func<IReadOnlyList<T>> read)
    {
        try
        {
            return read();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string Ratio(ConnectionCounts? counts) =>
        counts is null ? "—" : UiText.Format("SiteCard_Ratio", UiFormat.Number(counts.Connected), UiFormat.Number(counts.Active));

    private StatTile AddTile(TableLayoutPanel tiles, string name, string captionKey)
    {
        var tile = new StatTile(name, captionKey);
        tiles.Controls.Add(tile, _tiles.Count, 0);
        _tiles.Add(tile);
        return tile;
    }

    private void UpdateMachineToggle() =>
        _machineToggle.Text = (_machineExpanded ? "▾ " : "▸ ") + UiText.Get("Card_Machine");

    private void ShowDatabase(DatabaseStatus database)
    {
        var stateKey = database.Source switch
        {
            DatabaseConfigSource.NotConfigured => "Database_NotConfigured",
            DatabaseConfigSource.InvalidConfigFile => "Database_ConfigInvalid",
            DatabaseConfigSource.Disabled => "Database_Disabled",
            _ => null,
        };
        _dbServer.ForeColor = UiTheme.ForHealth(database.State);
        if (stateKey is null)
        {
            _dbServer.Text = "● " + database.Endpoint;
            _dbName.Text = database.Name;
            return;
        }

        _dbServer.Text = "● " + UiText.Get(stateKey);
        _dbName.Text = database.Source == DatabaseConfigSource.Disabled ? "—" : UiText.Get("Database_ClickToConfigure");
    }

    /// <summary>
    /// CSDL đang Tốt ⇒ đăng nhập được ⇒ cần quyền <c>system.manage</c>. Chưa cấu hình / lỗi / còn migration ⇒ không đăng nhập được (hoặc chưa có
    /// tài khoản) ⇒ mở không cần đăng nhập, như VMS.Server — nếu không thì không ai sửa được cấu hình.
    /// </summary>
    private void OpenDatabaseConfig(PageContext context, IDatabaseSetup setup)
    {
        var owner = FindForm();
        if (_last?.Database.State == HealthState.Ok && !context.Gate.Require(owner, UiOperation.DatabaseConfig))
        {
            return;
        }

        DatabaseConfigDialog.ShowAndApply(owner, setup);
    }

    private static void SetCount(Label label, int value, Color whenPositive)
    {
        label.Text = UiFormat.Number(value);
        label.ForeColor = value > 0 ? whenPositive : UiTheme.TextPrimary;
    }

    private InfoCard AddCard(
        TableLayoutPanel grid, string titleKey, IconChar icon, string? targetPage, PageContext context,
        int column, int row, int span, int columnPairs = 1, Action? activate = null)
    {
        var card = new InfoCard(titleKey, icon, clickable: targetPage is not null || activate is not null, columnPairs);
        if (activate is not null)
        {
            card.Activated += (_, _) => activate();
        }
        else if (targetPage is not null)
        {
            card.Activated += (_, _) => context.Navigate(targetPage);
        }

        _cards.Add(card);
        grid.Controls.Add(card, column, row);
        grid.SetColumnSpan(card, span);
        return card;
    }

    /// <summary>Số phiên bản các danh mục trang dựa vào; khác nhau = tính lại.</summary>
    private sealed record SiteVersions(
        long Devices, long DeviceLive, bool CamerasLoaded, long Cameras, long CameraLive, MapVersions Maps, long Rules, bool RulesLoaded, long Alarms,
        bool ArmsLoaded, long Arms);
}
