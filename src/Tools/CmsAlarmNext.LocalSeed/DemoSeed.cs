using System.Collections.Immutable;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.EventAlarm;
using CmsAlarmNext.Infrastructure.Maps;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Infrastructure.Notification;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.LocalSeed;

/// <summary>
/// Chép DỮ LIỆU MẪU của ứng dụng (thiết bị, kênh, camera, máy chủ VMS, danh bạ, luật, bản đồ + ảnh + icon) vào CSDL mới, mọi thứ thuộc site Local — như một server
/// độc lập của CMS cũ. Giữ nguyên id để luật / bản đồ vẫn trỏ đúng thiết bị, camera, người nhận.
/// <b>Địa chỉ được đổi sang dải tài liệu RFC 5737</b> (192.0.2.x, 198.51.100.x, 203.0.113.x — không định tuyến tới thiết bị thật): địa chỉ mẫu gốc
/// (192.168.0.x, 192.168.10.x) có thể trùng máy thật trong mạng LAN, Server chạy với CSDL sẽ thử kết nối tới chúng.
/// </summary>
internal static class DemoSeed
{
    private const string Actor = "localseed";
    private static readonly AdminUser Admin = new(Actor, "Công cụ chép dữ liệu") { Permissions = PermissionSet.Administrator };

    public static async Task<int> RunAsync(DatabaseOptions target, bool apply, CancellationToken cancellationToken)
    {
        var prefs = Path.Combine(Path.GetTempPath(), "cmsnext-localseed-" + Guid.NewGuid().ToString("N") + ".json");
        using var demo = DemoEnvironment.Create(preferencesPath: prefs, startBackgroundLog: false);
        await MakeLocalOnlyAsync(demo.Services, cancellationToken);

        var devices = demo.DeviceCatalog;
        var deviceState = new DeviceCatalogState([], [.. SafeDevices(devices.GetDevices())], devices.GetChannels(), devices.LocalSite);
        var cameraState = SafeCameras(demo.CameraCatalog.State);
        var contacts = demo.AlarmCatalogs.Contacts.State;
        var rules = demo.AlarmCatalogs.Rules.State;
        var maps = demo.MapCatalogs.Maps.State;
        var imageIds = maps.Maps.Values.Select(m => m.Settings.Image?.Id).OfType<Guid>().Distinct().ToList();
        var images = new List<MapImageContent>();
        foreach (var id in imageIds)
        {
            if (await demo.MapCatalogs.Images.LoadAsync(id, cancellationToken) is { } image)
            {
                images.Add(image);
            }
        }

        Console.WriteLine($"Dữ liệu mẫu (mọi thứ thuộc Local): {deviceState.Devices.Count} thiết bị ({deviceState.Devices.Count(d => d.Deleted)} đã xoá mềm), " +
            $"{deviceState.Channels.Count} kênh, {cameraState.Cameras.Count} camera, {cameraState.Servers.Count} máy chủ VMS, {contacts.Contacts.Count} người nhận, " +
            $"{rules.Rules.Count} luật, {maps.Maps.Count} bản đồ, {images.Count} ảnh nền, {maps.Icons.Count} icon tự thêm");
        Console.WriteLine("  Địa chỉ thiết bị / camera / VMS đã đổi sang dải RFC 5737 (không trỏ tới thiết bị thật).");
        if (!apply)
        {
            return 0;
        }

        // Thứ tự theo khoá ngoại: thiết bị (+ kênh) → camera → danh bạ → luật (trỏ kênh, camera, người nhận) → bản đồ
        await Save("thiết bị", () => new EfDeviceStore(target).SaveAsync(DeviceChangeSet.Diff(DeviceCatalogState.Empty, deviceState), Actor,
            [new DeviceAuditEntry("seed_devices", "Chép dữ liệu mẫu", $"{deviceState.Devices.Count} thiết bị vào site Local")], cancellationToken));
        await Save("camera", () => new EfCameraStore(target).SaveAsync(CameraChangeSet.Diff(CameraCatalogState.Empty, cameraState), Actor,
            [new CmsAlarmNext.Core.Media.Ports.CameraAuditEntry("seed_cameras", "Chép dữ liệu mẫu", $"{cameraState.Cameras.Count} camera")], cancellationToken));
        await Save("danh bạ", () => new EfContactStore(target).SaveAsync(ContactChangeSet.Diff(ContactCatalogState.Empty, contacts), Actor,
            [new CatalogAuditEntry("seed_contacts", "Chép dữ liệu mẫu", $"{contacts.Contacts.Count} người nhận")], cancellationToken));
        await Save("luật", () => new EfRuleStore(target).SaveAsync(RuleChangeSet.Diff(RuleCatalogState.Empty, rules), Actor,
            [new CatalogAuditEntry("seed_rules", "Chép dữ liệu mẫu", $"{rules.Rules.Count} luật")], cancellationToken));
        var mapChanges = new MapChangeSet([.. Ordered(maps)], [], [], [.. maps.Icons.Values], [], images, []);
        await Save("bản đồ", () => new EfMapStore(target).SaveAsync(mapChanges, Actor,
            [new CatalogAuditEntry("seed_maps", "Chép dữ liệu mẫu", $"{maps.Maps.Count} bản đồ")], cancellationToken));

        // Đọc lại từ CSDL để chắc đã lưu
        var savedDevices = await new EfDeviceStore(target).LoadAsync(cancellationToken);
        var savedCameras = await new EfCameraStore(target).LoadAsync(cancellationToken);
        var savedRules = await new EfRuleStore(target).LoadAsync(cancellationToken);
        var savedMaps = await new EfMapStore(target).LoadAsync(cancellationToken);
        var savedContacts = await new EfContactStore(target).LoadAsync(cancellationToken);
        Console.WriteLine($"ĐÃ CHÉP vào {target.Database}: {savedDevices.Devices.Count} thiết bị, {savedDevices.Channels.Count} kênh, {savedDevices.Sites.Count} site khác Local, " +
            $"{savedCameras.Cameras.Count} camera, {savedCameras.Servers.Count} máy chủ VMS, {savedContacts.Contacts.Count} người nhận, {savedRules.Rules.Count} luật, " +
            $"{savedMaps.Maps.Count} bản đồ.");
        return 0;
    }

