using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Tổng quan: 8 thẻ (kế hoạch mục 4.1) — Máy chủ, Tài nguyên, Vai trò, Thiết bị, Báo động, CSDL / máy trạm, Sự cố,
/// Vùng đang bỏ qua. Chỉ hiển thị ảnh chụp trạng thái MainForm đưa vào mỗi giây.
/// </summary>
internal sealed class OverviewPage : PageForm
{
    private readonly List<InfoCard> _cards = [];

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
    private readonly Label _alarmAreas;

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
        // Cửa sổ nhỏ hơn mức đủ cho 8 thẻ thì cuộn, không cắt dòng trong thẻ
        AutoScroll = true;

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = UiTheme.PageBackground,
            MinimumSize = new Size(760, 640),
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        for (var i = 0; i < 4; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
        }

        var machine = AddCard(grid, "Card_Machine", IconChar.Server, null, context);
        _machineName = machine.AddRow("Machine_Name");
        _machineOs = machine.AddRow("Machine_Os");
        _machineCpu = machine.AddRow("Machine_Cpu");
        _machineMemory = machine.AddRow("Machine_Memory");
        _machineIp = machine.AddRow("Machine_Ip");

        var resources = AddCard(grid, "Card_Resources", IconChar.ChartLine, null, context);
        _cpu = resources.AddRow("Resource_Cpu");
        _cpuMeter = resources.AddMeter();
        _memory = resources.AddRow("Resource_Memory");
        _memoryMeter = resources.AddMeter();
        _uptime = resources.AddRow("Resource_Uptime");

        // 6 vai trò xếp 2 cột cho vừa thẻ
        var roles = AddCard(grid, "Card_Roles", IconChar.LayerGroup, PageCatalog.System, context, columnPairs: 2);
        foreach (var role in Enum.GetValues<ServerRole>())
        {
            _roleValues[role] = roles.AddRow(() => UiFormat.Role(role));
        }

        var devices = AddCard(grid, "Card_Devices", IconChar.Microchip, PageCatalog.Devices, context);
        _devTotal = devices.AddRow("Devices_Total");
        _devConnected = devices.AddRow("Devices_Connected");
        _devDisconnected = devices.AddRow("Devices_Disconnected");
        _devDisabled = devices.AddRow("Devices_Disabled");

        var alarms = AddCard(grid, "Card_Alarms", IconChar.Bell, PageCatalog.Map, context);
        _alarmOpen = alarms.AddRow("Alarms_Open");
        _alarmUnack = alarms.AddRow("Alarms_Unacknowledged");
        _alarmAreas = alarms.AddRow("Alarms_AreasArmed");

        var database = AddCard(grid, "Card_Database", IconChar.Database, PageCatalog.System, context);
        _dbServer = database.AddRow("Database_Server");
        _dbName = database.AddRow("Database_Name");
        _desktopClients = database.AddRow("Clients_Desktop");
        _webClients = database.AddRow("Clients_Web");

        var troubles = AddCard(grid, "Card_Troubles", IconChar.TriangleExclamation, PageCatalog.Map, context);
        _troubleOpen = troubles.AddRow("Troubles_Open");
        _troubleUnack = troubles.AddRow("Troubles_Unacknowledged");

        var bypassed = AddCard(grid, "Card_Bypassed", IconChar.EyeSlash, PageCatalog.Map, context);
        _bypassZones = bypassed.AddRow("Bypassed_Zones");
        _bypassExpiring = bypassed.AddRow("Bypassed_ExpiringSoon");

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
        SetCount(_alarmOpen, a.Open, UiTheme.StatusAlarm);
        SetCount(_alarmUnack, a.Unacknowledged, UiTheme.StatusAlarm);
        _alarmAreas.Text = $"{UiFormat.Number(a.AreasArmed)} / {UiFormat.Number(a.AreasTotal)}";

        _dbServer.Text = "● " + snapshot.Database.Endpoint;
        _dbServer.ForeColor = UiTheme.ForHealth(snapshot.Database.State);
        _dbName.Text = snapshot.Database.Name;
        _desktopClients.Text = UiFormat.Number(snapshot.Clients.DesktopClients);
        _webClients.Text = UiFormat.Number(snapshot.Clients.WebClients);

        SetCount(_troubleOpen, snapshot.Troubles.Open, UiTheme.StatusTrouble);
        SetCount(_troubleUnack, snapshot.Troubles.Unacknowledged, UiTheme.StatusTrouble);

        SetCount(_bypassZones, snapshot.Bypassed.Zones, UiTheme.StatusOff);
        SetCount(_bypassExpiring, snapshot.Bypassed.ExpiringSoon, UiTheme.StatusTrouble);
    }

    protected override void ApplyLocalization()
    {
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

    private static void SetCount(Label label, int value, Color whenPositive)
    {
        label.Text = UiFormat.Number(value);
        label.ForeColor = value > 0 ? whenPositive : UiTheme.TextPrimary;
    }

    private InfoCard AddCard(TableLayoutPanel grid, string titleKey, IconChar icon, string? targetPage, PageContext context, int columnPairs = 1)
    {
        var card = new InfoCard(titleKey, icon, clickable: targetPage is not null, columnPairs);
        if (targetPage is not null)
        {
            card.Activated += (_, _) => context.Navigate(targetPage);
        }

        _cards.Add(card);
        grid.Controls.Add(card);
        return card;
    }
}
