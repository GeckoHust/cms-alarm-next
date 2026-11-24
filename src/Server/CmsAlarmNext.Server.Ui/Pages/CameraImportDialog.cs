using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Xem trước nhập camera (CAM-07): mỗi dòng Thêm mới / Cập nhật / Không đổi / Lỗi + lý do. Còn lỗi hoặc không có gì để lưu thì không cho áp dụng; áp dụng nguyên khối — lõi kiểm lại
/// toàn bộ lúc áp dụng.
/// </summary>
internal sealed class CameraImportDialog : DeviceDialogBase
{
    private readonly CameraImportPlan _plan;
    private readonly Func<Task<CameraWriteResult>?> _apply;
    private readonly string _fileName;
    private readonly Label _summaryLabel = UiGrid.Label(secondary: false);
    private readonly Label _passwordLabel = UiGrid.Label();
    private readonly CheckBox _errorsOnlyBox = UiGrid.Check();
    private readonly DataGridView _grid = UiGrid.Create();
    private List<CameraImportPlanRow> _visible = [];

    public CameraImportDialog(string fileName, CameraImportPlan plan, Func<Task<CameraWriteResult>?> apply, IUiErrorReporter errors)
        : base(errors, new Size(900, 620))
    {
        _fileName = fileName;
        _plan = plan;
        _apply = apply;
        FormBorderStyle = FormBorderStyle.Sizable;
        UiIcons.Set(OkButton, IconChar.FileImport);
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        _summaryLabel.MaximumSize = new Size(860, 0);
        _passwordLabel.MaximumSize = new Size(860, 0);
        top.Controls.AddRange([_summaryLabel, _passwordLabel, _errorsOnlyBox]);
        _errorsOnlyBox.CheckedChanged += (_, _) => Filter();
        _grid.Columns.AddRange(UiGrid.Column("row", 7), UiGrid.Column("key", 36), UiGrid.Column("action", 13), UiGrid.Column("detail", 44));
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.CellValueNeeded += Grid_CellValueNeeded;
        _grid.CellFormatting += Grid_CellFormatting;
        Body.Controls.AddRange([_grid, top]);
        OkButton.Click += async (_, _) => await ApplyAsync();
        _errorsOnlyBox.Checked = _plan.Count(CameraImportAction.Error) > 0;
        Filter();   // không có dòng lỗi thì Checked không đổi ⇒ CheckedChanged không chạy
        Localize();
    }

    internal int GridRowCount => _grid.RowCount;

    internal bool CanApply => OkButton.Enabled;

    internal string ProblemText => ProblemLabel.Text;

    public override void Localize()
    {
        Text = UiText.Format("Import_Title", _fileName);
        var errors = _plan.Count(CameraImportAction.Error);
        _summaryLabel.Text = UiText.Format("Import_Summary",
                _plan.Count(CameraImportAction.Create), _plan.Count(CameraImportAction.Update), _plan.Count(CameraImportAction.Unchanged), errors)
            + (errors > 0 ? "  " + UiText.Get("Import_CannotApply") : HasChanges ? string.Empty : "  " + UiText.Get("CamImport_NothingToDo"));
        _summaryLabel.ForeColor = errors > 0 ? UiTheme.StatusAlarm : UiTheme.TextPrimary;
        _passwordLabel.Text = UiText.Get("CamImport_PasswordNote");
        _errorsOnlyBox.Text = UiText.Get("Import_ErrorsOnly");
        _grid.Columns["row"]!.HeaderText = UiText.Get("Import_ColRow");
        _grid.Columns["key"]!.HeaderText = UiText.Get("CamImport_ColKey");
        _grid.Columns["action"]!.HeaderText = UiText.Get("Import_ColAction");
        _grid.Columns["detail"]!.HeaderText = UiText.Get("Import_ColDetail");
        LocalizeButtons("Import_Apply");
        OkButton.Enabled = _plan.CanApply && HasChanges;
        _grid.Invalidate();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiGrid.FitRowHeight(_grid, this);
        OkButton.Enabled = _plan.CanApply && HasChanges;
    }

    /// <summary>Vị trí lỗi lõi trả về là thứ tự dòng trong lô ⇒ đổi sang số dòng trong tệp.</summary>
    internal Task ApplyAsync() => RunAsync(_apply, r => r.Succeeded, r => ShowProblemLines(CameraFormat.ProblemLines(
        r, p => p >= 0 && p < _plan.Rows.Count ? UiText.Format("Import_RowRef", _plan.Rows[p].Row) : string.Empty)));

    private bool HasChanges => _plan.Count(CameraImportAction.Create) + _plan.Count(CameraImportAction.Update) > 0;

    private void Filter()
    {
        _visible = [.. _plan.Rows.Where(r => !_errorsOnlyBox.Checked || r.Action == CameraImportAction.Error)];
        _grid.RowCount = _visible.Count;
        _grid.Invalidate();
    }

    private void Grid_CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count)
        {
            return;
        }

        var row = _visible[e.RowIndex];
        e.Value = _grid.Columns[e.ColumnIndex].Name switch
        {
            "row" => row.Row.ToString(UiText.Culture),
            "key" => row.Key,
            "action" => UiText.Get("Import_" + row.Action),
            _ => row.Problems.Count > 0 ? CameraFormat.Problems(row.Problems) : string.Join(", ", row.ChangedFields.Select(CameraFormat.Field)),
        };
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _visible.Count || e.CellStyle is null)
        {
            return;
        }

        e.CellStyle.ForeColor = _visible[e.RowIndex].Action switch
        {
            CameraImportAction.Error => UiTheme.StatusAlarm,
            CameraImportAction.Create => UiTheme.StatusOk,
            CameraImportAction.Update => UiTheme.Accent,
            _ => UiTheme.TextSecondary,
        };
    }
}
