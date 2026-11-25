using System.Drawing.Drawing2D;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Controls;

/// <summary>
/// Thẻ thông tin trên trang Tổng quan: tiêu đề có icon + các dòng "nhãn — giá trị" (+ thanh mức nếu cần).
/// Nền bo góc tự vẽ; bấm vào thẻ phát <see cref="Activated"/> (MainForm chuyển sang trang liên quan).
/// </summary>
internal sealed class InfoCard : Panel
{
    private readonly string _titleKey;
    private readonly PictureBox _iconBox;
    private readonly Label _titleLabel;
    private readonly TableLayoutPanel _rows;
    private readonly List<(Label Label, Func<string> Text)> _rowLabels = [];
    private readonly bool _clickable;
    private readonly int _pairs;
    private Font? _metricFont;
    private int _rowCount;
    private int _slotInRow;

    /// <param name="columnPairs">Số cặp "nhãn — giá trị" trên một hàng (2 cho thẻ nhiều dòng ngắn như Vai trò).</param>
    public InfoCard(string titleKey, IconChar icon, bool clickable, int columnPairs = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columnPairs, 1);
        _titleKey = titleKey;
        _clickable = clickable;
        _pairs = columnPairs;
        DoubleBuffered = true;
        BackColor = UiTheme.PageBackground;
        Padding = new Padding(14, 6, 14, 6);
        Margin = new Padding(6);
        Dock = DockStyle.Fill;

