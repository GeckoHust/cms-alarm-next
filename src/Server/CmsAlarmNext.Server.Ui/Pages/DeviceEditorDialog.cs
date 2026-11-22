using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Hộp thoại thêm / sửa thiết bị (chủ dự án chốt 2026-11-21: thêm / sửa / xoá mở form mới, thay khung trượt bên phải).
/// Nội dung là <see cref="DeviceEditorPanel"/>; lưu và kiểm tra kết nối đi qua hàm trang truyền vào (trang lo đăng nhập + gọi
/// <see cref="IDeviceCatalog"/>). Lỗi kiểm tra hiện ngay trong hộp, hộp vẫn mở; đóng khi còn thay đổi chưa lưu thì hỏi trước.
/// </summary>
internal sealed class DeviceEditorDialog : Form
{
    private readonly Func<Guid?, long, DeviceDraft, Task<DeviceWriteResult>?> _save;
    private readonly Func<DeviceDraft, Task<ConnectionTestResult>> _test;
    private readonly IUiErrorReporter _errors;
    private bool _saved;

    public DeviceEditorDialog(
        IReadOnlyList<DeviceProfile> profiles,
        IReadOnlyList<string> sites,
        IReadOnlyList<string> areas,
        Func<Guid?, long, DeviceDraft, Task<DeviceWriteResult>?> save,
        Func<DeviceDraft, Task<ConnectionTestResult>> test,
        IUiErrorReporter errors)
    {
        _save = save;
        _test = test;
        _errors = errors;
        AutoScaleDimensions = new SizeF(7F, 17F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = UiTheme.CardBackground;
        ForeColor = UiTheme.TextPrimary;
        Font = UiTheme.BodyFont;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowIcon = false;
        ClientSize = new Size(540, 660);
        MinimumSize = new Size(460, 520);

        Panel = new DeviceEditorPanel(profiles) { Dock = DockStyle.Fill };
        AcceptButton = Panel.SaveButton;
        Panel.SetChoices(sites, areas);
        Panel.SaveRequested += async (_, _) => await SaveAsync();
        Panel.CancelRequested += (_, _) => Close();
        Panel.TestRequested += async (_, _) => await TestAsync();
        Panel.ContentHeightChanged += (_, _) => FitHeight();
        Controls.Add(Panel);
    }

    internal DeviceEditorPanel Panel { get; }

    /// <summary>Thiết bị vừa lưu (để trang chọn lại dòng).</summary>
    public IReadOnlyList<Guid> SavedIds { get; private set; } = [];

    public void BeginAdd(DeviceDraft? template)
    {
        Panel.BeginAdd(template);
        Localize();
    }

    public void BeginEdit(DeviceRecord device)
    {
        Panel.BeginEdit(device);
        Localize();
    }

    public void Localize()
    {
        Panel.Localize();
        Text = Panel.EditingId is null ? UiText.Get("Dev_EditorAdd") : UiText.Format("Dev_EditorEdit", Panel.OriginalName);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiTheme.UseDarkTitleBar(this);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeight();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Panel.ClearComboSelection();
    }

    /// <summary>Co / giãn chiều cao theo nội dung (không thừa khoảng trống, không thanh cuộn), tối đa 90 % vùng làm việc của màn hình.</summary>
    private void FitHeight()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        var limit = (int)(Screen.FromControl(this).WorkingArea.Height * 0.9);
        var wanted = Math.Min(Panel.PreferredContentHeight, limit);
        if (ClientSize.Height != wanted)
        {
            MinimumSize = new Size(MinimumSize.Width, 0);
            ClientSize = new Size(ClientSize.Width, wanted);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_saved && e.CloseReason == CloseReason.UserClosing && Panel.IsDirty
            && MessageBox.Show(this, UiText.Get("Dev_DiscardChanges"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            e.Cancel = true;
        }

        base.OnFormClosing(e);
    }

    private async Task SaveAsync()
    {
        Panel.SetBusy(true);
        try
        {
            var task = _save(Panel.EditingId, Panel.EditingRevision, Panel.Read());
            if (task is null)
            {
                return;   // huỷ đăng nhập
            }

            var result = await task;
            if (!result.Succeeded)
            {
                Panel.ShowProblems(result.Problems.Select(p => p.Problem));
                return;
            }

            SavedIds = result.Ids;
            _saved = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _errors.Report("Lưu thiết bị", ex);
            MessageBox.Show(this, ex.Message, UiText.Get("Common_Error"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed)
            {
                Panel.SetBusy(false);
            }
        }
    }

    private async Task TestAsync()
    {
        Panel.SetBusy(true);
        Panel.ShowTestResult(UiText.Get("Dev_Testing"), UiTheme.TextSecondary);
        try
        {
            var result = await _test(Panel.Read());
            var color = result.Outcome switch
            {
                ConnectionTestOutcome.Succeeded => UiTheme.StatusOk,
                ConnectionTestOutcome.Failed => UiTheme.StatusAlarm,
                _ => UiTheme.StatusTrouble,
            };
            Panel.ShowTestResult(UiText.Get("DevTest_" + result.Outcome) + " — " + result.Detail, color);
        }
        catch (Exception ex)
        {
            // Lỗi giữa chừng = chưa rõ, không phải "thất bại"
            _errors.Report("Kiểm tra kết nối thiết bị", ex);
            Panel.ShowTestResult(UiText.Get("DevTest_Unknown") + " — " + ex.Message, UiTheme.StatusTrouble);
        }
        finally
        {
            if (!IsDisposed)
            {
                Panel.SetBusy(false);
            }
        }
    }
}
