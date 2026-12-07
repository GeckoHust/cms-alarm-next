using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.MapView;
using CmsAlarmNext.MapView.Editing;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Bản đồ, giám sát (MAP-04, kế hoạch bản đồ mục 3.6 phần Xem và Quản lý bản đồ): cây bản đồ, khung vẽ, đường dẫn, phóng, nhãn, dòng trạng thái, thông tin mục; thêm / sửa / xoá / đổi
/// thứ tự bản đồ. Xem không cần đăng nhập; ghi cần <c>map.edit</c> và lõi kiểm lại. Trang không chứa luật trạng thái: mọi màu / chữ đến từ <see cref="IMapCatalog.CreateStateView"/>, một lượt
/// làm mới dùng một ảnh chụp. Chế độ Sửa (MAP-05): đặt / dời / gỡ mục, thuộc tính, hàng rào, hoàn tác, lưu cả bản đồ theo <c>revision</c>. Báo động (MAP-06): dải báo động, tự chuyển
/// theo <see cref="MapJump"/>, thời gian giữ nhấp nháy, lệnh thử báo động (chỉ dữ liệu mẫu).
/// </summary>
internal sealed class MapPage : PageForm
{
    // Ảnh đang mở và một ảnh gần nhất (quay lại bản đồ vừa xem không phải tải lại)
    private const int KeptBackgrounds = 2;

    // Cảnh GIS: "ảnh" là cả thế giới Web Mercator một ô ở zoom 0
    private static readonly SizeF GeoSceneSize = new((float)Viewport.TileSize, (float)Viewport.TileSize);

