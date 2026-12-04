using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using CmsAlarmNext.Server.Ui.Sites;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Thao tác trên site dùng chung cho Bảng điều khiển site và trang Site (GD-05d): ARM / DISARM, thêm, sửa (cả site Local — GD-05g), xoá. Mọi lệnh ghi đi qua
/// đăng nhập + quyền (<see cref="AdminGate"/>) rồi tới lõi (kiểm lại quyền, revision, nhật ký).
/// </summary>
internal sealed class SiteActions(PageContext context)
{
    /// <summary>Hộp xác nhận (test thay bằng trả lời sẵn).</summary>
    internal Func<IWin32Window?, string, string, bool> Confirm { get; set; } = (owner, text, title) =>
        MessageBox.Show(owner, text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    /// <summary>Hộp báo kết quả (test ghi lại).</summary>
    internal Action<IWin32Window?, string, string> Notify { get; set; } = (owner, text, title) =>
        MessageBox.Show(owner, text, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    /// <summary>Nhóm ARM của một site: Local = <c>ArmGroup(null)</c>.</summary>
    public static ArmGroup GroupOf(SiteSelection site) => new(site.Kind == SiteScopeKind.Site ? site.SiteId : null);

    /// <summary>
    /// ARM / DISARM các site (xác nhận một lần). Báo từng site lỗi; lỗi hạ tầng ⇒ "không rõ đã lưu chưa" (lõi tự về chưa rõ và nạp lại). Trả số site đã đặt được.
    /// </summary>
    public async Task<int> SetArmAsync(IWin32Window? owner, IReadOnlyList<SiteSummary> sites, ArmState target)
    {
        if (sites.Count == 0 || target is not (ArmState.Armed or ArmState.Disarmed))
        {
            return 0;
        }

        var armed = target == ArmState.Armed;
        var title = UiText.Get(armed ? "Site_ArmTitle" : "Site_DisarmTitle");
        var names = string.Join(", ", sites.Select(s => s.Name));
        if (!Confirm(owner, UiText.Format(armed ? "Site_ArmConfirm" : "Site_DisarmConfirm", names), title))
        {
            return 0;
        }

        // Đăng nhập / quyền sau khi xác nhận (hộp đăng nhập hiện khi cần)
        if (!context.Gate.Require(owner, armed ? UiOperation.Arm : UiOperation.Disarm) || context.Session.CurrentUser is not { } actor)
        {
            return 0;
        }

        var failures = new List<string>();
        var done = 0;
        foreach (var site in sites)
        {
            var group = GroupOf(site.Selection);
            try
            {
                var problem = await context.Services.Arms.SetAsync(group, target, context.Services.Arms.States.RevisionOf(group), actor, CancellationToken.None);
                if (problem is null)
                {
                    done++;
                }
                else
                {
                    failures.Add($"{site.Name}: {UiText.Get("ArmIssue_" + problem.Issue)}");
                }
            }
            catch (Exception ex)
            {
                // Lỗi hạ tầng: không biết đã lưu chưa — không báo thành công, không báo thất bại chắc chắn
                context.Services.Errors.Report($"Đặt ARM site {site.Name}", ex);
                failures.Add($"{site.Name}: {UiText.Get("Site_ArmOutcomeUnknown")}");
            }
        }

        if (failures.Count > 0)
        {
            Notify(owner, string.Join(Environment.NewLine, failures), title);
        }

        return done;
    }

    /// <summary>Thêm site. Trả id site mới (null = huỷ / lỗi).</summary>
    public Guid? Add(IWin32Window? owner)
    {
        using var dialog = new SiteEditDialog(null, (name, description) => Actor() is { } actor
            ? context.Services.Devices.CreateSiteAsync(name, description, actor, CancellationToken.None)
            : null, context.Services.Errors);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SavedId : null;
    }

    /// <summary>Sửa tên / mô tả site; site Local đổi qua <see cref="IDeviceCatalog.UpdateLocalSiteAsync"/>.</summary>
    public bool Edit(IWin32Window? owner, SiteSelection selection)
    {
        if (Find(selection) is not { } site)
        {
            return false;
        }

        using var dialog = new SiteEditDialog(site, (name, description) => Save(site, name, description), context.Services.Errors);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    /// <summary>Lưu sửa site (test gọi thẳng, bỏ qua hộp nhập). Null = huỷ đăng nhập.</summary>
    internal Task<DeviceWriteResult>? Save(DeviceSite site, string name, string description) => Actor() is { } actor
        ? site.IsLocal
            ? context.Services.Devices.UpdateLocalSiteAsync(site.Revision, name, description, actor, CancellationToken.None)
            : context.Services.Devices.UpdateSiteAsync(site.Id, site.Revision, name, description, actor, CancellationToken.None)
        : null;

    /// <summary>Xoá site (Local không xoá được). Còn thiết bị / camera / bản đồ ⇒ lõi từ chối, báo lại.</summary>
    public async Task<bool> DeleteAsync(IWin32Window? owner, SiteSummary site)
    {
        if (site.Selection.Kind != SiteScopeKind.Site || site.Selection.SiteId is not { } id)
        {
            return false;
        }

        var title = UiText.Get("Site_Title");
        if (!Confirm(owner, UiText.Format("Site_DeleteConfirm", site.Name), title) || Actor() is not { } actor)
        {
            return false;
        }

        try
        {
            var result = await context.Services.Devices.DeleteSiteAsync(id, actor, CancellationToken.None);
            if (!result.Succeeded)
            {
                Notify(owner, DeviceFormat.Problems(result.Problems.Select(p => p.Problem)), title);
            }

            return result.Succeeded;
        }
        catch (Exception ex)
        {
            context.Services.Errors.Report($"Xoá site {site.Name}", ex);
            Notify(owner, ex.Message, title);
            return false;
        }
    }

    /// <summary>Site (kể cả Local) theo lựa chọn; null = không còn / chưa nạp.</summary>
    public DeviceSite? Find(SiteSelection selection)
    {
        var devices = context.Services.Devices;
        return selection.Kind switch
        {
            SiteScopeKind.Local => devices.LocalSite,
            SiteScopeKind.Site => SiteData.TryRead(devices.GetSites)?.FirstOrDefault(s => s.Id == selection.SiteId),
            _ => null,
        };
    }

    private AdminUser? Actor() => context.Gate.Require(null, UiOperation.SiteManage) ? context.Session.CurrentUser : null;
}
