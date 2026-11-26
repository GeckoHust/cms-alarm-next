using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Maps;

/// <summary>Kênh, camera, site cho lõi bản đồ, đọc từ danh mục thiết bị và camera (bản đồ không đọc bảng của vai trò khác).</summary>
internal sealed class MapObjectDirectory(IDeviceCatalog devices, Func<bool> devicesLoaded, ICameraCatalog cameras, ISiteDirectory sites) : IMapObjectDirectory
{
    private readonly VersionedIndex<MapObject, MapChannelInfo> _channels = new(() => devices.ConfigurationVersion, () => BuildChannels(devices));
    private readonly VersionedIndex<Guid, MapCameraInfo> _cameras = new(
        () => cameras.ConfigurationVersion,
        () => cameras.GetCameras().ToDictionary(c => c.Id, c => new MapCameraInfo(c.Settings.Name, c.Settings.SiteId, c.Deleted)));

    public Lookup<MapChannelInfo> FindChannel(MapObject channel) => devicesLoaded() ? _channels.Find(channel) : Lookup<MapChannelInfo>.Unknown;

    public Lookup<MapCameraInfo> FindCamera(Guid cameraId) => cameras.IsLoaded ? _cameras.Find(cameraId) : Lookup<MapCameraInfo>.Unknown;

    public bool? SiteExists(Guid siteId) => sites.Exists(siteId);

    internal static MapObject ToObject(ChannelRecord channel) => channel.Kind == ChannelKind.DigitalInput
        ? MapObject.Input(channel.DeviceId, channel.Index)
        : MapObject.Output(channel.DeviceId, channel.Index);

    private static Dictionary<MapObject, MapChannelInfo> BuildChannels(IDeviceCatalog devices)
    {
        // Hai lần chụp có thể lệch nhau một thay đổi: kênh của thiết bị chưa thấy thì bỏ qua, lần thay đổi đó làm bảng tra dựng lại
        var byId = devices.GetDevices().ToDictionary(d => d.Id);
        var channels = new Dictionary<MapObject, MapChannelInfo>();
        foreach (var channel in devices.GetChannels())
        {
            if (byId.TryGetValue(channel.DeviceId, out var device))
            {
                channels[ToObject(channel)] = new MapChannelInfo(device.Settings.Name, channel.Name, device.Settings.SiteId, device.Deleted);
            }
        }

        return channels;
    }
}

/// <summary>Luật có tích "Nhấp nháy và nhảy tới bản đồ" theo đầu vào.</summary>
internal sealed class MapRuleUsage(RuleCatalogService rules) : IMapRuleUsage
{
    private readonly VersionedIndex<MapObject, object> _flashing = new(
        () => rules.Version,
        () => rules.State.Rules.Values
            .Where(r => r.Settings.Enabled && r.Settings.Actions.FlashMap)
            .Select(r => MapObject.Input(r.Settings.Input.DeviceId, r.Settings.Input.Index))
            .Distinct()
            .ToDictionary(input => input, _ => new object()));

    public bool? HasFlashRule(MapObject input) => rules.IsLoaded ? _flashing.Find(input).State == LookupState.Found : null;
}

/// <summary>
/// Trạng thái sống của kênh và camera. <see cref="Current"/> trả ảnh chụp bất biến: một lượt vẽ chỉ dùng một ảnh, không trộn hai nhịp. Dựng lại khi phiên bản nguồn đổi; đọc phiên bản
/// <b>trước</b> dữ liệu nên dữ liệu có thể mới hơn nhãn, không bao giờ cũ hơn.
/// </summary>
internal sealed class MapLiveSource(IDeviceCatalog devices, Func<bool> devicesLoaded, ICameraCatalog cameras)
{
    private Snapshot? _snapshot;

    public IMapLiveSource Current()
    {
        var key = new Versions(devicesLoaded(), devices.ConfigurationVersion, devices.LiveVersion, cameras.IsLoaded, cameras.ConfigurationVersion, cameras.LiveVersion);
        var snapshot = Volatile.Read(ref _snapshot);
        if (snapshot is null || snapshot.Versions != key)
        {
            snapshot = new Snapshot(key, key.DevicesLoaded ? BuildChannels(devices) : null, key.CamerasLoaded ? BuildCameras(cameras) : null);
            Volatile.Write(ref _snapshot, snapshot);
        }

        return snapshot;
    }

    private static Dictionary<MapObject, MapChannelLive> BuildChannels(IDeviceCatalog devices)
    {
        var byId = devices.GetDevices().ToDictionary(d => d.Id);
        var channels = new Dictionary<MapObject, MapChannelLive>();
        foreach (var channel in devices.GetChannels())
        {
            if (byId.TryGetValue(channel.DeviceId, out var device))
            {
                channels[MapObjectDirectory.ToObject(channel)] = new MapChannelLive(
                    device.Settings.Enabled, device.Deleted, ToConnection(device.State), channel.Value, channel.Contact == ContactType.NormallyClosed);
            }
        }

        return channels;
    }

    private static Dictionary<Guid, MapCameraLive> BuildCameras(ICameraCatalog cameras)
    {
        var statuses = cameras.GetStatuses();
        return cameras.GetCameras().ToDictionary(c => c.Id, c =>
        {
            // Camera vắng trong bảng trạng thái = chưa kiểm ⇒ chưa rõ
            var state = statuses.TryGetValue(c.Id, out var status) ? status.State : CameraConnectionState.Unknown;
            return new MapCameraLive(
                c.Settings.Enabled && state is not (CameraConnectionState.Disabled or CameraConnectionState.DisabledOnVms),
                c.Deleted,
                state switch
                {
                    CameraConnectionState.Connected => MapConnection.Connected,
                    CameraConnectionState.Disconnected => MapConnection.Disconnected,
                    _ => MapConnection.Unknown,
                });
        });
    }

    private static MapConnection ToConnection(DeviceConnectionState state) => state switch
    {
        DeviceConnectionState.Connected => MapConnection.Connected,
        DeviceConnectionState.Disconnected => MapConnection.Disconnected,
        _ => MapConnection.Unknown,
    };

    private readonly record struct Versions(bool DevicesLoaded, long Devices, long DeviceLive, bool CamerasLoaded, long Cameras, long CameraLive);

    private sealed record Snapshot(Versions Versions, Dictionary<MapObject, MapChannelLive>? Channels, Dictionary<Guid, MapCameraLive>? Cameras) : IMapLiveSource
    {
        public Lookup<MapChannelLive> FindChannel(MapObject channel) => Find(Channels, channel);

        public Lookup<MapCameraLive> FindCamera(Guid cameraId) => Find(Cameras, cameraId);

        private static Lookup<TValue> Find<TKey, TValue>(Dictionary<TKey, TValue>? index, TKey key)
            where TKey : notnull
            where TValue : class =>
            index is null ? Lookup<TValue>.Unknown : index.TryGetValue(key, out var value) ? Lookup<TValue>.Found(value) : Lookup<TValue>.Missing;
    }
}
