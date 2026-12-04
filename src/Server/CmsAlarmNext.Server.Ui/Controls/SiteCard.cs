using System.Drawing.Drawing2D;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Sites;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Controls;

/// <summary>Vẽ nền bo góc dùng chung cho ô số và thẻ site.</summary>
internal static class CardPainter
{
    public static void Fill(Graphics g, Control control, Color? stripe = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, control.Width - 1, control.Height - 1);
        using var path = Rounded(rect, control.LogicalToDeviceUnits(8));
        using (var brush = new SolidBrush(UiTheme.CardBackground))
        {
            g.FillPath(brush, path);
        }

        if (stripe is { } color)
        {
            // Vạch màu trạng thái bên trái như thẻ máy chủ của VMS Pro
            var old = g.Clip;
            g.SetClip(path);
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, 0, 0, control.LogicalToDeviceUnits(4), control.Height);
            g.Clip = old;
        }
    }

    private static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color ForHealth(SiteHealth health) => health switch
    {
        SiteHealth.Alarm => UiTheme.StatusAlarm,
        SiteHealth.Trouble => UiTheme.StatusTrouble,
        SiteHealth.Ok => UiTheme.StatusOk,
        _ => UiTheme.StatusOff,
    };
}

/// <summary>Ô số ở hàng trên trang Tổng quan hệ thống (GD-05c): nhãn nhỏ + số lớn.</summary>
internal sealed class StatTile : Panel
{
    private static readonly Font ValueFont = new("Segoe UI Semibold", 16F, FontStyle.Regular, GraphicsUnit.Point);
    private readonly string _captionKey;
    private readonly Label _caption;

    public StatTile(string name, string captionKey)
    {
        Name = name;
        _captionKey = captionKey;
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        Margin = new Padding(6);
        Padding = new Padding(14, 8, 8, 6);
        BackColor = UiTheme.PageBackground;
        _caption = new Label
        {
            // Hai dòng: cửa sổ 1024 px chia 6 ô còn ~90 px / nhãn
            Dock = DockStyle.Top, AutoSize = false, Height = 36, AutoEllipsis = false, UseMnemonic = false,
            ForeColor = UiTheme.TextSecondary, BackColor = UiTheme.CardBackground,
        };
        Value = new Label
        {
            Name = name + "Value", Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, UseMnemonic = false, Text = "—",
            Font = ValueFont, ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.CardBackground, TextAlign = ContentAlignment.BottomLeft,
        };
        Controls.Add(Value);
        Controls.Add(_caption);
    }

    public Label Value { get; }

    public void Localize() => _caption.Text = UiText.Get(_captionKey);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        CardPainter.Fill(e.Graphics, this);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Invalidate();
    }
}

/// <summary>Thanh tỉ lệ kết nối (đang kết nối / đang bật): đầy = tốt.</summary>
internal sealed class RatioBar : Control
{
    private double? _ratio;

    public RatioBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        BackColor = UiTheme.CardBackground;
    }

    /// <summary>null = chưa rõ (vẽ thanh trống).</summary>
    public double? Ratio => _ratio;

    public void SetRatio(double? ratio)
    {
        var clamped = ratio is { } r ? Math.Clamp(r, 0, 1) : (double?)null;
        if (clamped == _ratio)
        {
            return;
        }

        _ratio = clamped;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var bar = new Rectangle(0, (Height - LogicalToDeviceUnits(5)) / 2, Width, LogicalToDeviceUnits(5));
        using var track = new SolidBrush(Color.FromArgb(84, 110, 122));
        e.Graphics.FillRectangle(track, bar);
        if (_ratio is { } ratio && ratio > 0)
        {
            using var fill = new SolidBrush(ratio >= 1 ? UiTheme.StatusOk : UiTheme.Accent);
            e.Graphics.FillRectangle(fill, bar.Left, bar.Top, (int)Math.Round(bar.Width * ratio), bar.Height);
        }
    }
}

