using System.Buffers.Binary;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;

namespace CmsAlarmNext.Core.Tests;

internal sealed class FakeMapStore() : FakeCatalogStore<MapCatalogState, MapChangeSet, MapProblem>(MapCatalogState.Empty), IMapStore
{
    protected override MapCatalogState Apply(MapCatalogState state, MapChangeSet changes) => MapCatalogState.Create(
        state.Maps.RemoveRange(changes.MapsRemoved.Select(m => m.Id))
            .SetItems(changes.MapsAdded.Concat(changes.MapsChanged.Select(c => c.New)).Select(m => KeyValuePair.Create(m.Id, m))).Values,
        state.Icons.RemoveRange(changes.IconsRemoved.Select(i => i.Id)).SetItems(changes.IconsAdded.Select(i => KeyValuePair.Create(i.Id, i))).Values)
        with { Geo = changes.GeoChanged?.New ?? state.Geo };
}

/// <summary>Kênh, camera, site, luật, trạng thái sống giả. <see cref="Loaded"/> false = chưa nạp ⇒ "chưa rõ".</summary>
internal sealed class FakeMapObjects : IMapObjectDirectory, IMapRuleUsage, IMapLiveSource
{
    public bool Loaded { get; set; } = true;

    public bool RulesLoaded { get; set; } = true;

    public Dictionary<MapObject, MapChannelInfo> Channels { get; } = [];

    public Dictionary<Guid, MapCameraInfo> Cameras { get; } = [];

    public HashSet<Guid> Sites { get; } = [];

    public Dictionary<Guid, string> SiteNames { get; } = [];

    public Dictionary<Guid, MapSiteLive> LiveSites { get; } = [];

    public HashSet<MapObject> FlashInputs { get; } = [];

    public Dictionary<MapObject, MapChannelLive> LiveChannels { get; } = [];

    public Dictionary<Guid, MapCameraLive> LiveCameras { get; } = [];

    public int LiveReads { get; private set; }

    public MapObject AddInput(string device = "Kho 1", string channel = "Cửa chính", int index = 0) => AddChannel(MapObject.Input(Guid.NewGuid(), index), device, channel);

    public MapObject AddOutput(string device = "Kho 1", string channel = "Còi") => AddChannel(MapObject.Output(Guid.NewGuid(), 0), device, channel);

    public MapObject AddCamera(string name = "Cam sảnh")
    {
        var camera = MapObject.Camera(Guid.NewGuid());
        Cameras[camera.Id] = new MapCameraInfo(name, null, false);
        return camera;
    }

    public Guid AddSite()
    {
        var id = Guid.NewGuid();
        Sites.Add(id);
        return id;
    }

    public Lookup<MapChannelInfo> FindChannel(MapObject channel) => Find(Channels, channel);

    public Lookup<MapCameraInfo> FindCamera(Guid cameraId) => Find(Cameras, cameraId);

    public bool? SiteExists(Guid siteId) => Loaded ? Sites.Contains(siteId) : null;

    public Lookup<MapSiteInfo> FindSite(Guid siteId) =>
        !Loaded ? Lookup<MapSiteInfo>.Unknown : Sites.Contains(siteId) ? Lookup<MapSiteInfo>.Found(new MapSiteInfo(SiteNames.GetValueOrDefault(siteId, "Site"))) : Lookup<MapSiteInfo>.Missing;

    public bool? HasFlashRule(MapObject input) => RulesLoaded ? FlashInputs.Contains(input) : null;

    Lookup<MapChannelLive> IMapLiveSource.FindChannel(MapObject channel)
    {
        LiveReads++;
        return Find(LiveChannels, channel);
    }

    Lookup<MapCameraLive> IMapLiveSource.FindCamera(Guid cameraId)
    {
        LiveReads++;
        return Find(LiveCameras, cameraId);
    }

    Lookup<MapSiteLive> IMapLiveSource.FindSite(Guid siteId)
    {
        LiveReads++;
        return Find(LiveSites, siteId);
    }

    private MapObject AddChannel(MapObject channel, string device, string name)
    {
        Channels[channel] = new MapChannelInfo(device, name, null, false);
        return channel;
    }

    private Lookup<TValue> Find<TKey, TValue>(Dictionary<TKey, TValue> items, TKey key)
        where TKey : notnull
        where TValue : class =>
        !Loaded ? Lookup<TValue>.Unknown : items.TryGetValue(key, out var value) ? Lookup<TValue>.Found(value) : Lookup<TValue>.Missing;
}

/// <summary>Đồng hồ có giờ máy và đồng hồ đơn điệu <b>tách nhau</b> — thử chỉnh giờ máy.</summary>
internal sealed class SplitClock : TimeProvider
{
    private TimeSpan _elapsed;

    public DateTimeOffset Wall { get; set; } = new(2026, 11, 25, 1, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(double seconds)
    {
        _elapsed += TimeSpan.FromSeconds(seconds);
        Wall += TimeSpan.FromSeconds(seconds);
    }

    public override DateTimeOffset GetUtcNow() => Wall;

    public override long GetTimestamp() => _elapsed.Ticks;
}

/// <summary>Đầu tệp ảnh tối thiểu để thử kiểm định dạng (không giải mã được thành ảnh thật).</summary>
internal static class ImageBytes
{
    public static byte[] Png(int width, int height, byte seed = 0)
    {
        var data = new byte[40];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(data, 0);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);
        data[39] = seed;
        return data;
    }

    public static byte[] Bmp(int width, int height)
    {
        var data = new byte[54];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22), height);
        return data;
    }

    public static byte[] OldBmp(ushort width, ushort height)
    {
        var data = new byte[26];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(14), 12);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(18), width);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(20), height);
        return data;
    }

    /// <param name="beforeFrame">Các đoạn chèn giữa SOI và khung ảnh.</param>
    public static byte[] Jpeg(ushort width, ushort height, byte frameMarker = 0xC0, params byte[] beforeFrame)
    {
        byte[] frame = [0xFF, frameMarker, 0, 17, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1];
        return [0xFF, 0xD8, .. beforeFrame, .. frame, 0xFF, 0xD9];
    }

    /// <summary>Một đoạn APPn / COM / DHT… có độ dài.</summary>
    public static byte[] Segment(byte marker, int payload) => [0xFF, marker, (byte)((payload + 2) >> 8), (byte)(payload + 2), .. new byte[payload]];
}
