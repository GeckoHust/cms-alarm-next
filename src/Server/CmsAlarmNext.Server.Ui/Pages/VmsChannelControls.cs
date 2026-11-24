using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Máy chủ VMS trong ô chọn.</summary>
internal sealed record VmsServerItem(Guid Id, string Text)
{
    public override string ToString() => Text;

    /// <summary>Điền danh sách, chọn <paramref name="selected"/> (không có ⇒ mục đầu nếu chỉ có một máy chủ, còn lại không chọn).</summary>
    public static void Fill(ComboBox combo, IReadOnlyList<VmsServer> servers, Guid? selected)
    {
        ArgumentNullException.ThrowIfNull(combo);
        combo.BeginUpdate();
        combo.Items.Clear();
        combo.Items.AddRange([.. servers.Select(s => new VmsServerItem(s.Id, $"{s.Settings.Name} ({CameraFormat.ServerAddress(s.Settings)})"))]);
        combo.EndUpdate();
        var index = servers.ToList().FindIndex(s => s.Id == selected);
        combo.SelectedIndex = index >= 0 ? index : servers.Count == 1 ? 0 : -1;
    }

    public static Guid? Selected(ComboBox combo) => (combo.SelectedItem as VmsServerItem)?.Id;
}

/// <summary>
/// Ô chọn một kênh VMS Pro (CAM-05): tìm theo tên / IP, mỗi dòng tên · IP · trạng thái bên VMS · đã thêm hay chưa. Bấm dòng để chọn (● ở cột đầu); kênh đã có trong CMS
/// không chọn được, trừ kênh của chính camera đang sửa. Không lấy được danh sách thì giữ nguyên kênh đang chọn.
/// </summary>
internal sealed class VmsChannelPicker : UserControl
{
    private readonly TextBox _searchBox = UiGrid.Input(220);
    private readonly Button _refreshButton = UiGrid.Button();
    private readonly Label _statusLabel = UiGrid.Label();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly Guid? _cameraId;
    private IReadOnlyList<VmsChannelChoice> _choices = [];
    private List<VmsChannelChoice> _visible = [];
    private Func<(string Text, Color Color)> _status = () => (string.Empty, UiTheme.TextSecondary);

