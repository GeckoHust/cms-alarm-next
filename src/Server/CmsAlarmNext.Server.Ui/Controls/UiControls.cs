using System.ComponentModel;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Controls;

/// <summary>
/// Chip lọc có chấm màu và số đếm (vd "● Mất kết nối 3"). Bấm để chọn; trang tự bỏ chọn các chip cùng nhóm.
/// Tự vẽ để giữ nền tối (nút WinForms không bo góc, không vẽ chấm màu).
/// </summary>
internal sealed class StatusChip : Control
{
    private bool _selected;
    private bool _hover;
    private Color? _dotColor;

    public StatusChip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Cursor = Cursors.Hand;
        BackColor = UiTheme.PageBackground;
        ForeColor = UiTheme.TextPrimary;
        Margin = new Padding(0, 2, 6, 2);
        TabStop = true;
    }

    /// <summary>Màu chấm; null = không vẽ chấm (chip "Tất cả").</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? DotColor
    {
        get => _dotColor;
        set
        {
            if (_dotColor != value)
            {
                _dotColor = value;
                Invalidate();
            }
        }
    }

    /// <summary>Chữ dùng màu cảnh báo khi số đếm &gt; 0 (vd mất kết nối).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? AlertColor { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Count { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Label { get; set; } = string.Empty;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Invalidate();
            }
        }
    }

    public void SetContent(string label, int count)
    {
        Label = label;
        Count = count;
        SetText($"{label} {count}");
    }

    /// <summary>Chip chỉ hiển thị (không số đếm), vd kênh trong khung chi tiết.</summary>
    public void SetText(string text)
    {
        if (Text == text)
        {
            return;   // không đổi ⇒ không đo lại kích thước (tránh xếp lại cả hàng mỗi nhịp)
        }

        Text = text;
        Size = Measure();
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            OnClick(EventArgs.Empty);
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? UiTheme.PageBackground);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var alert = AlertColor is { } a && Count > 0 ? a : (Color?)null;
        var fill = _selected ? UiTheme.Selection : _hover ? UiTheme.CardBackground : UiTheme.PageBackground;
        var border = _selected ? UiTheme.Accent : alert ?? UiTheme.GridLine;
        using (var path = RoundRect(rect, Height / 2))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        var x = Pad;
        if (DotColor is { } dot)
        {
            var size = Font.Height / 2;
            using var dotBrush = new SolidBrush(dot);
            g.FillEllipse(dotBrush, x, (Height - size) / 2, size, size);
            x += size + Pad / 2;
        }

        var color = _selected ? UiTheme.Accent : alert ?? UiTheme.TextPrimary;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x - Pad + 2, Height), color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(rect, -2, -2));
        }
    }

    private int Pad => LogicalToDeviceUnits(10);

    private Size Measure()
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix);
        var dot = DotColor is null ? 0 : Font.Height / 2 + Pad / 2;
        return new Size(text.Width + dot + Pad * 2, Font.Height + LogicalToDeviceUnits(10));
    }

    private static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var d = Math.Max(2, radius * 2);
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// Ô nhập số nguyên nền tối (thay <see cref="NumericUpDown"/>: nút lên / xuống luôn vẽ nền sáng và tự đặt lại vị trí, để lại khối trắng).
/// Chỉ nhận chữ số; phím ↑ / ↓ và cuộn chuột tăng / giảm theo <see cref="Increment"/>; rời ô thì kẹp về [Minimum, Maximum].
/// </summary>
internal sealed class IntBox : TextBox
{
    private decimal _value;
    private bool _updating;

    public IntBox()
    {
        TextAlign = HorizontalAlignment.Left;
        Text = "0";
    }

