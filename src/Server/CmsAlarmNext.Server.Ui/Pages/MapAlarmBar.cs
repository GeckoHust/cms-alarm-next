using System.Globalization;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>Một báo động trên dải; trang dựng chữ. <paramref name="OnMap"/> false = đầu vào chưa đặt lên bản đồ nào — vẫn hiện, bấm không làm gì.</summary>
internal sealed record MapAlarmEntry(MapObject Input, string Text, string Tip, bool OnMap);

/// <summary>
/// Dải báo động của trang Bản đồ (MAP-06): "N báo động:" rồi các báo động đang giữ theo thứ tự trang đưa vào (ưu tiên cao trước); không đủ chỗ thì "+N khác" mở danh sách đủ.
/// Cuối dải: "Tự chuyển khi báo động", "Giữ nhấp nháy N giây". Dòng luôn hiện (không có báo động thì ghi rõ) để khung vẽ không co / giãn mỗi khi báo động đến / hết.
/// Không chứa luật: trang dựng chữ, quyết định mở bản đồ nào. Mục là control dùng lại (không dựng lại mỗi lần đổi).
/// </summary>
internal sealed class MapAlarmBar : TableLayoutPanel
{
    private const int Gap = 14;

    private readonly Label _caption = new();
    private readonly Panel _items = new();
    private readonly List<LinkLabel> _links = [];
    private readonly LinkLabel _more = NewLink();
    private readonly ContextMenuStrip _moreMenu = new();
    private readonly FlowLayoutPanel _options = new() { AutoSize = true, WrapContents = false, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
    private readonly CheckBox _autoJumpBox = UiGrid.Check();
    private readonly Label _holdLabel = UiGrid.Label();
    private readonly IntBox _holdBox = UiGrid.Number((int)MapAlarmBoard.MinHold.TotalSeconds, (int)MapAlarmBoard.MaxHold.TotalSeconds, width: 58);
    private readonly Label _holdUnit = UiGrid.Label();
    private readonly ToolTip _tip = new();
    private IReadOnlyList<MapAlarmEntry> _entries = [];
    private int _shown;
    private int _hold = MapPagePreferences.DefaultHoldSeconds;
    private bool _filling;

    public MapAlarmBar()
    {
        Dock = DockStyle.Top;
        AutoSize = true;
        ColumnCount = 3;
        RowCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        BackColor = UiTheme.PageBackground;
        Margin = Padding.Empty;
        Padding = new Padding(0, 0, 0, 2);

        _caption.AutoSize = true;
        _caption.UseMnemonic = false;
        _caption.Margin = new Padding(0, 6, 8, 0);
        _caption.Font = UiTheme.TitleFont;

        // Mục tự xếp trong khung một dòng: không đủ chỗ thì dừng, phần còn lại vào "+N khác"
        _items.Dock = DockStyle.Fill;
        _items.Margin = Padding.Empty;
        _items.BackColor = UiTheme.PageBackground;
        _items.Height = 1;   // cao theo dòng (chữ đầu dải, ô tuỳ chọn); Panel không tự co nên phải đặt nhỏ
        _items.Resize += (_, _) => LayoutItems();
        _more.LinkColor = UiTheme.Accent;
        _more.ActiveLinkColor = UiTheme.Accent;
        _more.VisitedLinkColor = UiTheme.Accent;
        _more.Visible = false;
        _more.LinkClicked += (_, _) => ShowMoreMenu();
        _items.Controls.Add(_more);
        UiMenus.ApplyDark(_moreMenu);

        _autoJumpBox.Margin = new Padding(12, 7, 12, 0);
        _autoJumpBox.CheckedChanged += (_, _) =>
        {
            if (!_filling)
            {
                AutoJumpChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        _holdLabel.Margin = new Padding(0, 7, 4, 0);
        _holdBox.Margin = new Padding(0, 3, 4, 0);
        _holdUnit.Margin = new Padding(0, 7, 0, 0);

        // Áp khi rời ô hoặc Enter, không theo từng phím: gõ "120" đi qua "12" — áp 12 giây sẽ bỏ hẳn các báo động đã giữ quá 12 giây
        _holdBox.Leave += (_, _) => CommitHold();
        _holdBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                _holdBox.Value = decimal.TryParse(_holdBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var typed) ? typed : _holdBox.Value;
                CommitHold();
                e.SuppressKeyPress = true;
            }
        };
        _holdBox.Value = _hold;
        _options.Controls.AddRange([_autoJumpBox, _holdLabel, _holdBox, _holdUnit]);

        Controls.Add(_caption, 0, 0);
        Controls.Add(_items, 1, 0);
        Controls.Add(_options, 2, 0);
        Localize();
    }

    /// <summary>Bấm một báo động có bản đồ.</summary>
    public event EventHandler<MapObject>? AlarmClicked;

    /// <summary>Người dùng bật / tắt "Tự chuyển khi báo động".</summary>
    public event EventHandler? AutoJumpChanged;

    /// <summary>Người dùng chốt thời gian giữ mới (rời ô hoặc Enter).</summary>
    public event EventHandler? HoldChanged;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AutoJump
    {
        get => _autoJumpBox.Checked;
        set
        {
            _filling = true;
            _autoJumpBox.Checked = value;
            _filling = false;
        }
    }

    /// <summary>Thời gian giữ đã chốt (giây, đã kẹp 5–3600).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int HoldSeconds
    {
        get => _hold;
        set
        {
            _holdBox.Value = value;
            _hold = (int)_holdBox.Value;
        }
    }

    internal string CaptionText => _caption.Text;

    /// <summary>Chữ các mục đang hiện trên dải (test).</summary>
    internal IReadOnlyList<string> ShownTexts => [.. _links.Take(_shown).Select(l => l.Text)];

    /// <summary>"+N khác"; null = không cần (đủ chỗ cho mọi mục).</summary>
    internal string? MoreText => _shown < _entries.Count ? _more.Text : null;

    internal IntBox HoldBox => _holdBox;

    internal CheckBox AutoJumpBox => _autoJumpBox;

    /// <summary>Thay danh sách báo động (theo thứ tự hiện).</summary>
    public void Show(IReadOnlyList<MapAlarmEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = entries;
        UpdateCaption();
        LayoutItems();
    }

    public void Localize()
    {
        _autoJumpBox.Text = UiText.Get("Map_AutoJump");
        _holdLabel.Text = UiText.Get("Map_Hold");
        _holdUnit.Text = UiText.Get("Map_HoldUnit");
        _tip.SetToolTip(_autoJumpBox, UiText.Get("Map_AutoJumpTip"));
        _tip.SetToolTip(_holdLabel, UiText.Get("Map_HoldTip"));
        _tip.SetToolTip(_holdBox, UiText.Get("Map_HoldTip"));
        UpdateCaption();
        LayoutItems();
    }

    /// <summary>Như người dùng gõ <paramref name="seconds"/> vào ô giữ nhấp nháy rồi Enter (test).</summary>
    internal void ChooseHold(int seconds)
    {
        _holdBox.Value = seconds;
        CommitHold();
    }

    /// <summary>Như bấm mục thứ <paramref name="index"/> của danh sách (test; cả mục nằm trong "+N khác").</summary>
    internal void ClickEntry(int index) => Open(_entries[index]);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
            ClearMoreMenu();
            _moreMenu.Dispose();
        }