/// <summary>
/// Thẻ một site trên trang Tổng quan hệ thống (GD-05c, như thẻ máy chủ của web admin VMS Pro): chấm + vạch màu trạng thái, tên, mô tả, thanh kết nối
/// thiết bị / camera, các số đếm, nút "Mở bảng điều khiển". Bấm đúp thẻ = bấm nút.
/// </summary>
internal sealed class SiteCard : Panel
{
    private readonly Label _dot;
    private readonly Label _name;
    private readonly Label _description;
    private readonly Label _arm;
    private readonly Label _deviceCaption;
    private readonly Label _cameraCaption;
    private readonly RatioBar _deviceBar = new() { Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 0) };
    private readonly RatioBar _cameraBar = new() { Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 0) };
    private readonly Label _deviceRatio;
    private readonly Label _cameraRatio;
    private readonly Dictionary<string, (Label Caption, Label Value)> _metrics = [];
    private readonly Button _open;
    private SiteHealth _health = SiteHealth.Unknown;

    public SiteCard(SiteSummary summary)
    {
        Summary = summary;
        DoubleBuffered = true;
        BackColor = UiTheme.PageBackground;
        Padding = new Padding(16, 10, 12, 10);
        Margin = Padding.Empty;

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            BackColor = UiTheme.CardBackground,
            Margin = Padding.Empty,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29F));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29F));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));

        // Hàng tiêu đề: chấm, tên, ARM (GD-05b), mô tả
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _dot = new Label { Name = "siteDot", AutoSize = true, Anchor = AnchorStyles.Left, Text = "●", Margin = new Padding(0, 0, 4, 0), BackColor = UiTheme.CardBackground };
        _name = new Label
        {
            Name = "siteName", AutoSize = true, Anchor = AnchorStyles.Left, Font = UiTheme.TitleFont, ForeColor = UiTheme.TextPrimary,
            BackColor = UiTheme.CardBackground, UseMnemonic = false, Margin = new Padding(0, 0, 8, 0),
        };
        _description = new Label
        {
            Name = "siteDescription", AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight,
            ForeColor = UiTheme.TextSecondary, BackColor = UiTheme.CardBackground, UseMnemonic = false, Margin = Padding.Empty,
        };
        _arm = new Label
        {
            Name = "siteArm", AutoSize = true, Anchor = AnchorStyles.Left, UseMnemonic = false, Font = UiTheme.BodyFont,
            BackColor = UiTheme.ChipBackground, Padding = new Padding(6, 1, 6, 1), Margin = new Padding(0, 0, 8, 0),
        };
        header.Controls.Add(_dot, 0, 0);
        header.Controls.Add(_name, 1, 0);
        header.Controls.Add(_arm, 2, 0);
        header.Controls.Add(_description, 3, 0);
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        table.Controls.Add(header, 0, 0);
        table.SetColumnSpan(header, 4);

        (_deviceCaption, _deviceRatio) = AddBar(table, 1, _deviceBar);
        (_cameraCaption, _cameraRatio) = AddBar(table, 2, _cameraBar);

        var row = 3;
        foreach (var pair in new[] { ("devices", "alarms"), ("devicesLost", "unknown"), ("cameras", "camerasLost"), ("maps", "rules") })
        {
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            AddMetric(table, pair.Item1, 0, row);
            AddMetric(table, pair.Item2, 2, row);
            row++;
        }

        _open = new Button { Name = "openSiteButton", Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        UiTheme.StyleSecondary(_open);
        _open.Click += (_, _) => RaiseOpen();
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
        table.Controls.Add(_open, 0, row);
        table.SetColumnSpan(_open, 4);
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        table.RowCount = row + 2;

        Controls.Add(table);
        foreach (var control in Descendants(table).Where(c => c is not Button))
        {
            control.DoubleClick += (_, _) => RaiseOpen();
        }

        DoubleClick += (_, _) => RaiseOpen();
        Localize();
        Show(summary);
    }

    /// <summary>Bấm "Mở bảng điều khiển" hoặc bấm đúp thẻ.</summary>
    public event EventHandler? OpenRequested;

    public SiteSummary Summary { get; private set; }

    /// <summary>Chiều cao chuẩn (đơn vị logic 96 DPI).</summary>
    public const int LogicalHeight = 226;

    internal string MetricText(string key) => _metrics[key].Value.Text;

    internal Color MetricColor(string key) => _metrics[key].Value.ForeColor;

    internal Color HealthColor => _dot.ForeColor;

    internal string ArmText => _arm.Text;

    /// <summary>Như bấm nút "Mở bảng điều khiển" (test; <see cref="Button.PerformClick"/> không chạy khi thẻ chưa hiện).</summary>
    internal void PerformOpen() => RaiseOpen();

    private void RaiseOpen() => OpenRequested?.Invoke(this, EventArgs.Empty);

    public void Localize()
    {
        _deviceCaption.Text = UiText.Get("SiteCard_DeviceBar");
        _cameraCaption.Text = UiText.Get("SiteCard_CameraBar");
        foreach (var (key, (caption, _)) in _metrics)
        {
            caption.Text = UiText.Get("SiteCard_" + key);
        }

        _open.Text = UiText.Get("SiteCard_Open") + " →";
        Show(Summary);
    }

    public void Show(SiteSummary summary)
    {
        Summary = summary;
        _name.Text = summary.Name;
        _description.Text = summary.Description;
        (_arm.Text, _arm.ForeColor) = summary.Arm switch
        {
            ArmState.Armed => (UiText.Get("SiteCard_Armed"), UiTheme.StatusOk),
            ArmState.Disarmed => (UiText.Get("SiteCard_Disarmed"), UiTheme.TextSecondary),
            _ => (UiText.Get("SiteCard_ArmUnknown"), UiTheme.StatusTrouble),
        };
        _health = summary.Health;
        _dot.ForeColor = CardPainter.ForHealth(_health);

        ShowRatio(_deviceBar, _deviceRatio, summary.Devices);
        ShowRatio(_cameraBar, _cameraRatio, summary.Cameras);
        SetMetric("devices", summary.Devices?.Total, null);
        SetMetric("devicesLost", summary.Devices?.Disconnected, UiTheme.StatusAlarm);
        SetMetric("unknown", summary.Devices is null || summary.Cameras is null ? null : summary.Devices.Unknown + summary.Cameras.Unknown, UiTheme.StatusTrouble);
        SetMetric("cameras", summary.Cameras?.Total, null);
        SetMetric("camerasLost", summary.Cameras?.Disconnected, UiTheme.StatusAlarm);
        SetMetric("maps", summary.Maps, null);
        SetMetric("rules", summary.Rules, null);
        SetMetric("alarms", summary.Alarms, UiTheme.StatusAlarm);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        CardPainter.Fill(e.Graphics, this, CardPainter.ForHealth(_health));
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        Invalidate();
    }

    private static void ShowRatio(RatioBar bar, Label text, ConnectionCounts? counts)
    {
        if (counts is null)
        {
            bar.SetRatio(null);
            text.Text = "—";
            return;
        }

        bar.SetRatio(counts.Active == 0 ? null : (double)counts.Connected / counts.Active);
        text.Text = UiText.Format("SiteCard_Ratio", UiFormat.Number(counts.Connected), UiFormat.Number(counts.Active));
    }

    private void SetMetric(string key, int? value, Color? whenPositive)
    {
        var label = _metrics[key].Value;
        label.Text = value is { } v ? UiFormat.Number(v) : "—";
        label.ForeColor = value > 0 && whenPositive is { } color ? color : UiTheme.TextPrimary;
    }

    /// <summary>
    /// Hàng thanh kết nối: nhãn | thanh (co giãn) | tỉ lệ (rộng theo chữ). Tỉ lệ không bao giờ bị cắt khi số lớn (vd "1.111 / 1.116") — thanh tự ngắn lại.
    /// </summary>
    private static (Label Caption, Label Value) AddBar(TableLayoutPanel table, int row, RatioBar bar)
    {
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
        var caption = Caption();
        var value = new Label
        {
            Name = "ratio", AutoSize = true, Anchor = AnchorStyles.Right, TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false,
            ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.CardBackground, Margin = new Padding(6, 0, 10, 0),
        };
        var cell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = UiTheme.CardBackground,
        };
        cell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        cell.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        cell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        cell.Controls.Add(bar, 0, 0);
        cell.Controls.Add(value, 1, 0);
        table.Controls.Add(caption, 0, row);
        table.Controls.Add(cell, 1, row);
        table.SetColumnSpan(cell, 3);
        return (caption, value);
    }

    private void AddMetric(TableLayoutPanel table, string key, int column, int row)
    {
        var caption = Caption();
        var value = Value();
        value.Name = "metric_" + key;
        table.Controls.Add(caption, column, row);
        table.Controls.Add(value, column + 1, row);
        _metrics[key] = (caption, value);
    }

    private static Label Caption() => new()
    {
        AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
        ForeColor = UiTheme.TextSecondary, BackColor = UiTheme.CardBackground, Margin = Padding.Empty,
    };

    private static Label Value() => new()
    {
        AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false,
        ForeColor = UiTheme.TextPrimary, BackColor = UiTheme.CardBackground, Margin = new Padding(0, 0, 10, 0),
    };

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}

