using System.Globalization;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.MapView.Editing;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Một dòng "Cần xem lại" đã thành chữ; <see cref="Item"/> null = cả bản đồ.</summary>
internal sealed record MapReviewLine(string Text, SceneKey? Item)
{
    public override string ToString() => Text;
}

/// <summary>
/// Khung phải của chế độ Sửa bản đồ (MAP-05): tab "Chưa đặt lên bản đồ" (lọc site, tìm, chọn nhiều, kéo thả hoặc đặt theo lưới) và tab "Thuộc tính" (icon, cỡ, nhãn, hàng rào, căn), dưới cùng là
/// "Cần xem lại". Chỉ gọi lệnh của <see cref="MapEditor"/>; trang lo dữ liệu, lưu, đăng nhập. Control cố định, chỉ đổi nội dung.
/// </summary>
internal sealed class MapEditPanel : Panel
{
    private static readonly double[] FontSizes = [5, 6, 6.75, 8, 9, 10, 12, 14, 16, 18, 20, 24];

    private readonly TabHeader _unplacedTab = new();
    private readonly TabHeader _propertiesTab = new();
    private readonly Panel _unplacedPage = new() { Dock = DockStyle.Fill };
    private readonly Panel _propertiesPage = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _siteBox = UiGrid.Combo(200);
    private readonly TextBox _searchBox = UiGrid.Input(200);
    private readonly ListView _list = new();
    private readonly Label _unplacedNote = UiGrid.Label();
    private readonly Button _placeButton = UiGrid.Primary();
    private readonly Label _selectionLabel = UiGrid.Label(secondary: false);
    private readonly ComboBox _iconBox = UiGrid.Combo(200);
    private readonly IntBox _iconSizeBox = UiGrid.Number(MapLimits.MinIconSize, MapLimits.MaxIconSize, 80);
    private readonly CheckBox _labelHiddenBox = UiGrid.Check();
    private readonly ComboBox _fontBox = UiGrid.Combo(80);
    private readonly Button _resetLabelButton = UiGrid.Button();
    private readonly Button _drawFenceButton = UiGrid.Button();
    private readonly Button _removeFenceButton = UiGrid.Button();
    private readonly IntBox _fenceWidthBox = UiGrid.Number(MapLimits.MinFenceWidth, MapLimits.MaxFenceWidth, 80);
    private readonly CheckBox _coneBox = UiGrid.Check();
    private readonly IntBox _directionBox = UiGrid.Number(0, 359, 80);
    private readonly IntBox _viewAngleBox = UiGrid.Number(MapLimits.MinViewAngle, MapLimits.MaxViewAngle, 80);
    private readonly TextBox _latLonBox = UiGrid.Input(200);
    private readonly Label _latLonLabel;
    private readonly Label _alignLabel = UiGrid.Label();
    private readonly List<(Button Button, AlignMode? Mode, bool Horizontal)> _alignButtons = [];
    private readonly Label _reviewTitle = UiGrid.Label(secondary: false);
    private readonly ListBox _reviewList = new();
    private readonly List<(Label Label, string Key)> _texts = [];
    private MapEditor? _editor;
    private IReadOnlyList<MapCandidate> _candidates = [];
    private bool _updating;
    private bool _geo;
    private SceneKey? _latLonKey;
    private string _latLonShown = string.Empty;

