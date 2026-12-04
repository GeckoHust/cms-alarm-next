using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Quản lý site (GD-02f): danh sách site (tên, mô tả, số thiết bị, số camera) với Thêm / Sửa / Xoá. Một cấp — cây nhiều cấp kiểu VMS làm sau.
/// Thao tác ghi đi qua hàm trang truyền vào (trang lo đăng nhập + gọi <see cref="IDeviceCatalog"/>); hàm trả null = huỷ đăng nhập.
/// Xoá site còn thiết bị hoặc camera bị danh mục từ chối (<see cref="DeviceIssue.SiteNotEmpty"/>) — hộp báo lỗi, không tự chuyển.
/// Site Local (GD-05g, <see cref="DeviceSite.IsLocal"/>) nếu có trong danh sách: Sửa được, không Xoá được; tên hiện kèm ★.
/// </summary>
internal sealed class SiteManagerDialog : DeviceDialogBase
{
    private readonly Func<IReadOnlyList<DeviceSite>> _load;
    private readonly Func<IReadOnlyDictionary<Guid, int>> _deviceCounts;
    private readonly Func<IReadOnlyDictionary<Guid, int>> _cameraCounts;
    private readonly Func<string, string, Task<DeviceWriteResult>?> _create;
    private readonly Func<DeviceSite, string, string, Task<DeviceWriteResult>?> _update;
    private readonly Func<DeviceSite, Task<DeviceWriteResult>?> _delete;
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Label _countLabel = UiGrid.Label();
    private readonly DataGridView _grid = UiGrid.Create(multiSelect: false);
    private IReadOnlyList<DeviceSite> _sites = [];
    private IReadOnlyDictionary<Guid, int> _counts = new Dictionary<Guid, int>();
    private IReadOnlyDictionary<Guid, int> _cameras = new Dictionary<Guid, int>();

