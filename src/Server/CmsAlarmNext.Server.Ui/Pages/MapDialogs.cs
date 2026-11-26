using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Thêm / sửa bản đồ (MAP-04): tên, site, bản đồ cha, ảnh nền, ghi chú. Mục trên bản đồ giữ nguyên (sửa mục ở MAP-05). Ảnh chọn được kiểm cỡ, định dạng, số điểm ảnh và giải mã thử
/// trước khi gửi; lõi vẫn kiểm lại. Hàm lưu trả null (huỷ đăng nhập khi phiên hết hạn) ⇒ hộp vẫn mở, giữ nguyên mọi thứ đã nhập.
/// </summary>
internal sealed class MapEditDialog : DeviceDialogBase
{
    private readonly MapRow? _map;
    private readonly MapCatalogState _state;
    private readonly Func<MapDraft, MapImageChange, Task<CatalogWriteResult<MapProblem>>?> _save;
    private readonly FormGrid _form = new();
    private readonly TextBox _nameBox = UiGrid.Input(300);
    private readonly ComboBox _siteBox = UiGrid.Combo(300);
    private readonly ComboBox _parentBox = UiGrid.Combo(300);
    private readonly TextBox _noteBox = UiGrid.Input(300);
    private readonly Label _imageLabel = UiGrid.Label();
    private readonly Label _imageWarning = UiGrid.Label();
    private readonly Button _chooseImageButton = UiGrid.Button();
    private readonly Button _removeImageButton = UiGrid.Button();
    private readonly CheckBox _linkBox = UiGrid.Check();
    private readonly bool _offerLink;
    private MapImageChange _image = MapImageChange.Keep;
    private (int Width, int Height, MapImageFormat Format, long Bytes)? _newImage;

    /// <param name="defaults">Thêm mới: site và bản đồ cha gợi ý. Sửa: bỏ qua.</param>
    /// <param name="save">null = huỷ đăng nhập, hộp vẫn mở.</param>
    /// <param name="offerLink">Thêm bản đồ con nhanh: có ô "Đặt liên kết lên bản đồ cha" (mặc định bật).</param>
    public MapEditDialog(
        MapRow? map,
        MapDraft defaults,
        MapCatalogState state,
        IReadOnlyList<DeviceSite> sites,
        Func<MapDraft, MapImageChange, Task<CatalogWriteResult<MapProblem>>?> save,
        IUiErrorReporter errors,
        bool offerLink = false)
        : base(errors, new Size(560, 360), compact: true)
    {
        _map = map;
        _offerLink = offerLink && map is null;
        _state = state;
        _save = save;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        UiTheme.StyleSecondary(_chooseImageButton);
        UiTheme.StyleSecondary(_removeImageButton);
        UiIcons.Set(_chooseImageButton, IconChar.Image);
        UiIcons.Set(_removeImageButton, IconChar.Xmark);
        _nameBox.MaxLength = MapDraft.MaxNameLength;
        _noteBox.MaxLength = MapDraft.MaxNoteLength;
        var settings = map?.Settings ?? defaults;
        _nameBox.Text = settings.Name;
        _noteBox.Text = settings.Note;
        SitePicker.Fill(_siteBox, sites, settings.SiteId);
        FillParents(settings.ParentId);
        _imageWarning.ForeColor = UiTheme.StatusTrouble;

        _form.Section("Dev_SecInfo");
        _form.Row();
        _form.Field("MapField_Name", _nameBox, span: 3, required: true);
        _form.Row();
        _form.Field("MapField_Site", _siteBox, span: 3);
        _form.Row();
        _form.Field("MapField_Parent", _parentBox, span: 3);
        if (_offerLink)
        {
            _form.Row();
            _linkBox.Checked = true;
            _form.Full(_linkBox);
            _parentBox.SelectedIndexChanged += (_, _) => _linkBox.Enabled = SelectedParent is not null;
            _linkBox.Enabled = SelectedParent is not null;
        }
        _form.Section("Map_SecImage");
        _form.Row();
        _imageLabel.MaximumSize = new Size(400, 0);
        _form.Full(_imageLabel);
        _form.Row();
        var imageButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.CardBackground };
        imageButtons.Controls.AddRange([_chooseImageButton, _removeImageButton]);
        _form.Full(imageButtons);
        _form.Row();
        _imageWarning.MaximumSize = new Size(400, 0);
        _form.Full(_imageWarning);
        _form.Section("Dev_SecOther");
        _form.Row();
        _form.Field("MapField_Note", _noteBox, span: 3);
        Body.Controls.Add(_form.Panel);