    /// <param name="cameraId">Camera đang sửa — kênh của nó vẫn chọn được.</param>
    public VmsChannelPicker(Guid? cameraId)
    {
        _cameraId = cameraId;
        BackColor = UiTheme.CardBackground;
        Font = UiTheme.BodyFont;
        MinimumSize = new Size(0, 230);
        Height = 230;

        var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _searchBox.Dock = DockStyle.Fill;
        _searchBox.Margin = new Padding(0, 4, 6, 4);
        UiTheme.StyleSecondary(_refreshButton);
        UiIcons.Set(_refreshButton, IconChar.RotateRight);
        _refreshButton.Margin = new Padding(0, 0, 0, 4);
        bar.Controls.Add(_searchBox, 0, 0);
        bar.Controls.Add(_refreshButton, 1, 0);

        _grid.Columns.AddRange(
            UiGrid.Column("pick", 6), UiGrid.Column("name", 36), UiGrid.Column("ip", 20), UiGrid.Column("state", 18), UiGrid.Column("availability", 22));
        _grid.Columns["pick"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.Columns["pick"]!.DefaultCellStyle.ForeColor = UiTheme.Accent;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellClick += (_, e) => Pick(e.RowIndex);
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Space or Keys.Enter && _grid.CurrentCell is { RowIndex: var row })
            {
                e.Handled = true;
                Pick(row);
            }
        };
        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 8;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _statusLabel, bar]);
        _searchBox.TextChanged += (_, _) => Filter();
        _refreshButton.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Người dùng chọn kênh khác.</summary>
    public event EventHandler? Picked;

    public event EventHandler? RefreshRequested;

    /// <summary>Kênh đang chọn; null = chưa chọn.</summary>
    public Guid? SelectedId { get; private set; }

    public VmsChannelChoice? SelectedChoice => _choices.FirstOrDefault(c => c.ChannelId == SelectedId);

    public TextBox SearchBox => _searchBox;

    internal int VisibleCount => _visible.Count;

    internal string StatusText => _statusLabel.Text;

    /// <summary>Đặt kênh đang chọn mà không phát <see cref="Picked"/> (mở camera đang sửa, đổi máy chủ).</summary>
    public void SetSelected(Guid? channelId)
    {
        SelectedId = channelId;
        _grid.Invalidate();
    }

    public void ShowChoices(IReadOnlyList<VmsChannelChoice> choices)
    {
        _choices = choices;
        SetStatus(() => (UiText.Format("Vms_ChannelCount", _choices.Count, _choices.Count(c => c.CanAdd)), UiTheme.TextSecondary));
        Filter();
        var index = _visible.FindIndex(c => c.ChannelId == SelectedId);
        if (index >= 0)
        {
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }
    }

    public void ShowLoading()
    {
        _choices = [];
        Filter();
        SetStatus(() => (UiText.Get("Vms_Loading"), UiTheme.TextSecondary));
    }

    /// <summary>Không có danh sách: báo lý do, kênh đang chọn giữ nguyên.</summary>
    public void ShowProblem(Func<string> text)
    {
        _choices = [];
        Filter();
        SetStatus(() => (SelectedId is null ? text() : text() + " " + UiText.Get("Vms_KeepsChannel"), UiTheme.StatusTrouble));
    }

    public void ShowNoServer()
    {
        _choices = [];
        Filter();
        SetStatus(() => (UiText.Get("Vms_PickServer"), UiTheme.TextSecondary));
    }

    public void Localize()
    {
        _searchBox.PlaceholderText = UiText.Get("Vms_SearchChannel");
        _refreshButton.Text = UiText.Get("Vms_Refresh");
        _grid.Columns["pick"]!.HeaderText = string.Empty;
        foreach (var name in new[] { "name", "ip", "state", "availability" })
        {
            _grid.Columns[name]!.HeaderText = UiText.Get("VmsCol_" + name);
        }

        ApplyStatus();
        _grid.Invalidate();
    }

    internal bool CanPick(VmsChannelChoice choice) => choice.CanAdd || (_cameraId is not null && choice.CameraId == _cameraId);

    internal void Pick(int row)
    {
        if (row < 0 || row >= _visible.Count || !CanPick(_visible[row]) || _visible[row].ChannelId == SelectedId)
        {
            return;
        }

        SelectedId = _visible[row].ChannelId;
        _grid.Invalidate();
        Picked?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiGrid.FitRowHeight(_grid, this);
    }

    private void SetStatus(Func<(string Text, Color Color)> status)
    {
        _status = status;
        ApplyStatus();
    }

    private void ApplyStatus() => (_statusLabel.Text, _statusLabel.ForeColor) = _status();

    private void Filter()
    {
        var search = _searchBox.Text.Trim();
        _visible = [.. _choices.Where(c => VmsChannelSearch.Matches(c, search))];
        _grid.RowCount = _visible.Count;
        _grid.Invalidate();
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var choice = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "pick" => choice.ChannelId == SelectedId ? "●" : string.Empty,
            "name" => choice.Name,
            "ip" => choice.IpAddress,
            "state" => CameraFormat.ChannelState(choice.State),
            _ => _cameraId is not null && choice.CameraId == _cameraId ? UiText.Get("VmsChannel_ThisCamera") : CameraFormat.Availability(choice),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.CellStyle is null)
        {
            return;
        }

        var choice = _visible[e.RowIndex];
        if (!CanPick(choice))
        {
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = UiTheme.StatusOff;
        }
        else if (choice.Availability == VmsChannelAvailability.SameIpAsDirect && _grid.Columns[e.ColumnIndex].Name == "availability")
        {
            e.CellStyle.ForeColor = UiTheme.StatusTrouble;
        }
    }
}