    private static async Task Save<TProblem>(string what, Func<Task<TProblem?>> save)
        where TProblem : class
    {
        if (await save() is { } problem)
        {
            throw new InvalidOperationException($"Không lưu được {what}: {problem}");
        }

        Console.WriteLine($"  Đã lưu {what}");
    }

    /// <summary>Đưa mọi thiết bị / camera / bản đồ mẫu về Local rồi xoá các site mẫu (như test LocalOnlyServerTests).</summary>
    private static async Task MakeLocalOnlyAsync(UiServices s, CancellationToken cancellationToken)
    {
        var all = s.Devices.GetDevices();
        var deleted = all.Where(d => d.Deleted && d.Settings.SiteId is not null).Select(d => d.Id).ToList();
        if (deleted.Count > 0)
        {
            await Check(s.Devices.RestoreAsync(deleted, Admin, cancellationToken));
        }

        var moved = s.Devices.GetDevices().Where(d => d.Settings.SiteId is not null).Select(d => d.Id).ToList();
        if (moved.Count > 0)
        {
            await Check(s.Devices.UpdateManyAsync(moved, new DevicePatch(new SiteChange(null)), Admin, cancellationToken));
        }

        if (deleted.Count > 0)
        {
            await Check(s.Devices.DeleteAsync(deleted, Admin, cancellationToken));
        }

        var cameras = s.Cameras.GetCameras().Where(c => c.Settings.SiteId is not null).Select(c => c.Id).ToList();
        if (cameras.Count > 0 && !(await s.Cameras.UpdateCamerasAsync(cameras, new CameraPatch(new CameraSiteChange(null)), Admin, cancellationToken)).Succeeded)
        {
            throw new InvalidOperationException("Không chuyển được camera mẫu về Local");
        }

        foreach (var map in s.Maps.State.Maps.Values.Where(m => m.Settings.SiteId is not null).ToList())
        {
            if (!(await s.Maps.SaveAsync(map.Id, map.Revision, map.Settings with { SiteId = null }, MapImageChange.Keep, Admin, cancellationToken)).Succeeded)
            {
                throw new InvalidOperationException($"Không chuyển được bản đồ {map.Settings.Name} về Local");
            }
        }

        foreach (var site in s.Devices.GetSites().ToList())
        {
            await Check(s.Devices.DeleteSiteAsync(site.Id, Admin, cancellationToken));
        }

        static async Task Check(Task<DeviceWriteResult> write)
        {
            var result = await write;
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("Dữ liệu mẫu: " + string.Join("; ", result.Problems.Select(p => p.Problem.Issue)));
            }
        }
    }

    /// <summary>Địa chỉ thiết bị → 198.51.100.x / 203.0.113.x (RFC 5737), giữ duy nhất theo thứ tự.</summary>
    private static IEnumerable<DeviceRecord> SafeDevices(IReadOnlyList<DeviceRecord> devices)
    {
        for (var i = 0; i < devices.Count; i++)
        {
            var host = i < 254 ? $"198.51.100.{i + 1}" : $"203.0.113.{i - 253}";
            if (i >= 508)
            {
                throw new InvalidOperationException("Quá 508 thiết bị mẫu — không đủ địa chỉ RFC 5737");
            }

            yield return devices[i] with { Settings = devices[i].Settings with { Host = host } };
        }
    }

    /// <summary>Camera / máy chủ VMS → 192.0.2.x (RFC 5737).</summary>
    private static CameraCatalogState SafeCameras(CameraCatalogState state)
    {
        var next = 100;
        var cameras = state.Cameras.Values.OrderBy(c => c.Settings.Name, StringComparer.Ordinal).ToImmutableDictionary(c => c.Id, c =>
        {
            var host = $"192.0.2.{next++}";
            CameraConnection connection = c.Settings.Connection switch
            {
                VendorConnection v => v with { Host = host },
                CustomRtspConnection r => new CustomRtspConnection(Rehost(r.MainUrl, host), r.SubUrl is null ? null : Rehost(r.SubUrl, host)),
                var other => other,
            };
            return c with { Settings = c.Settings with { Connection = connection } };
        });
        var server = 20;
        var servers = state.Servers.Values.OrderBy(s => s.Settings.Name, StringComparer.Ordinal)
            .ToImmutableDictionary(s => s.Id, s => s with { Settings = s.Settings with { Host = $"192.0.2.{server++}" } });
        return state with { Cameras = cameras, Servers = servers };
    }

    private static string Rehost(string url, string host) => new UriBuilder(url) { Host = host }.Uri.ToString();

    /// <summary>Bản đồ cha trước con.</summary>
    private static IEnumerable<MapRow> Ordered(MapCatalogState maps)
    {
        var done = new HashSet<Guid>();
        var pending = maps.Maps.Values.ToList();
        while (pending.Count > 0)
        {
            var ready = pending.Where(m => m.Settings.ParentId is not { } parent || done.Contains(parent) || !maps.Maps.ContainsKey(parent)).ToList();
            if (ready.Count == 0)
            {
                throw new InvalidOperationException("Bản đồ mẫu có vòng cha / con");
            }

            foreach (var map in ready)
            {
                done.Add(map.Id);
                pending.Remove(map);
                yield return map;
            }
        }
    }
}