        base.Dispose(disposing);
    }

    private static LinkLabel NewLink() => new()
    {
        AutoSize = true,
        UseMnemonic = false,
        LinkBehavior = LinkBehavior.HoverUnderline,
        Margin = Padding.Empty,
    };

    private void UpdateCaption()
    {
        var any = _entries.Count > 0;
        _caption.Text = any ? UiText.Format("Map_AlarmCount", UiFormat.Number(_entries.Count)) : UiText.Get("Map_AlarmNone");
        _caption.ForeColor = any ? UiTheme.StatusAlarm : UiTheme.TextSecondary;
    }

    private void LayoutItems()
    {
        var width = _items.ClientSize.Width;
        var top = Math.Max(0, (_items.ClientSize.Height - _more.Height) / 2);
        _items.SuspendLayout();
        try
        {
            var x = 0;
            var shown = 0;
            for (; shown < _entries.Count; shown++)
            {
                var link = LinkAt(shown);
                Fill(link, _entries[shown]);
                var rest = _entries.Count - shown - 1;
                if (rest > 0)
                {
                    _more.Text = UiText.Format("Map_AlarmMore", UiFormat.Number(rest));
                }

                // Mục đầu luôn hiện (bị cắt nếu khung quá hẹp); mục sau phải còn chỗ cho "+N khác" nếu chưa hết
                var end = x + link.PreferredWidth + (rest > 0 ? Gap + _more.PreferredWidth : 0);
                if (shown > 0 && end > width)
                {
                    break;
                }

                link.Location = new Point(x, top);
                SetVisible(link, true);
                x += link.PreferredWidth + Gap;
            }

            _shown = shown;
            for (var i = shown; i < _links.Count; i++)
            {
                SetVisible(_links[i], false);
            }

            var hidden = _entries.Count - shown;
            if (hidden > 0)
            {
                _more.Text = UiText.Format("Map_AlarmMore", UiFormat.Number(hidden));
                _more.Location = new Point(x, top);
            }

            SetVisible(_more, hidden > 0);
        }
        finally
        {
            _items.ResumeLayout(false);
        }
    }

    private LinkLabel LinkAt(int index)
    {
        while (_links.Count <= index)
        {
            var link = NewLink();
            link.Visible = false;
            link.LinkClicked += (sender, _) =>
            {
                if (sender is LinkLabel { Tag: MapAlarmEntry entry })
                {
                    Open(entry);
                }
            };
            _links.Add(link);
            _items.Controls.Add(link);
        }

        return _links[index];
    }

    private void Fill(LinkLabel link, MapAlarmEntry entry)
    {
        link.Tag = entry;
        if (link.Text != entry.Text)
        {
            link.Text = entry.Text;
        }

        // Chưa có trên bản đồ: chữ thường, không bấm được (không có chỗ để mở)
        link.LinkArea = entry.OnMap ? new LinkArea(0, entry.Text.Length) : new LinkArea(0, 0);
        link.ForeColor = UiTheme.StatusAlarm;
        link.LinkColor = UiTheme.StatusAlarm;
        link.ActiveLinkColor = UiTheme.TextPrimary;
        link.VisitedLinkColor = UiTheme.StatusAlarm;
        _tip.SetToolTip(link, entry.Tip);
    }

    // Chỉ đặt khi đổi: đặt Visible dồn dập làm đo lại cả khung (xem MapPage.UpdateButtons)
    private static void SetVisible(Control control, bool visible)
    {
        if (control.Visible != visible)
        {
            control.Visible = visible;
        }
    }

    private void Open(MapAlarmEntry entry)
    {
        if (entry.OnMap)
        {
            AlarmClicked?.Invoke(this, entry.Input);
        }
    }

    private void ShowMoreMenu()
    {
        ClearMoreMenu();
        foreach (var entry in _entries)
        {
            var item = new ToolStripMenuItem(entry.Text) { Enabled = entry.OnMap, ToolTipText = entry.Tip };
            item.Click += (_, _) => Open(entry);
            _moreMenu.Items.Add(item);
        }

        _moreMenu.Show(_more, new Point(0, _more.Height));
    }

    private void ClearMoreMenu()
    {
        var old = _moreMenu.Items.Cast<ToolStripItem>().ToList();
        _moreMenu.Items.Clear();
        foreach (var item in old)
        {
            item.Dispose();
        }
    }

    private void CommitHold()
    {
        var seconds = (int)_holdBox.Value;
        if (seconds != _hold)
        {
            _hold = seconds;
            HoldChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
