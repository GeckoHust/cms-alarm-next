using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Media;

/// <summary>Nơi lưu camera trong bộ nhớ cho chế độ dữ liệu mẫu (<c>--no-db</c>, <c>--legacy-db</c>) — cùng luật với CSDL vì luật nằm ở lõi.</summary>
internal sealed class MemoryCameraStore(CameraCatalogState seed) : ICameraStore
{
    private readonly Lock _gate = new();
    private CameraCatalogState _state = seed;

    public string Name => "dữ liệu mẫu";

    public Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_state);
        }
    }

    public Task<CameraProblem?> SaveAsync(
        CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        lock (_gate)
        {
            _state = new CameraCatalogState(
                _state.Cameras.SetItems(changes.CamerasAdded.Concat(changes.CamerasChanged.Select(c => c.New)).Select(c => KeyValuePair.Create(c.Id, c))),
                _state.Servers.SetItems(changes.ServersAdded.Concat(changes.ServersChanged.Select(s => s.New)).Select(s => KeyValuePair.Create(s.Id, s))));
            return Task.FromResult<CameraProblem?>(null);
        }
    }
}

/// <summary>Site cho lõi camera, đọc từ danh mục thiết bị (vai trò Media không đọc bảng của Directory).</summary>
internal sealed class DeviceSiteDirectory(IDeviceCatalog devices, Func<bool> isLoaded) : ISiteDirectory
{
    public bool? Exists(Guid siteId) => isLoaded() ? devices.GetSites().Any(s => s.Id == siteId) : null;
}
