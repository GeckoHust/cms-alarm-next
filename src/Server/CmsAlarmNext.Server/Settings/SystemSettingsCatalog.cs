using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Core.Settings.Ports;
using CmsAlarmNext.Core.Settings.UseCases;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Settings;

internal sealed class SystemSettingsCatalog : ISystemSettingsCatalog, IAsyncDisposable
{
    private readonly SystemSettingsService _service;
    private readonly CatalogLoader _loader;

    public SystemSettingsCatalog(ISystemSettingsStore? store, Action<string, CatalogAuditEntry> audited, IUiErrorReporter errors, TimeProvider time)
    {
        store ??= new MemorySystemSettingsStore();
        _service = new(store, audited, errors.Report);
        _loader = new("Đọc cấu hình hệ thống", _service.ReloadAsync, errors, time);
        // Kho bộ nhớ hoàn thành đồng bộ, không chờ I/O trên luồng giao diện.
        if (store is MemorySystemSettingsStore) _service.ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public bool IsLoaded => _service.IsLoaded;
    public long Version => _service.Version;
    public SystemSettingsState State => _service.State;
    public void Start() => _loader.Start();
    public ValueTask DisposeAsync() => _loader.DisposeAsync();
    public Task RefreshAsync() => Task.Run(() => _service.ReloadAsync(CancellationToken.None));
    public Task<CatalogWriteResult<SystemSettingsProblem>> SaveOrganizationAsync(
        long expectedRevision, OrganizationProfile profile, AdminUser actor, CancellationToken cancellationToken) =>
        Task.Run(() => _service.SaveOrganizationAsync(expectedRevision, profile, new CatalogActor(actor.Login, actor.Permissions), cancellationToken),
            cancellationToken);
}