        AcceptButton = OkButton;
        _chooseImageButton.Click += (_, _) => ChooseImage();
        _removeImageButton.Click += (_, _) => RemoveImage();
        OkButton.Click += async (_, _) => await SaveAsync();
        Localize();
    }

    /// <summary>Bản đồ vừa lưu.</summary>
    public Guid? SavedId { get; private set; }

    internal string ProblemText => ProblemLabel.Text;

    internal string ImageText => _imageLabel.Text;

    internal string ImageWarningText => _imageWarning.Text;

    internal ComboBox ParentBox => _parentBox;

    internal CheckBox LinkBox => _linkBox;

    /// <summary>Lưu xong thì đặt liên kết lên bản đồ cha: chỉ khi thêm bản đồ con nhanh, có chọn cha và để tích.</summary>
    public bool PlaceLink => _offerLink && _linkBox.Checked && SavedParent is not null;

    /// <summary>Bản đồ cha lúc bấm Lưu.</summary>
    public Guid? SavedParent { get; private set; }

    private Guid? SelectedParent => (_parentBox.SelectedItem as SitePicker.Item)?.Id;

    internal TextBox NameBox => _nameBox;

    public override void Localize()
    {
        Text = _map is null ? UiText.Get(_offerLink ? "Map_AddChild" : "Op_MapAdd") : UiText.Format("Map_EditTitle", _map.Settings.Name);
        _form.Localize();
        _chooseImageButton.Text = UiText.Get("Map_ChooseImage");
        _linkBox.Text = UiText.Get("Map_PlaceLink");
        _removeImageButton.Text = UiText.Get("Map_RemoveImage");
        if (_parentBox.Items.Count > 0 && _parentBox.Items[0] is SitePicker.Item { Id: null })
        {
            _parentBox.Items[0] = new SitePicker.Item(null, UiText.Get("Map_NoParent"));
        }

        UpdateImageText();
        LocalizeButtons("Common_Save");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _nameBox;
    }

    /// <summary>Kiểm và nhận nội dung tệp ảnh (nút "Chọn ảnh"; test gọi thẳng). false = ảnh bị từ chối, lý do ở dòng lỗi.</summary>
    internal bool SetImage(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ProblemLabel.Text = string.Empty;
        if (MapRules.CheckImage(data, out _) is { } problem)
        {
            ProblemLabel.Text = MapFormat.Problem(problem);
            FitHeightToContent();
            return false;
        }

        // Đầu tệp đúng chưa đủ: giải mã thử (tệp hỏng giữa chừng), lấy kích thước sau khi xoay theo hướng chụp
        SizeF size;
        try
        {
            using var decoded = MapBackground.Load(data);
            size = decoded.Size;
        }
        catch (InvalidDataException)
        {
            ProblemLabel.Text = MapFormat.Problem(new MapProblem(MapIssue.ImageUnsupported, MapField.Image));
            FitHeightToContent();
            return false;
        }

        _image = MapImageChange.Replace(data);
        _newImage = ((int)size.Width, (int)size.Height, ImageHeader.Read(data)!.Value.Format, data.LongLength);
        UpdateImageText();
        return true;
    }

    internal void RemoveImage()
    {
        _image = _map?.Settings.Image is null ? MapImageChange.Keep : MapImageChange.Remove;
        _newImage = null;
        UpdateImageText();
    }

    internal Task SaveAsync() => RunAsync(() => Track(_save(Read(), _image)), r => r.Succeeded, r =>
    {
        ShowProblemLines(MapFormat.ProblemLines(r));
        FitHeightToContent();
    });

    private MapDraft Read()
    {
        var parent = SelectedParent;
        SavedParent = parent;
        var current = _map?.Settings;
        return new MapDraft(_nameBox.Text, SitePicker.Selected(_siteBox), parent, current?.SortOrder ?? 0, _noteBox.Text, current?.Image, current?.Items ?? []);
    }

    // Bản đồ cha: mọi bản đồ trừ chính nó và con cháu của nó (thành vòng — lõi cũng chặn)
    private void FillParents(Guid? selected)
    {
        _parentBox.BeginUpdate();
        _parentBox.Items.Clear();
        _parentBox.Items.Add(new SitePicker.Item(null, UiText.Get("Map_NoParent")));
        var tree = new MapTree(_state);
        foreach (var map in Flatten(tree, tree.Roots, 0))
        {
            if (_map is null || !MapTree.WouldCycle(_state, _map.Id, map.Row.Id))
            {
                _parentBox.Items.Add(new SitePicker.Item(map.Row.Id, new string(' ', map.Depth * 3) + map.Row.Settings.Name));
            }
        }

        if (selected is { } id && !_state.Maps.ContainsKey(id))
        {
            _parentBox.Items.Add(new SitePicker.Item(id, UiText.Get("Map_ParentMissing")));
        }

        _parentBox.EndUpdate();
        SitePicker.Select(_parentBox, selected);
    }

    private static IEnumerable<(MapRow Row, int Depth)> Flatten(MapTree tree, IEnumerable<MapRow> maps, int depth)
    {
        foreach (var map in maps)
        {
            yield return (map, depth);
            foreach (var child in Flatten(tree, tree.Children(map.Id), depth + 1))
            {
                yield return child;
            }
        }
    }

    private void ChooseImage()
    {
        using var dialog = new OpenFileDialog
        {
            Title = UiText.Get("Map_ChooseImage"),
            Filter = UiText.Get("Map_ImageFilter") + "|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            // Quá cỡ thì không đọc cả tệp vào bộ nhớ
            if (new FileInfo(dialog.FileName).Length > MapImageInfo.MaxBytes)
            {
                ProblemLabel.Text = MapFormat.Problem(new MapProblem(MapIssue.ImageTooLarge, MapField.Image));
                FitHeightToContent();
                return;
            }

            SetImage(File.ReadAllBytes(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Errors.Report(Text, ex);
            ProblemLabel.Text = ex.Message;
        }
    }

    private void UpdateImageText()
    {
        var old = _map?.Settings.Image;
        (_imageLabel.Text, _removeImageButton.Enabled) = (_image.Action, _newImage, old) switch
        {
            (MapImageAction.Replace, { } n, _) => (UiText.Format("Map_ImageNew", MapFormat.Image(n.Width, n.Height, n.Format, n.Bytes)), true),
            (MapImageAction.Remove, _, _) => (UiText.Get("Map_ImageRemoved"), false),
            (_, _, { } o) => (MapFormat.Image(o.Width, o.Height, o.Format, o.ByteLength), true),
            _ => (UiText.Get("Map_ImageNone"), false),
        };

        // Thay ảnh khác tỉ lệ khi bản đồ đã có mục: vị trí lưu theo tỉ lệ ảnh nên biểu tượng có thể lệch
        _imageWarning.Text = _newImage is { } image && old is not null && _map is { Settings.Items.Count: > 0 }
            && Math.Abs(((double)image.Width / image.Height) - ((double)old.Width / old.Height)) > 0.01
                ? UiText.Get("Map_ImageAspectWarning")
                : string.Empty;
        _imageWarning.Visible = _imageWarning.Text.Length > 0;
        if (IsHandleCreated)
        {
            // Dòng cảnh báo hiện / ẩn sau khi mở hộp: co lại chiều cao, không che ô Ghi chú
            FitHeightToContent();
        }
    }

    private Task<CatalogWriteResult<MapProblem>>? Track(Task<CatalogWriteResult<MapProblem>>? save) => save is null ? null : TrackAsync(save);

    private async Task<CatalogWriteResult<MapProblem>> TrackAsync(Task<CatalogWriteResult<MapProblem>> save)
    {
        var result = await save;
        if (result.Succeeded && result.Ids.Count > 0)
        {
            SavedId = result.Ids[0];
        }

        return result;
    }
}