    private readonly PageContext _context;
    private readonly IMapCatalog _catalog;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 1000 };
    private readonly Label _titleLabel = new();
    private readonly Button _addButton = UiGrid.Primary();
    private readonly Button _editButton = UiGrid.Button();
    private readonly Button _deleteButton = UiGrid.Danger();
    private readonly Button _upButton = UiGrid.Button();
    private readonly Button _downButton = UiGrid.Button();
    private readonly Button _layoutButton = UiGrid.Primary();
    private readonly Button _addChildButton = UiGrid.Button();
    private readonly Button _iconsButton = UiGrid.Button();
    private readonly Button _geoButton = UiGrid.Button();
    private readonly ContextMenuStrip _kindMenu = new();
    private readonly ToolStripMenuItem _kindFloorItem = new();
    private readonly ToolStripMenuItem _kindGeoItem = new();
    private readonly TextBox _findBox = UiGrid.Input(180);
    private readonly Label _cursorLabel = UiGrid.Label();
    private readonly Button _saveButton = UiGrid.Primary();
    private readonly Button _cancelEditButton = UiGrid.Button();
    private readonly Button _undoButton = UiGrid.Button();
    private readonly Button _redoButton = UiGrid.Button();
    private readonly Button[] _viewTools;
    private readonly Button[] _editTools;
    private readonly MapEditPanel _editPanel = new() { Dock = DockStyle.Right, Visible = false };
    private readonly Func<UiOperation, AdminUser?> _requireActor;
    private readonly Label _noticeLabel = new();
    private readonly MapTreePanel _treePanel = new();
    private readonly FlowLayoutPanel _pathBar = new();
    private readonly Button _zoomOutButton = UiGrid.Button();
    private readonly Label _zoomLabel = UiGrid.Label(secondary: false);
    private readonly Button _zoomInButton = UiGrid.Button();
    private readonly Button _fitButton = UiGrid.Button();
    private readonly CheckBox _labelsBox = UiGrid.Check();
    private readonly MapCanvas _canvas = new();
    private readonly ToolTip _canvasTip = new();
    private readonly MapInfoPanel _info;
    private readonly Label _statusLabel = new();
    private readonly MapAlarmBar _alarmBar = new();
    private readonly ContextMenuStrip _itemMenu = new();
    private readonly ToolStripMenuItem _testAlarmItem = new();

    // Nền ô của bản đồ GIS (GIS-03): một nguồn cho cả trang, đếm lỗi nền để báo trên dòng báo
    private readonly TileHealth _tileHealth = new();
    private readonly GeoTiles _geoTiles;
    private readonly Dictionary<Guid, MapBackground> _backgrounds = [];
    private readonly List<Guid> _recentImages = [];
    private HashSet<Guid> _iconIds = [];
    private MapVersions? _versions;
    private MapCatalogState _state = MapCatalogState.Empty;
    private MapStateView? _view;
    private Guid? _current;
    private Guid? _openedMap;
    private MapBackground? _openedBackground;
    private bool _openedGeo;
    private Guid? _loadingImage;
    private Guid? _failedImage;
    private CancellationTokenSource? _imageLoad;
    private SceneKey? _selectedItem;
    private string? _pathKey;
    private MapPagePreferences _preferences;
    private (string Text, int Index)? _lastFind;
    private Guid? _kindParent;
    private bool _geoTools;
    private Point? _pressedAt;
    private MapEditor? _editor;
    private MapRow? _editingRow;
    private HashSet<SceneKey> _placed = [];
    private bool _saving;
    private bool? _toolsEditing;
    private IReadOnlyList<MapAlarm> _alarms = [];
    private bool _alarmsSeen;
    private MapObject? _showing;
    private Guid? _showingMap;
    private SceneKey? _pendingCenter;
    private SceneKey? _menuItem;

    /// <param name="requireActor">Đăng nhập + quyền cho một thao tác; null = hỏi qua cửa đăng nhập của trang (test thay bằng hàm giả).</param>
    /// <param name="tileLoader">Tải ô nền GIS; null = GMap.NET (test thay bằng bộ tải giả, không gọi Map Server thật).</param>
    public MapPage(PageContext context, Func<UiOperation, AdminUser?>? requireActor = null, IGeoTileLoader? tileLoader = null)
    {
        _context = context;
        _geoTiles = new GeoTiles(_tileHealth, tileLoader);
        _tileHealth.Changed += TileHealth_Changed;
        _requireActor = requireActor ?? (operation => context.Gate.Require(FindForm(), operation) ? context.Session.CurrentUser : null);
        _catalog = context.Services.Maps;
        _info = new MapInfoPanel(context);
        _preferences = LoadPreferences();

        // Thời gian giữ là một số cho cả máy (B3), lưu trong sở thích máy; bảng báo động tự kẹp 5–3600 giây
        _catalog.AlarmHold = TimeSpan.FromSeconds(_preferences.HoldSeconds);
        _treePanel.Scope = context.Scope.Current;
        context.Scope.Changed += Scope_Changed;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(16, 10, 16, 8);

        // Đầu trang: tiêu đề + quản lý bản đồ
        // Tiêu đề giữ một dòng (cột theo chữ); nút lấy phần còn lại và xuống hàng khi hẹp — trước đây hàng nút không xuống dòng nên ép tiêu đề bẻ dọc từng chữ
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _titleLabel.AutoSize = true;
        _titleLabel.Font = UiTheme.PageTitleFont;
        _titleLabel.ForeColor = UiTheme.Accent;
        _titleLabel.Margin = new Padding(0, 4, 16, 6);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        UiTheme.StyleSecondary(_editButton);
        UiTheme.StyleSecondary(_iconsButton);
        UiTheme.StyleSecondary(_layoutButton);
        UiTheme.StyleSecondary(_addChildButton);
        UiIcons.Set(_addChildButton, IconChar.Sitemap);
        UiTheme.StyleSecondary(_cancelEditButton);
        UiTheme.StyleSecondary(_undoButton);
        UiTheme.StyleSecondary(_redoButton);
        UiIcons.Set(_layoutButton, IconChar.PenRuler);
        UiIcons.Set(_iconsButton, IconChar.Icons);
        UiIcons.Set(_saveButton, IconChar.FloppyDisk);
        UiIcons.Set(_cancelEditButton, IconChar.Xmark);
        UiIcons.Set(_undoButton, IconChar.RotateLeft);
        UiIcons.Set(_redoButton, IconChar.RotateRight);
        // Nút Lưu bị tắt: WinForms giữ nền màu nhấn nên trông như vẫn bấm được — tắt thì tô kiểu nút phụ (như hộp thiết bị). Không làm vậy với nút bật / tắt theo
        // ảnh nền đang tải: đổi kiểu dồn dập lúc chuyển bản đồ liên tục làm GDI+ báo "Object is currently in use elsewhere" (thấy ở test 200 lần chuyển, chưa rõ gốc)
        _saveButton.EnabledChanged += (_, _) =>
        {
            if (_saveButton.Enabled)
            {
                UiTheme.StylePrimary(_saveButton);
            }
            else
            {
                UiTheme.StyleSecondary(_saveButton);
            }
        };
        UiTheme.StyleSecondary(_upButton);
        UiTheme.StyleSecondary(_downButton);
        UiIcons.Set(_addButton, IconChar.Plus);
        UiIcons.Set(_editButton, IconChar.PenToSquare);
        UiIcons.Set(_deleteButton, IconChar.TrashCan);
        UiIcons.Set(_upButton, IconChar.ArrowUp);
        UiIcons.Set(_downButton, IconChar.ArrowDown);
        _viewTools = [_layoutButton, _addButton, _addChildButton, _editButton, _deleteButton, _upButton, _downButton];
        _editTools = [_undoButton, _redoButton, _cancelEditButton, _saveButton];
        foreach (var button in _editTools)
        {
            button.Visible = false;
        }

        UiTheme.StyleSecondary(_geoButton);
        UiIcons.Set(_geoButton, IconChar.Globe);
        tools.Controls.AddRange([.. _viewTools, .. _editTools, _iconsButton, _geoButton]);

        // Nút Thêm / Thêm bản đồ con: chọn loại bản đồ (GIS-03b)
        _kindMenu.Items.AddRange([_kindFloorItem, _kindGeoItem]);
        UiMenus.ApplyDark(_kindMenu);
        UiIcons.Set(_kindFloorItem, IconChar.Map);
        UiIcons.Set(_kindGeoItem, IconChar.Globe);
        header.Controls.Add(_titleLabel, 0, 0);
        header.Controls.Add(tools, 1, 0);

        _noticeLabel.Dock = DockStyle.Top;
        _noticeLabel.AutoSize = false;
        _noticeLabel.AutoEllipsis = true;
        _noticeLabel.Height = Font.Height + 8;
        _noticeLabel.TextAlign = ContentAlignment.MiddleLeft;
        _noticeLabel.ForeColor = UiTheme.StatusTrouble;
        _noticeLabel.UseMnemonic = false;

        // Dải báo động + tuỳ chọn tự chuyển / giữ nhấp nháy (MAP-06); chuột phải đầu vào: thử báo động (chỉ dữ liệu mẫu)
        _alarmBar.AutoJump = _preferences.AutoJump;
        _alarmBar.HoldSeconds = _preferences.HoldSeconds;
        _itemMenu.Items.Add(_testAlarmItem);
        UiMenus.ApplyDark(_itemMenu);
        UiIcons.Set(_testAlarmItem, IconChar.Bell);

        _treePanel.Dock = DockStyle.Left;
        _treePanel.Width = 260;
        var splitter = new Splitter { Dock = DockStyle.Left, Width = 6, BackColor = UiTheme.PageBackground, MinSize = 160 };

        // Khung bản đồ: đường dẫn + phóng ở trên, khung vẽ, thông tin mục bên phải
        // Đường dẫn giữ đủ chữ (cột theo nội dung); ô tìm + nút phóng canh phải, hẹp thì xuống hàng — không đè lên tên bản đồ
        var viewBar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = UiTheme.CardBackground, Padding = new Padding(8, 4, 8, 4) };
        viewBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        viewBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _pathBar.AutoSize = true;
        _pathBar.WrapContents = false;
        _pathBar.Dock = DockStyle.Fill;
        _pathBar.BackColor = UiTheme.CardBackground;
        _pathBar.Margin = Padding.Empty;
        var zoom = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, FlowDirection = FlowDirection.RightToLeft, BackColor = UiTheme.CardBackground, Margin = Padding.Empty,
        };
        UiTheme.StyleSecondary(_zoomOutButton);
        UiTheme.StyleSecondary(_zoomInButton);
        UiTheme.StyleSecondary(_fitButton);
        UiIcons.Set(_zoomOutButton, IconChar.Minus);
        UiIcons.Set(_zoomInButton, IconChar.Plus);
        UiIcons.Set(_fitButton, IconChar.Expand);
        foreach (var button in new[] { _zoomOutButton, _zoomInButton })
        {
            // Nút chỉ có icon: mặc định giữ rộng 75 px như nút có chữ
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            button.MinimumSize = new Size(34, 0);
        }

        _zoomLabel.MinimumSize = new Size(48, 0);
        _zoomLabel.TextAlign = ContentAlignment.MiddleCenter;
        _labelsBox.Margin = new Padding(10, 7, 0, 0);
        _labelsBox.Checked = _preferences.ShowLabels;
        // Bản đồ GIS: tìm mục trên bản đồ đang xem (thanh xem); vĩ / kinh độ dưới con trỏ ở góc phải dòng trạng thái (Ctrl + bấm để chép)
        _findBox.Margin = new Padding(0, 4, 8, 0);
        _findBox.Visible = false;
        // Xếp phải sang trái: thêm theo thứ tự ngược với thứ tự hiện
        zoom.Controls.AddRange([_labelsBox, _fitButton, _zoomInButton, _zoomLabel, _zoomOutButton, _findBox]);
        viewBar.Controls.Add(_pathBar, 0, 0);
        viewBar.Controls.Add(zoom, 1, 0);

        _canvas.Dock = DockStyle.Fill;
        _canvas.ShowLabels = _preferences.ShowLabels;
        _info.Dock = DockStyle.Right;
        _info.Visible = false;
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.AutoSize = false;
        _statusLabel.AutoEllipsis = true;
        _statusLabel.Height = Font.Height + 10;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.ForeColor = UiTheme.TextSecondary;
        _statusLabel.UseMnemonic = false;
        _cursorLabel.Dock = DockStyle.Right;
        _cursorLabel.AutoSize = true;
        _cursorLabel.MinimumSize = new Size(170, 0);
        _cursorLabel.TextAlign = ContentAlignment.MiddleRight;
        _cursorLabel.UseMnemonic = false;
        _cursorLabel.Visible = false;
        var statusRow = new Panel { Dock = DockStyle.Bottom, Height = Font.Height + 10, BackColor = UiTheme.PageBackground };
        statusRow.Controls.Add(_statusLabel);
        statusRow.Controls.Add(_cursorLabel);
        var view = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.PageBackground };
        view.Controls.Add(_canvas);
        view.Controls.Add(_info);
        view.Controls.Add(_editPanel);
        view.Controls.Add(viewBar);

        Controls.Add(view);
        Controls.Add(splitter);
        Controls.Add(_treePanel);
        Controls.Add(statusRow);
        Controls.Add(_noticeLabel);
        Controls.Add(_alarmBar);
        Controls.Add(header);

        _treePanel.MapSelected += (_, id) => OpenMap(id);
        _addButton.Click += (_, _) => ShowKindMenu(_addButton, null);
        _addChildButton.Click += (_, _) => ShowKindMenu(_addChildButton, _current);
        _treePanel.AddChildRequested += (_, id) => ShowKindMenu(_treePanel, id);
        _kindFloorItem.Click += async (_, _) => await AddOfKindAsync(MapKind.Floor);
        _kindGeoItem.Click += async (_, _) => await AddOfKindAsync(MapKind.Geo);
        _geoButton.Click += (_, _) => OpenGeoSettings();
        _findBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                FindItem(_findBox.Text);
            }
        };
        _canvas.MouseMove += (_, e) => ShowCursor(e.Location);
        _canvas.MouseDown += (_, e) => _pressedAt = e.Button == MouseButtons.Left ? e.Location : null;
        _canvas.MouseUp += (_, e) =>
        {
            // Ctrl + bấm (không kéo) trên bản đồ GIS: chép vĩ / kinh độ
            if (_pressedAt is { } at && e.Button == MouseButtons.Left && (ModifierKeys & Keys.Control) != 0
                && Math.Abs(e.X - at.X) <= SystemInformation.DragSize.Width / 2 && Math.Abs(e.Y - at.Y) <= SystemInformation.DragSize.Height / 2)
            {
                CopyLatLon(e.Location);
            }

            _pressedAt = null;
        };
        _editButton.Click += async (_, _) => await EditMapAsync();
        _deleteButton.Click += async (_, _) => await DeleteMapAsync();
        _upButton.Click += async (_, _) => await MoveAsync(-1);
        _downButton.Click += async (_, _) => await MoveAsync(1);
        _zoomOutButton.Click += (_, _) => _canvas.ZoomOut();
        _zoomInButton.Click += (_, _) => _canvas.ZoomIn();
        _fitButton.Click += (_, _) => _canvas.FitToView();
        _labelsBox.CheckedChanged += (_, _) =>
        {
            _canvas.ShowLabels = _labelsBox.Checked;
            SavePreferences(_preferences with { ShowLabels = _labelsBox.Checked });
        };
        _canvas.ViewportChanged += (_, _) => UpdateZoomText();
        _canvas.HoverChanged += (_, _) => _canvasTip.SetToolTip(_canvas, _canvas.HoveredItem is { } key ? HoverText(key) : null);
        _canvas.ItemClick += (_, e) => ShowInfo(e.Key);
        _canvas.ItemDoubleClick += (_, e) =>
        {
            if (e.Key.Kind == SceneItemKind.Link && _state.Maps.ContainsKey(e.Key.Id))
            {
                OpenMap(e.Key.Id);
            }
            else if (e.Key.Kind == SceneItemKind.Site)
            {
                OpenSiteMap(e.Key.Id);
            }
        };
        _canvas.ItemContext += (_, e) => ShowItemMenu(e);
        _testAlarmItem.Click += (_, _) =>
        {
            if (_menuItem is { } key)
            {
                TestAlarm(key);
            }
        };
        _alarmBar.AlarmClicked += (_, input) => OpenAlarm(input);
        _alarmBar.AutoJumpChanged += (_, _) => SavePreferences(_preferences with { AutoJump = _alarmBar.AutoJump });
        _alarmBar.HoldChanged += (_, _) =>
        {
            _catalog.AlarmHold = TimeSpan.FromSeconds(_alarmBar.HoldSeconds);
            SavePreferences(_preferences with { HoldSeconds = _alarmBar.HoldSeconds });
            Poll();
        };
        _info.OpenMapRequested += (_, id) => OpenMap(id);
        _info.OpenSiteRequested += (_, id) => OpenSiteMap(id);
        _info.Closed += (_, _) => _selectedItem = null;
        _layoutButton.Click += (_, _) => EnterEdit();
        _iconsButton.Click += (_, _) => OpenIconLibrary();
        _saveButton.Click += async (_, _) => await SaveEditAsync();
        _cancelEditButton.Click += (_, _) => CancelEdit();
        _undoButton.Click += (_, _) => _editor?.Undo();
        _redoButton.Click += (_, _) => _editor?.Redo();
        _editPanel.LoadCandidates = LoadCandidates;
        _editPanel.PlaceRequested += (_, keys) => PlaceAtCenter(keys);
        _editPanel.DrawFenceRequested += (_, _) => BeginFence();
        _pollTimer.Tick += (_, _) => Poll();
        Confirm = text => MessageBox.Show(FindForm(), text, UiText.Get("Page_Map"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        Notify = text => MessageBox.Show(FindForm(), text, UiText.Get("Page_Map"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        ResumeLayout(false);
        PerformLayout();
        Poll();
    }

    internal Guid? CurrentMap => _current;

    internal MapCanvas Canvas => _canvas;

    internal MapTreePanel TreePanel => _treePanel;

    internal MapInfoPanel Info => _info;

    internal string NoticeText => _noticeLabel.Text;

    internal string StatusText => _statusLabel.Text;

    internal IReadOnlyList<string> PathTexts => [.. _pathBar.Controls.OfType<Control>().Where(c => c is LinkLabel or Label).Select(c => c.Text)];

    /// <summary>Số ảnh nền đang giữ trong bộ nhớ (test: không rò khi chuyển bản đồ nhiều lần).</summary>
    internal int BackgroundCount => _backgrounds.Count;

    /// <summary>Đang tải ảnh nền (test chờ xong).</summary>
    internal Task? ImageLoad { get; private set; }

    internal bool CanEdit => _editButton.Enabled;

    internal bool CanEnterLayout => _layoutButton.Enabled;

    internal ContextMenuStrip KindMenu => _kindMenu;

    internal TextBox FindBox => _findBox;

    internal string CursorText => _cursorLabel.Text;

    internal bool GeoToolsVisible => _geoTools;

    /// <summary>Chép chữ vào clipboard (test thay bằng hàm giả — clipboard cần luồng STA, dùng chung với máy).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string> CopyText { get; set; } = Clipboard.SetText;

    /// <summary>Kiểm Map Server ở hộp "Cài đặt nền GIS" (test thay — không gọi mạng).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, CancellationToken, Task<string?>> ProbeMapServer { get; set; } = MapServerProbe.CheckAsync;

    /// <summary>Xoá bộ đệm nền trên đĩa / RAM của GMap, trả số ô đã xoá (test thay — không chạm bộ đệm thật).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int> ClearDiskTiles { get; set; } = GmapTileLoader.ClearCache;

    /// <summary>Đọc lại khi danh mục đổi (mỗi giây; test gọi trực tiếp). Phiên bản không đổi ⇒ không làm gì.</summary>
    internal void Poll()
    {
        var versions = _catalog.Versions;
        if (_versions == versions)
        {
            return;
        }

        // Chỉ trạng thái sống / báo động đổi: không dựng lại cây (giữ chỗ cuộn, nút đang mở)
        var structural = _versions is not { } old || Structure(old) != Structure(versions);
        _versions = versions;
        _state = _catalog.State;
        var view = _catalog.CreateStateView();
        _view = view;
        if (structural)
        {
            var sites = Sites(out var localOnly);
            _treePanel.Fill(_state, view.Tree, sites, view.Summary, localOnly);
            UpdateCustomIcons();
            if (_editor is not null)
            {
                // Đang sửa: không tự chuyển bản đồ kể cả khi nó vừa bị xoá ở nơi khác — lưu sẽ báo, người dùng tự quyết
                _editPanel.FillIcons(_state);
                _editPanel.RefreshCandidates();
                _treePanel.Select(_current);
            }
            else if (_current is not { } id || !_state.Maps.ContainsKey(id))
            {
                // Mở lần đầu, hoặc bản đồ đang xem vừa bị xoá ở nơi khác
                OpenMap(FirstMap(view.Tree), remember: false);
            }
            else
            {
                _treePanel.Select(_current);
            }
        }
        else
        {
            _treePanel.UpdateBadges(view.Summary);
        }

        UpdateAlarms(view);
        RefreshMap();
    }

    /// <summary>Mở một bản đồ (bấm cây, đường dẫn, đúp liên kết). null = không có bản đồ nào.</summary>
    /// <summary>GIS-04: nhấp đúp mục Site (hoặc nút trên bảng thông tin) ⇒ mở mặt bằng gốc của site; site chưa có mặt bằng thì báo.</summary>
    internal void OpenSiteMap(Guid siteId)
    {
        if (SiteRootMap(_state, siteId) is { } root)
        {
            OpenMap(root.Id);
            return;
        }

        Notify(UiText.Format("Map_SiteNoFloor", MapSceneBuilder.NameOf(MapObject.Site(siteId), _state, _catalog.References)));
    }

    /// <summary>
    /// Mặt bằng gốc của site: mặt bằng thuộc site nằm nông nhất trên cây (cùng tầng thì theo thứ tự người dùng đặt rồi theo tên). Không có ⇒ null.
    /// </summary>
    internal static MapRow? SiteRootMap(MapCatalogState state, Guid siteId)
    {
        var tree = new MapTree(state);
        for (IReadOnlyList<MapRow> level = tree.Roots; level.Count > 0; level = [.. level.SelectMany(m => tree.Children(m.Id))])
        {
            if (level.FirstOrDefault(m => m.Settings is { Kind: MapKind.Floor } settings && settings.SiteId == siteId) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    internal void OpenMap(Guid? id, bool remember = true)
    {
        if (id == _current && _openedMap == id)
        {
            // Đã mở: chỉ chọn lại trên cây (có thể đang bị ô tìm lọc mất)
            _treePanel.Select(id);
            return;
        }

        if (_editor is not null)
        {
            if (!ConfirmLeaveEdit())
            {
                _treePanel.Select(_current);
                return;
            }

            ExitEdit();
        }

        _current = id;
        _failedImage = null;
        _pendingCenter = null;
        HideInfo();
        _treePanel.Select(id);
        if (remember && id is { } mapId && _preferences.LastMap != mapId)
        {
            SavePreferences(_preferences with { LastMap = mapId });
        }

        RefreshMap();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _pollTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _context.Scope.Changed -= Scope_Changed;
            _pollTimer.Dispose();
            if (_editor is not null)
            {
                _editor.Changed -= Editor_Changed;
            }

            _imageLoad?.Cancel();
            _imageLoad?.Dispose();
            _imageLoad = null;
            _canvasTip.Dispose();
            _itemMenu.Dispose();
            _kindMenu.Dispose();
            _canvas.Open(MapScene.Empty, null);
            _tileHealth.Changed -= TileHealth_Changed;
            _geoTiles.Dispose();
            foreach (var background in _backgrounds.Values)
            {
                background.Dispose();
            }

            _backgrounds.Clear();
        }

        base.Dispose(disposing);
    }

    protected override void ApplyLocalization()
    {
        _titleLabel.Text = UiText.Get("Page_Map");
        _addButton.Text = UiText.Get("Op_MapAdd");
        _addChildButton.Text = UiText.Get("Map_AddChild");
        _editButton.Text = UiText.Get("Op_MapEdit");
        _deleteButton.Text = UiText.Get("Op_MapDelete");
        _upButton.Text = UiText.Get("Map_MoveUp");
        _downButton.Text = UiText.Get("Map_MoveDown");
        _fitButton.Text = UiText.Get("Map_Fit");
        _labelsBox.Text = UiText.Get("Map_Labels");
        _layoutButton.Text = UiText.Get("Op_MapLayout");
        _iconsButton.Text = UiText.Get("Op_MapIcons");
        _geoButton.Text = UiText.Get("Map_GeoSettings");
        _kindFloorItem.Text = UiText.Get("Map_KindFloor");
        _kindGeoItem.Text = UiText.Get("Map_KindGeo");
        _findBox.PlaceholderText = UiText.Get("Map_FindItem");
        _canvasTip.SetToolTip(_cursorLabel, UiText.Get("Map_CursorHint"));
        _saveButton.Text = UiText.Get("Common_Save");
        _cancelEditButton.Text = UiText.Get("Common_Cancel");
        _undoButton.Text = UiText.Get("Map_Undo");
        _redoButton.Text = UiText.Get("Map_Redo");
        _testAlarmItem.Text = UiText.Get("Map_TestAlarm");
        _editPanel.Localize();
        _treePanel.Localize();
        _info.Localize();
        _alarmBar.Localize();
        ShowAlarms();
        UpdateZoomText();
        RefreshMap();
    }

    private static MapVersions Structure(MapVersions v) => v with { DeviceLive = 0, CameraLive = 0, Alarms = 0 };

    private IReadOnlyList<DeviceSite> Sites() => Sites(out _);

    /// <param name="localOnly">Đã nạp và không có site nào ngoài Local. Chưa nạp ⇒ false (chưa rõ, giữ "(Chung)").</param>
    private IReadOnlyList<DeviceSite> Sites(out bool localOnly)
    {
        try
        {
            var sites = _context.Services.Devices.GetSites();
            SitePicker.LocalTextOf(_context.Services.Devices);
            localOnly = sites.Count == 0;
            return sites;
        }
        catch (InvalidOperationException)
        {
            // Danh mục thiết bị chưa nạp: cây ghi "site không còn" cho tới lần đọc sau
            localOnly = false;
            return [];
        }
    }

    /// <summary>
    /// Bản đồ mở đầu tiên: bản đồ mở gần nhất nếu còn và thuộc site đang làm việc; không thì bản đồ gốc của site đang làm việc, rồi tới bản đồ chung (GD-05e).
    /// </summary>
    private Guid? FirstMap(MapTree tree)
    {
        var scope = _context.Scope.Current;
        return _preferences.LastMap is { } last && _state.Maps.TryGetValue(last, out var row) && Fits(row, scope) ? last
            : tree.Roots.Where(r => MapTreePanel.InScope(r, scope))
                .OrderBy(r => r.Settings.SiteId is null ? (scope.Kind == SiteScopeKind.All ? 0 : 1) : (scope.Kind == SiteScopeKind.All ? 1 : 0))
                .FirstOrDefault()?.Id;
    }

    /// <summary>Bản đồ nên giữ khi đang làm việc với <paramref name="scope"/>: chọn một site ⇒ bản đồ của chính site đó (bản đồ chung vẫn hiện trên cây nhưng không giữ).</summary>
    private static bool Fits(MapRow map, SiteSelection scope) =>
        scope.Kind == SiteScopeKind.Site ? map.Settings.SiteId == scope.SiteId : MapTreePanel.InScope(map, scope);

    /// <summary>
    /// Đổi site đang làm việc: lọc cây; bản đồ đang xem không phải của site mới ⇒ mở bản đồ mở gần nhất của site, không có thì bản đồ gốc đầu của site, rồi bản đồ chung. Đang sửa thì giữ bản đồ đang sửa (đổi bản đồ khi sửa phải hỏi).
    /// </summary>
    private void Scope_Changed(object? sender, EventArgs e)
    {
        _treePanel.Scope = _context.Scope.Current;
        if (_editor is not null)
        {
            _treePanel.Select(_current);
            return;
        }

        if (_current is { } id && _state.Maps.TryGetValue(id, out var row) && Fits(row, _context.Scope.Current))
        {
            _treePanel.Select(_current);
            return;
        }

        OpenMap(FirstMap(_view?.Tree ?? new MapTree(_state)), remember: false);
    }

    // ───────────────────────────── Vẽ

    /// <summary>Nền dùng thật của bản đồ GIS (VMC-2): nền của bản đồ; Map Server chưa có địa chỉ ⇒ Google (như VMSPro — không để nền trắng).</summary>
    private GeoBasemap EffectiveBasemap(MapRow? row) =>
        row?.Settings.Basemap is { } basemap && (basemap != GeoBasemap.MapServer || _state.Geo.IsConfigured) ? basemap : GeoBasemap.GoogleMap;

    /// <summary>Tên hiển thị của nền GIS (hộp sửa bản đồ, dòng báo).</summary>
    internal static string BasemapName(GeoBasemap basemap) => UiText.Get("Map_Basemap_" + basemap);

    private void RefreshMap()
    {
        // Đang sửa: vẽ bản đang sửa (ảnh nền theo lúc bắt đầu sửa), không phải bản trong danh mục
        var row = EditingRow ?? (_current is { } id ? _state.Maps.GetValueOrDefault(id) : null);
        var geo = row?.Settings is { Kind: MapKind.Geo, DefaultView: not null };
        var image = geo ? null : row?.Settings.Image;
        MapBackground? background = null;
        var loading = false;
        if (image is not null && image.Id != _failedImage && !_backgrounds.TryGetValue(image.Id, out background))
        {
            loading = true;
            if (_loadingImage != image.Id)
            {
                StartImageLoad(image.Id);
            }
        }

        // Ảnh chưa tải xong: chưa đặt mục (vị trí tính theo kích thước ảnh đã xoay, chỉ biết khi giải mã xong)
        var scene = row is null || loading || _view is null
            ? MapScene.Empty
            : MapSceneBuilder.Build(row.Settings, geo ? GeoSceneSize : background?.Size ?? SizeF.Empty, _state, _view, _catalog.References);
        _geoTiles.SetSource(EffectiveBasemap(row), _state.Geo.TileBaseUrl, _preferences.BrightTiles ? GeoTileStyle.Bright : GeoTileStyle.Dark);
        if (_geoTools != geo)
        {
            // Cờ riêng: Control.Visible đọc ra false khi trang chưa hiện
            _geoTools = geo;
            _cursorLabel.Visible = _findBox.Visible = geo;
        }
        if (_openedMap != _current || !ReferenceEquals(_openedBackground, background) || _openedGeo != geo)
        {
            if (geo)
            {
                _canvas.OpenGeo(scene, _geoTiles, row!.Settings.DefaultView!);
            }
            else
            {
                _canvas.Open(scene, background);
            }

            (_openedMap, _openedBackground, _openedGeo) = (_current, background, geo);
        }
        else
        {
            _canvas.UpdateScene(scene);
        }

        // Vừa nhảy tới mà ảnh nền chưa tải xong (cảnh rỗng): đưa mục vào giữa khi đã có
        if (_pendingCenter is { } pending && _canvas.CenterOn(pending))
        {
            _pendingCenter = null;
        }

        UpdatePath(row);
        UpdateStatus(row, loading);
        UpdateNotice(row);
        UpdateButtons(row);
        if (_selectedItem is { } selected)
        {
            ShowInfo(selected);
        }

        if (_editor is not null && row is not null)
        {
            UpdateReview(row.Settings);
        }
    }

    private void StartImageLoad(Guid imageId)
    {
        _imageLoad?.Cancel();
        _imageLoad?.Dispose();
        var cancellation = new CancellationTokenSource();
        _imageLoad = cancellation;
        _loadingImage = imageId;
        ImageLoad = LoadImageAsync(imageId, cancellation.Token);
    }

    private async Task LoadImageAsync(Guid imageId, CancellationToken cancellationToken)
    {
        MapBackground? background = null;
        try
        {
            var content = await _catalog.LoadImageAsync(imageId, cancellationToken);
            if (content is not null)
            {
                background = await MapBackground.LoadAsync(content.Data, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            if (cancellationToken.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            // Ảnh hỏng hoặc lỗi đọc CSDL: hiện mục trên nền trống + dòng báo; mở lại bản đồ thì thử lại
            _context.Services.Errors.Report(UiText.Get("Map_ImageLoadFailed"), ex);
            background = null;
        }

        if (cancellationToken.IsCancellationRequested || IsDisposed)
        {
            background?.Dispose();
            return;
        }

        _loadingImage = null;
        if (background is null)
        {
            // Ảnh không còn (bản đồ vừa đổi ảnh ở nơi khác — lần đọc sau có ảnh mới) hoặc không mở được
            _failedImage = imageId;
        }
        else
        {
            KeepBackground(imageId, background);
        }

        RefreshMap();
    }

    private void KeepBackground(Guid imageId, MapBackground background)
    {
        if (_backgrounds.Remove(imageId, out var old) && !ReferenceEquals(old, background))
        {
            old.Dispose();
        }

        _backgrounds[imageId] = background;
        _recentImages.Remove(imageId);
        _recentImages.Add(imageId);
        while (_recentImages.Count > KeptBackgrounds)
        {
            var oldest = _recentImages[0];
            _recentImages.RemoveAt(0);
            if (_backgrounds.Remove(oldest, out var evicted))
            {
                if (ReferenceEquals(evicted, _openedBackground))
                {
                    // Khung vẽ còn dùng: thả khỏi khung trước khi giải phóng
                    _canvas.Open(MapScene.Empty, null);
                    (_openedMap, _openedBackground, _openedGeo) = (null, null, false);
                }

                evicted.Dispose();
            }
        }
    }

    private void UpdateCustomIcons()
    {
        var ids = _state.Icons.Keys.ToHashSet();
        if (ids.SetEquals(_iconIds))
        {
            return;
        }

        _iconIds = ids;
        var icons = new Dictionary<string, Bitmap>();
        foreach (var icon in _state.Icons.Values)
        {
            try
            {
                using var stream = new MemoryStream(icon.Image.Data.ToArray(), writable: false);
                using var decoded = Image.FromStream(stream);
                icons[MapIconKeys.CustomKey(icon.Id)] = new Bitmap(decoded);
            }
            catch (ArgumentException ex)
            {
                // Icon hỏng: mục dùng nó vẽ icon mặc định theo loại
                _context.Services.Errors.Report(UiText.Get("Map_IconLoadFailed"), ex);
            }
        }

        _canvas.SetCustomIcons(icons);
    }

    // GIS: mức zoom (ô nền theo mức), mặt bằng: phần trăm
    private void UpdateZoomText() =>
        _zoomLabel.Text = _canvas.IsGeo ? UiText.Format("Map_GeoZoom", _canvas.Viewport.Zoom) : UiFormat.Percent(_canvas.Viewport.Scale * 100);

    // Luồng nền (ô vừa tải lỗi / tải được): cập nhật dòng báo trên luồng giao diện
    private void TileHealth_Changed()
    {
        if (!IsHandleCreated || IsDisposed)
        {
            return;
        }

        try
        {
            BeginInvoke(() => UpdateNotice(_current is { } id ? _state.Maps.GetValueOrDefault(id) : null));
        }
        catch (InvalidOperationException)
        {
            // Trang vừa đóng
        }
    }

    private void UpdatePath(MapRow? row)
    {
        // Đường dẫn không đổi (chỉ trạng thái đổi) thì giữ nguyên control
        var path = row is null || _view is null ? [] : _view.Tree.Path(row.Id);
        var key = string.Join("\n", path.Select(m => $"{m.Id:N} {m.Settings.Name}"));
        if (key == _pathKey)
        {
            return;
        }

        _pathKey = key;
        _pathBar.SuspendLayout();
        try
        {
            // Gỡ hết rồi mới huỷ trên bản chép: huỷ từng cái khi khung đang tự co giãn làm FlowLayout tính trên danh sách đã đổi
            var old = _pathBar.Controls.Cast<Control>().ToList();
            _pathBar.Controls.Clear();
            foreach (var control in old)
            {
                control.Dispose();
            }

            AddPath(path);
        }
        finally
        {
            _pathBar.ResumeLayout(true);
        }
    }

    private void AddPath(IReadOnlyList<MapRow> path)
    {
        for (var i = 0; i < path.Count; i++)
        {
            if (i > 0)
            {
                _pathBar.Controls.Add(new Label { AutoSize = true, Text = "›", ForeColor = UiTheme.TextSecondary, Margin = new Padding(2, 4, 2, 0), UseMnemonic = false });
            }

            var map = path[i];
            if (i == path.Count - 1)
            {
                _pathBar.Controls.Add(new Label
                {
                    AutoSize = true, Text = map.Settings.Name, Font = UiTheme.TitleFont, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 3, 0, 0), UseMnemonic = false,
                });
            }
            else
            {
                var link = new LinkLabel
                {
                    AutoSize = true, Text = map.Settings.Name, LinkColor = UiTheme.Accent, ActiveLinkColor = UiTheme.Accent, Margin = new Padding(0, 4, 0, 0), UseMnemonic = false,
                };
                var target = map.Id;
                link.LinkClicked += (_, _) => OpenMap(target);
                _pathBar.Controls.Add(link);
            }
        }
    }

    private void UpdateStatus(MapRow? row, bool loading)
    {
        if (row is null || _view is null)
        {
            _statusLabel.Text = string.Empty;
            return;
        }

        // Gồm cả bản đồ con (như số trên cây): bản đồ toà nhà chỉ có liên kết vẫn cho biết bên dưới có gì
        // Đang sửa: đếm theo bản đang sửa (mục vừa đặt / gỡ), không theo bản đã lưu
        var view = _view;
        var text = MapFormat.Summary(_editor is not null
            ? MapSummary.Of(row.Settings.Items.Select(i => i.Object).Where(o => o.Kind is not (MapObjectKind.Map or MapObjectKind.Site)).Select(view.Of))
            : view.Summary(row.Id));
        _statusLabel.Text = loading ? $"{text} · {UiText.Get("Map_ImageLoading")}" : text;
    }

    private void UpdateNotice(MapRow? row)
    {
        var notes = new List<string>();
        var versions = _versions;
        if (versions is { MapsLoaded: false })
        {
            notes.Add(UiText.Get("Map_NotLoaded"));
        }
        else if (_state.Maps.IsEmpty)
        {
            notes.Add(UiText.Get("Map_NoMaps"));
        }
        else if (row?.Settings.Kind == MapKind.Geo)
        {
            // Lỗi nền không che điểm hay báo động — chỉ báo (kế hoạch GIS 4.3). Map Server chưa có địa chỉ ⇒ đang dùng Google (VMC-2)
            var basemap = EffectiveBasemap(row);
            if (row.Settings.Basemap == GeoBasemap.MapServer && basemap != GeoBasemap.MapServer)
            {
                notes.Add(UiText.Get("Map_GeoNoServer"));
            }

            if (_tileHealth.IsFailing)
            {
                notes.Add(UiText.Format("Map_GeoTilesFailed", basemap == GeoBasemap.MapServer ? _state.Geo.TileBaseUrl : BasemapName(basemap)));
            }
        }
        else if (row is not null && row.Settings.Image is null)
        {
            notes.Add(UiText.Get("Map_NoImage"));
        }
        else if (row?.Settings.Image is { } image && image.Id == _failedImage)
        {
            notes.Add(UiText.Get("Map_ImageLoadFailed"));
        }

        if (versions is { DevicesLoaded: false } or { CamerasLoaded: false })
        {
            notes.Add(UiText.Get("Map_ObjectsNotLoaded"));
        }

        // Chạy CSDL chưa có Device Gateway: mọi đầu vào / đầu ra là "Chưa rõ" — đúng thực tế, không phải lỗi
        if (_catalog.SourceName is { } source)
        {
            notes.Add(UiText.Format("Map_NoGateway", source));
        }

        _noticeLabel.Text = string.Join(" · ", notes);
        _noticeLabel.Visible = notes.Count > 0;
    }

    private void UpdateButtons(MapRow? row)
    {
        var loaded = _versions is { MapsLoaded: true };
        var editing = _editor is not null;

        // Chỉ đặt khi đổi: đặt Visible (kể cả giá trị cũ) làm đo lại cả thanh nút mỗi lần làm mới. Chuyển bản đồ liên tục trong lúc luồng nền giải mã ảnh
        // từng làm GDI+ báo "Object is currently in use elsewhere" khi đo nút (test 200 lần chuyển, chưa rõ gốc — phiếu MAP-05)
        if (_toolsEditing != editing)
        {
            // Cờ riêng: Control.Visible đọc ra false khi trang chưa hiện, không dùng để so được
            _toolsEditing = editing;
            foreach (var button in _viewTools)
            {
                button.Visible = !editing;
            }

            foreach (var button in _editTools)
            {
                button.Visible = editing;
            }
        }
        if (_editor is { } editor)
        {
            _saveButton.Enabled = !_saving && editor.IsDirty && !editor.IsDragging && !editor.IsDrawingFence;
            _undoButton.Enabled = !_saving && editor.CanUndo;
            _redoButton.Enabled = !_saving && editor.CanRedo;
            _cancelEditButton.Enabled = !_saving;
            return;
        }

        // Sửa mục cần ảnh nền đã giải mã (vị trí tính theo kích thước ảnh đã xoay); ảnh không mở được thì vẫn cho sửa trên nền trống. Bản đồ GIS không có ảnh nền
        var geo = row?.Settings.Kind == MapKind.Geo;
        _layoutButton.Enabled = loaded && row is not null && (geo || row.Settings.Image is null || row.Settings.Image.Id == _failedImage || _backgrounds.ContainsKey(row.Settings.Image.Id));
        _addButton.Enabled = loaded;
        _addChildButton.Enabled = loaded && row is not null;
        _editButton.Enabled = loaded && row is not null;
        _geoButton.Enabled = loaded;
        _deleteButton.Enabled = loaded && row is not null;
        var siblings = row is null ? [] : Siblings(row);
        var index = row is null ? -1 : siblings.FindIndex(s => s.Id == row.Id);
        _upButton.Enabled = loaded && index > 0;
        _downButton.Enabled = loaded && index >= 0 && index < siblings.Count - 1;
    }

    // ───────────────────────────── Báo động (MAP-06)

    internal MapAlarmBar AlarmBar => _alarmBar;

    /// <summary>Đã nhảy tới nhưng chưa đưa được mục vào giữa (ảnh nền đang tải).</summary>
    internal bool CenterPending => _pendingCenter is not null;

    /// <summary>Đầu vào màn hình đang theo (vừa tự chuyển hoặc bấm tới trên dải) khi người dùng chưa chuyển sang bản đồ khác; null = không có.</summary>
    internal MapObject? ShowingAlarm => _showingMap == _current ? _showing : null;

    /// <summary>"Thử báo động (dữ liệu mẫu)" cho một đầu vào trên bản đồ (chuột phải; test gọi thẳng). false = không thử được (có CSDL, không phải đầu vào, kênh không còn).</summary>
    internal bool TestAlarm(SceneKey key)
    {
        if (!_catalog.TestAlarm(MapSceneBuilder.ToObject(key)))
        {
            return false;
        }

        Poll();
        return true;
    }

    /// <summary>
    /// Danh sách báo động có thể đã đổi: dựng lại dải, tự chuyển nếu được (kế hoạch bản đồ 3.5). Lần đọc đầu không chuyển: báo động có sẵn lúc mở trang chỉ hiện ở dải.
    /// Đang sửa / tắt "Tự chuyển" thì báo động mới vẫn tính là đã thấy — thôi sửa không bị kéo đi.
    /// </summary>
    private void UpdateAlarms(MapStateView view)
    {
        if (_showingMap != _current)
        {
            (_showing, _showingMap) = (null, null);
        }

        var before = _alarms;
        _alarms = view.Alarms;
        var target = _alarmsSeen ? MapJump.Choose(before, _alarms, _showing, allowed: _alarmBar.AutoJump && _editor is null) : null;
        _alarmsSeen = true;
        ShowAlarms();
        if (target is not null && AlarmMap(target.Input, view.Tree, anyScope: false) is { } map)
        {
            // Tự chuyển không ghi "bản đồ mở gần nhất" — không phải người dùng chọn
            GoToAlarm(target.Input, map.Id, remember: false);
        }
    }

    private void ShowAlarms()
    {
        var tree = _view?.Tree;
        _alarmBar.Show([.. _alarms.Select(a => AlarmEntry(a, tree))]);
    }

    private MapAlarmEntry AlarmEntry(MapAlarm alarm, MapTree? tree)
    {
        var map = tree is null ? null : AlarmMap(alarm.Input, tree, anyScope: true);
        var text = UiText.Format("Map_AlarmEntry", AlarmName(alarm.Input), alarm.Priority);
        var tip = new List<string> { UiText.Format("Map_AlarmTip", alarm.Priority, UiFormat.Time(alarm.At)) };
        if (alarm.ArmUnknown)
        {
            text += " · " + UiText.Get("Map_AlarmArmUnknown");
            tip.Add(UiText.Get("Map_AlarmArmUnknown"));
        }

        if (tree is null || map is null)
        {
            // Không im lặng: báo động của đầu vào chưa đặt lên bản đồ nào vẫn hiện (kế hoạch 3.5)
            text += " — " + UiText.Get("Map_AlarmNotOnMap");
            tip.Add(UiText.Get("Map_AlarmNotOnMap"));
        }
        else
        {
            tip.Add(UiText.Format("Map_AlarmOpens", string.Join(" › ", tree.Path(map.Id).Select(m => m.Settings.Name))));
        }

        return new MapAlarmEntry(alarm.Input, text, string.Join(Environment.NewLine, tip), map is not null);
    }

    /// <summary>"Thiết bị / kênh"; kênh chưa nạp / không còn thì tên mặc định ("DI3").</summary>
    private string AlarmName(MapObject input) => _catalog.References.Channel(input) is { State: LookupState.Found, Value: { } channel }
        ? $"{channel.DeviceName} / {channel.ChannelName}"
        : MapSceneBuilder.NameOf(input, _state, _catalog.References);

    /// <summary>
    /// Bản đồ để mở cho một báo động: sâu nhất có đầu vào trong các bản đồ hiện trên cây theo site đang làm việc (bản đồ chung luôn có); <paramref name="anyScope"/> ⇒ không có thì xét
    /// mọi bản đồ (người dùng tự bấm). null = chưa đặt lên bản đồ nào.
    /// </summary>
    private MapRow? AlarmMap(MapObject input, MapTree tree, bool anyScope)
    {
        var scope = _context.Scope.Current;
        return tree.FindDeepest(input, m => MapTreePanel.InScope(m, scope)) ?? (anyScope ? tree.FindDeepest(input) : null);
    }

    /// <summary>Bấm một báo động trên dải.</summary>
    private void OpenAlarm(MapObject input)
    {
        if (_view is { } view && AlarmMap(input, view.Tree, anyScope: true) is { } map)
        {
            GoToAlarm(input, map.Id, remember: true);
        }
    }

    /// <summary>Mở bản đồ, đưa đầu vào vào giữa khung (ảnh nền chưa tải xong ⇒ khi tải xong). Đang sửa thì hỏi như đổi bản đồ.</summary>
    private void GoToAlarm(MapObject input, Guid mapId, bool remember)
    {
        OpenMap(mapId, remember);
        if (_current != mapId)
        {
            // Người dùng ở lại sửa
            return;
        }

        (_showing, _showingMap) = (input, mapId);
        var key = MapSceneBuilder.ToKey(input);
        _pendingCenter = _canvas.CenterOn(key) ? null : key;
    }

    private void ShowItemMenu(MapItemEventArgs e)
    {
        if (_editor is not null || !_catalog.CanTestAlarm || e.Key.Kind != SceneItemKind.Input)
        {
            return;
        }

        _menuItem = e.Key;
        _itemMenu.Show(_canvas, e.Location);
    }

    // ───────────────────────────── Rê chuột, thông tin

    private string HoverText(SceneKey key)
    {
        if (_canvas.ClusterOf(key) is { } cluster)
        {
            return cluster.AlarmCount > 0
                ? UiText.Format("Map_ClusterAlarm", cluster.Members.Length, cluster.AlarmCount)
                : UiText.Format("Map_Cluster", cluster.Members.Length);
        }

        var item = MapSceneBuilder.ToObject(key);
        var name = MapSceneBuilder.NameOf(item, _state, _catalog.References);
        var visual = _view?.Of(item) ?? MapVisual.NotLoaded;
        return $"{MapFormat.Kind(item.Kind)}: {name}{Environment.NewLine}{MapFormat.Visual(visual)}";
    }

    /// <summary>Hiện khung thông tin của mục vừa bấm (test gọi thẳng).</summary>
    internal void ShowInfo(SceneKey key)
    {
        var row = _current is { } id ? _state.Maps.GetValueOrDefault(id) : null;
        var item = MapSceneBuilder.ToObject(key);
        if (row is null || _view is null || !row.Settings.Items.Any(i => i.Object == item))
        {
            HideInfo();
            return;
        }

        _selectedItem = key;
        _info.ShowItem(item, _state, _view, _catalog.References, _versions is { RulesLoaded: true } ? RuleCount(item) : null);
        _info.Visible = true;
    }

    private void HideInfo()
    {
        _selectedItem = null;
        _info.Visible = false;
    }

    private int? RuleCount(MapObject item) => item.Kind == MapObjectKind.Input
        ? _context.Services.Rules.State.Rules.Values.Count(r => r.Settings.Input == new InputRef(item.Id, item.Index))
        : null;

    // ───────────────────────────── Thanh xem GIS (GIS-03b)

    private void ShowCursor(Point location)
    {
        if (_canvas.GeoAt(location) is { } at)
        {
            _cursorLabel.Text = GeoText.Format(at.Latitude, at.Longitude);
        }
    }

    /// <summary>Ctrl + bấm trên bản đồ GIS (test gọi thẳng): chép "vĩ độ, kinh độ" tại điểm đó.</summary>
    internal void CopyLatLon(Point location)
    {
        if (_canvas.GeoAt(location) is not { } at)
        {
            return;
        }

        var text = GeoText.Format(at.Latitude, at.Longitude);
        try
        {
            CopyText(text);
            _cursorLabel.Text = UiText.Format("Map_Copied", text);
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            // Clipboard đang bị ứng dụng khác giữ
            _context.Services.Errors.Report(UiText.Get("Map_CursorHint"), ex);
        }
    }

    /// <summary>
    /// Ô tìm mục trên bản đồ đang xem (Enter; test gọi thẳng): mục đầu tiên có tên chứa chữ gõ (không phân biệt hoa thường / dấu) ⇒ đưa vào giữa, mở thông tin.
    /// Enter lại cùng chữ ⇒ mục khớp tiếp theo. false = không có mục nào khớp.
    /// </summary>
    internal bool FindItem(string text)
    {
        var search = text.Trim();
        if (search.Length == 0 || _editor is not null || _current is not { } id || _state.Maps.GetValueOrDefault(id) is not { } row)
        {
            return false;
        }

        var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions options = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        var matches = row.Settings.Items
            .Where(i => compare.IndexOf(MapSceneBuilder.NameOf(i.Object, _state, _catalog.References), search, options) >= 0)
            .Select(i => i.Object)
            .ToList();
        if (matches.Count == 0)
        {
            _lastFind = null;
            _statusLabel.Text = UiText.Format("Map_FindNone", search);
            return false;
        }

        var index = _lastFind is { } last && last.Text == search ? (last.Index + 1) % matches.Count : 0;
        _lastFind = (search, index);
        var key = MapSceneBuilder.ToKey(matches[index]);
        _canvas.CenterOn(key);
        ShowInfo(key);
        return true;
    }

    /// <summary>Nút "Nền GIS": địa chỉ Map Server (lõi, theo <c>revision</c> lúc mở hộp), kiểu nền của máy, xoá bộ đệm.</summary>
    private void OpenGeoSettings()
    {
        if (_editor is not null || RequireActor(UiOperation.MapGeoSettings) is null)
        {
            return;
        }

        // Giữ revision lúc mở: trang đọc lại danh mục khi hộp đang mở — lưu phải báo "nơi khác đã sửa", không ghi đè
        var geo = _state.Geo;
        using var dialog = new MapGeoSettingsDialog(geo, _preferences.BrightTiles,
            url => RequireActor(UiOperation.MapGeoSettings) is { } actor ? _catalog.SaveGeoSettingsAsync(geo.Revision, url, actor, CancellationToken.None) : null,
            ProbeMapServer, ClearTileCache, _context.Services.Errors);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            ApplyTileStyle(dialog.Bright);
        }

        Poll();
    }

    /// <summary>Kiểu nền tối / sáng của máy này (lưu trong sở thích trang; test gọi thẳng).</summary>
    internal void ApplyTileStyle(bool bright)
    {
        if (bright == _preferences.BrightTiles)
        {
            return;
        }

        SavePreferences(_preferences with { BrightTiles = bright });
        RefreshMap();
    }

    /// <summary>"Xoá bộ đệm nền": ô đã giải mã của trang + bộ đệm GMap (RAM + đĩa), vẽ lại từ Map Server.</summary>
    internal int ClearTileCache()
    {
        var removed = ClearDiskTiles();
        _geoTiles.Clear();
        _canvas.Invalidate();
        return removed;
    }

    // ───────────────────────────── Quản lý bản đồ

    private AdminUser? RequireActor(UiOperation operation) => _requireActor(operation);

    /// <summary>Menu chọn loại bản đồ dưới nút Thêm / Thêm bản đồ con (GIS-03b). <paramref name="parentId"/> null = thêm cùng cấp bản đồ đang xem.</summary>
    private void ShowKindMenu(Control anchor, Guid? parentId)
    {
        if (_editor is not null || (anchor != _addButton && parentId is null))
        {
            return;
        }

        _kindParent = parentId;
        if (anchor is Button)
        {
            _kindMenu.Show(anchor, new Point(0, anchor.Height));
        }
        else
        {
            _kindMenu.Show(Cursor.Position);
        }
    }

    private Task AddOfKindAsync(MapKind kind) => _kindParent is { } parent ? AddChildAsync(parent, kind) : AddMapAsync(kind);

    /// <summary>Thêm bản đồ cùng cấp bản đồ đang xem (menu "Thêm"; test gọi thẳng — hộp mở modal).</summary>
    internal Task AddMapAsync(MapKind kind) => OpenEditorAsync(null, kind: kind);

    /// <summary>Thêm bản đồ con của <paramref name="parentId"/>: điền sẵn cha + site, lưu xong đặt liên kết lên bản đồ cha (nếu để tích).</summary>
    internal Task AddChildAsync(Guid? parentId, MapKind kind) =>
        _editor is null && parentId is { } id && _state.Maps.GetValueOrDefault(id) is { } parent ? OpenEditorAsync(null, parent, kind) : Task.CompletedTask;

    private Task EditMapAsync() => _current is { } id && _state.Maps.GetValueOrDefault(id) is { } row ? OpenEditorAsync(row) : Task.CompletedTask;

    /// <summary>
    /// Thêm (<paramref name="row"/> null) hoặc sửa. Đăng nhập hỏi ngay khi mở; khi lưu kiểm lại (phiên có thể hết lúc hộp đang mở — huỷ đăng nhập thì hộp vẫn mở, không mất gì).
    /// <paramref name="parent"/>: thêm bản đồ con nhanh của bản đồ này.
    /// </summary>
    private async Task OpenEditorAsync(MapRow? row, MapRow? parent = null, MapKind kind = MapKind.Floor)
    {
        var operation = row is null ? UiOperation.MapAdd : UiOperation.MapEdit;
        if (RequireActor(operation) is null)
        {
            return;
        }

        // Thêm mới: cùng site, cùng cấp với bản đồ đang xem; thêm bản đồ con: cha + site của bản đồ cha
        var current = _current is { } id ? _state.Maps.GetValueOrDefault(id) : null;
        var (siteId, parentId) = parent is not null ? (parent.Settings.SiteId, (Guid?)parent.Id) : (current?.Settings.SiteId, current?.Settings.ParentId);
        var defaults = kind == MapKind.Geo ? MapDraft.CreateGeo(string.Empty, siteId, parentId) : MapDraft.Create(string.Empty, siteId, parentId);
        // "Lấy khung đang xem": chỉ khi sửa đúng bản đồ GIS đang mở
        Func<GeoView?>? currentView = row is not null && row.Id == _openedMap && _canvas.IsGeo ? () => _canvas.CurrentGeoView : null;
        using var dialog = new MapEditDialog(row, defaults, _state, Sites(),
            (draft, image) => RequireActor(operation) is { } actor ? _catalog.SaveAsync(row?.Id, row?.Revision ?? 0, draft, image, actor, CancellationToken.None) : null,
            _context.Services.Errors,
            offerLink: parent is not null,
            currentView: currentView);
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && dialog.SavedId is { } saved)
        {
            Poll();
            if (dialog.PlaceLink && dialog.SavedParent is { } savedParent)
            {
                await PlaceLinkAsync(savedParent, saved);
            }

            OpenMap(saved);
        }
        else
        {
            // Kể cả khi "nơi khác đã sửa": đọc lại để lấy số phiên bản mới
            Poll();
        }
    }

    /// <summary>
    /// Lần lưu thứ hai của "Thêm bản đồ con": thêm liên kết tới <paramref name="childId"/> lên bản đồ cha theo <c>revision</c> hiện tại. Lỗi thì bản đồ con vẫn còn — báo rõ để đặt tay.
    /// </summary>
    internal async Task<bool> PlaceLinkAsync(Guid parentId, Guid childId)
    {
        if (_state.Maps.GetValueOrDefault(parentId) is not { } parent || _state.Maps.GetValueOrDefault(childId) is not { } child)
        {
            return false;
        }

        string reason;
        if (RequireActor(UiOperation.MapEdit) is not { } actor)
        {
            reason = UiText.Get("Map_LinkSignInCancelled");
        }
        else
        {
            try
            {
                var result = await _catalog.SaveAsync(parent.Id, parent.Revision, MapEditBridge.WithLink(parent.Settings, childId), MapImageChange.Keep, actor, CancellationToken.None);
                if (result.Succeeded)
                {
                    Poll();
                    return true;
                }

                reason = string.Join("; ", MapFormat.ProblemLines(result));
            }
            catch (Exception ex)
            {
                _context.Services.Errors.Report(UiText.Get("Map_AddChild"), ex);
                reason = ex.Message;
            }
        }

        if (!IsDisposed)
        {
            Poll();
            Notify(UiText.Format("Map_LinkFailed", child.Settings.Name, parent.Settings.Name, reason));
        }

        return false;
    }

    private async Task DeleteMapAsync()
    {
        if (_current is not { } id || _state.Maps.GetValueOrDefault(id) is not { } row || RequireActor(UiOperation.MapDelete) is null)
        {
            return;
        }

        if (_catalog.PreviewDelete(id) is not { } impact)
        {
            Poll();
            return;
        }

        if (impact.Children > 0)
        {
            // Báo trước, không gọi xoá: lõi cũng từ chối
            MessageBox.Show(FindForm(), UiText.Format("Map_DeleteBlocked", row.Settings.Name, impact.Children), UiText.Get("Op_MapDelete"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var confirm = MessageBox.Show(FindForm(), UiText.Format("Map_DeleteConfirm", row.Settings.Name, impact.Items, impact.Links), UiText.Get("Op_MapDelete"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.Yes || RequireActor(UiOperation.MapDelete) is not { } actor)
        {
            return;
        }

        await WriteAsync(UiText.Get("Op_MapDelete"), () => _catalog.DeleteAsync(id, actor, CancellationToken.None));
    }

    /// <summary>Đổi thứ tự trong các bản đồ cùng site, cùng cha.</summary>
    private async Task MoveAsync(int step)
    {
        if (_current is not { } id || _state.Maps.GetValueOrDefault(id) is not { } row)
        {
            return;
        }

        var siblings = Siblings(row);
        var index = siblings.FindIndex(s => s.Id == id);
        var target = index + step;
        if (index < 0 || target < 0 || target >= siblings.Count || RequireActor(UiOperation.MapEdit) is not { } actor)
        {
            return;
        }

        (siblings[index], siblings[target]) = (siblings[target], siblings[index]);
        await WriteAsync(UiText.Get("Op_MapEdit"), () => _catalog.ReorderAsync([.. siblings.Select(s => s.Id)], actor, CancellationToken.None));
    }

    // Anh em = cùng site, cùng cha (luật đổi thứ tự của lõi), theo thứ tự đang hiện trên cây
    private List<MapRow> Siblings(MapRow row)
    {
        var tree = _view?.Tree ?? new MapTree(_state);
        var candidates = row.Settings.ParentId is { } parent && _state.Maps.ContainsKey(parent) ? tree.Children(parent) : tree.Roots;
        return [.. candidates.Where(m => m.Settings.SiteId == row.Settings.SiteId && m.Settings.ParentId == row.Settings.ParentId)];
    }

    private async Task WriteAsync(string title, Func<Task<CatalogWriteResult<MapProblem>>> write)
    {
        try
        {
            var result = await write();
            if (!result.Succeeded && !IsDisposed)
            {
                MessageBox.Show(FindForm(), string.Join(Environment.NewLine, MapFormat.ProblemLines(result)), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            _context.Services.Errors.Report(title, ex);
            if (!IsDisposed)
            {
                MessageBox.Show(FindForm(), ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        if (!IsDisposed)
        {
            Poll();
        }
    }

    // ───────────────────────────── Sửa bản đồ (MAP-05)

    internal MapEditor? Editor => _editor;

    internal MapEditPanel EditPanel => _editPanel;

    internal bool CanEnterEdit => _editor is null && _layoutButton.Enabled;

    internal bool CanSave => _editor is not null && _saveButton.Enabled;

    /// <summary>Hỏi có / không (mặc định hộp thông báo; test thay).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool> Confirm { get; set; }

    /// <summary>Báo một điều (mặc định hộp thông báo; test thay).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<string> Notify { get; set; }

    /// <summary>Bản đồ như đang sửa: thuộc tính và <c>revision</c> lúc bắt đầu sửa, mục theo bản đang sửa.</summary>
    private MapRow? EditingRow =>
        _editor is not null && _editingRow is { } row ? row with { Settings = MapEditBridge.Apply(row.Settings, _editor.Items) } : null;

    /// <summary>Vào chế độ sửa bản đồ đang xem (nút "Sửa bản đồ"; test gọi thẳng). false = không vào được hoặc huỷ đăng nhập.</summary>
    internal bool EnterEdit()
    {
        if (_editor is not null || _current is not { } id || _state.Maps.GetValueOrDefault(id) is not { } row || !_layoutButton.Enabled
            || RequireActor(UiOperation.MapLayout) is null)
        {
            return false;
        }

        _editingRow = row;
        _editor = new MapEditor(MapEditBridge.ToEdit(row.Settings));
        _placed = [.. _editor.Items.Keys];
        _editor.Changed += Editor_Changed;
        HideInfo();
        _canvas.SetEditor(_editor);
        _editPanel.Attach(_editor, Sites(), row.Settings.SiteId, _state, geo: row.Settings.Kind == MapKind.Geo);
        _editPanel.Visible = true;
        RefreshMap();
        _canvas.Focus();
        return true;
    }

    /// <summary>Nút Huỷ: còn thay đổi thì hỏi.</summary>
    internal void CancelEdit()
    {
        if (!_saving && ConfirmLeaveEdit())
        {
            ExitEdit();
        }
    }

    /// <summary>Lưu cả bản đồ theo <c>revision</c> lúc bắt đầu sửa. Huỷ đăng nhập ⇒ giữ nguyên thay đổi; nơi khác vừa sửa ⇒ hỏi tải lại hay ở lại.</summary>
    internal async Task SaveEditAsync()
    {
        if (_editor is not { IsDirty: true } editor || _editingRow is not { } original || _saving || editor.IsDragging || editor.IsDrawingFence)
        {
            return;
        }

        if (RequireActor(UiOperation.MapLayout) is not { } actor)
        {
            return;
        }

        // Ghi lại đúng bản đã gửi: sửa tiếp trong lúc đang lưu vẫn là chưa lưu
        var sent = editor.Items;
        var draft = MapEditBridge.Apply(original.Settings, sent);
        _saving = true;
        UpdateButtons(EditingRow);
        CatalogWriteResult<MapProblem> result;
        try
        {
            result = await _catalog.SaveAsync(original.Id, original.Revision, draft, MapImageChange.Keep, actor, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _saving = false;
            _context.Services.Errors.Report(UiText.Get("Op_MapLayout"), ex);
            if (!IsDisposed)
            {
                // Không rõ đã lưu hay chưa: giữ thay đổi; nếu thật ra đã lưu, lần lưu sau sẽ báo "nơi khác đã sửa"
                Notify(UiText.Format("Map_SaveUnknown", ex.Message));
                Poll();
                RefreshMap();
            }

            return;
        }

        _saving = false;
        if (IsDisposed || !ReferenceEquals(_editor, editor))
        {
            return;
        }

        if (result.Succeeded)
        {
            editor.MarkSaved(sent);
            Poll();
            if (_state.Maps.GetValueOrDefault(original.Id) is { } saved)
            {
                _editingRow = saved;
            }

            if (!editor.IsDirty)
            {
                ExitEdit();
            }
            else
            {
                RefreshMap();
            }

            return;
        }

        if (result.Problems.Any(p => p.Problem.Issue is MapIssue.ModifiedElsewhere or MapIssue.NotFound))
        {
            Poll();
            if (Confirm(UiText.Get(result.Problems.Any(p => p.Problem.Issue == MapIssue.NotFound) ? "Map_SaveGone" : "Map_SaveConflict")))
            {
                // Tải lại: bỏ thay đổi, xem bản mới nhất
                ExitEdit();
            }
            else
            {
                RefreshMap();
            }

            return;
        }

        var objects = result.Problems.Select(p => p.Problem.Object).OfType<MapObject>().Select(MapSceneBuilder.ToKey).ToList();
        if (objects.Count > 0)
        {
            editor.SelectMany(objects, add: false);
        }

        RefreshMap();
        Notify(string.Join(Environment.NewLine, result.Problems.Select(p => p.Problem).Distinct().Select(p =>
            p.Object is { } o ? $"{MapSceneBuilder.NameOf(o, _state, _catalog.References)}: {MapFormat.Problem(p)}" : MapFormat.Problem(p))));
    }

    /// <summary>Đặt các đối tượng quanh giữa khung (nút "Đặt các mục đã chọn").</summary>
    internal int PlaceAtCenter(IReadOnlyList<SceneKey> keys)
    {
        if (_editor is null)
        {
            return 0;
        }

        var viewport = _canvas.Viewport;
        var center = viewport.ToMap(new PointF(viewport.View.Width / 2, viewport.View.Height / 2)).Inside();
        var placed = _editor.PlaceGrid(keys, center, MapEditBridge.GridStep(viewport, _canvas.DeviceDpi / 96.0));
        _canvas.Focus();
        return placed;
    }

    /// <summary>Vẽ hàng rào cho đầu vào đang chọn (độ dày giữ theo hàng rào cũ nếu có).</summary>
    internal bool BeginFence()
    {
        if (_editor is not { Selection.Count: 1 } editor || editor.Selection.First() is not { Kind: SceneItemKind.Input } key)
        {
            return false;
        }

        var started = editor.BeginFence(key, editor.Items.GetValueOrDefault(key)?.Fence?.Width ?? MapLimits.DefaultFenceWidth);
        _canvas.Focus();
        return started;
    }

    private void ExitEdit()
    {
        if (_editor is null)
        {
            return;
        }

        _editor.Changed -= Editor_Changed;
        _editor = null;
        _editingRow = null;
        _placed = [];
        _canvas.SetEditor(null);
        _editPanel.Attach(null, [], null, _state);
        _editPanel.Visible = false;
        if (_current is { } id && !_state.Maps.ContainsKey(id))
        {
            // Bản đồ vừa sửa đã bị xoá ở nơi khác
            OpenMap(FirstMap(_view?.Tree ?? new MapTree(_state)), remember: false);
            return;
        }

        RefreshMap();
    }

    private bool ConfirmLeaveEdit() => _editor is not { IsDirty: true } || Confirm(UiText.Get("Map_DiscardConfirm"));

    private void Editor_Changed(object? sender, EventArgs e)
    {
        if (_editor is null)
        {
            return;
        }

        RefreshMap();
        var placed = _editor.Items.Keys.ToHashSet();
        if (!placed.SetEquals(_placed))
        {
            _placed = placed;
            _editPanel.RefreshCandidates();
        }
    }

    /// <summary>"Chưa đặt": null = danh mục thiết bị / camera chưa nạp (không phải "không còn gì").</summary>
    private IReadOnlyList<MapCandidate>? LoadCandidates(Guid? site, string search)
    {
        if (_editor is null || _current is not { } id)
        {
            return [];
        }

        if (_versions is not { DevicesLoaded: true, CamerasLoaded: true })
        {
            return null;
        }

        try
        {
            var placed = _editor.Items.Keys.Select(MapSceneBuilder.ToObject).ToHashSet();
            var devices = _context.Services.Devices;
            var geo = _state.Maps.GetValueOrDefault(id)?.Settings.Kind == MapKind.Geo;
            return MapEditBridge.Unplaced(
                id, placed, devices.GetDevices(), devices.GetChannels(), _context.Services.Cameras.GetCameras(), _state, site, search, geo ? devices.GetSites() : null);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void UpdateReview(MapDraft draft)
    {
        var review = _catalog.Review(draft);
        var lines = review.Warnings.Select(w => new MapReviewLine(
                w.Object is { } o ? $"{MapSceneBuilder.NameOf(o, _state, _catalog.References)}: {UiText.Get("MapWarning_" + w.Kind)}" : UiText.Get("MapWarning_" + w.Kind),
                w.Object is { } item ? MapSceneBuilder.ToKey(item) : null))
            .ToList();
        if (!review.Complete)
        {
            lines.Add(new MapReviewLine(UiText.Get("Map_ReviewIncomplete"), null));
        }

        if (lines.Count == 0)
        {
            lines.Add(new MapReviewLine(UiText.Get("Map_ReviewNone"), null));
        }

        _editPanel.ShowReview(lines);
    }

    private void OpenIconLibrary()
    {
        if (RequireActor(UiOperation.MapIcons) is null)
        {
            return;
        }

        using var dialog = new MapIconLibraryDialog(
            () => _catalog.State,
            (name, png) => RequireActor(UiOperation.MapIcons) is { } actor ? _catalog.AddIconAsync(name, png, actor, CancellationToken.None) : null,
            id => RequireActor(UiOperation.MapIcons) is { } actor ? _catalog.DeleteIconAsync(id, actor, CancellationToken.None) : null,
            _context.Services.Errors);
        dialog.ShowDialog(FindForm());
        Poll();
    }

    // ───────────────────────────── Sở thích

    private MapPagePreferences LoadPreferences()
    {
        try
        {
            return _context.Services.Preferences.Load().Map ?? new MapPagePreferences();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Đọc sở thích trang Bản đồ", ex);
            return new MapPagePreferences();
        }
    }

    private void SavePreferences(MapPagePreferences preferences)
    {
        _preferences = preferences;
        try
        {
            var store = _context.Services.Preferences;
            store.Save(store.Load() with { Map = preferences });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _context.Services.Errors.Report("Lưu sở thích trang Bản đồ", ex);
        }
    }
}

/// <summary>Khung thông tin của mục vừa bấm: tên, loại, thiết bị, kênh, site, trạng thái, số luật + nút mở trang liên quan. Control cố định, chỉ đổi chữ (không dựng lại).</summary>
internal sealed class MapInfoPanel : Panel
{
    private readonly PageContext _context;
    private readonly Label _titleLabel = new();
    private readonly Label _detailLabel = UiGrid.Label(secondary: false);
    private readonly Label _stateLabel = UiGrid.Label(secondary: false);
    private readonly Button _openButton = UiGrid.Button();
    private readonly Button _rulesButton = UiGrid.Button();
    private readonly Button _closeButton = UiGrid.Button();
    private MapObject? _item;

    public MapInfoPanel(PageContext context)
    {
        _context = context;
        Width = 280;
        BackColor = UiTheme.CardBackground;
        Padding = new Padding(12, 8, 12, 8);
        _titleLabel.AutoSize = true;
        _titleLabel.Font = UiTheme.TitleFont;
        _titleLabel.ForeColor = UiTheme.TextPrimary;
        _titleLabel.UseMnemonic = false;
        _titleLabel.MaximumSize = new Size(250, 0);
        _detailLabel.MaximumSize = new Size(250, 0);
        _stateLabel.MaximumSize = new Size(250, 0);
        UiTheme.StyleSecondary(_openButton);
        UiTheme.StyleSecondary(_rulesButton);
        UiTheme.StyleSecondary(_closeButton);
        UiIcons.Set(_openButton, IconChar.ArrowUpRightFromSquare);
        UiIcons.Set(_rulesButton, IconChar.Bell);
        UiIcons.Set(_closeButton, IconChar.Xmark);
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = UiTheme.CardBackground, AutoScroll = true };
        layout.Controls.AddRange([_titleLabel, _detailLabel, _stateLabel, _openButton, _rulesButton, _closeButton]);
        Controls.Add(layout);
        _openButton.Click += (_, _) => OpenRelated();
        _rulesButton.Click += (_, _) => _context.Navigate(PageCatalog.Rules);
        _closeButton.Click += (_, _) =>
        {
            Visible = false;
            Closed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Bấm "Vào bản đồ" trên liên kết.</summary>
    public event EventHandler<Guid>? OpenMapRequested;

    /// <summary>Bấm "Mở mặt bằng" trên mục Site (GIS-04).</summary>
    public event EventHandler<Guid>? OpenSiteRequested;

    public event EventHandler? Closed;

    internal string TitleText => _titleLabel.Text;

    internal string DetailText => _detailLabel.Text;

    internal string StateText => _stateLabel.Text;

    internal string OpenText => _openButton.Text;

    public void Localize()
    {
        _rulesButton.Text = UiText.Get("Map_OpenRules");
        _closeButton.Text = UiText.Get("Common_Close");
    }

    /// <param name="rules">Số luật của đầu vào; null = không áp dụng hoặc danh mục luật chưa nạp ("?").</param>
    public void ShowItem(MapObject item, MapCatalogState state, MapStateView view, MapReferences references, int? rules)
    {
        _item = item;
        _titleLabel.Text = MapSceneBuilder.NameOf(item, state, references);
        var lines = new List<string> { $"{UiText.Get("Map_InfoKind")}: {MapFormat.Kind(item.Kind)}" };
        switch (item.Kind)
        {
            case MapObjectKind.Input or MapObjectKind.Output:
                var channel = references.Channel(item);
                lines.Add($"{UiText.Get("Map_InfoDevice")}: {channel.Value?.DeviceName ?? "?"}");
                lines.Add($"{UiText.Get("Map_InfoChannel")}: {(item.Kind == MapObjectKind.Input ? "DI" : "DO")}{item.Index}");
                lines.Add($"{UiText.Get("Map_InfoSite")}: {SiteName(channel.State == LookupState.Unknown, channel.Value?.SiteId)}");
                if (item.Kind == MapObjectKind.Input)
                {
                    lines.Add($"{UiText.Get("Map_InfoRules")}: {(rules is { } count ? UiFormat.Number(count) : "?")}");
                }

                break;
            case MapObjectKind.Camera:
                var camera = references.Camera(item.Id);
                lines.Add($"{UiText.Get("Map_InfoSite")}: {SiteName(camera.State == LookupState.Unknown, camera.Value?.SiteId)}");
                break;
            case MapObjectKind.Site:
                lines.Add(UiText.Get(view.SiteArm(item.Id) switch
                {
                    MapArm.Armed => "SiteCard_Armed",
                    MapArm.Disarmed => "SiteCard_Disarmed",
                    _ => "SiteCard_ArmUnknown",
                }));
                lines.Add($"{UiText.Get("SiteCard_devices")} {(view.SiteDevices(item.Id) is { } devices ? UiFormat.Number(devices) : "?")}");
                lines.Add($"{UiText.Get("SiteCard_alarms")} {UiFormat.Number(view.SiteAlarms(item.Id))}");
                break;
            default:
                lines.Add(MapFormat.Summary(view.Summary(item.Id)));
                break;
        }

        _detailLabel.Text = string.Join(Environment.NewLine, lines);
        var visual = view.Of(item);
        _stateLabel.Text = $"{UiText.Get("Map_InfoState")}: {MapFormat.Visual(visual)}";
        _stateLabel.ForeColor = MapFormat.TreeColor(visual);
        _openButton.Text = UiText.Get(item.Kind switch
        {
            MapObjectKind.Input or MapObjectKind.Output => "Map_OpenDevices",
            MapObjectKind.Camera => "Map_OpenCameras",
            MapObjectKind.Site => "Map_OpenSiteMap",
            _ => "Map_OpenMap",
        });
        _rulesButton.Visible = item.Kind == MapObjectKind.Input;
    }

    private string SiteName(bool unknown, Guid? siteId)
    {
        if (unknown)
        {
            return "?";
        }

        if (siteId is not { } id)
        {
            return SitePicker.LocalTextOf(_context.Services.Devices);
        }

        try
        {
            return _context.Services.Devices.GetSites().FirstOrDefault(s => s.Id == id)?.Name ?? UiText.Get("Site_Missing");
        }
        catch (InvalidOperationException)
        {
            return "?";
        }
    }

    private void OpenRelated()
    {
        switch (_item)
        {
            case { Kind: MapObjectKind.Input or MapObjectKind.Output }:
                _context.Navigate(PageCatalog.Devices);
                break;
            case { Kind: MapObjectKind.Camera }:
                _context.Navigate(PageCatalog.Cameras);
                break;
            case { Kind: MapObjectKind.Map } link:
                OpenMapRequested?.Invoke(this, link.Id);
                break;
            case { Kind: MapObjectKind.Site } site:
                OpenSiteRequested?.Invoke(this, site.Id);
                break;
        }
    }
}
