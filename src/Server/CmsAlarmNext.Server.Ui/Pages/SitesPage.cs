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
/// Trang Site (GD-05d, "Cấu hình chung → Site" như web admin VMS Pro): lưới Local ★ + mọi site với số liệu, ARM; Thêm / Sửa / Xoá (Local không xoá),
/// ARM / DISARM nhiều site, Mở bảng điều khiển (bấm đúp cũng vậy).
/// </summary>
internal sealed class SitesPage : PageForm
{
    private static readonly string[] ColumnNames = ["name", "description", "arm", "devices", "cameras", "maps", "rules", "alarms"];
    private readonly PageContext _context;
    private readonly SiteActions _actions;
    private readonly Label _title;
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Button _armButton = UiGrid.Button();
    private readonly Button _disarmButton = UiGrid.Button();
    private readonly Button _openButton = UiGrid.Button();
    private readonly Label _status = UiGrid.Label();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: true);
    private IReadOnlyList<SiteSummary> _sites = [];
    private SiteData.Versions? _versions;

    public SitesPage(PageContext context)
    {
        _context = context;
        _actions = new SiteActions(context);
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);

        _title = new Label { Dock = DockStyle.Top, Height = 40, Font = UiTheme.PageTitleFont, ForeColor = UiTheme.TextPrimary, UseMnemonic = false };
        foreach (var button in new[] { _editButton, _armButton, _disarmButton, _openButton })
        {
            UiTheme.StyleSecondary(button);
        }

        UiIcons.Set(_addButton, IconChar.Plus);
        UiIcons.Set(_editButton, IconChar.PenToSquare);
        UiIcons.Set(_deleteButton, IconChar.TrashCan);
        UiIcons.Set(_armButton, IconChar.ShieldHalved);
        UiIcons.Set(_disarmButton, IconChar.ShieldVirus);
        UiIcons.Set(_openButton, IconChar.Gauge);
        (_addButton.Name, _editButton.Name, _deleteButton.Name, _armButton.Name, _disarmButton.Name, _openButton.Name) =
            ("addSite", "editSite", "deleteSite", "armSites", "disarmSites", "openSite");
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 0, 0, 8) };
        foreach (var button in new[] { _addButton, _editButton, _deleteButton, _armButton, _disarmButton, _openButton })
        {
            button.Margin = new Padding(0, 0, 8, 0);
            toolbar.Controls.Add(button);
        }

        _status.Dock = DockStyle.Bottom;
        _status.Height = 26;
        _grid.Name = "sitesGrid";
        _grid.Columns.AddRange(
            UiGrid.Column("name", 18), UiGrid.Column("description", 22), UiGrid.Column("arm", 11), UiGrid.Column("devices", 11), UiGrid.Column("cameras", 10),
            UiGrid.Column("maps", 8), UiGrid.Column("rules", 8), UiGrid.Column("alarms", 9));
        foreach (var name in ColumnNames.Skip(3))
        {
            _grid.Columns[name]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }

        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                OpenSelected();
            }
        };

        _addButton.Click += (_, _) =>
        {
            if (_actions.Add(FindForm()) is { } id)
            {
                Refresh(force: true);
                Select(SiteSelection.Of(id));
            }
        };
        _editButton.Click += (_, _) =>
        {
            if (Selected().FirstOrDefault() is { } site && _actions.Edit(FindForm(), site.Selection))
            {
                Refresh(force: true);
            }
        };
        _deleteButton.Click += async (_, _) =>
        {
            if (Selected().FirstOrDefault() is { } site && await _actions.DeleteAsync(FindForm(), site))
            {
                Refresh(force: true);
            }
        };
        _armButton.Click += async (_, _) => await SetArmAsync(ArmState.Armed);
        _disarmButton.Click += async (_, _) => await SetArmAsync(ArmState.Disarmed);
        _openButton.Click += (_, _) => OpenSelected();

        Controls.Add(_grid);
        Controls.Add(_status);
        Controls.Add(toolbar);
        Controls.Add(_title);
        ResumeLayout(false);
        PerformLayout();
    }

    internal IReadOnlyList<SiteSummary> Sites => _sites;

    internal SiteActions Actions => _actions;

    internal (bool Edit, bool Delete, bool Arm, bool Open) ButtonStates => (_editButton.Enabled, _deleteButton.Enabled, _armButton.Enabled, _openButton.Enabled);

    public override void OnStatusSnapshot(ServerStatusSnapshot snapshot) => Refresh();

    internal void Refresh(bool force = false)
    {
        var versions = SiteData.ReadVersions(_context.Services);
        if (!force && versions == _versions)
        {
            return;
        }

        _versions = versions;
        var selected = Selected().Select(s => s.Selection).ToHashSet();
        var overview = SiteData.Read(_context.Services);
        _sites = overview.Sites;
        _grid.RowCount = _sites.Count;
        _grid.ClearSelection();
        for (var i = 0; i < _sites.Count; i++)
        {
            if (selected.Contains(_sites[i].Selection))
            {
                _grid.Rows[i].Selected = true;
            }
        }

        _grid.Invalidate();
        _status.Text = overview.SitesLoaded ? UiText.Format("Sites_Count", _sites.Count) : UiText.Get("Overview_Loading");
        UpdateButtons();
    }

    /// <summary>Chọn một dòng (test).</summary>
    internal void Select(SiteSelection site)
    {
        var index = _sites.ToList().FindIndex(s => s.Selection == site);
        _grid.ClearSelection();
        if (index >= 0 && index < _grid.RowCount)
        {
            _grid.Rows[index].Selected = true;
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }

        UpdateButtons();
    }

    /// <summary>Chọn mọi dòng (test).</summary>
    internal void SelectAll()
    {
        _grid.SelectAll();
        UpdateButtons();
    }

    internal Task SetArmAsync(ArmState target) => SetArmCoreAsync(target);

    protected override void ApplyLocalization()
    {
        _title.Text = UiText.Get("Page_Sites");
        _addButton.Text = UiText.Get("Site_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _armButton.Text = UiText.Get("Dash_Arm");
        _disarmButton.Text = UiText.Get("Dash_Disarm");
        _openButton.Text = UiText.Get("SiteCard_Open");
        foreach (var name in ColumnNames)
        {
            _grid.Columns[name]!.HeaderText = UiText.Get("Sites_Col_" + name);
        }

        Refresh(force: true);
    }

    private List<SiteSummary> Selected() =>
        [.. _grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < _sites.Count).OrderBy(r => r.Index).Select(r => _sites[r.Index])];

    private void UpdateButtons()
    {
        var selected = Selected();
        _editButton.Enabled = selected.Count == 1;
        _openButton.Enabled = selected.Count == 1;
        _deleteButton.Enabled = selected.Count == 1 && selected[0].Selection.Kind == SiteScopeKind.Site;
        _armButton.Enabled = selected.Count > 0 && _context.Services.Arms.IsLoaded;
        _disarmButton.Enabled = selected.Count > 0 && _context.Services.Arms.IsLoaded;
    }

    private async Task SetArmCoreAsync(ArmState target)
    {
        var selected = Selected();
        if (selected.Count == 0)
        {
            return;
        }

        await _actions.SetArmAsync(FindForm(), selected, target);
        Refresh(force: true);
    }

    private void OpenSelected()
    {
        if (Selected() is [var site])
        {
            _context.Scope.Select(site.Selection);
            _context.Navigate(PageCatalog.SiteDashboard);
        }
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _sites.Count)
        {
            return;
        }

        var site = _sites[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "name" => site.Name,
            "description" => site.Description,
            "arm" => ArmText(site.Arm),
            "devices" => site.Devices is { } d ? UiText.Format("SiteCard_Ratio", UiFormat.Number(d.Connected), UiFormat.Number(d.Total)) : "—",
            "cameras" => site.Cameras is { } c ? UiText.Format("SiteCard_Ratio", UiFormat.Number(c.Connected), UiFormat.Number(c.Total)) : "—",
            "maps" => Count(site.Maps),
            "rules" => Count(site.Rules),
            _ => Count(site.Alarms),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _sites.Count || e.CellStyle is null)
        {
            return;
        }

        var site = _sites[e.RowIndex];
        switch (_grid.Columns[e.ColumnIndex].Name)
        {
            case "arm":
                e.CellStyle.ForeColor = site.Arm switch
                {
                    ArmState.Armed => UiTheme.StatusOk,
                    ArmState.Disarmed => UiTheme.TextSecondary,
                    _ => UiTheme.StatusTrouble,
                };
                break;
            case "alarms" when site.Alarms > 0:
                e.CellStyle.ForeColor = UiTheme.StatusAlarm;
                break;
        }
    }

    private static string ArmText(ArmState arm) => arm switch
    {
        ArmState.Armed => UiText.Get("SiteCard_Armed"),
        ArmState.Disarmed => UiText.Get("SiteCard_Disarmed"),
        _ => UiText.Get("SiteCard_ArmUnknown"),
    };

    private static string Count(int? value) => value is { } v ? UiFormat.Number(v) : "—";
}
