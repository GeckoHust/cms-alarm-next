using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Tổng quan: ưu tiên cảnh báo, tiếp đến dịch vụ / thiết bị và tài nguyên; thông tin máy chủ thu gọn được.
/// Chỉ hiển thị ảnh chụp trạng thái MainForm đưa vào mỗi giây, không suy diễn trạng thái thiết bị.
/// </summary>
internal sealed class OverviewPage : PageForm
{
    private readonly List<InfoCard> _cards = [];
    private readonly Button _machineToggle;
    private readonly Label _areaTitle;
    private readonly Label _areaSummary;
    private readonly Button _manageAreas;
    private bool _machineExpanded;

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

    private readonly Label _devTotal;
    private readonly Label _devConnected;
    private readonly Label _devDisconnected;
    private readonly Label _devDisabled;

    private readonly Label _alarmOpen;
    private readonly Label _alarmUnack;

    private readonly Label _dbServer;
    private readonly Label _dbName;
    private readonly Label _desktopClients;
    private readonly Label _webClients;

    private readonly Label _troubleOpen;
    private readonly Label _troubleUnack;

    private readonly Label _bypassZones;
    private readonly Label _bypassExpiring;

    private ServerStatusSnapshot? _last;

    public OverviewPage(PageContext context)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(8);
        // Giữ chiều cao nội dung khi thu nhỏ; trang cuộn thay vì ép chữ trong thẻ.
        AutoScroll = true;

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 6,
            RowCount = 6,
            BackColor = UiTheme.PageBackground,
            MinimumSize = new Size(740, 0),
            Height = 670,
        };
        for (var i = 0; i < 6; i++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 6));
        }
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 174F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 218F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 164F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));

        var alarms = AddCard(grid, "Card_Alarms", IconChar.Bell, PageCatalog.Map, context, 0, 0, 2);
        _alarmOpen = alarms.AddMetric("Alarms_Open");
        _alarmUnack = alarms.AddRow("Alarms_Unacknowledged");

        var troubles = AddCard(grid, "Card_Troubles", IconChar.TriangleExclamation, PageCatalog.Map, context, 2, 0, 2);
        _troubleOpen = troubles.AddMetric("Troubles_Open");
        _troubleUnack = troubles.AddRow("Troubles_Unacknowledged");

        var bypassed = AddCard(grid, "Card_Bypassed", IconChar.EyeSlash, PageCatalog.Map, context, 4, 0, 2);
        _bypassZones = bypassed.AddMetric("Bypassed_Zones");
        _bypassExpiring = bypassed.AddRow("Bypassed_ExpiringSoon");

        var areaStrip = new TableLayoutPanel
        {
            Name = "areaStatusStrip",
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(6),
            Padding = new Padding(14, 4, 14, 4),
            BackColor = UiTheme.PageBackground,
        };
        areaStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        areaStrip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        areaStrip.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        areaStrip.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        _areaTitle = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Font = UiTheme.TitleFont, ForeColor = UiTheme.Accent };
        _areaSummary = new Label { Name = "areaSummary", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = UiTheme.TextPrimary };
        _manageAreas = new Button
        {
            Name = "manageAreasButton",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            Padding = new Padding(10, 4, 10, 4),
        };
        UiTheme.StyleSecondary(_manageAreas);
        // Chỉ điều hướng tới trang hiện có; chưa phát lệnh ARM/DISARM khi chưa có bước chọn khu vực.
        _manageAreas.Click += (_, _) => context.Navigate(PageCatalog.Map);
        areaStrip.Controls.Add(_areaTitle, 0, 0);
        areaStrip.Controls.Add(_areaSummary, 0, 1);
        areaStrip.Controls.Add(_manageAreas, 1, 0);
        areaStrip.SetRowSpan(_manageAreas, 2);
        grid.Controls.Add(areaStrip, 0, 1);
        grid.SetColumnSpan(areaStrip, 6);

        var machine = AddCard(grid, "Card_Machine", IconChar.Server, null, context, 0, 5, 6, columnPairs: 2);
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
            grid.RowStyles[5].Height = _machineExpanded ? detailsHeight : 0;
            grid.Height += _machineExpanded ? detailsHeight : -detailsHeight;
            machine.Visible = _machineExpanded;
            UpdateMachineToggle();
            grid.ResumeLayout(true);
        };
        grid.Controls.Add(_machineToggle, 0, 4);
        grid.SetColumnSpan(_machineToggle, 6);

        var resources = AddCard(grid, "Card_Resources", IconChar.ChartLine, null, context, 0, 3, 3);
        _cpu = resources.AddRow("Resource_Cpu");
        _cpuMeter = resources.AddMeter();
        _memory = resources.AddRow("Resource_Memory");
        _memoryMeter = resources.AddMeter();
        _uptime = resources.AddRow("Resource_Uptime");

        // Mỗi dịch vụ một dòng, đủ chỗ cho tên tiếng Việt và trạng thái.
        var roles = AddCard(grid, "Card_Roles", IconChar.LayerGroup, PageCatalog.System, context, 0, 2, 3);
        foreach (var role in Enum.GetValues<ServerRole>())
        {
            _roleValues[role] = roles.AddRow(() => UiFormat.Role(role));
        }

        var devices = AddCard(grid, "Card_Devices", IconChar.Microchip, PageCatalog.Devices, context, 3, 2, 3);
        _devTotal = devices.AddRow("Devices_Total");
        _devConnected = devices.AddRow("Devices_Connected");
        _devDisconnected = devices.AddRow("Devices_Disconnected");
        _devDisabled = devices.AddRow("Devices_Disabled");

        // DB-01: có cấu hình CSDL ⇒ bấm thẻ mở hộp Cấu hình CSDL (như bấm nhãn CSDL của VMS.Server); không thì sang trang Hệ thống như cũ
        var database = context.Services.DatabaseSetup is { } setup
            ? AddCard(grid, "Card_Database", IconChar.Database, null, context, 3, 3, 3, activate: () => OpenDatabaseConfig(context, setup))
            : AddCard(grid, "Card_Database", IconChar.Database, PageCatalog.System, context, 3, 3, 3);
        _dbServer = database.AddRow("Database_Server");
        _dbName = database.AddRow("Database_Name");
        _desktopClients = database.AddRow("Clients_Desktop");
        _webClients = database.AddRow("Clients_Web");

        Controls.Add(grid);
        ResumeLayout(false);
        PerformLayout();
    }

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

        var d = snapshot.Devices;
        _devTotal.Text = UiFormat.Number(d.Total);
        _devConnected.Text = UiFormat.Number(d.Connected);
        _devConnected.ForeColor = UiTheme.StatusOk;
        SetCount(_devDisconnected, d.Disconnected, UiTheme.StatusAlarm);
        _devDisabled.Text = UiFormat.Number(d.Disabled);

        var a = snapshot.Alarms;
        _areaSummary.Text = UiText.Format("Overview_AreaSummary", a.AreasArmed, a.AreasTotal);
        SetCount(_alarmOpen, a.Open, UiTheme.StatusAlarm);
        SetCount(_alarmUnack, a.Unacknowledged, UiTheme.StatusAlarm);

        ShowDatabase(snapshot.Database);
        _desktopClients.Text = UiFormat.Number(snapshot.Clients.DesktopClients);
        _webClients.Text = UiFormat.Number(snapshot.Clients.WebClients);

        SetCount(_troubleOpen, snapshot.Troubles.Open, UiTheme.StatusTrouble);
        SetCount(_troubleUnack, snapshot.Troubles.Unacknowledged, UiTheme.StatusTrouble);

        SetCount(_bypassZones, snapshot.Bypassed.Zones, UiTheme.TextPrimary);
        SetCount(_bypassExpiring, snapshot.Bypassed.ExpiringSoon, UiTheme.StatusTrouble);
    }

    protected override void ApplyLocalization()
    {
        UpdateMachineToggle();
        _areaTitle.Text = UiText.Get("Overview_AreaStatus");
        _manageAreas.Text = UiText.Get("Overview_ManageAreas") + " →";
        foreach (var card in _cards)
        {
            card.ApplyLocalization();
        }

        if (_last is not null)
        {
            // Chữ trong giá trị (trạng thái, thời gian chạy…) cũng theo ngôn ngữ
            OnStatusSnapshot(_last);
        }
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
}