        _iconBox = new PictureBox
        {
            Dock = DockStyle.Left,
            Width = 26,
            SizeMode = PictureBoxSizeMode.CenterImage,
            BackColor = UiTheme.CardBackground,
            Image = icon.ToBitmap(UiTheme.Accent, 18),
        };
        _titleLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Font = UiTheme.TitleFont,
            ForeColor = UiTheme.Accent,
            BackColor = UiTheme.CardBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
        };
        var titleBar = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = UiTheme.CardBackground };
        titleBar.Controls.Add(_titleLabel);
        titleBar.Controls.Add(_iconBox);

        // Chỉ cao vừa các dòng (Dock Top + AutoSize): dòng không bị giãn cách khi thẻ cao hơn cần
        _rows = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2 * columnPairs,
            BackColor = UiTheme.CardBackground,
            AutoScroll = false,
        };
        for (var i = 0; i < columnPairs; i++)
        {
            _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F / columnPairs));
            _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F / columnPairs));
        }

        Controls.Add(_rows);
        Controls.Add(titleBar);

        if (clickable)
        {
            Cursor = Cursors.Hand;
            WireClick(this);
            WireClick(titleBar);
            WireClick(_iconBox);
            WireClick(_titleLabel);
            WireClick(_rows);
        }
    }

    public event EventHandler? Activated;

    /// <summary>Thêm dòng có nhãn dịch theo <paramref name="labelKey"/>; trả về nhãn giá trị để cập nhật.</summary>
    public Label AddRow(string labelKey) => AddRow(() => UiText.Get(labelKey));

    /// <summary>Thêm dòng có nhãn tính lại mỗi lần đổi ngôn ngữ (vd tên vai trò); trả về nhãn giá trị.</summary>
    public Label AddRow(Func<string> labelText) => AddRowCore(labelText);

    /// <summary>Số chính của thẻ cảnh báo: tách khỏi nhãn để đọc nhanh, không ép vào cột giá trị hẹp.</summary>
    public Label AddMetric(string labelKey)
    {
        // Dòng phụ chỉ chứa bộ đếm ngắn; dành phần lớn chiều ngang cho nhãn ở cửa sổ hẹp.
        if (_pairs == 1)
        {
            _rows.ColumnStyles[0].Width = 75F;
            _rows.ColumnStyles[1].Width = 25F;
        }
        _metricFont ??= new Font("Segoe UI Semibold", 28F, FontStyle.Regular, GraphicsUnit.Point);
        var value = new Label
        {
            AutoSize = true,
            Font = _metricFont,
            ForeColor = UiTheme.TextPrimary,
            BackColor = UiTheme.CardBackground,
            Margin = new Padding(3, 0, 3, 0),
            Text = "—",
            UseMnemonic = false,
        };
        var label = new Label
        {
            AutoSize = true,
            ForeColor = UiTheme.TextPrimary,
            BackColor = UiTheme.CardBackground,
            Margin = new Padding(3, 0, 3, 8),
            UseMnemonic = false,
        };
        foreach (var control in new[] { value, label })
        {
            _rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _rows.Controls.Add(control, 0, _rowCount++);
            _rows.SetColumnSpan(control, 2 * _pairs);
            if (_clickable)
            {
                WireClick(control);
            }
        }

        _rowLabels.Add((label, () => UiText.Get(labelKey)));
        return value;
    }

    /// <summary>Thêm thanh mức ngay dưới dòng vừa thêm.</summary>
    public MeterBar AddMeter()
    {
        var meter = new MeterBar { Dock = DockStyle.Top, Height = 5, Margin = new Padding(3, 0, 3, 4) };
        _rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 9F));
        _rowCount++;
        _slotInRow = 0;
        _rows.Controls.Add(meter, 0, _rowCount - 1);
        _rows.SetColumnSpan(meter, 2 * _pairs);
        if (_clickable)
        {
            WireClick(meter);
        }

        return meter;
    }

    public void ApplyLocalization()
    {
        _titleLabel.Text = UiText.Get(_titleKey);
        foreach (var (label, text) in _rowLabels)
        {
            label.Text = text();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var radius = LogicalToDeviceUnits(10);
        using var path = RoundedRectangle(rect, radius);
        using var brush = new SolidBrush(UiTheme.CardBackground);
        e.Graphics.FillPath(brush, path);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconBox.Image?.Dispose();
            _metricFont?.Dispose();
        }

        base.Dispose(disposing);
    }

    private Label AddRowCore(Func<string> labelText)
    {
        if (_slotInRow == 0)
        {
            _rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _rowCount++;
        }

        var rowIndex = _rowCount - 1;
        var column = _slotInRow * 2;
        _slotInRow = (_slotInRow + 1) % _pairs;
        var label = new Label
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            ForeColor = UiTheme.TextSecondary,
            BackColor = UiTheme.CardBackground,
            Margin = new Padding(3, 2, 3, 2),
            UseMnemonic = false,
        };
        var value = new Label
        {
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            ForeColor = UiTheme.TextPrimary,
            BackColor = UiTheme.CardBackground,
            Margin = new Padding(3, 2, 12, 2),
            TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false,
        };
        _rows.Controls.Add(label, column, rowIndex);
        _rows.Controls.Add(value, column + 1, rowIndex);
        _rowLabels.Add((label, labelText));
        if (_clickable)
        {
            WireClick(label);
            WireClick(value);
        }

        return value;
    }

    private void WireClick(Control control)
    {
        control.Cursor = Cursors.Hand;
        control.Click += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Thanh mức mảnh (CPU %, RAM %) — tự vẽ để hợp nền tối.</summary>
internal sealed class MeterBar : Control
{
    private double _percent;

    public MeterBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        BackColor = UiTheme.CardBackground;
    }

    public void SetPercent(double percent)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        if (Math.Abs(clamped - _percent) < 0.1)
        {
            return;
        }

        _percent = clamped;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var track = new SolidBrush(Color.FromArgb(84, 110, 122));
        e.Graphics.FillRectangle(track, ClientRectangle);
        var width = (int)Math.Round(ClientSize.Width * _percent / 100.0);
        if (width > 0)
        {
            var color = _percent >= 90 ? UiTheme.StatusAlarm : _percent >= 75 ? UiTheme.StatusTrouble : UiTheme.Accent;
            using var fill = new SolidBrush(color);
            e.Graphics.FillRectangle(fill, 0, 0, width, ClientSize.Height);
        }
    }
}
