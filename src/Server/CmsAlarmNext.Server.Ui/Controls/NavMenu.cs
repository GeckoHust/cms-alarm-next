using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Controls;

/// <summary>Một dòng của <see cref="NavMenu"/>: tiêu đề nhóm (<see cref="Key"/> null) hoặc mục bấm được.</summary>
public sealed record NavEntry(string? Key, string Text, IconChar Icon = IconChar.None)
{
    public static NavEntry Header(string text) => new(null, text);

    public static NavEntry Item(string key, string text, IconChar icon) => new(key, text, icon);

    public bool IsHeader => Key is null;
}

/// <summary>
/// Menu trái tự vẽ (GD-05a, thay <c>MaterialDrawer</c>): tiêu đề nhóm chữ nhỏ, mục có icon, mục đang chọn tô nền + vạch accent như web admin VMS Pro.
/// Cửa sổ thấp ⇒ cuộn (panel AutoScroll chứa khung vẽ cao bằng nội dung). Chỉ hiển thị — chọn trang do nơi dùng xử lý qua <see cref="ItemClicked"/>.
/// </summary>
internal sealed class NavMenu : Panel
{
    private const int ItemHeight = 38;
    private const int HeaderHeight = 34;
    private const int TopGap = 8;
    private const int IconSize = 18;

    private static readonly Font HeaderFont = new("Segoe UI Semibold", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
    private static readonly Color HoverBackground = Color.FromArgb(46, 60, 67);

    private readonly Canvas _canvas;
    private readonly Dictionary<(IconChar Icon, Color Color), Bitmap> _icons = [];
    private IReadOnlyList<NavEntry> _entries = [];
    private string? _selectedKey;
    private int _hoverIndex = -1;

    public NavMenu()
    {
        AutoScroll = true;
        BackColor = UiTheme.HeaderBackground;
        _canvas = new Canvas(this) { Dock = DockStyle.Top, BackColor = UiTheme.HeaderBackground };
        Controls.Add(_canvas);
    }

    /// <summary>Bấm một mục (không phát cho tiêu đề nhóm).</summary>
    public event EventHandler<string>? ItemClicked;

    public IReadOnlyList<NavEntry> Entries => _entries;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? SelectedKey
    {
        get => _selectedKey;
        set
        {
            if (_selectedKey == value)
            {
                return;
            }

            _selectedKey = value;
            _canvas.Invalidate();
        }
    }

    /// <summary>Đặt lại danh sách dòng (đổi ngôn ngữ gọi lại); giữ mục đang chọn.</summary>
    public void SetEntries(IEnumerable<NavEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = entries.ToArray();
        _hoverIndex = -1;
        _canvas.Height = ContentHeight();
        _canvas.Invalidate();
    }

    /// <summary>Vùng của mục <paramref name="key"/> trong toạ độ khung vẽ (test dùng); không có ⇒ <see cref="Rectangle.Empty"/>.</summary>
    internal Rectangle ItemBounds(string key)
    {
        var index = _entries.ToList().FindIndex(e => e.Key == key);
        return index < 0 ? Rectangle.Empty : RowBounds(index);
    }

    /// <summary>Giả lập bấm mục (test).</summary>
    internal void PerformClick(string key) => ItemClicked?.Invoke(this, key);

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ClearIcons();
        _canvas.Height = ContentHeight();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ClearIcons();
        }

        base.Dispose(disposing);
    }

    private int ContentHeight() => RowTop(_entries.Count) + LogicalToDeviceUnits(TopGap);

    private int RowHeight(NavEntry entry) => LogicalToDeviceUnits(entry.IsHeader ? HeaderHeight : ItemHeight);

    private int RowTop(int index)
    {
        var top = LogicalToDeviceUnits(TopGap);
        for (var i = 0; i < index && i < _entries.Count; i++)
        {
            top += RowHeight(_entries[i]);
        }

        return top;
    }

    private Rectangle RowBounds(int index) => new(0, RowTop(index), _canvas.Width, RowHeight(_entries[index]));

    private int IndexAt(Point point)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (RowBounds(i).Contains(point))
            {
                return i;
            }
        }

        return -1;
    }

    private Bitmap Icon(IconChar icon, Color color)
    {
        if (!_icons.TryGetValue((icon, color), out var bitmap))
        {
            bitmap = icon.ToBitmap(color, LogicalToDeviceUnits(IconSize));
            _icons[(icon, color)] = bitmap;
        }

        return bitmap;
    }

    private void ClearIcons()
    {
        foreach (var bitmap in _icons.Values)
        {
            bitmap.Dispose();
        }

        _icons.Clear();
    }

    private void PaintRows(Graphics g)
    {
        var pad = LogicalToDeviceUnits(14);
        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            var row = RowBounds(i);
            if (entry.IsHeader)
            {
                // Tiêu đề nhóm: chữ nhỏ, in hoa, màu phụ, sát đáy dòng (như "CẤU HÌNH THEO SERVER" của VMS Pro)
                TextRenderer.DrawText(g, entry.Text.ToUpperInvariant(), HeaderFont,
                    Rectangle.FromLTRB(row.Left + pad, row.Top, row.Right - pad, row.Bottom - LogicalToDeviceUnits(4)),
                    UiTheme.TextSecondary, TextFormatFlags.Bottom | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                continue;
            }

            var selected = entry.Key == _selectedKey;
            var card = Rectangle.FromLTRB(row.Left + LogicalToDeviceUnits(6), row.Top + LogicalToDeviceUnits(2),
                row.Right - LogicalToDeviceUnits(6), row.Bottom - LogicalToDeviceUnits(2));
            if (selected || i == _hoverIndex)
            {
                using var back = new SolidBrush(selected ? UiTheme.ChipBackground : HoverBackground);
                g.FillRectangle(back, card);
            }

            if (selected)
            {
                using var bar = new SolidBrush(UiTheme.Accent);
                g.FillRectangle(bar, card.Left, card.Top, LogicalToDeviceUnits(3), card.Height);
            }

            var color = selected ? UiTheme.Accent : UiTheme.TextPrimary;
            var iconLeft = card.Left + pad;
            if (entry.Icon != IconChar.None)
            {
                var image = Icon(entry.Icon, color);
                g.DrawImage(image, iconLeft, card.Top + (card.Height - image.Height) / 2, image.Width, image.Height);
            }

            var textLeft = iconLeft + LogicalToDeviceUnits(IconSize + 12);
            TextRenderer.DrawText(g, entry.Text, UiTheme.BodyFont, Rectangle.FromLTRB(textLeft, card.Top, card.Right - LogicalToDeviceUnits(4), card.Bottom),
                color, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Khung vẽ cao bằng nội dung; panel ngoài lo cuộn.</summary>
    private sealed class Canvas : Control
    {
        private readonly NavMenu _owner;

        public Canvas(NavMenu owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Tự tô nền: MaterialSkinManager tô lại BackColor control con theo form (đã thấy nền xám khác phần panel bên dưới)
            e.Graphics.Clear(UiTheme.HeaderBackground);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            _owner.PaintRows(e.Graphics);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var index = _owner.IndexAt(e.Location);
            if (index >= 0 && _owner._entries[index].IsHeader)
            {
                index = -1;
            }

            if (index != _owner._hoverIndex)
            {
                _owner._hoverIndex = index;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_owner._hoverIndex >= 0)
            {
                _owner._hoverIndex = -1;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var index = _owner.IndexAt(e.Location);
            if (index >= 0 && _owner._entries[index].Key is { } key)
            {
                _owner.ItemClicked?.Invoke(_owner, key);
            }
        }
    }
}
