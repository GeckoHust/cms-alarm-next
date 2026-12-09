using System.Globalization;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>Bản đồ thử: A (gốc) → B → C; D (gốc). Đầu vào X có trên A và C, Y trên B, Z trên D. A có liên kết sang B.</summary>
internal static class MapFixture
{
    public static readonly Guid A = Id(1);
    public static readonly Guid B = Id(2);
    public static readonly Guid C = Id(3);
    public static readonly Guid D = Id(4);
    public static readonly Guid ImageA = Id(101);
    public static readonly Guid ImageB = Id(102);
    public static readonly Guid Device = Id(900);
    public static readonly MapObjectRef X = MapObjectRef.Input(Device, 0);
    public static readonly MapObjectRef Y = MapObjectRef.Input(Device, 1);
    public static readonly MapObjectRef Z = MapObjectRef.Input(Device, 2);

    public static MapCatalogDto Catalog(long version = 1) => new(version,
    [
        Map(A, null, "A", ImageA, Item(X), Item(MapObjectRef.Map(B))),
        Map(B, A, "B", ImageB, Item(Y)),
        Map(C, B, "C", null, Item(X)),
        Map(D, null, "D", null, Item(Z)) with { SortOrder = 1 },
    ]);

    public static MapDto Map(Guid id, Guid? parent, string name, Guid? image, params MapItemDto[] items) =>
        new(id, parent, name, 0, MapKind.Floor, null, image, image is null ? 0 : 800, image is null ? 0 : 600, items);

    public static MapItemDto Item(MapObjectRef target, double x = 0.5, double y = 0.5) =>
        new(target, new MapPointDto(x, y), string.Empty, string.Empty, 24, new MapLabelDto(false, 6.75, null));

    public static MapLiveDto Live(params (MapObjectRef Input, int Priority)[] alarms) => Live(1, alarms);

    public static MapLiveDto Live(long version, params (MapObjectRef Input, int Priority)[] alarms) => new(
        version,
        [.. new[] { X, Y, Z }.Select(o => new MapPointStatusDto(o, alarms.Any(a => a.Input == o) ? MapPointState.Alarm : MapPointState.Normal))],
        [],
        [.. alarms.Select(a => new MapAlarmDto(a.Input, a.Priority, false, DateTimeOffset.UnixEpoch))]);

    public static MapAlarmDto Alarm(MapObjectRef input, int priority) => new(input, priority, false, DateTimeOffset.UnixEpoch);

    public static Guid Id(int n) => Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"0000a000-0000-4000-8000-{n:x12}"));
}

/// <summary>Nguồn bản đồ điều khiển được từng bước: danh mục / trạng thái / ảnh theo kịch bản, đếm số lần gọi.</summary>
internal sealed class ScriptedMapApi : IMapApi
{
    public MapCatalogDto Catalog { get; set; } = MapFixture.Catalog();

    public MapLiveDto Live { get; set; } = MapFixture.Live();

    /// <summary>Lỗi cho lần gọi kế tiếp (rồi tự xoá).</summary>
    public Exception? NextCatalogError { get; set; }

    public Exception? LiveError { get; set; }

    /// <summary>Đặt thì lần gọi trạng thái chờ tới khi hoàn tất.</summary>
    public TaskCompletionSource<MapLiveDto>? LiveGate { get; set; }

    /// <summary>Kịch bản từng lần tải ảnh: <c>byte[]</c>, <see cref="Exception"/>, hoặc <see cref="TaskCompletionSource{T}"/>. Hết kịch bản ⇒ ảnh mặc định.</summary>
    public Dictionary<Guid, Queue<object>> Images { get; } = [];

    public Dictionary<Guid, byte[]> Icons { get; } = [];

    public int CatalogCalls { get; private set; }

    public int LiveCalls { get; private set; }

    public List<Guid> ImageCalls { get; } = [];

    public bool CanTestAlarm => false;

    public Task<MapCatalogDto> GetCatalogAsync(CancellationToken cancellationToken)
    {
        CatalogCalls++;
        if (NextCatalogError is { } error)
        {
            NextCatalogError = null;
            return Task.FromException<MapCatalogDto>(error);
        }

        return Task.FromResult(Catalog);
    }

    public Task<MapLiveDto> GetLiveAsync(CancellationToken cancellationToken)
    {
        LiveCalls++;
        if (LiveGate is { } gate)
        {
            return gate.Task;
        }

        return LiveError is { } error ? Task.FromException<MapLiveDto>(error) : Task.FromResult(Live);
    }

    public Task<byte[]> GetImageAsync(Guid imageId, CancellationToken cancellationToken)
    {
        ImageCalls.Add(imageId);
        if (!Images.TryGetValue(imageId, out var script) || script.Count == 0)
        {
            return Task.FromResult(ImageBytes(imageId));
        }

        return script.Dequeue() switch
        {
            byte[] data => Task.FromResult(data),
            Exception error => Task.FromException<byte[]>(error),
            TaskCompletionSource<byte[]> pending => pending.Task,
            var other => throw new InvalidOperationException(other.ToString()),
        };
    }

    public Task<byte[]> GetIconAsync(Guid iconId, CancellationToken cancellationToken) =>
        Icons.TryGetValue(iconId, out var data) ? Task.FromResult(data) : Task.FromException<byte[]>(new MapResourceNotFoundException());

    public Task TestAlarmAsync(MapObjectRef input, CancellationToken cancellationToken) => Task.FromException(new ServerNotSupportedException());

    /// <summary>Lưu khung (VMC-3): mặc định không cho (như nguồn thật chưa có API).</summary>
    public bool CanSaveGeoView { get; set; }

    /// <summary>Lỗi trả cho lần lưu kế tiếp; null = lưu được (cập nhật <see cref="Catalog"/>, revision + 1, phiên bản + 1).</summary>
    public Exception? NextSaveError { get; set; }

    public TaskCompletionSource? SaveGate { get; set; }

    public List<(Guid MapId, long Revision, double Latitude, double Longitude, double Zoom)> Saves { get; } = [];

    public async Task<MapDto> SaveGeoViewAsync(Guid mapId, long expectedRevision, double latitude, double longitude, double zoom, CancellationToken cancellationToken)
    {
        Saves.Add((mapId, expectedRevision, latitude, longitude, zoom));
        if (SaveGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (NextSaveError is { } error)
        {
            NextSaveError = null;
            throw error;
        }

        var map = Catalog.Maps.Single(m => m.Id == mapId);
        var saved = map with { Geo = map.Geo! with { Latitude = latitude, Longitude = longitude, Zoom = zoom }, Revision = map.Revision + 1 };
        Catalog = Catalog with { Version = Catalog.Version + 1, Maps = [.. Catalog.Maps.Select(m => m.Id == mapId ? saved : m)] };
        return saved;
    }

    /// <summary>Ảnh mặc định: id ảnh làm nội dung (phân biệt được).</summary>
    public static byte[] ImageBytes(Guid imageId) => imageId.ToByteArray();
}
