using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Core.Notification.Ports;
using CmsAlarmNext.Core.Notification.UseCases;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>Kênh vào / ra cho lõi luật, đọc từ danh mục thiết bị. Danh sách luật tra hàng nghìn kênh mỗi lần làm mới ⇒ giữ bảng tra theo phiên bản cấu hình.</summary>
internal sealed class DevicePointDirectory(IDeviceCatalog devices, Func<bool> isLoaded) : IPointDirectory
{
    private readonly VersionedIndex<ChannelKey, PointInfo> _points = new(() => devices.ConfigurationVersion, () => Build(devices));

    public Lookup<PointInfo> FindInput(InputRef input) => Find(new ChannelKey(input.DeviceId, ChannelKind.DigitalInput, input.Index));

    public Lookup<PointInfo> FindOutput(OutputRef output) => Find(new ChannelKey(output.DeviceId, ChannelKind.DigitalOutput, output.Index));

    private Lookup<PointInfo> Find(ChannelKey key) => isLoaded() ? _points.Find(key) : Lookup<PointInfo>.Unknown;

    private static Dictionary<ChannelKey, PointInfo> Build(IDeviceCatalog devices)
    {
        // Hai lần chụp có thể lệch nhau một thay đổi: kênh của thiết bị chưa thấy thì bỏ qua, lần thay đổi đó làm bảng tra dựng lại
        var byId = devices.GetDevices().ToDictionary(d => d.Id);
        var points = new Dictionary<ChannelKey, PointInfo>();
        foreach (var channel in devices.GetChannels())
        {
            if (byId.TryGetValue(channel.DeviceId, out var device))
            {
                points[ChannelKey.Of(channel)] =
                    new PointInfo(device.Settings.Name, channel.Name, device.Settings.SiteId, device.Settings.Enabled, device.Deleted);
            }
        }

        return points;
    }
}

/// <summary>Camera cho lõi luật, đọc từ danh mục camera (vai trò Event &amp; Alarm không đọc bảng của Media).</summary>
internal sealed class RuleCameraDirectory(ICameraCatalog cameras) : ICameraDirectory
{
    private readonly VersionedIndex<Guid, CameraInfo> _cameras = new(
        () => cameras.ConfigurationVersion,
        () => cameras.GetCameras().ToDictionary(c => c.Id, c => new CameraInfo(c.Settings.Name, c.Settings.Enabled, c.Deleted)));

    public Lookup<CameraInfo> FindCamera(Guid cameraId) => cameras.IsLoaded ? _cameras.Find(cameraId) : Lookup<CameraInfo>.Unknown;
}

/// <summary>Danh bạ cho lõi luật — không mang số / email / Zalo ID.</summary>
internal sealed class RuleContactDirectory(ContactCatalogService contacts) : IContactDirectory
{
    public Lookup<ContactInfo> FindContact(Guid contactId)
    {
        if (!contacts.IsLoaded)
        {
            return Lookup<ContactInfo>.Unknown;
        }

        return contacts.State.Contacts.TryGetValue(contactId, out var row)
            ? Lookup<ContactInfo>.Found(new ContactInfo(row.Settings.Name, row.Settings.Enabled, row.Deleted,
                row.Settings.Phone.Length > 0, row.Settings.Email.Length > 0, row.Settings.ZaloId.Length > 0))
            : Lookup<ContactInfo>.Missing;
    }
}

/// <summary>Luật đang dùng người nhận (vai trò Notification không đọc bảng luật). Danh bạ dựng trước danh mục luật nên nhận qua hàm.</summary>
internal sealed class RuleContactUsage(Func<RuleCatalogService?> rules) : IContactUsage
{
    public int? CountRules(Guid contactId) => rules() is { IsLoaded: true } loaded ? loaded.State.RulesUsingContact(contactId).Count() : null;
}

/// <summary>Bảng tra dựng lại khi phiên bản nguồn đổi. Đọc phiên bản <b>trước</b> dữ liệu: dữ liệu có thể mới hơn nhãn, không bao giờ cũ hơn.</summary>
internal sealed class VersionedIndex<TKey, TValue>(Func<long> version, Func<Dictionary<TKey, TValue>> build)
    where TKey : notnull
    where TValue : class
{
    private Snapshot? _snapshot;

    public Lookup<TValue> Find(TKey key) => Current().TryGetValue(key, out var value) ? Lookup<TValue>.Found(value) : Lookup<TValue>.Missing;

    private Dictionary<TKey, TValue> Current()
    {
        var now = version();
        var snapshot = Volatile.Read(ref _snapshot);
        if (snapshot is null || snapshot.Version != now)
        {
            snapshot = new Snapshot(now, build());
            Volatile.Write(ref _snapshot, snapshot);
        }

        return snapshot.Items;
    }

    private sealed record Snapshot(long Version, Dictionary<TKey, TValue> Items);
}
