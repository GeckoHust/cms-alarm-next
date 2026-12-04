using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Sites;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Bảng điều khiển của site đang làm việc (GD-05d, như "Bảng điều khiển" theo server của web admin VMS Pro): tên / mô tả, ARM + nút ARM / DISARM / Sửa site,
/// ô số, thiết bị mất kết nối / chưa rõ, đầu vào đang báo, lối tắt sang các trang của site. "Tất cả site" (có nhiều site) ⇒ hướng dẫn chọn site + thẻ site.
/// Server chỉ có Local ⇒ luôn là Local.
/// </summary>
internal sealed class SiteDashboardPage : PageForm
{
    private readonly PageContext _context;
    private readonly SiteActions _actions;
    private readonly Label _title;
    private readonly Label _subtitle;
    private readonly Label _arm;
    private readonly Button _armButton = UiGrid.Primary();
    private readonly Button _disarmButton = UiGrid.Button();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Panel _sitePanel;
    private readonly Panel _pickPanel;
    private readonly Label _pickHint;
    private readonly SiteCardPanel _pickCards = new() { Dock = DockStyle.Top, Padding = new Padding(6, 4, 6, 4) };
    private readonly List<StatTile> _tiles = [];
    private readonly StatTile _devicesTile;
    private readonly StatTile _lostTile;
    private readonly StatTile _camerasTile;
    private readonly StatTile _alarmsTile;
    private readonly StatTile _mapsTile;
    private readonly StatTile _rulesTile;
    private readonly Label _problemTitle;
    private readonly Label _alarmTitle;
    private readonly DataGridView _problemGrid = UiGrid.Create(multiSelect: false);
    private readonly DataGridView _alarmGrid = UiGrid.Create(multiSelect: false);
    private readonly List<(string Key, Button Button, string Page)> _shortcuts = [];
    private List<DeviceRecord> _problems = [];
    private List<(string Input, string Name, int Priority, DateTimeOffset At)> _alarms = [];
    private SiteData.Versions? _versions;
    private SiteSelection? _shown;
    private SiteSummary? _summary;

