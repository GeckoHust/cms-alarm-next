using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;

namespace CmsAlarmNext.Server.Maps;

/// <summary>Nơi lưu bản đồ và ảnh nền — luôn đi cùng nhau.</summary>
internal sealed record MapStores(IMapStore Catalog, IMapImageStore Images);

/// <summary>
/// Nơi lưu bản đồ và ảnh nền trong bộ nhớ cho chế độ dữ liệu mẫu (<c>--no-db</c>, <c>--legacy-db</c>). Luật nằm ở lõi nên giống chế độ CSDL; phần CSDL làm bằng ràng buộc (kiểm phiên
/// bản, ảnh mới lưu trước, ảnh thừa xoá sau, tất cả hoặc không gì cả) thì làm ở đây.
/// </summary>
internal sealed class MemoryMapStore : IMapStore, IMapImageStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, MapImageContent> _images;
    private MapCatalogState _state;

    public MemoryMapStore(MapCatalogState seed, IEnumerable<MapImageContent> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        _state = seed ?? throw new ArgumentNullException(nameof(seed));
        _images = images.ToDictionary(i => i.Info.Id);
    }

    public string Name => "dữ liệu mẫu";

    internal int ImageCount
    {
        get
        {
            lock (_gate)
            {
                return _images.Count;
            }
        }
    }

    public Task<MapCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_state);
        }
    }

    public Task<MapImageContent?> LoadAsync(Guid imageId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_images.GetValueOrDefault(imageId));
        }
    }

    /// <summary>
    /// Đối tượng đã bị xoá hẳn (kênh): gỡ mục của chúng khỏi mọi bản đồ như khoá ngoại CASCADE ở CSDL — không tăng <c>revision</c> (CSDL cũng không), không ghi nhật ký.
    /// </summary>
    public void RemoveObjects(IReadOnlySet<MapObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        lock (_gate)
        {
            var changed = _state.Maps.Values
                .Where(m => m.Settings.Items.Any(i => objects.Contains(i.Object)))
                .Select(m => KeyValuePair.Create(m.Id, m with { Settings = m.Settings with { Items = m.Settings.Items.Where(i => !objects.Contains(i.Object)).ToValueList() } }))
                .ToList();
            if (changed.Count > 0)
            {
                _state = _state with { Maps = _state.Maps.SetItems(changed) };
            }
        }
    }

    public Task<MapProblem?> SaveAsync(MapChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        lock (_gate)
        {
            // CSDL: UPDATE / DELETE … WHERE revision ra 0 dòng
            if (changes.MapsRemoved.Concat(changes.MapsChanged.Select(c => c.Old)).Any(old => _state.Maps.GetValueOrDefault(old.Id)?.Revision != old.Revision)
                || changes.IconsRemoved.Any(i => !_state.Icons.ContainsKey(i.Id))
                || (changes.GeoChanged is { } geo && geo.Old.Revision != _state.Geo.Revision))
            {
                return Task.FromResult<MapProblem?>(new MapProblem(MapIssue.ModifiedElsewhere));
            }

            _state = new MapCatalogState(
                _state.Maps.RemoveRange(changes.MapsRemoved.Select(m => m.Id))
                    .SetItems(changes.MapsAdded.Concat(changes.MapsChanged.Select(c => c.New)).Select(m => KeyValuePair.Create(m.Id, m))),
                _state.Icons.RemoveRange(changes.IconsRemoved.Select(i => i.Id)).AddRange(changes.IconsAdded.Select(i => KeyValuePair.Create(i.Id, i))))
            {
                Geo = changes.GeoChanged?.New ?? _state.Geo,
            };
            foreach (var image in changes.ImagesAdded)
            {
                _images[image.Info.Id] = image;
            }

            foreach (var id in changes.ImagesRemoved)
            {
                _images.Remove(id);
            }

            return Task.FromResult<MapProblem?>(null);
        }
    }
}
