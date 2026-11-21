using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Controls;

/// <summary>Lưới nền tối, chế độ ảo, double buffer (cuộn hàng nghìn dòng không nháy) — dùng cho trang Thiết bị và các hộp thoại.</summary>
internal static class UiGrid
{
    public static DataGridView Create(bool multiSelect = true)
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            VirtualMode = true,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AllowUserToOrderColumns = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = multiSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            BackgroundColor = UiTheme.PageBackground,
            BorderStyle = BorderStyle.None,
            GridColor = UiTheme.GridLine,
            EnableHeadersVisualStyles = false,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            StandardTab = true,
        };
        grid.DefaultCellStyle.BackColor = UiTheme.CardBackground;
        grid.DefaultCellStyle.ForeColor = UiTheme.TextPrimary;
        grid.DefaultCellStyle.SelectionBackColor = UiTheme.Selection;
        grid.DefaultCellStyle.SelectionForeColor = UiTheme.TextPrimary;
        grid.ColumnHeadersDefaultCellStyle.BackColor = UiTheme.HeaderBackground;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = UiTheme.HeaderBackground;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;

        // DoubleBuffered là thuộc tính protected
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(grid, true);
        return grid;
    }

    public static DataGridViewTextBoxColumn Column(string name, float weight, bool sortable = false) => new()
    {
        Name = name,
        FillWeight = weight,
        SortMode = sortable ? DataGridViewColumnSortMode.Programmatic : DataGridViewColumnSortMode.NotSortable,
    };

    /// <summary>Chiều cao dòng theo cỡ chữ thật (lưới không tự giãn theo DPI).</summary>
    public static void FitRowHeight(DataGridView grid, Control owner) =>
        grid.RowTemplate.Height = owner.Font.Height + owner.LogicalToDeviceUnits(6);

    public static Button Button(string? tag = null)
    {
        var button = new Button { AutoSize = true, Margin = new Padding(0, 2, 6, 4), Tag = tag };
        UiTheme.StyleButton(button);
        return button;
    }

    public static Label Label(bool secondary = true) => new()
    {
        AutoSize = true,
        Margin = new Padding(0, 7, 4, 0),
        ForeColor = secondary ? UiTheme.TextSecondary : UiTheme.TextPrimary,
        UseMnemonic = false,
    };

    /// <summary>
    /// Ô chọn nền tối. Kiểu danh sách (không gõ được) tự vẽ — WinForms mặc định vẽ ô đóng nền trắng; kiểu gõ được dùng màu ô nhập.
    /// </summary>
    public static ComboBox Combo(int width, bool editable = false)
    {
        var combo = new DarkComboBox
        {
            DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList,
            Width = width,
            BackColor = UiTheme.InputBackground,
            ForeColor = UiTheme.TextPrimary,
            FlatStyle = FlatStyle.Flat,
        };
        if (!editable)
        {
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.DrawItem += DrawDarkComboItem;
        }

        return combo;
    }

    private static void DrawDarkComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo)
        {
            return;
        }

        var selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using (var back = new SolidBrush(selected ? UiTheme.Selection : UiTheme.InputBackground))
        {
            e.Graphics.FillRectangle(back, e.Bounds);
        }

        if (e.Index >= 0)
        {
            TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), e.Font ?? combo.Font, e.Bounds,
                selected ? UiTheme.Accent : UiTheme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
    }

    public static TextBox Input(int width)
    {
        var box = new TextBox { Width = width };
        UiTheme.StyleInput(box);
        return box;
    }

    /// <summary>Ô số nền tối; ẩn nút lên / xuống (vẽ nền trắng, không đổi màu được) — vẫn tăng / giảm bằng phím mũi tên, cuộn chuột.</summary>
    public static IntBox Number(int min, int max, int width = 110, int increment = 1)
    {
        var number = new IntBox
        {
            Minimum = min,
            Maximum = max,
            Increment = increment,
            Width = width,
        };
        UiTheme.StyleInput(number);
        number.Value = min;
        return number;
    }

    public static Button Primary(string? tag = null)
    {
        var button = Button(tag);
        UiTheme.StylePrimary(button);
        return button;
    }

    public static Button Danger(string? tag = null, bool filled = false)
    {
        var button = Button(tag);
        UiTheme.StyleDanger(button, filled);
        return button;
    }

    public static CheckBox Check() => new() { AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 6, 8, 0) };

    public static FlowLayoutPanel Toolbar() => new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        BackColor = UiTheme.PageBackground,
        WrapContents = true,
        Margin = Padding.Empty,
    };

    /// <summary>Đặt lại danh sách chữ của ô chọn, giữ vị trí đang chọn.</summary>
    public static void SetItems(ComboBox combo, IEnumerable<string> items)
    {
        var selected = Math.Max(combo.SelectedIndex, 0);
        combo.BeginUpdate();
        combo.Items.Clear();
        foreach (var item in items)
        {
            combo.Items.Add(item);
        }

        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = Math.Min(selected, combo.Items.Count - 1);
        }

        combo.EndUpdate();
    }
}
