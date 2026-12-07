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
/// Thêm / sửa bản đồ (MAP-04): tên, site, bản đồ cha, ảnh nền, ghi chú. Bản đồ GIS (GIS-03b): không có ảnh nền, thay bằng khung mặc định (tâm "vĩ độ, kinh độ", zoom mặc định,
/// zoom tối đa); loại bản đồ lấy theo <c>defaults</c> khi thêm, không đổi khi sửa. Mục trên bản đồ giữ nguyên (sửa mục ở MAP-05). Ảnh chọn được kiểm cỡ, định dạng, số điểm ảnh và giải mã thử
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
    private readonly bool _geo;
    private readonly Func<GeoView?>? _currentView;
    private readonly TextBox _centerBox = UiGrid.Input(300);
    private readonly IntBox _zoomBox = UiGrid.Number(GeoView.MinZoom, GeoView.MaxZoomLimit, 80);
    private readonly IntBox _maxZoomBox = UiGrid.Number(GeoView.MinZoom, GeoView.MaxZoomLimit, 80);
    private readonly Button _useViewButton = UiGrid.Button();
    private readonly ComboBox _basemapBox = UiGrid.Combo(300);
    private MapImageChange _image = MapImageChange.Keep;
    private (int Width, int Height, MapImageFormat Format, long Bytes)? _newImage;

    /// <param name="defaults">Thêm mới: site và bản đồ cha gợi ý. Sửa: bỏ qua.</param>
    /// <param name="save">null = huỷ đăng nhập, hộp vẫn mở.</param>
    /// <param name="offerLink">Thêm bản đồ con nhanh: có ô "Đặt liên kết lên bản đồ cha" (mặc định bật).</param>
    /// <param name="currentView">Bản đồ GIS đang xem trên trang: khung đang xem (nút "Lấy khung đang xem"); null = không có nút.</param>
    public MapEditDialog(
        MapRow? map,
        MapDraft defaults,
        MapCatalogState state,
        IReadOnlyList<DeviceSite> sites,
        Func<MapDraft, MapImageChange, Task<CatalogWriteResult<MapProblem>>?> save,
        IUiErrorReporter errors,
        bool offerLink = false,
        Func<GeoView?>? currentView = null)
        : base(errors, new Size(560, 360), compact: true)
    {
        _map = map;
        _geo = (map?.Settings ?? defaults).Kind == MapKind.Geo;
        _currentView = _geo ? currentView : null;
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
        if (_geo)
        {
            AddGeoView(settings.DefaultView ?? GeoView.Vietnam, settings.Basemap ?? GeoBasemap.GoogleMap);
        }
        else
        {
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
        }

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

    internal TextBox CenterBox => _centerBox;

    internal IntBox ZoomBox => _zoomBox;

    internal IntBox MaxZoomBox => _maxZoomBox;

    internal Button UseViewButton => _useViewButton;

    public override void Localize()
    {
        Text = _map is null ? UiText.Get(_offerLink ? "Map_AddChild" : "Op_MapAdd") : UiText.Format("Map_EditTitle", _map.Settings.Name);
        _form.Localize();
        _chooseImageButton.Text = UiText.Get("Map_ChooseImage");
        _linkBox.Text = UiText.Get("Map_PlaceLink");
        _removeImageButton.Text = UiText.Get("Map_RemoveImage");
        _useViewButton.Text = UiText.Get("Map_GeoUseCurrentView");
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

    internal Task SaveAsync()
    {
        GeoView? view = null;
        if (_geo && !TryReadView(out view))
        {
            // Tâm gõ sai: báo ngay, không gửi (lõi chỉ thấy số, không thấy chữ đã gõ)
            ProblemLabel.Text = UiText.Get("Map_GeoCenterInvalid");
            FitHeightToContent();
            return Task.CompletedTask;
        }

        return RunAsync(() => Track(_save(Read(view), _geo ? MapImageChange.Keep : _image)), r => r.Succeeded, r =>
        {
            ShowProblemLines(MapFormat.ProblemLines(r));
            FitHeightToContent();
        });
    }

    /// <summary>Nút "Lấy khung đang xem" (test gọi thẳng): tâm + zoom (làm tròn — ô nền nét ở mức nguyên) của bản đồ GIS đang xem.</summary>
    internal void UseCurrentView()
    {
        if (_currentView?.Invoke() is not { } view)
        {
            return;
        }

        _centerBox.Text = GeoText.Format(view.Latitude, view.Longitude);
        _zoomBox.Value = Math.Clamp((int)Math.Round(view.Zoom), GeoView.MinZoom, GeoView.MaxZoomLimit);
    }

    private MapDraft Read(GeoView? view)
    {
        var parent = SelectedParent;
        SavedParent = parent;
        // Sửa: giữ mọi thứ hộp không hiện (loại, mục, ảnh, thứ tự); thêm: bản nháp mới đúng loại
        var current = _map?.Settings ?? (_geo ? MapDraft.CreateGeo(string.Empty) : MapDraft.Create(string.Empty));
        var draft = current with { Name = _nameBox.Text, SiteId = SitePicker.Selected(_siteBox), ParentId = parent, Note = _noteBox.Text };
        return view is null ? draft : draft with { DefaultView = view, Basemap = SelectedBasemap };
    }

    /// <summary>Nền đang chọn trong hộp (VMC-2; test đặt / đọc).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal GeoBasemap SelectedBasemap
    {
        get => _basemapBox.SelectedItem is BasemapItem item ? item.Value : GeoBasemap.GoogleMap;
        set => _basemapBox.SelectedItem = _basemapBox.Items.OfType<BasemapItem>().FirstOrDefault(i => i.Value == value);
    }

    private void AddGeoView(GeoView view, GeoBasemap basemap)
    {
        _form.Section("Map_SecGeoView");
        _form.Row();
        // Nền theo bản đồ (VMC-2, như VMSPro): Google mặc định; Map Server chưa có địa chỉ thì trang vẽ Google
        foreach (var value in Enum.GetValues<GeoBasemap>())
        {
            _basemapBox.Items.Add(new BasemapItem(value, MapPage.BasemapName(value)));
        }

        SelectedBasemap = basemap;
        _form.Field("Map_GeoBasemap", _basemapBox, span: 3);
        _form.Row();
        _form.Field("Map_GeoCenter", _centerBox, span: 3, required: true);
        _form.Row();
        _form.Field("Map_GeoZoomDefault", _zoomBox);
        _form.Field("Map_GeoMaxZoom", _maxZoomBox, column: 2);
        _centerBox.Text = GeoText.Format(view.Latitude, view.Longitude);
        _zoomBox.Value = Math.Clamp((int)Math.Round(view.Zoom), GeoView.MinZoom, GeoView.MaxZoomLimit);
        _maxZoomBox.Value = view.MaxZoom;
        if (_currentView is not null)
        {
            _form.Row();
            UiTheme.StyleSecondary(_useViewButton);
            UiIcons.Set(_useViewButton, IconChar.Crosshairs);
            _form.Full(_useViewButton);
            _useViewButton.Click += (_, _) => UseCurrentView();
        }
    }

    private bool TryReadView(out GeoView? view)
    {
        view = null;
        if (!GeoText.TryParse(_centerBox.Text, out var latitude, out var longitude) || !_zoomBox.IsTextAccepted || !_maxZoomBox.IsTextAccepted)
        {
            return false;
        }

        // Zoom mặc định > zoom tối đa: để lõi báo (GeoViewInvalid), không tự sửa số người dùng gõ
        view = new GeoView(latitude, longitude, (double)_zoomBox.Value, (int)_maxZoomBox.Value);
        return true;
    }

    private sealed record BasemapItem(GeoBasemap Value, string Text)
    {
        public override string ToString() => Text;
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