    public SiteDashboardPage(PageContext context)
    {
        _context = context;
        _actions = new SiteActions(context);
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(8);
        AutoScroll = true;

        // ── Đầu trang: tên, mô tả, ARM, nút
        _title = new Label { Name = "dashboardTitle", AutoSize = true, Font = UiTheme.PageTitleFont, ForeColor = UiTheme.TextPrimary, UseMnemonic = false, Margin = new Padding(0, 0, 10, 0) };
        _arm = new Label
        {
            Name = "dashboardArm", AutoSize = true, BackColor = UiTheme.ChipBackground, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(0, 6, 12, 0), UseMnemonic = false,
        };
        _subtitle = new Label { AutoSize = true, ForeColor = UiTheme.TextSecondary, UseMnemonic = false, Margin = new Padding(2, 2, 0, 0) };
        UiTheme.StyleSecondary(_disarmButton);
        UiTheme.StyleSecondary(_editButton);
        UiIcons.Set(_armButton, IconChar.ShieldHalved);
        UiIcons.Set(_disarmButton, IconChar.ShieldVirus);
        UiIcons.Set(_editButton, IconChar.PenToSquare);
        _armButton.Name = "armButton";
        _disarmButton.Name = "disarmButton";
        _editButton.Name = "editSiteButton";
        _armButton.Click += async (_, _) => await SetArmAsync(ArmState.Armed);
        _disarmButton.Click += async (_, _) => await SetArmAsync(ArmState.Disarmed);
        _editButton.Click += (_, _) =>
        {
            if (_shown is { } site && _actions.Edit(FindForm(), site))
            {
                Refresh(force: true);
            }
        };
        var titleRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Padding = new Padding(6, 2, 0, 0) };
        titleRow.Controls.AddRange([_title, _arm, _armButton, _disarmButton, _editButton]);
        var subtitleRow = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = UiTheme.PageBackground, Padding = new Padding(6, 0, 0, 0) };
        subtitleRow.Controls.Add(_subtitle);

        // ── Ô số
        var tiles = new TableLayoutPanel { Name = "dashboardTiles", Dock = DockStyle.Top, Height = 98, ColumnCount = 6, RowCount = 1, BackColor = UiTheme.PageBackground, MinimumSize = new Size(740, 0) };
        _devicesTile = AddTile(tiles, "tileDevices", "Tile_DevicesOnline");
        _lostTile = AddTile(tiles, "tileDevicesLost", "Tile_DevicesLost");
        _camerasTile = AddTile(tiles, "tileCameras", "Tile_CamerasOnline");
        _alarmsTile = AddTile(tiles, "tileAlarms", "Tile_Alarms");
        _mapsTile = AddTile(tiles, "tileMaps", "Dash_Maps");
        _rulesTile = AddTile(tiles, "tileRules", "Dash_Rules");
        for (var i = 0; i < 6; i++)
        {
            tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 6));
        }

        // ── Hai danh sách
        _problemTitle = SectionTitle();
        _alarmTitle = SectionTitle();
        _problemGrid.Name = "problemGrid";
        _alarmGrid.Name = "alarmGrid";
        _problemGrid.Columns.AddRange(UiGrid.Column("name", 40), UiGrid.Column("address", 30), UiGrid.Column("state", 30));
        _alarmGrid.Columns.AddRange(UiGrid.Column("input", 45), UiGrid.Column("priority", 20), UiGrid.Column("at", 35));
        _problemGrid.CellValueNeeded += (_, e) => e.Value = ProblemCell(e.RowIndex, e.ColumnIndex);
        _alarmGrid.CellValueNeeded += (_, e) => e.Value = AlarmCell(e.RowIndex, e.ColumnIndex);
        var lists = new TableLayoutPanel { Dock = DockStyle.Top, Height = 300, ColumnCount = 2, RowCount = 2, BackColor = UiTheme.PageBackground, MinimumSize = new Size(740, 0) };
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        lists.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
        lists.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        lists.Controls.Add(_problemTitle, 0, 0);
        lists.Controls.Add(_alarmTitle, 1, 0);
        lists.Controls.Add(Framed(_problemGrid), 0, 1);
        lists.Controls.Add(Framed(_alarmGrid), 1, 1);

        // ── Lối tắt
        var shortcuts = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Padding = new Padding(6, 10, 0, 6) };
        foreach (var (key, icon, page) in new[]
        {
            ("Page_Map", IconChar.Map, PageCatalog.Map), ("Page_Devices", IconChar.Microchip, PageCatalog.Devices),
            ("Page_Cameras", IconChar.Video, PageCatalog.Cameras), ("Page_Rules", IconChar.Bell, PageCatalog.Rules),
        })
        {
            var button = UiGrid.Button();
            UiTheme.StyleSecondary(button);
            UiIcons.Set(button, icon);
            button.Name = "goto_" + page;
            button.Click += (_, _) => context.Navigate(page);
            button.Margin = new Padding(0, 0, 8, 0);
            shortcuts.Controls.Add(button);
            _shortcuts.Add((key, button, page));
        }

        _sitePanel = new Panel { Name = "sitePanel", Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground };
        _sitePanel.Controls.Add(shortcuts);
        _sitePanel.Controls.Add(lists);
        _sitePanel.Controls.Add(tiles);
        _sitePanel.Controls.Add(subtitleRow);
        _sitePanel.Controls.Add(titleRow);

        // ── Chưa chọn site (có nhiều site): hướng dẫn + thẻ site
        _pickHint = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = UiTheme.TextSecondary, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0), UseMnemonic = false };
        _pickPanel = new Panel { Name = "pickPanel", Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, Visible = false };
        _pickPanel.Controls.Add(_pickCards);
        _pickPanel.Controls.Add(_pickHint);

        Controls.Add(_pickPanel);
        Controls.Add(_sitePanel);
        context.Scope.Changed += Scope_Changed;
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Site đang hiện; null = đang hướng dẫn chọn site (test).</summary>
    internal SiteSelection? ShownSite => _shown;

    internal SiteSummary? Summary => _summary;

    internal IReadOnlyList<DeviceRecord> ProblemDevices => _problems;

    internal int AlarmCount => _alarms.Count;

    internal SiteActions Actions => _actions;

    public override void OnStatusSnapshot(ServerStatusSnapshot snapshot) => Refresh();

    /// <summary>Tính lại khi dữ liệu hoặc site đang làm việc đổi.</summary>
    internal void Refresh(bool force = false)
    {
        var versions = SiteData.ReadVersions(_context.Services);
        var target = Target();
        if (!force && versions == _versions && target == _shown)
        {
            return;
        }

        _versions = versions;
        var overview = SiteData.Read(_context.Services);
        if (target is not { } site)
        {
            ShowPicker(overview);
            return;
        }

        ShowSite(site, overview);
    }

    protected override void ApplyLocalization()
    {
        _armButton.Text = UiText.Get("Dash_Arm");
        _disarmButton.Text = UiText.Get("Dash_Disarm");
        _editButton.Text = UiText.Get("Dash_EditSite");
        _problemTitle.Text = UiText.Get("Dash_ProblemDevices");
        _alarmTitle.Text = UiText.Get("Dash_ActiveAlarms");
        _problemGrid.Columns["name"]!.HeaderText = UiText.Get("Dash_ColDevice");
        _problemGrid.Columns["address"]!.HeaderText = UiText.Get("Dash_ColAddress");
        _problemGrid.Columns["state"]!.HeaderText = UiText.Get("Dash_ColState");
        _alarmGrid.Columns["input"]!.HeaderText = UiText.Get("Dash_ColInput");
        _alarmGrid.Columns["priority"]!.HeaderText = UiText.Get("Dash_ColPriority");
        _alarmGrid.Columns["at"]!.HeaderText = UiText.Get("Dash_ColTime");
        _pickHint.Text = UiText.Get("Dash_PickSite");
        foreach (var tile in _tiles)
        {
            tile.Localize();
        }

        foreach (var (key, button, _) in _shortcuts)
        {
            button.Text = UiText.Get(key) + " →";
        }

        foreach (var card in _pickCards.Cards)
        {
            card.Localize();
        }

        Refresh(force: true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _context.Scope.Changed -= Scope_Changed;
        }

        base.Dispose(disposing);
    }

    /// <summary>Site sẽ hiện: site đang làm việc; "Tất cả" mà server chỉ có Local ⇒ Local; "Tất cả" có nhiều site / chưa nạp ⇒ null (hướng dẫn chọn).</summary>
    private SiteSelection? Target()
    {
        var current = _context.Scope.Current;
        if (current.Kind != SiteScopeKind.All)
        {
            return current;
        }

        return SiteData.TryRead(_context.Services.Devices.GetSites) is { Count: 0 } ? SiteSelection.Local : null;
    }

    private void Scope_Changed(object? sender, EventArgs e) => Refresh(force: true);

    private void ShowPicker(SystemOverview overview)
    {
        _shown = null;
        _summary = null;
        _sitePanel.Visible = false;
        _pickPanel.Visible = true;
        foreach (var card in _pickCards.Cards.ToList())
        {
            _pickCards.Controls.Remove(card);
            card.Dispose();
        }

        foreach (var summary in overview.Sites)
        {
            var card = new SiteCard(summary) { Name = "siteCard" };
            card.OpenRequested += (_, _) => _context.Scope.Select(card.Summary.Selection);
            _pickCards.Controls.Add(card);
        }

        _pickCards.ShowEmpty(overview.SitesLoaded ? null : UiText.Get("Overview_Loading"));
    }

    private void ShowSite(SiteSelection site, SystemOverview overview)
    {
        _shown = site;
        _pickPanel.Visible = false;
        _sitePanel.Visible = true;
        _summary = overview.Sites.FirstOrDefault(s => s.Selection == site);
        if (_summary is not { } summary)
        {
            // Site không còn / chưa nạp
            _title.Text = UiText.Get("Site_Missing");
            _subtitle.Text = string.Empty;
            _arm.Text = string.Empty;
            SetButtons(false);
            _problems = [];
            _alarms = [];
            RefreshGrids();
            return;
        }

        _title.Text = summary.Name;
        _subtitle.Text = summary.Description;
        (_arm.Text, _arm.ForeColor) = summary.Arm switch
        {
            ArmState.Armed => (UiText.Get("SiteCard_Armed"), UiTheme.StatusOk),
            ArmState.Disarmed => (UiText.Get("SiteCard_Disarmed"), UiTheme.TextSecondary),
            _ => (UiText.Get("SiteCard_ArmUnknown"), UiTheme.StatusTrouble),
        };
        SetButtons(true);
        _armButton.Enabled = _context.Services.Arms.IsLoaded && summary.Arm != ArmState.Armed;
        _disarmButton.Enabled = _context.Services.Arms.IsLoaded && summary.Arm != ArmState.Disarmed;

        _devicesTile.Value.Text = Ratio(summary.Devices);
        SetCount(_lostTile.Value, summary.Devices?.Disconnected, UiTheme.StatusAlarm);
        _camerasTile.Value.Text = Ratio(summary.Cameras);
        SetCount(_alarmsTile.Value, summary.Alarms, UiTheme.StatusAlarm);
        SetCount(_mapsTile.Value, summary.Maps, UiTheme.TextPrimary);
        SetCount(_rulesTile.Value, summary.Rules, UiTheme.TextPrimary);

        var devices = SiteData.TryRead(_context.Services.Devices.GetDevices) ?? [];
        var inSite = devices.Where(d => !d.Deleted && site.Includes(d.Settings.SiteId)).ToDictionary(d => d.Id);
        _problems = [.. inSite.Values
            .Where(d => d.State is DeviceConnectionState.Disconnected or DeviceConnectionState.Unknown)
            .OrderBy(d => d.State == DeviceConnectionState.Disconnected ? 0 : 1).ThenBy(d => d.Settings.Name, StringComparer.CurrentCultureIgnoreCase)];
        var channels = (SiteData.TryRead(_context.Services.Devices.GetChannels) ?? [])
            .Where(c => c.Kind == ChannelKind.DigitalInput && inSite.ContainsKey(c.DeviceId))
            .ToDictionary(c => (c.DeviceId, c.Index));
        _alarms = [.. _context.Services.Maps.Alarms.GetActive()
            .Where(a => a.Input.IsChannel && inSite.ContainsKey(a.Input.Id))
            .Select(a => (
                Input: $"{inSite[a.Input.Id].Settings.Name} / DI{a.Input.Index}",
                Name: channels.TryGetValue((a.Input.Id, a.Input.Index), out var c) ? c.Name : string.Empty,
                a.Priority, a.At))];
        RefreshGrids();
    }

    private void RefreshGrids()
    {
        _problemGrid.RowCount = _problems.Count;
        _alarmGrid.RowCount = _alarms.Count;
        _problemGrid.Invalidate();
        _alarmGrid.Invalidate();
        _problemTitle.Text = UiText.Format("Dash_ProblemDevicesCount", _problems.Count);
        _alarmTitle.Text = UiText.Format("Dash_ActiveAlarmsCount", _alarms.Count);
    }

    private void SetButtons(bool enabled)
    {
        _armButton.Enabled = enabled;
        _disarmButton.Enabled = enabled;
        _editButton.Enabled = enabled;
        foreach (var (_, button, _) in _shortcuts)
        {
            button.Enabled = enabled;
        }
    }

    private async Task SetArmAsync(ArmState target)
    {
        if (_summary is not { } summary)
        {
            return;
        }

        await _actions.SetArmAsync(FindForm(), [summary], target);
        Refresh(force: true);
    }

    private object? ProblemCell(int row, int column)
    {
        if (row < 0 || row >= _problems.Count)
        {
            return null;
        }

        var device = _problems[row];
        return _problemGrid.Columns[column].Name switch
        {
            "name" => device.Settings.Name,
            "address" => DeviceFormat.Address(device.Settings),
            _ => DeviceFormat.State(device),
        };
    }

    private object? AlarmCell(int row, int column)
    {
        if (row < 0 || row >= _alarms.Count)
        {
            return null;
        }

        var alarm = _alarms[row];
        return _alarmGrid.Columns[column].Name switch
        {
            "input" => alarm.Name.Length > 0 ? $"{alarm.Input} · {alarm.Name}" : alarm.Input,
            "priority" => alarm.Priority.ToString(UiText.Culture),
            _ => UiFormat.Time(alarm.At),
        };
    }

    private static string Ratio(ConnectionCounts? counts) =>
        counts is null ? "—" : UiText.Format("SiteCard_Ratio", UiFormat.Number(counts.Connected), UiFormat.Number(counts.Active));

    private static void SetCount(Label label, int? value, Color whenPositive)
    {
        label.Text = value is { } v ? UiFormat.Number(v) : "—";
        label.ForeColor = value > 0 ? whenPositive : UiTheme.TextPrimary;
    }

    private StatTile AddTile(TableLayoutPanel tiles, string name, string captionKey)
    {
        var tile = new StatTile(name, captionKey);
        tiles.Controls.Add(tile, _tiles.Count, 0);
        _tiles.Add(tile);
        return tile;
    }

    private static Label SectionTitle() => new()
    {
        Dock = DockStyle.Fill, Font = UiTheme.TitleFont, ForeColor = UiTheme.Accent, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(6, 0, 0, 4), UseMnemonic = false,
    };

    private static Panel Framed(Control grid)
    {
        var frame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6), BackColor = UiTheme.PageBackground };
        frame.Controls.Add(grid);
        return frame;
    }
}
