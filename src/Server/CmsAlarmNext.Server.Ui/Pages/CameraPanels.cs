using System.ComponentModel;
using System.Globalization;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Thao tác máy chủ VMS Pro dùng chung cho tab Máy chủ VMS Pro và nút [+] trong hộp camera.</summary>
internal sealed class VmsServerCommands(PageContext context, Func<UiOperation, AdminUser?> requireActor)
{
    private ICameraCatalog Catalog => context.Services.Cameras;

    /// <summary>Mở hộp thêm / sửa; trả id máy chủ vừa lưu, null = huỷ.</summary>
    public Guid? Open(IWin32Window? owner, VmsServer? server)
    {
        if (requireActor(UiOperation.VmsServerManage) is null)
        {
            return null;
        }

        using var dialog = new VmsServerDialog(
            server,
            (draft, secret) => requireActor(UiOperation.VmsServerManage) is { } actor
                ? Catalog.SaveVmsServerAsync(server?.Id, server?.Revision ?? 0, draft, secret, actor, CancellationToken.None)
                : null,
            (draft, secret, token) => requireActor(UiOperation.VmsServerManage) is { } actor
                ? Catalog.TestVmsServerAsync(server?.Id, draft, secret, actor, token)
                : null,
            context.Services.Errors);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SavedId : null;
    }
}

/// <summary>
/// Tab Máy chủ VMS Pro: thêm / sửa / xoá / kiểm tra, số camera đang dùng, thêm kênh của máy chủ đang chọn vào CMS. Thêm máy chủ xong thì hỏi thêm kênh ngay — không để
/// người dùng phải tự tìm bước tiếp theo ở tab khác (chủ dự án phản hồi 2026-11-24).
/// </summary>
internal sealed class VmsServersPanel : UserControl
{
    private readonly PageContext _context;
    private readonly ICameraCatalog _catalog;
    private readonly Func<UiOperation, AdminUser?> _requireActor;
    private readonly Func<Guid, int> _addChannels;
    private readonly Func<IWin32Window?, VmsServer?, Guid?> _openServer;
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _channelsButton = UiGrid.Button();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _testButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private readonly Label _resultLabel = UiGrid.Label();
    private IReadOnlyList<VmsServer> _servers = [];
    private Dictionary<Guid, int> _cameraCounts = [];
    private bool _busy;

    /// <param name="addChannels">Mở hộp thêm kênh với máy chủ chọn sẵn; trả số camera vừa thêm.</param>
    /// <param name="openServer">Mở hộp thêm / sửa máy chủ (test thay); null = hộp thật.</param>
    public VmsServersPanel(
        PageContext context, Func<UiOperation, AdminUser?> requireActor, Func<Guid, int> addChannels, Func<IWin32Window?, VmsServer?, Guid?>? openServer = null)
    {
        _context = context;
        _catalog = context.Services.Cameras;
        _requireActor = requireActor;
        _addChannels = addChannels;
        _openServer = openServer ?? new VmsServerCommands(context, requireActor).Open;
        AskAddChannels = server => MessageBox.Show(
            FindForm(), UiText.Format("Vms_AskAddChannels", server.Settings.Name), UiText.Get("Cam_TabServers"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 10, 0, 8) };
        UiTheme.StyleSecondary(_channelsButton);
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_testButton);
        foreach (var (button, icon) in new[]
        {
            (_addButton, IconChar.Plus), (_channelsButton, IconChar.LayerGroup), (_editButton, IconChar.PenToSquare), (_testButton, IconChar.PlugCircleCheck), (_deleteButton, IconChar.TrashCan),
        })
        {
            UiIcons.Set(button, icon);
        }