    /// <param name="cameraCounts">Số camera của từng site (CAM-05).</param>
    public SiteManagerDialog(
        Func<IReadOnlyList<DeviceSite>> load,
        Func<IReadOnlyDictionary<Guid, int>> deviceCounts,
        Func<IReadOnlyDictionary<Guid, int>> cameraCounts,
        Func<string, string, Task<DeviceWriteResult>?> create,
        Func<DeviceSite, string, string, Task<DeviceWriteResult>?> update,
        Func<DeviceSite, Task<DeviceWriteResult>?> delete,
        IUiErrorReporter errors)
        : base(errors, new Size(640, 480))
    {
        _load = load;
        _deviceCounts = deviceCounts;
        _cameraCounts = cameraCounts;
        _create = create;
        _update = update;
        _delete = delete;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(520, 360);

        // Chỉ có nút Đóng: mỗi thao tác Thêm / Sửa / Xoá lưu ngay
        OkButton.Visible = false;
        UiTheme.StyleSecondary(_editButton);
        UiIcons.Set(_addButton, IconChar.Plus);
        UiIcons.Set(_editButton, IconChar.PenToSquare);
        UiIcons.Set(_deleteButton, IconChar.TrashCan);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, 8) };
        _countLabel.Margin = new Padding(14, 8, 0, 0);
        toolbar.Controls.AddRange([_addButton, _editButton, _deleteButton, _countLabel]);

        _grid.Columns.AddRange(UiGrid.Column("name", 33), UiGrid.Column("description", 39), UiGrid.Column("devices", 14), UiGrid.Column("cameras", 14));
        _grid.Columns["devices"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns["cameras"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditSelected();
            }
        };
        _grid.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                await DeleteSelectedAsync();
            }
            else if (e.KeyCode == Keys.F2)
            {
                e.Handled = true;
                EditSelected();
            }
        };
        Body.Controls.AddRange([_grid, toolbar]);

        _addButton.Click += (_, _) => AddSite();
        _editButton.Click += (_, _) => EditSelected();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync();
        Reload(null);
        Localize();
    }

    /// <summary>Nút Xoá đang bật (test).</summary>
    internal bool CanDelete => _deleteButton.Enabled;

    /// <summary>Sửa site (test gọi thẳng, bỏ qua hộp nhập).</summary>
    internal async Task<bool> UpdateAsync(DeviceSite site, string name, string description) =>
        await RunWriteAsync(() => _update(site, name, description), name);

    /// <summary>Số site đang hiện (test).</summary>
    internal int SiteCount => _sites.Count;

    /// <summary>Lỗi đang hiện (test).</summary>
    internal string ProblemText => ProblemLabel.Text;

    public override void Localize()
    {
        Text = UiText.Get("Site_Title");
        _addButton.Text = UiText.Get("Site_Add");
        _editButton.Text = UiText.Get("Dev_Edit");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _grid.Columns["name"]!.HeaderText = UiText.Get("Site_ColName");
        _grid.Columns["description"]!.HeaderText = UiText.Get("Site_ColDescription");
        _grid.Columns["devices"]!.HeaderText = UiText.Get("Site_ColDevices");
        _grid.Columns["cameras"]!.HeaderText = UiText.Get("Site_ColCameras");
        CancelButtonControl.Text = UiText.Get("Common_Close");
        _countLabel.Text = UiText.Format("Site_Count", _sites.Count);
        _grid.Invalidate();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_grid, this);
    }

    /// <summary>Thêm (test gọi thẳng, bỏ qua hộp nhập).</summary>
    internal async Task<bool> CreateAsync(string name, string description) =>
        await RunWriteAsync(() => _create(name, description), name);

    internal async Task<bool> DeleteAsync(DeviceSite site) => await RunWriteAsync(() => _delete(site), site.Name);

    internal void Select(Guid id)
    {
        var index = _sites.ToList().FindIndex(s => s.Id == id);
        if (index >= 0 && index < _grid.RowCount)
        {
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
        }

        // Đặt dòng bằng mã không phải lúc nào cũng phát SelectionChanged (vd chưa có handle) — cập nhật nút ngay
        UpdateButtons();
    }

    private DeviceSite? Selected =>
        _grid.CurrentCell is { RowIndex: var r } && r >= 0 && r < _sites.Count ? _sites[r] : null;

    private void Reload(Guid? select)
    {
        _sites = _load();
        _counts = _deviceCounts();
        _cameras = _cameraCounts();
        _grid.RowCount = _sites.Count;
        _grid.Invalidate();
        if (select is { } id)
        {
            Select(id);
        }

        _countLabel.Text = UiText.Format("Site_Count", _sites.Count);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _editButton.Enabled = Selected is not null;
        _deleteButton.Enabled = Selected is { IsLocal: false };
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
            "name" => site.IsLocal ? site.Name + " ★" : site.Name,
            "description" => site.Description,
            "cameras" => CountOf(_cameras, site).ToString(UiText.Culture),
            _ => CountOf(_counts, site).ToString(UiText.Culture),
        };
    }

    private static int CountOf(IReadOnlyDictionary<Guid, int> counts, DeviceSite site) => counts.TryGetValue(site.Id, out var count) ? count : 0;

    private void AddSite()
    {
        using var edit = new SiteEditDialog(null, _create, Errors);
        if (edit.ShowDialog(this) == DialogResult.OK)
        {
            ProblemLabel.Text = string.Empty;
            Reload(edit.SavedId);
        }
    }

    private void EditSelected()
    {
        if (Selected is not { } site)
        {
            return;
        }

        using var edit = new SiteEditDialog(site, (name, description) => _update(site, name, description), Errors);
        if (edit.ShowDialog(this) == DialogResult.OK)
        {
            ProblemLabel.Text = string.Empty;
        }

        // Kể cả khi lỗi "nơi khác đã sửa": nạp lại để lấy số phiên bản mới
        Reload(site.Id);
    }

    private async Task DeleteSelectedAsync()
    {
        // Site Local không xoá được (phím Delete cũng không)
        if (Selected is not { IsLocal: false } site)
        {
            return;
        }

        var (devices, cameras) = (CountOf(_counts, site), CountOf(_cameras, site));
        if (devices + cameras > 0)
        {
            // Báo trước, không gọi xoá: danh mục cũng từ chối (kể cả thiết bị / camera đã xoá mềm — số này chỉ đếm để báo)
            ProblemLabel.Text = UiText.Format("Site_DeleteBlocked", site.Name, devices, cameras);
            return;
        }

        var confirm = MessageBox.Show(this, UiText.Format("Site_DeleteConfirm", site.Name), UiText.Get("Site_Title"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        await DeleteAsync(site);
    }

    /// <summary>Ghi trực tiếp (xoá): thành công ⇒ nạp lại, giữ hộp mở; lỗi ⇒ hiện ở dòng lỗi.</summary>
    private async Task<bool> RunWriteAsync(Func<Task<DeviceWriteResult>?> action, string label)
    {
        ProblemLabel.Text = string.Empty;
        try
        {
            var task = action();
            if (task is null)
            {
                return false;
            }

            var result = await task;
            if (!result.Succeeded)
            {
                ShowProblems(result, _ => label);
                Reload(null);
                return false;
            }

            Reload(result.Ids.Count > 0 ? result.Ids[0] : null);
            return true;
        }
        catch (Exception ex)
        {
            Errors.Report(Text, ex);
            ProblemLabel.Text = ex.Message;
            return false;
        }
    }
}

/// <summary>Thêm / sửa một site: tên (bắt buộc, duy nhất) + mô tả. Bố cục gọn như hộp thiết bị.</summary>
internal sealed class SiteEditDialog : DeviceDialogBase
{
    private readonly DeviceSite? _site;
    private readonly Func<string, string, Task<DeviceWriteResult>?> _save;
    private readonly FormGrid _form = new();
    private readonly TextBox _nameBox = UiGrid.Input(300);
    private readonly TextBox _descriptionBox = UiGrid.Input(300);

    public SiteEditDialog(DeviceSite? site, Func<string, string, Task<DeviceWriteResult>?> save, IUiErrorReporter errors)
        : base(errors, new Size(480, 200), compact: true)
    {
        _site = site;
        _save = save;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        _nameBox.MaxLength = DeviceSite.MaxNameLength;
        _descriptionBox.MaxLength = DeviceSite.MaxDescriptionLength;
        _nameBox.Text = site?.Name ?? string.Empty;
        _descriptionBox.Text = site?.Description ?? string.Empty;

        _form.Section("Site_SecInfo");
        _form.Row();
        _form.Field("Site_ColName", _nameBox, span: 3, required: true);
        _form.Row();
        _form.Field("Site_ColDescription", _descriptionBox, span: 3);
        Body.Controls.Add(_form.Panel);
        AcceptButton = OkButton;
        OkButton.Click += async (_, _) => await RunAsync(() => TrackSaved(_save(_nameBox.Text, _descriptionBox.Text)), _ => _nameBox.Text.Trim());
        Localize();
    }

    /// <summary>Id site vừa lưu (thêm mới) — để danh sách chọn lại dòng.</summary>
    public Guid? SavedId { get; private set; }

    public override void Localize()
    {
        Text = _site is null ? UiText.Get("Site_Add") : UiText.Format("Site_EditTitle", _site.Name);
        _form.Localize();
        LocalizeButtons("Common_Save");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _nameBox;
    }

    private Task<DeviceWriteResult>? TrackSaved(Task<DeviceWriteResult>? save) => save is null ? null : TrackSavedAsync(save);

    private async Task<DeviceWriteResult> TrackSavedAsync(Task<DeviceWriteResult> save)
    {
        var result = await save;
        if (result.Succeeded && result.Ids.Count > 0)
        {
            SavedId = result.Ids[0];
        }

        return result;
    }
}
