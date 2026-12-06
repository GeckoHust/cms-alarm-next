using System.Globalization;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Cây bản đồ của trang Bản đồ (MAP-04): nhóm theo site ("(Chung)" trước), trong nhóm theo bản đồ cha / con, có ô tìm. Số bên cạnh tên = số mục bất thường (báo động + kích hoạt) của bản đồ và
/// các bản đồ con. Dựng lại khi danh mục đổi; trạng thái sống chỉ đổi chữ / màu của nút có sẵn, không dựng lại (giữ chỗ cuộn, nút đang mở).
/// </summary>
internal sealed class MapTreePanel : Panel
{
    private readonly TextBox _searchBox = UiGrid.Input(200);
    private readonly TreeView _tree = new();
    private readonly Dictionary<Guid, TreeNode> _nodes = [];
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _addChildItem = new();
    private MapCatalogState _state = MapCatalogState.Empty;
    private MapTree _mapTree = new(MapCatalogState.Empty);
    private IReadOnlyList<DeviceSite> _sites = [];
    private Func<Guid, MapSummary> _summary = _ => MapSummary.None;
    private bool _filling;
    private SiteSelection _scope = SiteSelection.All;
    private bool _localOnly;

    // Dấu loại bản đồ (GIS-03b): mặt bằng / GIS (quả cầu). Hệ thống vẽ ảnh, trang tự vẽ chữ (OwnerDrawText)
    private const int FloorImage = 0;
    private const int GeoImage = 1;
    private readonly ImageList _kindImages = new() { ColorDepth = ColorDepth.Depth32Bit };

