using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>Nối <see cref="IArmControl"/> của giao diện với lõi ARM (GD-05b). Không chứa luật — luật ở <see cref="ArmControlService"/>.</summary>
/// <param name="disarmed">Gọi sau khi DISARM đã lưu — bỏ giữ nhấp nháy bản đồ của luật Khi ARM thuộc nhóm (KB-51, MAP-06). Không được ném lỗi.</param>
internal sealed class ArmControl(ArmControlService arms, Action<Guid?>? disarmed = null) : IArmControl
{
    public ArmCatalogState States => arms.Snapshot;

    public bool IsLoaded => arms.IsLoaded;

    public long Version => arms.Version;

    public Task<ArmProblem?> SetAsync(ArmGroup group, ArmState target, long expectedRevision, AdminUser actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return SetCoreAsync(group, target, expectedRevision, new CatalogActor(actor.Login, actor.Permissions), cancellationToken);
    }

    private async Task<ArmProblem?> SetCoreAsync(ArmGroup group, ArmState target, long expectedRevision, CatalogActor actor, CancellationToken cancellationToken)
    {
        var problem = await arms.SetAsync(group, target, expectedRevision, actor, cancellationToken).ConfigureAwait(false);
        if (problem is null && target == ArmState.Disarmed)
        {
            disarmed?.Invoke(group.SiteId);
        }

        return problem;
    }
}

/// <summary>Site cho vai trò Event &amp; Alarm, tra từ danh mục thiết bị trong bộ nhớ. Danh mục chưa nạp ⇒ chưa rõ (để khoá ngoại ở CSDL quyết định).</summary>
internal sealed class DeviceArmSiteDirectory(IDeviceCatalog devices, Func<bool> isLoaded) : IArmSiteDirectory
{
    public Lookup<string> FindSite(Guid siteId)
    {
        if (!isLoaded())
        {
            return Lookup<string>.Unknown;
        }

        return devices.GetSites().FirstOrDefault(s => s.Id == siteId) is { } site ? Lookup<string>.Found(site.Name) : Lookup<string>.Missing;
    }
}
