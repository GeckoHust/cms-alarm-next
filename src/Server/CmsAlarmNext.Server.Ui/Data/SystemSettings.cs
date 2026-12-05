using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Settings.Model;

namespace CmsAlarmNext.Server.Ui.Data;

public interface ISystemSettingsCatalog
{
    bool IsLoaded { get; }
    long Version { get; }
    SystemSettingsState State { get; }
    Task RefreshAsync();
    Task<CatalogWriteResult<SystemSettingsProblem>> SaveOrganizationAsync(
        long expectedRevision, OrganizationProfile profile, AdminUser actor, CancellationToken cancellationToken);
}
