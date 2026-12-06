using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Maps;

/// <summary>Nối <see cref="IMapCatalog"/> của giao diện với lõi bản đồ (MAP-04). Không chứa luật.</summary>
internal sealed class MapCatalog(MapCatalogs maps, AlarmCatalogs alarms, IDeviceCatalog devices, Func<bool> devicesLoaded, ICameraCatalog cameras) : IMapCatalog
{
    public string? SourceName => maps.IsSample ? null : maps.Maps.StoreName;

    public MapVersions Versions => new(
        maps.Maps.Version, maps.Maps.IsLoaded, devices.ConfigurationVersion, devicesLoaded(), devices.LiveVersion, cameras.ConfigurationVersion, cameras.IsLoaded, cameras.LiveVersion,
        alarms.Rules.Version, alarms.Rules.IsLoaded, maps.Alarms.Version);

    public MapCatalogState State => maps.Maps.State;

    public MapReferences References => maps.Maps.References;

    public IMapAlarmSource Alarms => maps.Alarms;

    public TimeSpan AlarmHold
    {
        get => maps.Alarms.Hold;
        set => maps.Alarms.Hold = value;
    }

    public bool CanTestAlarm => maps.IsSample;

    public bool TestAlarm(MapObject input) => maps.RaiseTest(input);

    public int? CountItems(IReadOnlyCollection<MapObject> objects) => maps.Maps.CountItems(objects);

    public MapReview Review(MapDraft map) => maps.Maps.Review(map);

    public MapStateView CreateStateView() => new(maps.Maps.State, maps.Live.Current(), maps.Alarms.GetActive());

    public MapDeleteImpact? PreviewDelete(Guid id) => maps.Maps.PreviewDelete(id);

    public Task<MapImageContent?> LoadImageAsync(Guid imageId, CancellationToken cancellationToken) => maps.Images.LoadAsync(imageId, cancellationToken);

    public Task<CatalogWriteResult<MapProblem>> SaveAsync(
        Guid? id, long expectedRevision, MapDraft draft, MapImageChange image, AdminUser actor, CancellationToken cancellationToken) =>
        maps.Maps.SaveAsync(id, expectedRevision, draft, image, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<MapProblem>> DeleteAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) =>
        maps.Maps.DeleteAsync(id, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<MapProblem>> ReorderAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
        maps.Maps.ReorderAsync(ids, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<MapProblem>> AddIconAsync(string name, ReadOnlyMemory<byte> png, AdminUser actor, CancellationToken cancellationToken) =>
        maps.Maps.AddIconAsync(name, png, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<MapProblem>> DeleteIconAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) =>
        maps.Maps.DeleteIconAsync(id, ToActor(actor), cancellationToken);

    public Task<CatalogWriteResult<MapProblem>> SaveGeoSettingsAsync(long expectedRevision, string tileBaseUrl, AdminUser actor, CancellationToken cancellationToken) =>
        maps.Maps.SaveGeoSettingsAsync(expectedRevision, tileBaseUrl, ToActor(actor), cancellationToken);

    private static CatalogActor ToActor(AdminUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new CatalogActor(user.Login, user.Permissions);
    }
}