/// <summary>
/// Khung xếp thẻ site thành lưới tự chia cột theo độ rộng (tối thiểu ~300 px / thẻ, tối đa 3 cột); tự đặt chiều cao bằng nội dung để trang cuộn.
/// </summary>
internal sealed class SiteCardPanel : Panel
{
    private const int MinCardWidth = 300;
    private const int Gap = 12;
    private readonly Label _empty;

    public SiteCardPanel()
    {
        Name = "siteCardPanel";
        BackColor = UiTheme.PageBackground;
        _empty = new Label
        {
            Name = "siteCardsEmpty", AutoSize = false, Visible = false, ForeColor = UiTheme.TextSecondary, BackColor = UiTheme.PageBackground,
            TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
        };
        Controls.Add(_empty);
    }

    public IEnumerable<SiteCard> Cards => Controls.OfType<SiteCard>();

    /// <summary>Chữ khi không có thẻ (chưa nạp / chưa có site); null = ẩn.</summary>
    public void ShowEmpty(string? text)
    {
        _empty.Text = text ?? string.Empty;
        _empty.Visible = text is not null;
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var gap = LogicalToDeviceUnits(Gap);
        var cards = Cards.ToArray();
        var width = Math.Max(0, ClientSize.Width - Padding.Horizontal);
        var columns = Math.Clamp((width + gap) / (LogicalToDeviceUnits(MinCardWidth) + gap), 1, 3);
        var cardWidth = Math.Max(1, (width - (columns - 1) * gap) / columns);
        var cardHeight = LogicalToDeviceUnits(SiteCard.LogicalHeight);
        var y = Padding.Top;
        for (var i = 0; i < cards.Length; i++)
        {
            var column = i % columns;
            var top = Padding.Top + (i / columns) * (cardHeight + gap);
            cards[i].SetBounds(Padding.Left + column * (cardWidth + gap), top, cardWidth, cardHeight);
            y = top + cardHeight;
        }

        if (_empty.Visible)
        {
            _empty.SetBounds(Padding.Left, y, width, LogicalToDeviceUnits(32));
            y += _empty.Height;
        }

        var height = y + Padding.Bottom;
        if (Height != height)
        {
            Height = height;
        }
    }
}