internal static class VmsChannelSearch
{
    public static bool Matches(VmsChannelChoice choice, string search) =>
        search.Length == 0
        || choice.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
        || choice.IpAddress.Contains(search, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Thêm nhiều kênh từ VMS Pro (CAM-05): chọn máy chủ, tích các kênh, chọn site chung; thêm nguyên khối. Kênh đã có hoặc không còn trên VMS không tích được; kênh trùng IP camera
/// trực tiếp tích được nhưng "Chọn tất cả" bỏ qua (camera sẽ bị hai kết nối).
/// </summary>
internal sealed class AddVmsChannelsDialog : CameraDialogBase
{
    private readonly IReadOnlyList<DeviceSite> _sites;
    private readonly Func<Guid, bool, CancellationToken, Task<VmsChannelList>?> _load;
    private readonly Func<IReadOnlyList<CameraDraft>, Task<CameraWriteResult>?> _submit;
    private readonly CancellationTokenSource _closing = new();
    private readonly FormGrid _form = new();
    private readonly ComboBox _serverBox = UiGrid.Combo(300);
    private readonly ComboBox _siteBox = UiGrid.Combo(200);
    private readonly TextBox _searchBox = UiGrid.Input(200);
    private readonly Button _refreshButton = UiGrid.Button();
    private readonly Button _selectAllButton = UiGrid.Button();
    private readonly Button _clearButton = UiGrid.Button();
    private readonly Label _summaryLabel = UiGrid.Label();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly HashSet<Guid> _checked = [];
    private IReadOnlyList<VmsChannelChoice> _choices = [];
    private List<VmsChannelChoice> _visible = [];
    private Func<(string Text, Color Color)>? _message;
    private Guid? _loadedServer;
    private int _request;

    public AddVmsChannelsDialog(
        IReadOnlyList<VmsServer> servers, Guid? initialServer, IReadOnlyList<DeviceSite> sites, Guid? defaultSite,
        Func<Guid, bool, CancellationToken, Task<VmsChannelList>?> load,
        Func<IReadOnlyList<CameraDraft>, Task<CameraWriteResult>?> submit, IUiErrorReporter errors)
        : base(errors, new Size(820, 620))
    {
        _sites = sites;
        _load = load;
        _submit = submit;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(640, 460);
        UiIcons.Set(OkButton, IconChar.Plus);
        UiIcons.Set(_refreshButton, IconChar.RotateRight);
        UiIcons.Set(_selectAllButton, IconChar.SquareCheck);
        UiIcons.Set(_clearButton, IconChar.Square);
        VmsServerItem.Fill(_serverBox, servers, initialServer);
        SitePicker.Fill(_siteBox, sites, defaultSite);

        _form.Section("Vms_SecServer");
        _form.Row();
        _form.Field("CamField_VmsServer", _serverBox);
        _form.Field("Field_Site", _siteBox, column: 2);
        _form.Section("Vms_SecChannels");

        var bar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, BackColor = UiTheme.CardBackground, Padding = new Padding(14, 0, 18, 2) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 3; i++)
        {
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        }

        _searchBox.Dock = DockStyle.Fill;
        _searchBox.Margin = new Padding(0, 4, 6, 4);
        bar.Controls.Add(_searchBox, 0, 0);
        var column = 1;
        foreach (var button in new[] { _selectAllButton, _clearButton, _refreshButton })
        {
            UiTheme.StyleSecondary(button);
            button.Margin = new Padding(0, 0, 6, 4);
            bar.Controls.Add(button, column++, 0);
        }

        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "check", FillWeight = 6, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.AddRange(
            UiGrid.Column("name", 34), UiGrid.Column("ip", 16), UiGrid.Column("codec", 10), UiGrid.Column("state", 14), UiGrid.Column("availability", 26));
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.CellClick += (_, e) => Toggle(e.RowIndex);
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space && _grid.CurrentCell is { RowIndex: var row })
            {
                e.Handled = true;
                Toggle(row);
            }
        };
        _summaryLabel.Dock = DockStyle.Bottom;
        _summaryLabel.AutoSize = false;
        _summaryLabel.AutoEllipsis = true;
        _summaryLabel.Height = Font.Height + 10;
        _summaryLabel.TextAlign = ContentAlignment.MiddleLeft;
        var gridPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 18, 0), BackColor = UiTheme.CardBackground };
        gridPanel.Controls.AddRange([_grid, _summaryLabel]);
        Body.Controls.AddRange([gridPanel, bar, _form.Panel]);

        _serverBox.SelectedIndexChanged += async (_, _) => await LoadAsync(refresh: false);
        _refreshButton.Click += async (_, _) => await LoadAsync(refresh: true);
        _searchBox.TextChanged += (_, _) => Filter();
        _selectAllButton.Click += (_, _) => SelectAllNew();
        _clearButton.Click += (_, _) =>
        {
            _checked.Clear();
            UpdateSummary();
        };
        OkButton.Click += async (_, _) => await AddAsync();
        Localize();
    }

    /// <summary>Camera vừa thêm (để trang chọn các dòng đó).</summary>
    public IReadOnlyList<Guid> SavedIds { get; private set; } = [];

    internal int VisibleCount => _visible.Count;

    internal IReadOnlyCollection<Guid> Checked => _checked;

    internal string SummaryText => _summaryLabel.Text;

    internal bool CanAdd => OkButton.Enabled;

    public override void Localize()
    {
        Text = UiText.Get("Cam_AddVmsChannels");
        _form.Localize();
        SitePicker.Fill(_siteBox, _sites, SitePicker.Selected(_siteBox));
        _searchBox.PlaceholderText = UiText.Get("Vms_SearchChannel");
        _refreshButton.Text = UiText.Get("Vms_Refresh");
        _selectAllButton.Text = UiText.Get("Vms_SelectAllNew");
        _clearButton.Text = UiText.Get("Vms_ClearSelection");
        _grid.Columns["check"]!.HeaderText = string.Empty;
        foreach (var name in new[] { "name", "ip", "codec", "state", "availability" })
        {
            _grid.Columns[name]!.HeaderText = UiText.Get("VmsCol_" + name);
        }

        CancelButtonControl.Text = UiText.Get("Common_Cancel");
        UpdateSummary();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UiGrid.FitRowHeight(_grid, this);
        await LoadAsync(refresh: false);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closing.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closing.Dispose();
        }

        base.Dispose(disposing);
    }

    internal async Task LoadAsync(bool refresh)
    {
        // Đổi máy chủ: bỏ các dòng đã tích của máy chủ trước
        _checked.Clear();
        _choices = [];
        _loadedServer = null;
        var request = ++_request;
        if (VmsServerItem.Selected(_serverBox) is not { } server)
        {
            _message = () => (UiText.Get("Vms_PickServer"), UiTheme.TextSecondary);
            Filter();
            return;
        }

        _message = () => (UiText.Get("Vms_Loading"), UiTheme.TextSecondary);
        Filter();
        try
        {
            var task = _load(server, refresh, _closing.Token);
            var list = task is null ? null : await task;
            if (request != _request || IsDisposed)
            {
                return;   // đã chọn máy chủ khác / đóng hộp
            }

            if (list is null)
            {
                _message = () => (UiText.Get("Vms_PickServer"), UiTheme.TextSecondary);
            }
            else if (list.Succeeded)
            {
                _choices = list.Choices;
                _loadedServer = server;
                _message = null;
            }
            else
            {
                _message = () => (CameraFormat.ChannelListProblem(list), UiTheme.StatusTrouble);
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            Errors.Report("Lấy danh sách kênh VMS Pro", ex);
            if (request != _request || IsDisposed)
            {
                return;
            }

            _message = () => (ex.Message, UiTheme.StatusTrouble);
        }

        Filter();
    }

    internal void Toggle(int row)
    {
        if (row < 0 || row >= _visible.Count || !_visible[row].CanAdd)
        {
            return;
        }

        var id = _visible[row].ChannelId;
        if (!_checked.Remove(id))
        {
            _checked.Add(id);
        }

        UpdateSummary();
    }

    /// <summary>Tích mọi kênh Mới đang hiện (theo ô tìm); kênh trùng IP camera trực tiếp phải tự tích.</summary>
    internal void SelectAllNew()
    {
        foreach (var choice in _visible.Where(c => c.Availability == VmsChannelAvailability.New))
        {
            _checked.Add(choice.ChannelId);
        }

        UpdateSummary();
    }

    internal async Task AddAsync()
    {
        if (_loadedServer is not { } server || _checked.Count == 0)
        {
            return;
        }

        var site = SitePicker.Selected(_siteBox);
        var selected = _choices.Where(c => _checked.Contains(c.ChannelId) && c.CanAdd).ToList();
        var drafts = selected.Select(c => VmsChannelPlanner.ToDraft(server, c, site)).ToList();
        await RunAsync(() => TrackSaved(_submit(drafts)), p => p >= 0 && p < selected.Count ? selected[p].Name : string.Empty, _ => UpdateSummary());
        if (!IsDisposed && DialogResult != DialogResult.OK)
        {
            UpdateSummary();
        }
    }

    private void Filter()
    {
        var search = _searchBox.Text.Trim();
        _visible = [.. _choices.Where(c => VmsChannelSearch.Matches(c, search))];
        _grid.RowCount = _visible.Count;
        UpdateSummary();
    }

    private Task<CameraWriteResult>? TrackSaved(Task<CameraWriteResult>? save) => save is null ? null : TrackSavedAsync(save);

    private async Task<CameraWriteResult> TrackSavedAsync(Task<CameraWriteResult> save)
    {
        var result = await save;
        if (result.Succeeded)
        {
            SavedIds = result.Ids;
        }

        return result;
    }

    private void UpdateSummary()
    {
        int Count(VmsChannelAvailability availability) => _choices.Count(c => c.Availability == availability);
        (_summaryLabel.Text, _summaryLabel.ForeColor) = _message?.Invoke() ?? (UiText.Format("Vms_AddSummary", _choices.Count,
            Count(VmsChannelAvailability.New), Count(VmsChannelAvailability.Added), Count(VmsChannelAvailability.SameIpAsDirect),
            Count(VmsChannelAvailability.MissingOnVms)), UiTheme.TextSecondary);
        OkButton.Text = UiText.Format("Vms_AddCount", _checked.Count);
        OkButton.Enabled = _checked.Count > 0;
        _grid.Invalidate();
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var choice = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "check" => _checked.Contains(choice.ChannelId),
            "name" => choice.Name,
            "ip" => choice.IpAddress,
            "codec" => choice.Codec,
            "state" => CameraFormat.ChannelState(choice.State),
            _ => CameraFormat.Availability(choice),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.CellStyle is null)
        {
            return;
        }

        var choice = _visible[e.RowIndex];
        if (!choice.CanAdd)
        {
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = UiTheme.StatusOff;
        }
        else if (choice.Availability == VmsChannelAvailability.SameIpAsDirect && _grid.Columns[e.ColumnIndex].Name == "availability")
        {
            e.CellStyle.ForeColor = UiTheme.StatusTrouble;
        }
    }
}