    public MapEditPanel()
    {
        Width = 300;
        BackColor = UiTheme.CardBackground;
        Padding = new Padding(10, 6, 10, 8);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        _unplacedTab.BackColor = _propertiesTab.BackColor = UiTheme.CardBackground;
        tabs.Controls.AddRange([_unplacedTab, _propertiesTab]);
        _unplacedTab.Click += (_, _) => ShowProperties(false);
        _propertiesTab.Click += (_, _) => ShowProperties(true);

        // Tab "Chưa đặt"
        _siteBox.Dock = DockStyle.Top;
        _searchBox.Dock = DockStyle.Top;
        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.HeaderStyle = ColumnHeaderStyle.None;
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = UiTheme.InputBackground;
        _list.ForeColor = UiTheme.TextPrimary;
        _list.Columns.Add(string.Empty, 270);
        _list.ShowItemToolTips = true;
        _unplacedNote.Dock = DockStyle.Bottom;
        _unplacedNote.AutoSize = true;
        _unplacedNote.MaximumSize = new Size(270, 0);
        _unplacedNote.Padding = new Padding(0, 4, 0, 4);
        _placeButton.Dock = DockStyle.Bottom;
        UiIcons.Set(_placeButton, IconChar.LocationDot);
        _unplacedPage.Controls.AddRange([_list, Spacer(), _searchBox, Spacer(), _siteBox, _unplacedNote, _placeButton]);
        _siteBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_updating)
            {
                RefreshCandidates();
            }
        };
        _searchBox.TextChanged += (_, _) => RefreshCandidates();
        _list.ItemDrag += (_, _) =>
        {
            var keys = SelectedKeys();
            if (keys.Length > 0)
            {
                _list.DoDragDrop(new DataObject(typeof(SceneKey[]).FullName!, keys), DragDropEffects.Copy);
            }
        };
        _list.SelectedIndexChanged += (_, _) => _placeButton.Enabled = SelectedKeys().Length > 0;
        _list.DoubleClick += (_, _) => PlaceSelected();
        _placeButton.Click += (_, _) => PlaceSelected();

        // Tab "Thuộc tính"
        var props = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.CardBackground };
        props.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        props.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _selectionLabel.Margin = new Padding(0, 6, 0, 8);
        AddWide(props, _selectionLabel);
        _latLonLabel = AddRow(props, "Map_PropLatLon", _latLonBox);
        AddRow(props, "Map_PropIcon", _iconBox);
        AddRow(props, "Map_PropIconSize", _iconSizeBox);
        AddRow(props, "Map_PropFontSize", _fontBox);
        _labelHiddenBox.Margin = new Padding(0, 4, 0, 4);
        AddWide(props, _labelHiddenBox);
        AddWide(props, _resetLabelButton);
        AddRow(props, "Map_PropFenceWidth", _fenceWidthBox);
        AddWide(props, Flow(_drawFenceButton, _removeFenceButton));
        // Hướng camera (MAP-07): chỉ camera; kéo tay cầm ở đầu nón trên bản đồ cũng đổi hướng
        _coneBox.Margin = new Padding(0, 8, 0, 4);
        AddWide(props, _coneBox);
        AddRow(props, "Map_PropDirection", _directionBox);
        AddRow(props, "Map_PropViewAngle", _viewAngleBox);
        _alignLabel.Margin = new Padding(0, 10, 0, 2);
        AddWide(props, _alignLabel);
        var align = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(280, 0), BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        foreach (var (mode, icon) in new (AlignMode?, IconChar)[]
        {
            (AlignMode.Left, IconChar.AlignLeft), (AlignMode.CenterX, IconChar.AlignCenter), (AlignMode.Right, IconChar.AlignRight),
            (AlignMode.Top, IconChar.ArrowUp), (AlignMode.CenterY, IconChar.GripLines), (AlignMode.Bottom, IconChar.ArrowDown),
            (null, IconChar.ArrowsLeftRight), (null, IconChar.ArrowsUpDown),
        })
        {
            var button = UiGrid.Button();
            UiTheme.StyleSecondary(button);
            UiIcons.Set(button, icon);
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(34, 0);
            var horizontal = icon == IconChar.ArrowsLeftRight;
            _alignButtons.Add((button, mode, horizontal));
            button.Click += (_, _) => _ = mode is { } m ? _editor?.Align(m) : _editor?.Distribute(horizontal);
            align.Controls.Add(button);
        }

        AddWide(props, align);
        _propertiesPage.Controls.Add(props);
        foreach (var button in new[] { _resetLabelButton, _drawFenceButton, _removeFenceButton })
        {
            UiTheme.StyleSecondary(button);
        }

        UiIcons.Set(_resetLabelButton, IconChar.RotateLeft);
        UiIcons.Set(_drawFenceButton, IconChar.DrawPolygon);
        UiIcons.Set(_removeFenceButton, IconChar.Xmark);
        foreach (var size in FontSizes)
        {
            _fontBox.Items.Add(size.ToString("0.##", CultureInfo.CurrentCulture));
        }

        _iconBox.SelectedIndexChanged += (_, _) => Apply(e => (_iconBox.SelectedItem as IconChoice) is { } icon && e.SetIcon(icon.Key));
        _iconSizeBox.ValueChanged += (_, _) => Apply(e => _iconSizeBox.IsTextAccepted && e.SetIconSize((int)_iconSizeBox.Value));
        _fontBox.SelectedIndexChanged += (_, _) => Apply(e => _fontBox.SelectedIndex >= 0 && e.SetLabelFontSize(FontSizes[_fontBox.SelectedIndex]));
        _labelHiddenBox.CheckedChanged += (_, _) => Apply(e => e.SetLabelHidden(_labelHiddenBox.Checked));
        _fenceWidthBox.ValueChanged += (_, _) => Apply(e => _fenceWidthBox.IsTextAccepted && e.SetFenceWidth((int)_fenceWidthBox.Value));
        _coneBox.CheckedChanged += (_, _) => Apply(e => e.SetCone(_coneBox.Checked));
        _directionBox.ValueChanged += (_, _) => Apply(e => _directionBox.IsTextAccepted && e.SetConeDirection((int)_directionBox.Value));
        _viewAngleBox.ValueChanged += (_, _) => Apply(e => _viewAngleBox.IsTextAccepted && e.SetConeViewAngle((int)_viewAngleBox.Value));
        _latLonBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ApplyLatLon();
            }
        };
        _latLonBox.Leave += (_, _) => ApplyLatLon();
        _latLonBox.TextChanged += (_, _) => _latLonBox.ForeColor = UiTheme.TextPrimary;
        _resetLabelButton.Click += (_, _) => _editor?.ResetLabels();
        _removeFenceButton.Click += (_, _) => _editor?.RemoveFences();
        _drawFenceButton.Click += (_, _) => DrawFenceRequested?.Invoke(this, EventArgs.Empty);

        // Cần xem lại
        _reviewList.Dock = DockStyle.Bottom;
        _reviewList.Height = 110;
        _reviewList.BorderStyle = BorderStyle.None;
        _reviewList.BackColor = UiTheme.InputBackground;
        _reviewList.ForeColor = UiTheme.StatusTrouble;
        _reviewList.HorizontalScrollbar = true;
        _reviewList.SelectedIndexChanged += (_, _) =>
        {
            if (_reviewList.SelectedItem is MapReviewLine { Item: { } key })
            {
                _editor?.SelectOnly(key);
            }
        };
        _reviewTitle.Dock = DockStyle.Bottom;
        _reviewTitle.Padding = new Padding(0, 8, 0, 2);

        Controls.Add(_propertiesPage);
        Controls.Add(_unplacedPage);
        Controls.Add(_reviewTitle);
        Controls.Add(_reviewList);
        Controls.Add(tabs);
        // Thứ tự Dock: danh sách xem lại dưới cùng, tiêu đề ngay trên nó
        Controls.SetChildIndex(_reviewList, Controls.Count - 1);
        ShowProperties(false);
    }

    /// <summary>Bấm "Vẽ hàng rào" (trang kiểm chỉ một đầu vào đang chọn).</summary>
    public event EventHandler? DrawFenceRequested;

    /// <summary>Đặt các đối tượng đã chọn trong danh sách (trang đặt quanh giữa khung).</summary>
    public event EventHandler<IReadOnlyList<SceneKey>>? PlaceRequested;

    /// <summary>Danh sách "Chưa đặt" cần đọc lại theo site / chữ tìm: trang trả danh sách mới, null = danh mục chưa nạp.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<Guid?, string, IReadOnlyList<MapCandidate>?>? LoadCandidates { get; set; }

    internal bool ShowsProperties => _propertiesPage.Visible;

    internal IReadOnlyList<MapCandidate> Candidates => _candidates;

    internal string UnplacedNote => _unplacedNote.Text;

    internal ListView CandidateList => _list;

    internal ComboBox SiteBox => _siteBox;

    internal TextBox SearchBox => _searchBox;

    internal ComboBox IconBox => _iconBox;

    internal IntBox IconSizeBox => _iconSizeBox;

    internal TextBox LatLonBox => _latLonBox;

    internal CheckBox LabelHiddenBox => _labelHiddenBox;

    internal Button DrawFenceButton => _drawFenceButton;

    internal CheckBox ConeBox => _coneBox;

    internal IntBox DirectionBox => _directionBox;

    internal IntBox ViewAngleBox => _viewAngleBox;

    internal string SelectionText => _selectionLabel.Text;

    internal IReadOnlyList<string> ReviewLines => [.. _reviewList.Items.Cast<object>().Select(i => i.ToString() ?? string.Empty)];

    internal ListBox ReviewList => _reviewList;

    /// <summary>Gắn bản đang sửa (null = thoát sửa). <paramref name="geo"/>: bản đồ GIS — có ô "Vĩ độ, kinh độ" (GIS-03b).</summary>
    public void Attach(MapEditor? editor, IReadOnlyList<DeviceSite> sites, Guid? mapSite, MapCatalogState state, bool geo = false)
    {
        if (_editor is not null)
        {
            _editor.Changed -= Editor_Changed;
        }

        _editor = editor;
        if (editor is null)
        {
            return;
        }

        editor.Changed += Editor_Changed;
        _geo = geo;
        _latLonLabel.Visible = _latLonBox.Visible = geo;
        _updating = true;
        _siteBox.Items.Clear();
        _siteBox.Items.Add(new SitePicker.Item(null, UiText.Get("Map_AllSites")));
        _siteBox.Items.Add(new SitePicker.Item(Guid.Empty, SitePicker.LocalText));
        foreach (var site in sites)
        {
            _siteBox.Items.Add(new SitePicker.Item(site.Id, site.Name));
        }

        // Mặc định: site của bản đồ (bản đồ chung ⇒ mọi site)
        SitePicker.Select(_siteBox, mapSite is { } s && sites.Any(x => x.Id == s) ? s : null);
        _searchBox.Text = string.Empty;
        _updating = false;
        FillIcons(state);
        ShowProperties(false);
        RefreshCandidates();
        UpdateProperties();
    }

    public void Localize()
    {
        _unplacedTab.Text = UiText.Get("Map_TabUnplaced");
        _propertiesTab.Text = UiText.Get("Map_TabProperties");
        _searchBox.PlaceholderText = UiText.Get("Map_SearchObjects");
        _placeButton.Text = UiText.Get("Map_PlaceSelected");
        _labelHiddenBox.Text = UiText.Get("Map_PropLabelHidden");
        _resetLabelButton.Text = UiText.Get("Map_PropResetLabel");
        _coneBox.Text = UiText.Get("Map_PropCameraView");
        _drawFenceButton.Text = UiText.Get("Map_DrawFence");
        _removeFenceButton.Text = UiText.Get("Map_RemoveFence");
        _alignLabel.Text = UiText.Get("Map_PropAlign");
        _reviewTitle.Text = UiText.Get("Map_ReviewTitle");
        foreach (var (label, key) in _texts)
        {
            label.Text = UiText.Get(key);
        }

        string[] alignKeys = ["Map_AlignLeft", "Map_AlignCenterX", "Map_AlignRight", "Map_AlignTop", "Map_AlignCenterY", "Map_AlignBottom", "Map_DistributeX", "Map_DistributeY"];
        for (var i = 0; i < _alignButtons.Count; i++)
        {
            // Nút chỉ có icon: chữ nằm ở tên truy cập (đọc màn hình), không đặt tooltip cho control (bẫy D1)
            _alignButtons[i].Button.AccessibleName = UiText.Get(alignKeys[i]);
        }

        if (_siteBox.Items.Count > 1)
        {
            _siteBox.Items[0] = new SitePicker.Item(null, UiText.Get("Map_AllSites"));
            _siteBox.Items[1] = new SitePicker.Item(Guid.Empty, SitePicker.LocalText);
        }

        UpdateProperties();
        RefreshCandidates();
    }

    /// <summary>Danh mục đổi (thiết bị / camera / bản đồ): đọc lại danh sách, giữ chọn.</summary>
    public void RefreshCandidates()
    {
        if (_editor is null || LoadCandidates is null)
        {
            return;
        }

        var loaded = LoadCandidates((_siteBox.SelectedItem as SitePicker.Item)?.Id, _searchBox.Text);
        var selected = SelectedKeys().ToHashSet();
        _candidates = loaded ?? [];
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var candidate in _candidates)
        {
            var key = MapSceneBuilder.ToKey(candidate.Object);
            var text = candidate.Detail.Length > 0 ? $"{MapFormat.Kind(candidate.Object.Kind)} · {candidate.Name} ({candidate.Detail})" : $"{MapFormat.Kind(candidate.Object.Kind)} · {candidate.Name}";
            _list.Items.Add(new ListViewItem(text) { Tag = key, Selected = selected.Contains(key), ToolTipText = text });
        }

        _list.EndUpdate();
        _unplacedNote.Text = loaded is null ? UiText.Get("Map_UnplacedNotLoaded")
            : _candidates.Count == 0 ? UiText.Get("Map_UnplacedNone")
            : UiText.Format("Map_UnplacedCount", UiFormat.Number(_candidates.Count));
        _unplacedNote.ForeColor = loaded is null ? UiTheme.StatusTrouble : UiTheme.TextSecondary;
        _placeButton.Enabled = SelectedKeys().Length > 0;
    }

    public void ShowReview(IReadOnlyList<MapReviewLine> lines)
    {
        var text = lines.Select(l => l.Text).ToList();
        if (text.SequenceEqual(ReviewLines))
        {
            return;
        }

        _reviewList.BeginUpdate();
        _reviewList.Items.Clear();
        foreach (var line in lines)
        {
            _reviewList.Items.Add(line);
        }

        _reviewList.EndUpdate();
    }

    internal void ShowProperties(bool show)
    {
        _propertiesPage.Visible = show;
        _unplacedPage.Visible = !show;
        _propertiesTab.Selected = show;
        _unplacedTab.Selected = !show;
    }

    internal void SelectCandidates(IEnumerable<SceneKey> keys)
    {
        var wanted = keys.ToHashSet();
        foreach (ListViewItem item in _list.Items)
        {
            item.Selected = item.Tag is SceneKey key && wanted.Contains(key);
        }
    }

    internal void PlaceSelected()
    {
        var keys = SelectedKeys();
        if (keys.Length > 0)
        {
            PlaceRequested?.Invoke(this, keys);
        }
    }

    internal void FillIcons(MapCatalogState state)
    {
        _updating = true;
        _iconBox.Items.Clear();
        _iconBox.Items.Add(new IconChoice(string.Empty, UiText.Get("Map_IconDefault")));
        foreach (var name in MapIconKeys.Builtin)
        {
            _iconBox.Items.Add(new IconChoice(MapIconKeys.BuiltinKey(name), UiText.Get("MapIcon_" + name)));
        }

        foreach (var icon in state.Icons.Values.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            _iconBox.Items.Add(new IconChoice(MapIconKeys.CustomKey(icon.Id), icon.Name));
        }

        _updating = false;
        UpdateProperties();
    }

    private static Panel Spacer() => new() { Dock = DockStyle.Top, Height = 6, BackColor = UiTheme.CardBackground };

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(280, 0), BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        flow.Controls.AddRange(controls);
        return flow;
    }

    // Duyệt Items thay vì SelectedItems: khi danh sách chưa có handle (chưa hiện lần nào) SelectedItems luôn rỗng
    private SceneKey[] SelectedKeys() => [.. _list.Items.Cast<ListViewItem>().Where(i => i.Selected).Select(i => i.Tag).OfType<SceneKey>()];

    /// <summary>
    /// Ô "Vĩ độ, kinh độ" (Enter / rời ô; test gọi thẳng): dời một biểu tượng đang chọn tới toạ độ gõ, hoàn tác được. Gõ sai thì tô đỏ, không dời.
    /// </summary>
    internal void ApplyLatLon()
    {
        // Chữ chưa sửa (vd rời ô sau Hoàn tác): không dời — tránh áp lại vị trí cũ
        if (_updating || !_geo || _latLonBox.Text == _latLonShown || _editor is not { } editor || SingleIcon(editor) is not { } item || item.Key != _latLonKey)
        {
            return;
        }

        if (!GeoText.TryParse(_latLonBox.Text, out var latitude, out var longitude))
        {
            _latLonBox.ForeColor = UiTheme.StatusTrouble;
            return;
        }

        var target = CmsAlarmNext.MapView.WebMercator.ToVec(latitude, longitude);
        if (target != item.Position)
        {
            editor.Nudge(target - item.Position);
        }
    }

    private static EditItem? SingleIcon(MapEditor editor) =>
        editor.Selection.Count == 1 && editor.Items.GetValueOrDefault(editor.Selection.First()) is { Fence: null } item ? item : null;

    private Label AddRow(TableLayoutPanel table, string key, Control input)
    {
        var label = UiGrid.Label();
        label.Margin = new Padding(0, 7, 8, 0);
        _texts.Add((label, key));
        var row = table.RowCount++;
        table.Controls.Add(label, 0, row);
        input.Margin = new Padding(0, 3, 0, 3);
        table.Controls.Add(input, 1, row);
        return label;
    }

    private static void AddWide(TableLayoutPanel table, Control control)
    {
        var row = table.RowCount++;
        table.Controls.Add(control, 0, row);
        table.SetColumnSpan(control, 2);
    }

    private void Apply(Func<MapEditor, bool> change)
    {
        if (!_updating && _editor is { } editor)
        {
            change(editor);
        }
    }

    private void Editor_Changed(object? sender, EventArgs e) => UpdateProperties();

    // Ô thuộc tính lấy theo mục đầu của nhóm đang chọn; khác nhau thì để trống
    private void UpdateProperties()
    {
        if (_editor is not { } editor)
        {
            return;
        }

        var selected = editor.Selection.Select(k => editor.Items.GetValueOrDefault(k)).OfType<EditItem>().ToList();
        var any = selected.Count > 0 && !editor.IsDrawingFence;
        _updating = true;
        try
        {
            _selectionLabel.Text = editor.IsDrawingFence ? UiText.Get("Map_DrawingFence")
                : selected.Count == 0 ? UiText.Get("Map_NothingSelected")
                : UiText.Format("Map_SelectedCount", UiFormat.Number(selected.Count));
            foreach (var control in new Control[] { _iconBox, _iconSizeBox, _fontBox, _labelHiddenBox, _resetLabelButton })
            {
                control.Enabled = any;
            }

            // Ô vĩ / kinh độ: chỉ một biểu tượng; cùng mục mà đang gõ (ô có focus) thì không ghi đè chữ, đổi mục thì luôn ghi lại (chữ đang gõ là của mục cũ)
            var single = _geo && !editor.IsDrawingFence ? SingleIcon(editor) : null;
            _latLonBox.Enabled = single is not null;
            if (single is null)
            {
                _latLonBox.Text = string.Empty;
            }
            else if (single.Key != _latLonKey || !_latLonBox.Focused || _latLonBox.Text == _latLonShown)
            {
                var (latitude, longitude) = CmsAlarmNext.MapView.WebMercator.ToLatLon(single.Position);
                _latLonBox.Text = _latLonShown = GeoText.Format(latitude, longitude);
            }

            _latLonKey = single?.Key;

            var fences = selected.Where(i => i.Fence is not null).ToList();
            _fenceWidthBox.Enabled = any && fences.Count > 0;
            _removeFenceButton.Enabled = any && fences.Count > 0;
            _drawFenceButton.Enabled = !editor.IsDrawingFence && selected.Count == 1 && selected[0].Key.Kind == SceneItemKind.Input;
            var cameras = selected.Where(i => i.Key.Kind == SceneItemKind.Camera).ToList();
            var cones = cameras.Where(i => i.Cone is not null).ToList();
            _coneBox.Enabled = any && cameras.Count > 0;
            _directionBox.Enabled = _viewAngleBox.Enabled = any && cones.Count > 0;
            _coneBox.Checked = cameras.Count > 0 && cones.Count == cameras.Count;
            if (cones.Count > 0)
            {
                _directionBox.Value = cones[0].Cone!.Value.Direction;
                _viewAngleBox.Value = cones[0].Cone!.Value.ViewAngle;
            }

            var icons = selected.Count(i => i.Fence is null);
            foreach (var (button, mode, _) in _alignButtons)
            {
                button.Enabled = any && icons >= (mode is null ? 3 : 2);
            }

            if (selected.Count == 0)
            {
                return;
            }

            var first = selected[0];
            _iconBox.SelectedIndex = selected.All(i => i.Icon == first.Icon) ? IndexOfIcon(first.Icon) : -1;
            if (selected.All(i => i.IconSize == first.IconSize))
            {
                _iconSizeBox.Value = first.IconSize;
            }

            var fontIndex = Array.FindIndex(FontSizes, f => Math.Abs(f - first.LabelFontSize) < 0.01);
            _fontBox.SelectedIndex = selected.All(i => Math.Abs(i.LabelFontSize - first.LabelFontSize) < 0.01) ? fontIndex : -1;
            _labelHiddenBox.Checked = selected.All(i => i.LabelHidden);
            if (fences.Count > 0)
            {
                _fenceWidthBox.Value = fences[0].Fence!.Width;
            }
        }
        finally
        {
            _updating = false;
        }
    }

    private int IndexOfIcon(string key)
    {
        for (var i = 0; i < _iconBox.Items.Count; i++)
        {
            if (_iconBox.Items[i] is IconChoice choice && choice.Key == key)
            {
                return i;
            }
        }

        // Khoá lạ / icon tự thêm đã xoá: vẽ theo mặc định ⇒ hiện "Mặc định"
        return 0;
    }

    internal sealed record IconChoice(string Key, string Text)
    {
        public override string ToString() => Text;
    }
}
