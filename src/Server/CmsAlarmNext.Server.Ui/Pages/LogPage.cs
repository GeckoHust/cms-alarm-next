using System.Diagnostics;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Trang Nhật ký (kế hoạch mục 4.2): Log chương trình trực tiếp (lọc mức, tìm, tự cuộn) · Nhật ký thao tác · Xuất gói hỗ trợ.
/// Đọc nguồn theo kiểu "các mục sau số N" mỗi 500 ms trên luồng giao diện — không nhận sự kiện từ luồng nền.
/// Lưới ở chế độ ảo, giữ tối đa <see cref="MaxRows"/> dòng.
/// </summary>
internal sealed class LogPage : PageForm
{
    internal const int MaxRows = 5000;

    private readonly PageContext _context;
    private readonly List<LogEntry> _all = [];
    private readonly List<LogEntry> _visible = [];
    private readonly List<AuditEntry> _audit = [];
    private long _lastLogSequence;
    private long _lastAuditSequence;

    private readonly Button _logTabButton = new();
    private readonly Button _auditTabButton = new();
    private readonly Panel _logPanel = new();
    private readonly Panel _auditPanel = new();
    private readonly Label _levelLabel = new();
    private readonly ComboBox _levelBox = new();
    private readonly Label _searchLabel = new();
    private readonly TextBox _searchBox = new();
    private readonly CheckBox _autoScrollBox = new();
    private readonly Label _countLabel = new();
    private readonly Button _openFolderButton = new();
    private readonly Button _exportButton = new();
    private readonly DataGridView _logGrid;
    private readonly DataGridView _auditGrid;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer _searchDelay = new() { Interval = 300 };

    public LogPage(PageContext context)
    {
        _context = context;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(12);

        // Hàng chọn: Log chương trình | Nhật ký thao tác
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, Margin = Padding.Empty };
        foreach (var button in new[] { _logTabButton, _auditTabButton })
        {
            button.AutoSize = true;
            button.Margin = new Padding(0, 0, 6, 8);
            UiTheme.StyleButton(button);
            tabs.Controls.Add(button);
        }

        _logTabButton.Click += (_, _) => ShowLog(true);
        _auditTabButton.Click += (_, _) => ShowLog(false);