        bar.Controls.AddRange([_addButton, _channelsButton, _editButton, _testButton, new Panel { Width = 14, Height = 1, Margin = Padding.Empty }, _deleteButton]);
        _grid.Columns.AddRange(
            UiGrid.Column("name", 28), UiGrid.Column("address", 24), UiGrid.Column("username", 18), UiGrid.Column("password", 14), UiGrid.Column("cameras", 10));
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditSelected();
            }
        };
        _resultLabel.Dock = DockStyle.Bottom;
        _resultLabel.AutoSize = false;
        _resultLabel.AutoEllipsis = true;
        _resultLabel.Height = Font.Height + 10;
        _resultLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.AddRange([_grid, _resultLabel, bar]);

        _addButton.Click += (_, _) => Open(null);
        _channelsButton.Click += (_, _) => AddChannelsToSelected();
        _editButton.Click += (_, _) => EditSelected();
        _testButton.Click += async (_, _) => await TestSelectedAsync();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
    }

    /// <summary>Hỏi "thêm kênh ngay?" sau khi thêm máy chủ (test thay).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<VmsServer, bool> AskAddChannels { get; set; }

    internal int ServerCount => _servers.Count;

    internal string ResultText => _resultLabel.Text;

    public void Localize()
    {
        _addButton.Text = UiText.Get("Vms_Add");
        _channelsButton.Text = UiText.Get("Vms_AddChannels");
        _editButton.Text = UiText.Get("Dev_Edit");
        _testButton.Text = UiText.Get("Dev_TestConnection");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.HeaderText = UiText.Get("VmsSrvCol_" + column.Name);
        }

        _resultLabel.Text = string.Empty;
        _grid.Invalidate();
    }

    /// <summary>Đọc lại danh mục (trang gọi khi số phiên bản đổi).</summary>
    public void Reload(IReadOnlyList<Camera> cameras)
    {
        var selected = Selected?.Id;
        _servers = _catalog.GetVmsServers();
        _cameraCounts = cameras.Where(c => !c.Deleted && c.Settings.Connection is VmsProConnection)
            .GroupBy(c => ((VmsProConnection)c.Settings.Connection).ServerId).ToDictionary(g => g.Key, g => g.Count());
        _grid.RowCount = _servers.Count;
        Select(selected);
        _grid.Invalidate();
        UpdateButtons();
    }

    public void FitRows() => UiGrid.FitRowHeight(_grid, this);

    internal void Select(Guid? id)
    {
        var index = _servers.ToList().FindIndex(s => s.Id == id);
        if (index >= 0 && index < _grid.RowCount)
        {
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }
    }

    internal async Task TestSelectedAsync()
    {
        if (RequireSelected() is not { } server || _requireActor(UiOperation.VmsServerManage) is not { } actor)
        {
            return;
        }

        SetBusy(true);
        Show(UiText.Get("Vms_Testing"), UiTheme.TextSecondary);
        try
        {
            var result = await _catalog.TestVmsServerAsync(server.Id, server.Settings, SecretChange.Keep, actor, CancellationToken.None);
            Show($"{server.Settings.Name}: {CameraFormat.ServerTest(result)}", CameraFormat.ServerTestColor(result));
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report("Kiểm tra máy chủ VMS Pro", ex);
            Show($"{server.Settings.Name}: {UiText.Get("DevTest_Unknown")} — {ex.Message}", UiTheme.StatusTrouble);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private VmsServer? Selected =>
        _grid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _servers.Count ? _servers[r] : null;

    private void EditSelected()
    {
        if (!_busy && RequireSelected() is { } server)
        {
            Open(server);
        }
    }

    internal void AddChannelsToSelected()
    {
        if (!_busy && RequireSelected() is { } server)
        {
            AddChannels(server);
        }
    }

    private void AddChannels(VmsServer server)
    {
        var added = _addChannels(server.Id);
        Reload(_catalog.GetCameras());
        Show(added > 0 ? $"{server.Settings.Name}: {UiText.Format("Cam_ChannelsAdded", added)}" : string.Empty, UiTheme.StatusOk);
    }

    private VmsServer? RequireSelected()
    {
        if (Selected is null)
        {
            Show(UiText.Get("Vms_SelectOne"), UiTheme.StatusTrouble);
        }

        return Selected;
    }

    internal void Open(VmsServer? server)
    {
        if (_openServer(FindForm(), server) is { } saved)
        {
            Show(string.Empty, UiTheme.TextSecondary);
            Reload(_catalog.GetCameras());
            Select(saved);
            if (server is null && Selected is { } added && added.Id == saved && AskAddChannels(added))
            {
                AddChannels(added);
            }
        }
        else
        {
            // Kể cả khi lỗi "nơi khác đã sửa": nạp lại để lấy số phiên bản mới
            Reload(_catalog.GetCameras());
        }
    }

    private async Task DeleteSelectedAsync()
    {
        if (RequireSelected() is not { } server)
        {
            return;
        }

        if (_cameraCounts.TryGetValue(server.Id, out var count) && count > 0)
        {
            // Báo trước, không gọi xoá: lõi cũng từ chối
            Show(UiText.Format("Vms_DeleteBlocked", server.Settings.Name, count), UiTheme.StatusAlarm);
            return;
        }

        if (_requireActor(UiOperation.VmsServerManage) is null
            || MessageBox.Show(FindForm(), UiText.Format("Vms_DeleteConfirm", server.Settings.Name), UiText.Get("Cam_TabServers"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes
            || _requireActor(UiOperation.VmsServerManage) is not { } actor)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await _catalog.DeleteVmsServerAsync(server.Id, actor, CancellationToken.None);
            Show(result.Succeeded ? string.Empty : string.Join("; ", CameraFormat.ProblemLines(result, _ => server.Settings.Name)), UiTheme.StatusAlarm);
            Reload(_catalog.GetCameras());
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report($"Xoá máy chủ VMS Pro {server.Settings.Name}", ex);
            Show(ex.Message, UiTheme.StatusAlarm);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Show(string text, Color color)
    {
        if (!IsDisposed)
        {
            _resultLabel.ForeColor = color;
            _resultLabel.Text = text;
        }
    }

    private void SetBusy(bool busy)
    {
        if (!IsDisposed)
        {
            _busy = busy;
            UseWaitCursor = busy;
            UpdateButtons();
        }
    }

    private void UpdateButtons()
    {
        // Chỉ tắt khi đang bận (nút tắt trên nền tối gần như mất chữ)
        foreach (var button in new[] { _addButton, _channelsButton, _editButton, _testButton, _deleteButton })
        {
            button.Enabled = !_busy;
        }
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _servers.Count)
        {
            return;
        }

        var server = _servers[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "name" => server.Settings.Name,
            "address" => CameraFormat.ServerAddress(server.Settings),
            "username" => server.Settings.Username,
            "password" => UiText.Get(server.HasPassword ? "Vms_PasswordSaved" : "Vms_PasswordMissing"),
            _ => (_cameraCounts.TryGetValue(server.Id, out var count) ? count : 0).ToString(UiText.Culture),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex >= 0 && e.RowIndex < _servers.Count && e.CellStyle is not null
            && _grid.Columns[e.ColumnIndex].Name == "password" && !_servers[e.RowIndex].HasPassword)
        {
            e.CellStyle.ForeColor = UiTheme.StatusAlarm;
        }
    }
}

/// <summary>Tab VMS Core: trạng thái, cổng RTSP, số luồng, lỗi gần nhất, đổi cổng, khởi động lại.</summary>
internal sealed class VmsCorePanel : UserControl
{
    private static readonly string[] RowKeys = ["State", "Port", "Cameras", "Streams", "Detail"];
    private readonly PageContext _context;
    private readonly ICameraCatalog _catalog;
    private readonly Func<UiOperation, AdminUser?> _requireActor;
    private readonly Dictionary<string, (Label Caption, Label Value)> _rows = [];
    private readonly Label _portCaption = UiGrid.Label();
    private readonly IntBox _portBox = UiGrid.Number(0, 65535);
    private readonly Label _portHint = UiGrid.Label();
    private readonly Button _saveButton = UiGrid.Primary();
    private readonly Button _restartButton = UiGrid.Button();
    private readonly Label _resultLabel = UiGrid.Label();
    private readonly Label _helpLabel = UiGrid.Label();
    private VmsCoreView? _shown;
    private bool _portEdited;
    private bool _updating;
    private bool _busy;

    public VmsCorePanel(PageContext context, Func<UiOperation, AdminUser?> requireActor)
    {
        _context = context;
        _catalog = context.Services.Cameras;
        _requireActor = requireActor;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;

        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Padding = new Padding(0, 14, 0, 0) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var row = 0;
        foreach (var key in RowKeys)
        {
            var caption = UiGrid.Label();
            caption.Margin = new Padding(0, 5, 18, 5);
            var value = UiGrid.Label(secondary: false);
            value.Margin = new Padding(0, 5, 0, 5);
            value.MaximumSize = new Size(760, 0);
            _rows[key] = (caption, value);
            layout.Controls.Add(caption, 0, row);
            layout.Controls.Add(value, 1, row++);
        }

        _portCaption.Margin = new Padding(0, 16, 18, 5);
        _portBox.Margin = new Padding(0, 12, 8, 4);
        _portHint.Margin = new Padding(0, 15, 0, 4);
        var port = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = UiTheme.PageBackground };
        port.Controls.AddRange([_portBox, _portHint]);
        layout.Controls.Add(_portCaption, 0, row);
        layout.Controls.Add(port, 1, row++);

        UiIcons.Set(_saveButton, IconChar.FloppyDisk);
        UiIcons.Set(_restartButton, IconChar.RotateRight);
        UiTheme.StyleSecondary(_restartButton);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 4), BackColor = UiTheme.PageBackground };
        _resultLabel.Margin = new Padding(8, 8, 0, 0);
        buttons.Controls.AddRange([_saveButton, _restartButton, _resultLabel]);
        layout.Controls.Add(buttons, 1, row++);
        _helpLabel.MaximumSize = new Size(760, 0);
        _helpLabel.Margin = new Padding(0, 14, 0, 0);
        layout.Controls.Add(_helpLabel, 1, row);
        Controls.Add(layout);

        _portBox.ValueChanged += (_, _) =>
        {
            if (!_updating)
            {
                _portEdited = true;
                UpdateButtons();
            }
        };
        _saveButton.Click += async (_, _) => await SavePortAsync();
        _restartButton.Click += async (_, _) => await RestartAsync();
        UpdateButtons();
    }

    internal string StateText => _rows["State"].Value.Text;

    internal string ResultText => _resultLabel.Text;

    public void Localize()
    {
        foreach (var (key, (caption, _)) in _rows)
        {
            caption.Text = UiText.Get("VmsCore_" + key);
        }

        _portCaption.Text = UiText.Get("VmsCore_ConfiguredPort");
        _portHint.Text = UiText.Get("VmsCore_PortHint");
        _saveButton.Text = UiText.Get("VmsCore_SavePort");
        _restartButton.Text = UiText.Get("VmsCore_Restart");
        _helpLabel.Text = UiText.Get("VmsCore_Help");
        _resultLabel.Text = string.Empty;
        _shown = null;
        RefreshView();
    }

    /// <summary>Trang gọi mỗi giây khi tab đang mở; không đổi thì không vẽ lại.</summary>
    public void RefreshView()
    {
        var core = _catalog.GetCore();
        if (core == _shown)
        {
            return;
        }

        _shown = core;
        Set("State", CameraFormat.CoreState(core), CameraFormat.CoreColor(core));
        Set("Port", core.Status.RtspPort > 0 ? core.Status.RtspPort.ToString(CultureInfo.InvariantCulture) : "—", UiTheme.TextPrimary);
        Set("Cameras", UiText.Format("VmsCore_CameraCount", core.EnabledCameras, core.FailedCameras),
            core.FailedCameras > 0 ? UiTheme.StatusTrouble : UiTheme.TextPrimary);
        Set("Streams", core.Streams.ToString(UiText.Culture), UiTheme.TextPrimary);
        var problem = core.ConfigError
            ?? (core.Status.Fault is { } fault ? CameraFormat.CoreFault(fault) + (core.Status.Detail is { Length: > 0 } detail ? $" ({detail})" : string.Empty) : null);
        Set("Detail", problem ?? "—", problem is null ? UiTheme.TextPrimary : UiTheme.StatusAlarm);
        if (!_portEdited)
        {
            _updating = true;
            _portBox.Value = core.ConfiguredRtspPort;
            _updating = false;
        }

        UpdateButtons();
    }

    internal void EnterPort(int port) => _portBox.Value = port;

    internal async Task SavePortAsync()
    {
        if (_shown is { Managed: true } core && core.ConfigError is null && (int)_portBox.Value == core.ConfiguredRtspPort)
        {
            // Không lưu lại cổng cũ: lưu là khởi động lại Core, máy đang xem bị ngắt
            Show(UiText.Get("VmsCore_PortUnchanged"), UiTheme.TextSecondary);
            return;
        }

        await RunAsync(UiOperation.VmsCoreManage, actor => _catalog.SetCoreRtspPortAsync((int)_portBox.Value, actor, CancellationToken.None), "VmsCore_PortSaved",
            () => _portEdited = false);
    }

    internal async Task RestartAsync()
    {
        if (_shown?.Status.State == VmsCoreState.Stopped)
        {
            Show(CameraFormat.CoreState(_shown), UiTheme.TextSecondary);
            return;
        }

        await RunAsync(UiOperation.VmsCoreManage, actor => _catalog.RestartCoreAsync(actor, CancellationToken.None), "VmsCore_Restarting");
    }

    private async Task RunAsync(UiOperation operation, Func<AdminUser, Task<CameraWriteResult>> action, string doneKey, Action? done = null)
    {
        if (_requireActor(operation) is not { } actor)
        {
            return;
        }

        _busy = true;
        UpdateButtons();
        try
        {
            var result = await action(actor);
            if (result.Succeeded)
            {
                done?.Invoke();
            }

            Show(result.Succeeded ? UiText.Get(doneKey) : string.Join("; ", CameraFormat.ProblemLines(result, _ => string.Empty)),
                result.Succeeded ? UiTheme.StatusOk : UiTheme.StatusAlarm);
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report("Cấu hình VMS Core", ex);
            Show(ex.Message, UiTheme.StatusAlarm);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed)
            {
                _shown = null;
                RefreshView();
            }
        }
    }

    private void Show(string text, Color color)
    {
        if (!IsDisposed)
        {
            _resultLabel.ForeColor = color;
            _resultLabel.Text = text;
        }
    }

    private void Set(string key, string text, Color color)
    {
        _rows[key].Value.Text = text;
        _rows[key].Value.ForeColor = color;
    }

    private void UpdateButtons()
    {
        // Dữ liệu mẫu: ẩn hẳn; còn lại chỉ tắt khi đang bận (nút tắt trên nền tối gần như mất chữ)
        var managed = _shown?.Managed == true;
        _portBox.ReadOnly = !managed;
        _saveButton.Visible = _restartButton.Visible = managed;
        _saveButton.Enabled = _restartButton.Enabled = !_busy;
    }
}
