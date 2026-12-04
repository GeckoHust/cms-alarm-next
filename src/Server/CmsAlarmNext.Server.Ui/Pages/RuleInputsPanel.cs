using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Tab "Đầu vào chưa có luật" (LCB-05): mọi kênh DI của thiết bị chưa xoá mà chưa có luật nào (luật tắt cũng tính là đã có). Thiết bị đang tắt vẫn hiện, chữ mờ. Chọn nhiều dòng →
/// "Tạo luật…" lưu mỗi đầu vào một luật.
/// </summary>
internal sealed class RuleInputsPanel : UserControl
{
    private readonly PageContext _context;
    private readonly RuleCommands _commands;
    private readonly IRuleCatalog _catalog;
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };
    private readonly Button _createButton = UiGrid.Primary();
    private readonly TextBox _searchBox = UiGrid.Input(220);
    private readonly ComboBox _siteFilter = UiGrid.Combo(150);
    private readonly DataGridView _grid = UiGrid.Create();
    private readonly Label _statusLabel = UiGrid.Label();
    private List<PointChoice> _inputs = [];
    private List<PointChoice> _visible = [];
    private RuleVersions? _versions;
    private Func<string>? _message;
    private bool _refreshingFilters;

    public RuleInputsPanel(PageContext context, RuleCommands commands)
    {
        _context = context;
        _commands = commands;
        _catalog = commands.Catalog;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        UiIcons.Set(_createButton, IconChar.Plus);

        var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 6, 0, 6) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _siteFilter.Margin = new Padding(10, 4, 0, 0);
        _searchBox.Margin = new Padding(10, 4, 0, 0);
        bar.Controls.Add(_createButton, 0, 0);
        bar.Controls.Add(_siteFilter, 1, 0);
        bar.Controls.Add(_searchBox, 2, 0);

        _grid.Columns.AddRange(
            UiGrid.Column("index", 5), UiGrid.Column("device", 26), UiGrid.Column("channel", 9), UiGrid.Column("name", 24), UiGrid.Column("site", 16),
            UiGrid.Column("contact", 8), UiGrid.Column("state", 14));
        _grid.Columns["index"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["index"]!.DefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count && e.CellStyle is not null && !_visible[e.RowIndex].DeviceEnabled)
            {
                e.CellStyle.ForeColor = UiTheme.StatusOff;
            }
        };
        _grid.SelectionChanged += (_, _) =>
        {
            _message = null;
            UpdateStatusLabel();
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                CreateRules();
            }
        };
        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _statusLabel, bar]);

        _createButton.Click += (_, _) => CreateRules();
        _siteFilter.SelectedIndexChanged += (_, _) =>
        {
            if (!_refreshingFilters)
            {
                Rebuild();
            }
        };
        _searchBox.TextChanged += (_, _) =>
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            Rebuild();
        };
    }

    /// <summary>Số đầu vào chưa có luật (không kể bộ lọc); null = chưa biết (danh mục luật hoặc thiết bị chưa đọc được).</summary>
    public int? Count { get; private set; }

    public event EventHandler? CountChanged;

    /// <summary>Vừa tạo luật (id các luật mới).</summary>
    public event EventHandler<IReadOnlyList<Guid>>? RulesCreated;

    internal DataGridView Grid => _grid;

    internal IReadOnlyList<PointChoice> VisibleInputs => _visible;

    internal string StatusText => _statusLabel.Text;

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
            _searchDelay.Dispose();
        }

        base.Dispose(disposing);
    }

    public void FitRows()
    {
        UiGrid.FitRowHeight(_grid, this);
        _grid.RowTemplate.Height += LogicalToDeviceUnits(4);
        _grid.RowCount = 0;
        Rebuild();
    }

    public void Localize()
    {
        _createButton.Text = UiText.Get("Rule_CreateForInputs");
        _searchBox.PlaceholderText = UiText.Get("Rule_SearchInputs");
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.HeaderText = UiText.Get("RuleInputCol_" + column.Name);
        }

        RefreshSites();
        if (_versions is not null)
        {
            ReadInputs();   // chữ "(Chưa có site)" theo ngôn ngữ
            Rebuild();
        }
    }

    public void Poll()
    {
        var versions = _catalog.Versions;
        if (versions == _versions)
        {
            return;
        }

        var devicesChanged = _versions?.Devices != versions.Devices;
        _versions = versions;
        if (devicesChanged)
        {
            RefreshSites();
        }

        ReadInputs();
        Rebuild();
    }

    public bool HandleKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.F:
                _searchBox.Focus();
                return true;
            case Keys.Control | Keys.N:
                CreateRules();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Đầu vào đang chọn, theo thứ tự đang hiện.</summary>
    internal IReadOnlyList<InputRef> SelectedInputs() =>
        [.. _grid.SelectedRows.Cast<DataGridViewRow>().Where(r => r.Index >= 0 && r.Index < _visible.Count).OrderBy(r => r.Index).Select(r => _visible[r.Index].Input)];

    private void ReadInputs()
    {
        if (_versions is not { RulesLoaded: true, DevicesLoaded: true })
        {
            // Chưa đọc được một trong hai thì không biết đầu vào nào chưa có luật
            _inputs = [];
            SetCount(null);
            return;
        }

        var covered = _catalog.State.Rules.Values.Select(r => r.Settings.Input).ToHashSet();
        _inputs = [.. PointChoice.Load(_context.Services.Devices, ChannelKind.DigitalInput).Where(p => !covered.Contains(p.Input))];
        SetCount(_inputs.Count);
    }

    private void SetCount(int? count)
    {
        if (Count != count)
        {
            Count = count;
            CountChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Mục ô lọc Site: <see cref="Any"/> = tất cả; id null = chưa có site.</summary>
    private sealed record SiteItem(bool Any, Guid? SiteId, string Text)
    {
        public override string ToString() => Text;
    }

    private void RefreshSites()
    {
        var sites = _context.Services.Devices.GetSites();
        var selected = _siteFilter.SelectedItem as SiteItem;
        List<SiteItem> items = [new(true, null, UiText.Get("Rule_AllSites")), new(false, null, SitePicker.LocalTextOf(_context.Services.Devices)), .. sites.Select(s => new SiteItem(false, s.Id, s.Name))];
        _refreshingFilters = true;
        try
        {
            _siteFilter.BeginUpdate();
            _siteFilter.Items.Clear();
            _siteFilter.Items.AddRange([.. items]);
            _siteFilter.EndUpdate();
            _siteFilter.SelectedIndex = Math.Max(0, items.FindIndex(i => selected is not null && i.Any == selected.Any && i.SiteId == selected.SiteId));
        }
        finally
        {
            _refreshingFilters = false;
        }
    }

    private void Rebuild()
    {
        var selected = SelectedInputs().ToHashSet();
        var site = _siteFilter.SelectedItem as SiteItem;
        var search = _searchBox.Text.Trim();
        _visible = [.. _inputs.Where(v =>
            (site is null || site.Any || v.SiteId == site.SiteId)
            && (search.Length == 0 || v.Device.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || v.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) || v.Channel.Contains(search, StringComparison.OrdinalIgnoreCase)))];
        _grid.RowCount = _visible.Count;
        for (var i = 0; i < _visible.Count; i++)
        {
            var wanted = selected.Contains(_visible[i].Input);
            if (_grid.Rows[i].Selected != wanted)
            {
                _grid.Rows[i].Selected = wanted;
            }
        }

        _grid.Invalidate();
        UpdateStatusLabel();
    }

    private void UpdateStatusLabel()
    {
        if (_versions is not { RulesLoaded: true } versions)
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = (UiText.Get("Rule_NotLoaded"), UiTheme.StatusTrouble);
        }
        else if (!versions.DevicesLoaded)
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = (UiText.Get("Rule_DevicesNotLoaded"), UiTheme.StatusTrouble);
        }
        else if (_message is not null)
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = (_message(), UiTheme.StatusTrouble);
        }
        else if (_inputs.Count == 0)
        {
            // "Đã có luật" không có nghĩa là đang được bảo vệ
            (_statusLabel.Text, _statusLabel.ForeColor) = (UiText.Get("Rule_AllInputsHaveRules"), UiTheme.TextSecondary);
        }
        else
        {
            (_statusLabel.Text, _statusLabel.ForeColor) = (UiText.Format("Rule_InputsStatus", UiFormat.Number(_visible.Count), UiFormat.Number(_inputs.Count),
                UiFormat.Number(_grid.SelectedRows.Count)), UiTheme.TextSecondary);
        }
    }

    private void CreateRules()
    {
        var inputs = SelectedInputs();
        if (inputs.Count == 0)
        {
            _message = () => UiText.Get("Rule_SelectInput");
            UpdateStatusLabel();
            return;
        }

        var created = _commands.OpenCreateForInputs(FindForm(), inputs);
        Poll();
        if (created.Count > 0)
        {
            RulesCreated?.Invoke(this, created);
        }
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var v = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "index" => (e.RowIndex + 1).ToString(UiText.Culture),
            "device" => v.Device,
            "channel" => v.Channel,
            "name" => v.Name,
            "site" => v.Site,
            "contact" => DeviceFormat.Contact(v.Contact),
            _ => UiText.Get(v.DeviceEnabled ? "Rule_DeviceOn" : "DevState_Disabled"),
        };
    }
}