        // Thanh công cụ log
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = UiTheme.PageBackground, WrapContents = true };
        _levelLabel.AutoSize = true;
        _levelLabel.Margin = new Padding(0, 7, 4, 0);
        _levelLabel.ForeColor = UiTheme.TextSecondary;
        _levelBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _levelBox.Width = 130;
        _levelBox.BackColor = UiTheme.InputBackground;
        _levelBox.ForeColor = UiTheme.TextPrimary;
        _levelBox.FlatStyle = FlatStyle.Flat;
        _levelBox.SelectedIndexChanged += (_, _) => RebuildVisible();
        _searchLabel.AutoSize = true;
        _searchLabel.Margin = new Padding(12, 7, 4, 0);
        _searchLabel.ForeColor = UiTheme.TextSecondary;
        _searchBox.Width = 220;
        UiTheme.StyleInput(_searchBox);
        _searchBox.TextChanged += (_, _) =>
        {
            // Gõ liên tục chỉ lọc lại một lần sau 300 ms
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        _searchDelay.Tick += (_, _) =>
        {
            _searchDelay.Stop();
            RebuildVisible();
        };
        _autoScrollBox.AutoSize = true;
        _autoScrollBox.Checked = true;
        _autoScrollBox.Margin = new Padding(12, 6, 4, 0);
        _autoScrollBox.ForeColor = UiTheme.TextPrimary;
        _countLabel.AutoSize = true;
        _countLabel.Margin = new Padding(12, 7, 4, 0);
        _countLabel.ForeColor = UiTheme.TextSecondary;
        _openFolderButton.AutoSize = true;
        _openFolderButton.Margin = new Padding(12, 2, 4, 0);
        UiTheme.StyleButton(_openFolderButton);
        _openFolderButton.Click += OpenFolderButton_Click;
        _exportButton.AutoSize = true;
        _exportButton.Margin = new Padding(4, 2, 4, 0);
        UiTheme.StyleButton(_exportButton);
        _exportButton.Click += ExportButton_Click;
        toolbar.Controls.AddRange([_levelLabel, _levelBox, _searchLabel, _searchBox, _autoScrollBox, _countLabel, _openFolderButton, _exportButton]);

        _logGrid = CreateGrid();
        _logGrid.CellValueNeeded += LogGrid_CellValueNeeded;
        _logGrid.CellFormatting += LogGrid_CellFormatting;
        _logGrid.Columns.AddRange(
            Column("time", 16),
            Column("level", 10),
            Column("category", 16),
            Column("message", 58));

        _logPanel.Dock = DockStyle.Fill;
        _logPanel.Controls.Add(_logGrid);
        _logPanel.Controls.Add(toolbar);

        _auditGrid = CreateGrid();
        _auditGrid.CellValueNeeded += AuditGrid_CellValueNeeded;
        _auditGrid.Columns.AddRange(
            Column("time", 16),
            Column("user", 12),
            Column("source", 14),
            Column("action", 20),
            Column("detail", 38));
        _auditPanel.Dock = DockStyle.Fill;
        _auditPanel.Controls.Add(_auditGrid);

        Controls.Add(_auditPanel);
        Controls.Add(_logPanel);
        Controls.Add(tabs);

        _pollTimer.Tick += (_, _) => Poll();
        ResumeLayout(false);
        PerformLayout();

        ShowLog(true);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Lưới không tự giãn chiều cao dòng theo DPI → đặt theo cỡ chữ thật
        _logGrid.RowTemplate.Height = Font.Height + LogicalToDeviceUnits(6);
        _auditGrid.RowTemplate.Height = _logGrid.RowTemplate.Height;
        Poll();
        _pollTimer.Start();
    }

    protected override void ApplyLocalization()
    {
        _logTabButton.Text = UiText.Get("Log_TabProgram");
        _auditTabButton.Text = UiText.Get("Log_TabAudit");
        _levelLabel.Text = UiText.Get("Log_MinLevel");
        _searchLabel.Text = UiText.Get("Log_Search");
        _autoScrollBox.Text = UiText.Get("Log_AutoScroll");
        _openFolderButton.Text = UiText.Get("Log_OpenFolder");
        _exportButton.Text = UiText.Get("Log_ExportSupport");

        var selected = Math.Max(_levelBox.SelectedIndex, (int)UiLogLevel.Information);
        _levelBox.BeginUpdate();
        _levelBox.Items.Clear();
        foreach (var level in Enum.GetValues<UiLogLevel>())
        {
            _levelBox.Items.Add(UiFormat.LogLevel(level));
        }

        _levelBox.SelectedIndex = selected;
        _levelBox.EndUpdate();

        SetHeader(_logGrid, "time", "Log_ColTime");
        SetHeader(_logGrid, "level", "Log_ColLevel");
        SetHeader(_logGrid, "category", "Log_ColCategory");
        SetHeader(_logGrid, "message", "Log_ColMessage");
        SetHeader(_auditGrid, "time", "Log_ColTime");
        SetHeader(_auditGrid, "user", "Audit_ColUser");
        SetHeader(_auditGrid, "source", "Audit_ColSource");
        SetHeader(_auditGrid, "action", "Audit_ColAction");
        SetHeader(_auditGrid, "detail", "Audit_ColDetail");
        UpdateCount();
        _logGrid.Invalidate();
        _auditGrid.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
            _searchDelay.Dispose();
        }

        base.Dispose(disposing);
    }

    private void ShowLog(bool program)
    {
        _logPanel.Visible = program;
        _auditPanel.Visible = !program;
        _logTabButton.BackColor = program ? UiTheme.Selection : UiTheme.PageBackground;
        _auditTabButton.BackColor = program ? UiTheme.PageBackground : UiTheme.Selection;
        _logTabButton.ForeColor = program ? UiTheme.Accent : UiTheme.TextPrimary;
        _auditTabButton.ForeColor = program ? UiTheme.TextPrimary : UiTheme.Accent;
    }

    private void Poll()
    {
        var newLogs = _context.Services.Logs.GetSince(_lastLogSequence);
        if (newLogs.Count > 0)
        {
            _lastLogSequence = newLogs[^1].Sequence;
            _all.AddRange(newLogs);
            var trimmed = TrimFront(_all);
            if (trimmed > 0)
            {
                RebuildVisible();
            }
            else
            {
                foreach (var entry in newLogs)
                {
                    if (Matches(entry))
                    {
                        _visible.Add(entry);
                    }
                }

                RefreshLogGrid();
            }
        }

        var newAudit = _context.Services.Audit.GetSince(_lastAuditSequence);
        if (newAudit.Count > 0)
        {
            _lastAuditSequence = newAudit[^1].Sequence;
            // Thao tác mới nhất lên đầu
            _audit.InsertRange(0, newAudit.Reverse());
            if (_audit.Count > MaxRows)
            {
                _audit.RemoveRange(MaxRows, _audit.Count - MaxRows);
            }

            _auditGrid.RowCount = _audit.Count;
            _auditGrid.Invalidate();
        }
    }

    private static int TrimFront<T>(List<T> list)
    {
        var excess = list.Count - MaxRows;
        if (excess <= 0)
        {
            return 0;
        }

        list.RemoveRange(0, excess);
        return excess;
    }

    private bool Matches(LogEntry entry)
    {
        var minLevel = (UiLogLevel)Math.Max(_levelBox.SelectedIndex, 0);
        if (entry.Level < minLevel)
        {
            return false;
        }

        var text = _searchBox.Text.Trim();
        return text.Length == 0
            || entry.Message.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || entry.Category.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }

    private void RebuildVisible()
    {
        _visible.Clear();
        _visible.AddRange(_all.Where(Matches));
        RefreshLogGrid();
    }

    private void RefreshLogGrid()
    {
        _logGrid.RowCount = _visible.Count;
        _logGrid.Invalidate();
        if (_autoScrollBox.Checked && _visible.Count > 0 && _logGrid.IsHandleCreated)
        {
            _logGrid.FirstDisplayedScrollingRowIndex = _visible.Count - 1;
        }

        UpdateCount();
    }

    private void UpdateCount() => _countLabel.Text = UiText.Format("Log_Count", UiFormat.Number(_visible.Count), UiFormat.Number(_all.Count));

    private void LogGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var entry = _visible[e.RowIndex];
        e.Value = _logGrid.Columns[e.ColumnIndex].Name switch
        {
            "time" => UiFormat.Time(entry.Timestamp),
            "level" => UiFormat.LogLevel(entry.Level),
            "category" => entry.Category,
            _ => entry.Message,
        };
    }

    private void LogGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.CellStyle is null)
        {
            return;
        }

        e.CellStyle.ForeColor = _visible[e.RowIndex].Level switch
        {
            UiLogLevel.Warning => UiTheme.StatusTrouble,
            UiLogLevel.Error or UiLogLevel.Critical => UiTheme.StatusAlarm,
            UiLogLevel.Trace or UiLogLevel.Debug => UiTheme.TextSecondary,
            _ => UiTheme.TextPrimary,
        };
    }

    private void AuditGrid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _audit.Count)
        {
            return;
        }

        var entry = _audit[e.RowIndex];
        e.Value = _auditGrid.Columns[e.ColumnIndex].Name switch
        {
            "time" => UiFormat.Time(entry.Timestamp),
            "user" => entry.User,
            "source" => UiFormat.AuditSourceName(entry.Source),
            "action" => entry.Action,
            _ => entry.Detail,
        };
    }

    private void OpenFolderButton_Click(object? sender, EventArgs e)
    {
        var folder = _context.Services.Logs.LogDirectory;
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            MessageBox.Show(this, UiText.Get("Log_NoFolder"), UiText.Get("Page_Log"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _context.Services.Errors.Report($"Mở thư mục log {folder}", ex);
            MessageBox.Show(this, ex.Message, UiText.Get("Common_Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExportButton_Click(object? sender, EventArgs e)
    {
        if (!_context.Gate.Require(this, UiOperation.ExportSupport))
        {
            return;
        }

        PlannedPage.ShowNotYet(this, "GD-04", "4.2");
    }

    private static DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            VirtualMode = true,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            BackgroundColor = UiTheme.PageBackground,
            BorderStyle = BorderStyle.None,
            GridColor = UiTheme.GridLine,
            EnableHeadersVisualStyles = false,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
        };
        grid.DefaultCellStyle.BackColor = UiTheme.CardBackground;
        grid.DefaultCellStyle.ForeColor = UiTheme.TextPrimary;
        grid.DefaultCellStyle.SelectionBackColor = UiTheme.Selection;
        grid.DefaultCellStyle.SelectionForeColor = UiTheme.TextPrimary;
        grid.ColumnHeadersDefaultCellStyle.BackColor = UiTheme.HeaderBackground;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = UiTheme.TextSecondary;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = UiTheme.HeaderBackground;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;

        // Bật double buffer (thuộc tính protected) để cuộn nhanh không nháy
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(grid, true);
        return grid;
    }

    private static DataGridViewTextBoxColumn Column(string name, float weight) => new()
    {
        Name = name,
        FillWeight = weight,
        SortMode = DataGridViewColumnSortMode.NotSortable,
    };

    private static void SetHeader(DataGridView grid, string column, string key) =>
        grid.Columns[column]!.HeaderText = UiText.Get(key);
}