    public event EventHandler? ValueChanged;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Minimum { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Maximum { get; set; } = 100;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Increment { get; set; } = 1;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => _value;
        set
        {
            var clamped = Math.Clamp(Math.Round(value), Minimum, Maximum);
            var changed = clamped != _value;
            _value = clamped;
            _updating = true;
            Text = clamped.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _updating = false;
            if (changed)
            {
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
        {
            e.Handled = true;
        }

        base.OnKeyPress(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            Value = Parsed() + (e.KeyCode == Keys.Up ? Increment : -Increment);
            SelectAll();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (Focused)
        {
            Value = Parsed() + (e.Delta > 0 ? Increment : -Increment);
        }

        base.OnMouseWheel(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (_updating)
        {
            return;
        }

        // Đang gõ: cập nhật giá trị nếu nằm trong dải (không kẹp giữa chừng để gõ được số nhiều chữ số)
        if (decimal.TryParse(Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var typed)
            && typed >= Minimum && typed <= Maximum && typed != _value)
        {
            _value = typed;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnLeave(EventArgs e)
    {
        Value = Parsed();
        base.OnLeave(e);
    }

    private decimal Parsed() =>
        decimal.TryParse(Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : _value;
}

/// <summary>
/// Ô chọn nền tối: tự vẽ lại viền và nút mũi tên sau khi hệ thống vẽ (mặc định viền trắng, nút mũi tên nền sáng — không đổi màu được).
/// Viền màu nhấn khi đang nhập.
/// </summary>
internal sealed class DarkComboBox : ComboBox
{
    private const int WmPaint = 0x000F;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WmPaint && IsHandleCreated)
        {
            PaintChrome();
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        Invalidate();
    }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        Invalidate();
    }

    private void PaintChrome()
    {
        using var g = Graphics.FromHwnd(Handle);
        var r = ClientRectangle;
        var buttonWidth = SystemInformation.VerticalScrollBarWidth;
        var button = new Rectangle(r.Right - buttonWidth - 1, r.Top + 1, buttonWidth, r.Height - 2);
        using (var back = new SolidBrush(UiTheme.InputBackground))
        {
            g.FillRectangle(back, button);
        }

        // Mũi tên xuống nhỏ
        var cx = button.Left + button.Width / 2;
        var cy = button.Top + button.Height / 2;
        var a = LogicalToDeviceUnits(4);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var arrow = new SolidBrush(Enabled ? UiTheme.TextSecondary : UiTheme.StatusOff))
        {
            g.FillPolygon(arrow, [new Point(cx - a, cy - a / 2), new Point(cx + a, cy - a / 2), new Point(cx, cy + a / 2 + 1)]);
        }

        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        using var border = new Pen(ContainsFocus ? UiTheme.Accent : Color.FromArgb(96, 96, 96));
        g.DrawRectangle(border, 0, 0, r.Width - 1, r.Height - 1);
        // Khoảng giữa viền ngoài và ô chữ (hệ thống vẽ trắng)
        using var inner = new Pen(UiTheme.InputBackground);
        g.DrawRectangle(inner, 1, 1, r.Width - 3, r.Height - 3);
    }
}

/// <summary>Menu chuột phải / menu thả nền tối (mặc định WinForms nền sáng).</summary>
internal static class UiMenus
{
    public static void ApplyDark(ToolStrip menu)
    {
        menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) { RoundedEdges = false };
        menu.BackColor = UiTheme.CardBackground;
        menu.ForeColor = UiTheme.TextPrimary;
        menu.Font = UiTheme.BodyFont;
        menu.ItemAdded += (_, e) => Style(e.Item);
        foreach (ToolStripItem item in menu.Items)
        {
            Style(item);
        }
    }

    private static void Style(ToolStripItem? item)
    {
        if (item is null)
        {
            return;
        }

        item.ForeColor = UiTheme.TextPrimary;
        if (item is ToolStripMenuItem menuItem)
        {
            menuItem.DropDown.BackColor = UiTheme.CardBackground;
            if (menuItem.DropDown is ToolStripDropDownMenu dropDown)
            {
                dropDown.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()) { RoundedEdges = false };
                dropDown.ShowImageMargin = true;
            }

            menuItem.DropDown.ItemAdded += (_, e) => Style(e.Item);
            foreach (ToolStripItem child in menuItem.DropDownItems)
            {
                Style(child);
            }
        }
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => UiTheme.Selection;
        public override Color MenuItemSelectedGradientBegin => UiTheme.Selection;
        public override Color MenuItemSelectedGradientEnd => UiTheme.Selection;
        public override Color MenuItemBorder => UiTheme.Selection;
        public override Color MenuBorder => UiTheme.GridLine;
        public override Color ToolStripDropDownBackground => UiTheme.CardBackground;
        public override Color ImageMarginGradientBegin => UiTheme.CardBackground;
        public override Color ImageMarginGradientMiddle => UiTheme.CardBackground;
        public override Color ImageMarginGradientEnd => UiTheme.CardBackground;
        public override Color SeparatorDark => UiTheme.GridLine;
        public override Color SeparatorLight => UiTheme.CardBackground;
        public override Color CheckBackground => UiTheme.Selection;
        public override Color CheckSelectedBackground => UiTheme.Selection;
        public override Color CheckPressedBackground => UiTheme.Selection;
    }
}

/// <summary>Tiêu đề nhóm trong form: chữ nhỏ màu nhấn và đường kẻ mảnh kéo hết chiều ngang (gọn hơn tiêu đề lớn + khoảng trống).</summary>
internal sealed class SectionLine : Control
{
    private static readonly Font HeaderFont = new("Segoe UI Semibold", 9F, FontStyle.Regular, GraphicsUnit.Point);

    public SectionLine()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.CardBackground;
        TabStop = false;
    }

    protected override Size DefaultSize => new(200, 24);

    protected override void OnTextChanged(EventArgs e)
    {
        Height = HeaderFont.Height + LogicalToDeviceUnits(6);
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var size = TextRenderer.MeasureText(e.Graphics, Text, HeaderFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var y = (Height - size.Height) / 2;
        TextRenderer.DrawText(e.Graphics, Text, HeaderFont, new Point(0, y), UiTheme.Accent, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var x = size.Width + LogicalToDeviceUnits(8);
        if (x < Width)
        {
            using var pen = new Pen(UiTheme.GridLine);
            e.Graphics.DrawLine(pen, x, Height / 2, Width, Height / 2);
        }
    }
}

/// <summary>Tiêu đề tab dạng chữ có gạch chân màu nhấn (thay cho nút bấm làm tab).</summary>
internal sealed class TabHeader : Control
{
    private bool _selected;
    private bool _hover;

    public TabHeader()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        BackColor = UiTheme.PageBackground;
        Margin = new Padding(0, 0, 18, 0);
        TabStop = true;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Invalidate();
            }
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        var text = TextRenderer.MeasureText(Text, UiTheme.TitleFont, Size.Empty, TextFormatFlags.NoPrefix);
        Size = new Size(text.Width + LogicalToDeviceUnits(8), text.Height + LogicalToDeviceUnits(12));
        base.OnTextChanged(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            OnClick(EventArgs.Empty);
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var color = _selected ? UiTheme.TextPrimary : _hover ? UiTheme.TextPrimary : UiTheme.TextSecondary;
        TextRenderer.DrawText(e.Graphics, Text, UiTheme.TitleFont, new Rectangle(0, 0, Width, Height - LogicalToDeviceUnits(4)), color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (_selected)
        {
            using var brush = new SolidBrush(UiTheme.Accent);
            e.Graphics.FillRectangle(brush, 0, Height - LogicalToDeviceUnits(3), Width, LogicalToDeviceUnits(3));
        }
    }
}
