using System.Globalization;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Core.Media.UseCases;
using CmsAlarmNext.Infrastructure.Security;
using CmsAlarmNext.Server.Media;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Camera mẫu (CAM-05): 2 máy chủ VMS Pro giả, camera VMS Pro và camera trực tiếp. Không mở socket, không chạy VMS Core; luật vẫn là luật thật của lõi
/// (<see cref="CameraCatalogService"/>). Camera mẫu không gắn site (danh mục site có thể là bản sao CMS cũ).
/// </summary>
internal static class DemoCameras
{
    internal static readonly Guid OfficeServer = new("5f0c2b1e-2d3a-4a55-9a3e-000000000001");
    internal static readonly Guid WarehouseServer = new("5f0c2b1e-2d3a-4a55-9a3e-000000000002");

    public static CameraCatalog Create(ISiteDirectory sites, DemoAuditFeed audit, IUiErrorReporter errors, TimeProvider time)
    {
        var cipher = new DevicePasswordCipher();
        var service = new CameraCatalogService(
            new MemoryCameraStore(Seed(cipher)), cipher, sites,
            (login, entry) => audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail),
            errors.Report);
        // Nơi lưu trong bộ nhớ: nạp xong ngay, trang mở ra là có dữ liệu
        service.ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return new CameraCatalog(
            service, new DemoVmsProApi(), runtime: null, new DemoCameraStatuses(service), sourceName: null,
            (login, entry, _) =>
            {
                audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail);
                return Task.CompletedTask;
            },
            errors, time);
    }

    /// <summary>Id kênh thứ <paramref name="number"/> (từ 1) của máy chủ mẫu.</summary>
    internal static Guid Channel(Guid server, int number)
    {
        var bytes = server.ToByteArray();
        bytes[0] = (byte)number;
        bytes[1] = 0xCA;
        return new Guid(bytes);
    }

    private static CameraCatalogState Seed(DevicePasswordCipher cipher)
    {
        var servers = new[]
        {
            new VmsServerRow(OfficeServer, 1, new VmsServerDraft("VMS Trụ sở", "192.168.0.20", VmsServerDraft.DefaultApiPort, "cms"), cipher.Protect("mau-1"), false),
            new VmsServerRow(WarehouseServer, 1, new VmsServerDraft("VMS Kho", "192.168.0.21", VmsServerDraft.DefaultApiPort, "cms"), cipher.Protect("mau-2"), false),
        };
        var cameras = new List<CameraRow>();
        for (var i = 1; i <= 6; i++)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"Trụ sở — tầng {i}"), CameraType.VmsPro, new VmsProConnection(OfficeServer, Channel(OfficeServer, i)), string.Empty);
        }

        for (var i = 1; i <= 3; i++)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"Kho — cửa {i}"), CameraType.VmsPro, new VmsProConnection(WarehouseServer, Channel(WarehouseServer, i)), string.Empty);
        }

        Add("Cổng chính", CameraType.Hikvision, new VendorConnection("192.168.0.101", RtspUrls.DefaultPort, 1), "admin", password: true);
        Add("Sân sau", CameraType.Dahua, new VendorConnection("192.168.0.102", RtspUrls.DefaultPort, 1), "admin", password: true);
        Add("Bãi xe", CameraType.Uniview, new VendorConnection("192.168.0.103", RtspUrls.DefaultPort, 1), "admin", password: true);
        Add("Đầu ghi kho — kênh 4", CameraType.UniviewNvr, new VendorConnection("192.168.0.104", RtspUrls.DefaultPort, 4), "admin", password: true, enabled: false);
        Add("Camera cũ", CameraType.CustomRtsp, new CustomRtspConnection("rtsp://192.168.0.105/live/main", "rtsp://192.168.0.105/live/sub"), string.Empty);
        Add("Camera đã tháo", CameraType.Hikvision, new VendorConnection("192.168.0.106", RtspUrls.DefaultPort, 1), "admin", deleted: true);
        return CameraCatalogState.Create(cameras, servers);

        void Add(string name, CameraType type, CameraConnection connection, string username, bool password = false, bool enabled = true, bool deleted = false) =>
            cameras.Add(new CameraRow(
                Guid.NewGuid(), 1, new CameraDraft(name, type, connection, username, null, enabled, string.Empty),
                password ? cipher.Protect("mau") : null, deleted));
    }

    /// <summary>VMS Pro giả: danh sách kênh cố định, không gọi mạng.</summary>
    private sealed class DemoVmsProApi : IVmsProApi
    {
        private const int ChannelCount = 12;

        public async Task<IReadOnlyList<VmsProChannel>> GetChannelsAsync(VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken)
        {
            // Thấy được trạng thái "đang lấy danh sách" trên hộp thoại
            await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken).ConfigureAwait(false);
            var server = credential.Host == "192.168.0.21" ? WarehouseServer : OfficeServer;
            var prefix = server == WarehouseServer ? "Kho — cửa" : "Trụ sở — tầng";
            return
            [
                .. Enumerable.Range(1, ChannelCount).Select(i => new VmsProChannel(
                    Channel(server, i),
                    string.Create(CultureInfo.InvariantCulture, $"{prefix} {i}"),
                    string.Create(CultureInfo.InvariantCulture, $"192.168.{(server == WarehouseServer ? 2 : 1)}.{100 + i}"),
                    "H265", "H264", EnabledOnVms: i != 11, LicenseLimited: i == 12, CanPtz: i == 1,
                    i switch { 5 => VmsChannelState.Offline, 8 => VmsChannelState.Starting, 11 or 12 => VmsChannelState.Offline, _ => VmsChannelState.Recording })),
            ];
        }

        public async Task<IReadOnlyDictionary<Guid, VmsChannelState>> GetStatesAsync(
            VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken) =>
            (await GetChannelsAsync(credential, userInitiated, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.State);
    }

    /// <summary>Trạng thái mẫu cố định, tính lại khi danh mục đổi.</summary>
    private sealed class DemoCameraStatuses(CameraCatalogService service) : ICameraStatusSource
    {
        public long Version => service.Version;

        public void Start()
        {
            // Trạng thái mẫu cố định, không theo dõi gì
        }

        public IReadOnlyDictionary<Guid, CameraStatus> Statuses =>
            service.State.Cameras.Values.Where(c => !c.Deleted).ToDictionary(c => c.Id, Of);

        private static CameraStatus Of(CameraRow camera)
        {
            if (!camera.Settings.Enabled)
            {
                return CameraStatus.Disabled;
            }

            return camera.Settings.Connection switch
            {
                VmsProConnection vms when vms.ChannelId == Channel(OfficeServer, 5) =>
                    new CameraStatus(CameraConnectionState.Disconnected, CameraStatusReason.VmsOffline, ChannelName: "Trụ sở — tầng 5"),
                VmsProConnection vms when vms.ChannelId.ToByteArray()[1] == 0xCA =>
                    new CameraStatus(CameraConnectionState.Connected, Codec: "H265", Width: 2560, Height: 1440, ChannelName: camera.Settings.Name, Recording: true),
                VendorConnection { Host: "192.168.0.101" } => new CameraStatus(CameraConnectionState.Connected, Codec: "H264", Width: 1920, Height: 1080),
                VendorConnection { Host: "192.168.0.102" } => new CameraStatus(CameraConnectionState.Disconnected, CameraStatusReason.StreamUnauthorized),
                _ => new CameraStatus(CameraConnectionState.Unknown, CameraStatusReason.SampleData),
            };
        }
    }
}