    public MapTreePanel()
    {
        BackColor = UiTheme.CardBackground;
        Padding = new Padding(8);
        _searchBox.Dock = DockStyle.Top;
        _searchBox.TextChanged += (_, _) => Rebuild();
        _tree.Dock = DockStyle.Fill;
        _tree.BorderStyle = BorderStyle.None;
        _tree.BackColor = UiTheme.CardBackground;
        _tree.ForeColor = UiTheme.TextPrimary;
        _tree.HideSelection = false;
        _tree.FullRowSelect = false;   // cả dòng: hệ thống tô nền trắng ngoài phần chữ tự vẽ
        _tree.ShowLines = false;
        _tree.ItemHeight = Math.Max(_tree.ItemHeight, Font.Height + 8);
        var imageSize = LogicalToDeviceUnits(16);
        _kindImages.ImageSize = new Size(imageSize, imageSize);
        _kindImages.Images.Add(IconChar.Map.ToBitmap(UiTheme.TextSecondary, imageSize));
        _kindImages.Images.Add(IconChar.Globe.ToBitmap(UiTheme.Accent, imageSize));
        _tree.ImageList = _kindImages;

        // Tự vẽ chữ: dòng chọn mặc định nền trắng chữ đen, lệch nền tối và mất màu trạng thái
        _tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
        _tree.DrawNode += Tree_DrawNode;
        _tree.AfterSelect += (_, e) =>
        {
            if (!_filling && e.Node?.Tag is Guid id)
            {
                MapSelected?.Invoke(this, id);
            }
        };
        // Chuột phải: chọn nút dưới con trỏ rồi mới mở menu (TreeView mặc định không chọn khi bấm phải)
        UiMenus.ApplyDark(_menu);
        UiIcons.Set(_addChildItem, FontAwesome.Sharp.IconChar.Plus);
        _menu.Items.Add(_addChildItem);
        _addChildItem.Click += (_, _) =>
        {
            if (SelectedMap is { } id)
            {
                AddChildRequested?.Invoke(this, id);
            }
        };
        _tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.Node?.Tag is Guid)
            {
                _tree.SelectedNode = e.Node;
                _menu.Show(_tree, e.Location);
            }
        };
        Controls.Add(_tree);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = UiTheme.CardBackground });
        Controls.Add(_searchBox);
    }

    /// <summary>Người dùng chọn một bản đồ trên cây.</summary>
    public event EventHandler<Guid>? MapSelected;

    /// <summary>Chuột phải → "Thêm bản đồ con" của bản đồ này.</summary>
    public event EventHandler<Guid>? AddChildRequested;

    internal ToolStripMenuItem AddChildItem => _addChildItem;

    public Guid? SelectedMap => _tree.SelectedNode?.Tag as Guid?;

    internal TreeView Tree => _tree;

    internal TextBox SearchBox => _searchBox;

    /// <summary>Số bản đồ đang hiện (sau khi lọc).</summary>
    internal int VisibleMapCount => _nodes.Count;

    public void Localize()
    {
        _searchBox.PlaceholderText = UiText.Get("Map_Search");
        _addChildItem.Text = UiText.Get("Map_AddChild");
        Rebuild();
    }

    /// <summary>Dựng lại theo danh mục mới, giữ bản đồ đang chọn (không báo <see cref="MapSelected"/>).</summary>
    /// <param name="localOnly">
    /// Server chỉ có site Local (danh mục site đã nạp, không có site nào khác): nhóm bản đồ không gắn site mang tên Local thay "(Chung)" — như server độc lập
    /// của CMS cũ.
    /// </param>
    public void Fill(MapCatalogState state, MapTree tree, IReadOnlyList<DeviceSite> sites, Func<Guid, MapSummary> summary, bool localOnly = false)
    {
        _state = state;
        _mapTree = tree;
        _sites = sites;
        _localOnly = localOnly;
        _summary = summary;
        Rebuild();
    }

    /// <summary>
    /// Site đang làm việc (GD-05e): chỉ hiện nhóm của site đó và nhóm "(Chung)"; "Chưa có site" ⇒ chỉ nhóm "(Chung)" (bản đồ không gắn site là bản đồ chung).
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public SiteSelection Scope
    {
        get => _scope;
        set
        {
            if (_scope == value)
            {
                return;
            }

            _scope = value;
            Rebuild();
        }
    }

    /// <summary>Bản đồ có thuộc site đang làm việc không (bản đồ chung thuộc mọi site).</summary>
    public static bool InScope(MapRow map, SiteSelection scope) => map.Settings.SiteId is null || scope.Includes(map.Settings.SiteId);

    /// <summary>Trạng thái sống đổi: chỉ đổi chữ / màu.</summary>
    public void UpdateBadges(Func<Guid, MapSummary> summary)
    {
        _summary = summary;
        foreach (var (id, node) in _nodes)
        {
            Decorate(node, id);
        }
    }

    /// <summary>Chọn bản đồ trên cây mà không báo <see cref="MapSelected"/>. Bản đồ bị lọc mất thì bỏ lọc.</summary>
    public void Select(Guid? id)
    {
        if (id is { } mapId && !_nodes.ContainsKey(mapId) && _searchBox.TextLength > 0 && _state.Maps.ContainsKey(mapId))
        {
            _filling = true;
            _searchBox.Text = string.Empty;
            _filling = false;
            Rebuild();
        }

        _filling = true;
        try
        {
            _tree.SelectedNode = id is { } key && _nodes.TryGetValue(key, out var node) ? node : null;
            _tree.SelectedNode?.EnsureVisible();
        }
        finally
        {
            _filling = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu.Dispose();
            _tree.ImageList = null;
            _kindImages.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Rebuild()
    {
        if (_filling)
        {
            return;
        }

        var selected = SelectedMap;
        var filter = _searchBox.Text.Trim();
        var groups = Groups();
        _filling = true;
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            _nodes.Clear();
            foreach (var (siteId, roots) in groups)
            {
                var children = roots.Select(r => Node(r, filter)).OfType<TreeNode>().ToList();
                if (children.Count == 0)
                {
                    continue;
                }

                var group = new TreeNode(SiteName(siteId)) { ForeColor = UiTheme.TextSecondary };
                group.Nodes.AddRange([.. children]);
                _tree.Nodes.Add(group);
            }

            _tree.ExpandAll();
            _tree.SelectedNode = selected is { } id && _nodes.TryGetValue(id, out var node) ? node : null;
        }
        finally
        {
            _tree.EndUpdate();
            _filling = false;
        }
    }

    // Nhóm theo site của bản đồ gốc: "(Chung)" trước, rồi theo tên site; site không còn trong danh mục đứng cuối
    private List<(Guid? Site, List<MapRow> Roots)> Groups()
    {
        var order = _sites.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return
        [
            .. _mapTree.Roots
                .Where(r => InScope(r, _scope))
                .GroupBy(r => r.Settings.SiteId)
                .OrderBy(g => g.Key is null ? -1 : order.GetValueOrDefault(g.Key.Value, int.MaxValue))
                .Select(g => (g.Key, g.ToList())),
        ];
    }

    private string SiteName(Guid? siteId) =>
        siteId is not { } id ? (_localOnly ? SitePicker.LocalText : UiText.Get("Map_SiteCommon")) : _sites.FirstOrDefault(s => s.Id == id)?.Name ?? UiText.Get("Site_Missing");

    // Bản đồ khớp tìm kiếm, hoặc có bản đồ con khớp, thì hiện
    private TreeNode? Node(MapRow map, string filter)
    {
        var children = _mapTree.Children(map.Id).Select(c => Node(c, filter)).OfType<TreeNode>().ToList();
        var matches = filter.Length == 0
            || CultureInfo.InvariantCulture.CompareInfo.IndexOf(map.Settings.Name, filter, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        if (!matches && children.Count == 0)
        {
            return null;
        }

        var image = map.Settings.Kind == MapKind.Geo ? GeoImage : FloorImage;
        var node = new TreeNode { Tag = map.Id, ImageIndex = image, SelectedImageIndex = image };
        node.Nodes.AddRange([.. children]);
        _nodes[map.Id] = node;
        Decorate(node, map.Id);
        return node;
    }

    private void Tree_DrawNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node is not { } node || e.Bounds.IsEmpty)
        {
            return;
        }

        var selected = (e.State & TreeNodeStates.Selected) != 0;
        using (var back = new SolidBrush(selected ? UiTheme.Selection : _tree.BackColor))
        {
            e.Graphics.FillRectangle(back, e.Bounds);
        }

        var color = node.ForeColor.IsEmpty ? _tree.ForeColor : node.ForeColor;
        TextRenderer.DrawText(e.Graphics, node.Text, node.NodeFont ?? _tree.Font, e.Bounds, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    private void Decorate(TreeNode node, Guid id)
    {
        var name = _state.Maps.GetValueOrDefault(id)?.Settings.Name ?? string.Empty;
        var summary = _summary(id);
        var text = summary.Abnormal > 0 ? $"{name}  ● {UiFormat.Number(summary.Abnormal)}" : name;
        if (node.Text != text)
        {
            node.Text = text;
        }

        var color = MapFormat.TreeColor(summary.Worst);
        if (node.ForeColor != color)
        {
            node.ForeColor = color;
        }
    }
}
