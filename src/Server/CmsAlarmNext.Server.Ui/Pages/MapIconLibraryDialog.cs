using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Thư viện icon tự thêm của bản đồ (MAP-05): thêm PNG (≤ 128 px, ≤ 128 KB — kiểm trước khi gửi, lõi kiểm lại), xoá (đang dùng thì nêu số chỗ; mục dùng nó về icon mặc định). Mỗi thao tác lưu
/// ngay qua hàm trang truyền vào (trang lo đăng nhập); hàm trả null = huỷ đăng nhập.
/// </summary>
internal sealed class MapIconLibraryDialog : DeviceDialogBase
{
    private readonly Func<MapCatalogState> _state;
    private readonly Func<string, byte[], Task<CatalogWriteResult<MapProblem>>?> _add;
    private readonly Func<Guid, Task<CatalogWriteResult<MapProblem>>?> _delete;
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly ListView _list = new();
    private readonly ImageList _images = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(32, 32) };

    public MapIconLibraryDialog(
        Func<MapCatalogState> state,
        Func<string, byte[], Task<CatalogWriteResult<MapProblem>>?> add,
        Func<Guid, Task<CatalogWriteResult<MapProblem>>?> delete,
        IUiErrorReporter errors)
        : base(errors, new Size(460, 420))
    {
        _state = state;
        _add = add;
        _delete = delete;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(380, 300);
        OkButton.Visible = false;
        UiIcons.Set(_addButton, IconChar.Plus);
        UiIcons.Set(_deleteButton, IconChar.TrashCan);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, 8) };
        toolbar.Controls.AddRange([_addButton, _deleteButton]);
        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.SmallImageList = _images;
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = UiTheme.InputBackground;
        _list.ForeColor = UiTheme.TextPrimary;
        _list.Columns.Add(string.Empty, 260);
        _list.Columns.Add(string.Empty, 120);
        _list.SelectedIndexChanged += (_, _) => _deleteButton.Enabled = _list.Items.Cast<ListViewItem>().Any(i => i.Selected);
        Body.Controls.AddRange([_list, toolbar]);
        _addButton.Click += async (_, _) => await ChooseAndAddAsync();
        _deleteButton.Click += async (_, _) => await DeleteSelectedAsync(confirm: true);
        Reload();
        Localize();
    }

    internal int IconCount => _list.Items.Count;

    internal string ProblemText => ProblemLabel.Text;

    public override void Localize()
    {
        Text = UiText.Get("Op_MapIcons");
        _addButton.Text = UiText.Get("Map_IconAdd");
        _deleteButton.Text = UiText.Get("Dev_Delete");
        _list.Columns[0].Text = UiText.Get("Map_IconName");
        _list.Columns[1].Text = UiText.Get("Map_IconUses");
        CancelButtonControl.Text = UiText.Get("Common_Close");
        Reload();
    }

    /// <summary>Kiểm rồi thêm (nút "Thêm icon"; test gọi thẳng). false = bị từ chối, lý do ở dòng lỗi.</summary>
    internal async Task<bool> AddAsync(string name, byte[] png)
    {
        ProblemLabel.Text = string.Empty;
        if (MapIconImage.TryCreate(png) is null)
        {
            ProblemLabel.Text = MapFormat.Problem(new MapProblem(MapIssue.IconImageInvalid));
            return false;
        }

        return await WriteAsync(() => _add(name, png));
    }

    internal async Task<bool> DeleteSelectedAsync(bool confirm)
    {
        // Duyệt Items: khi danh sách chưa có handle SelectedItems luôn rỗng
        if (_list.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Selected)?.Tag is not Guid id || _state().Icons.GetValueOrDefault(id) is not { } icon)
        {
            return false;
        }

        var uses = _state().CountIconUses(id);
        if (confirm && MessageBox.Show(this, UiText.Format("Map_IconDeleteConfirm", icon.Name, uses), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return false;
        }

        return await WriteAsync(() => _delete(id));
    }

    internal void Select(Guid id)
    {
        foreach (ListViewItem item in _list.Items)
        {
            item.Selected = item.Tag is Guid tag && tag == id;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _images.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task ChooseAndAddAsync()
    {
        using var dialog = new OpenFileDialog { Title = UiText.Get("Map_IconAdd"), Filter = UiText.Get("Map_IconFilter") + "|*.png", CheckFileExists = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            // Quá cỡ thì không đọc cả tệp
            var info = new FileInfo(dialog.FileName);
            if (info.Length > MapIconImage.MaxBytes)
            {
                ProblemLabel.Text = MapFormat.Problem(new MapProblem(MapIssue.IconImageInvalid));
                return;
            }

            var name = Path.GetFileNameWithoutExtension(info.Name);
            await AddAsync(name.Length > MapIconRow.MaxNameLength ? name[..MapIconRow.MaxNameLength] : name, File.ReadAllBytes(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Errors.Report(Text, ex);
            ProblemLabel.Text = ex.Message;
        }
    }

    private async Task<bool> WriteAsync(Func<Task<CatalogWriteResult<MapProblem>>?> write)
    {
        ProblemLabel.Text = string.Empty;
        try
        {
            if (write() is not { } task)
            {
                return false;
            }

            var result = await task;
            if (IsDisposed)
            {
                return result.Succeeded;
            }

            Reload();
            if (!result.Succeeded)
            {
                ProblemLabel.Text = string.Join(Environment.NewLine, MapFormat.ProblemLines(result));
                return false;
            }

            if (result.Ids.Count > 0)
            {
                Select(result.Ids[0]);
            }

            return true;
        }
        catch (Exception ex)
        {
            Errors.Report(Text, ex);
            ProblemLabel.Text = ex.Message;
            return false;
        }
    }

    private void Reload()
    {
        var state = _state();
        _list.BeginUpdate();
        _list.Items.Clear();
        _images.Images.Clear();
        foreach (var icon in state.Icons.Values.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var index = -1;
            try
            {
                using var stream = new MemoryStream(icon.Image.Data.ToArray(), writable: false);
                using var decoded = Image.FromStream(stream);
                _images.Images.Add(new Bitmap(decoded, _images.ImageSize));
                index = _images.Images.Count - 1;
            }
            catch (ArgumentException)
            {
                // Icon hỏng: vẫn liệt kê để xoá được
            }

            _list.Items.Add(new ListViewItem([icon.Name, UiFormat.Number(state.CountIconUses(icon.Id))], index) { Tag = icon.Id });
        }

        _list.EndUpdate();
        _deleteButton.Enabled = _list.Items.Cast<ListViewItem>().Any(i => i.Selected);
    }
}
