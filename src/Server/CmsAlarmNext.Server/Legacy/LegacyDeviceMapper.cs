using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;

namespace CmsAlarmNext.Server.Legacy;

internal sealed record LegacyStation(int Id, string Name);

/// <summary>
/// Dòng <c>tblline</c>. Bản cũ dùng Line TCP: IP nằm ở <c>comport</c>, cổng ở <c>baudrate</c>. <paramref name="DeviceType"/> =
/// <c>devicetype</c> ("Loại thiết bị" của Line, mặc định 0 = ADAM60XX như lược đồ cũ) — chủng loại (GD-02e).
/// </summary>
internal sealed record LegacyLine(int Id, string Name, int StationId, string ComPort, int BaudRate, bool Deactive, int DeviceType = 0);

/// <summary>Dòng <c>tbldevice</c> — chỉ các cột không nhạy cảm (không đọc username / password / installercode).</summary>
internal sealed record LegacyDevice(int Id, string Name, string Model, int NodeId, int LineId, bool Deactive, string Description);

/// <summary>Dòng <c>tblinputoutput</c>: <c>iotype</c> 0 = DI, 1 = DO; <c>ioindex</c> đếm từ 0; <c>normalstate</c> 1 = NC.</summary>
internal sealed record LegacyInputOutput(int Id, string Name, int DeviceId, int IoIndex, int IoType, int NormalState);

/// <summary>
/// Chuyển dữ liệu thiết bị của CMS cũ sang model trang Thiết bị — <b>bỏ Line</b> (kế hoạch giao diện mục 5.1): thiết bị nhận địa chỉ
/// của Line chứa nó. Thuần, không đọc CSDL (để test). Adapter tạm cho bản mẫu; khi làm Migrator phần này chuyển sang
/// <c>src/Tools/CmsAlarmNext.Migrator</c> (ngoại lệ ADR 0003).
/// </summary>
internal static class LegacyDeviceMapper
{
    internal const int DefaultModbusPort = DeviceAddress.DefaultPort;

    /// <summary>
    /// "Loại thiết bị" của Line ở CMS cũ theo chỉ số <c>tblline.devicetype</c> (enum <c>DeviceType</c>, chữ như ô chọn của hộp Line cũ) —
    /// dùng làm chủng loại cho mã hiệu CMS Next chưa hỗ trợ (GD-02e).
    /// </summary>
    internal static readonly string[] LineDeviceTypes =
    [
        "ADAM60XX", "ADAM50XX", "ADAM40XX", "DVR", "OSM_SERVER", "REDSCAN", "CP", "DAHUA", "USB_RELAY", "LILIN_SMART_IO",
        "KORENIX", "SOYAL_AR727CM", "STEK_CONTROLLER_VH1.2", "YOTTA1860", "EBYTE4040", "RISCO",
    ];

    /// <summary>
    /// Chuyển thiết bị / kênh; trả kèm danh sách mã hiệu = <paramref name="profiles"/> (mã hiệu CMS Next hỗ trợ) + mã hiệu CMS Next chưa hỗ trợ
    /// gặp trong dữ liệu (0 DI / 0 DO, chủng loại theo loại thiết bị của Line chứa nó) — để trang hiện được chủng loại của mọi thiết bị.
    /// Trạm (<c>tblstation</c>) ⇒ site cùng tên (GD-02f); các trạm trùng tên (không phân biệt hoa / thường) gộp một site; tên trống ⇒ không có site.
    /// </summary>
    public static (IReadOnlyList<DeviceRecord> Devices, IReadOnlyList<ChannelRecord> Channels, IReadOnlyList<DeviceProfile> Profiles,
        IReadOnlyList<DeviceSite> Sites) Map(
        IReadOnlyList<LegacyStation> stations,
        IReadOnlyList<LegacyLine> lines,
        IReadOnlyList<LegacyDevice> devices,
        IReadOnlyList<LegacyInputOutput> ios,
        IReadOnlyList<DeviceProfile> profiles)
    {
        var sites = new List<DeviceSite>();
        var siteByStation = new Dictionary<int, Guid>();
        foreach (var station in stations.OrderBy(s => s.Id))
        {
            var name = station.Name.Trim();
            if (name.Length == 0)
            {
                continue;
            }

            var site = sites.FirstOrDefault(s => DeviceSite.SameName(s.Name, name));
            if (site is null)
            {
                site = new DeviceSite(SiteId(name), name, string.Empty, 1);
                sites.Add(site);
            }

            siteByStation[station.Id] = site.Id;
        }

        var lineById = lines.ToDictionary(l => l.Id);
        var deviceRecords = new List<DeviceRecord>();
        var channelRecords = new List<ChannelRecord>();
        var allProfiles = new List<DeviceProfile>(profiles);

        foreach (var device in devices.OrderBy(d => d.Id))
        {
            lineById.TryGetValue(device.LineId, out var line);
            var isTcp = line is not null && DeviceBatchGenerator.TryParseIPv4(line.ComPort, out _);
            var host = line?.ComPort.Trim() ?? string.Empty;
            var port = isTcp ? (line!.BaudRate is >= 1 and <= 65535 ? line.BaudRate : DefaultModbusPort) : line?.BaudRate ?? 0;
            var enabled = !device.Deactive && line is { Deactive: false };
            Guid? siteId = line is not null && siteByStation.TryGetValue(line.StationId, out var stationSite) ? stationSite : null;

            var profileId = ProfileId(device.Model, profiles);
            if (profileId.Length > 0 && !allProfiles.Any(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase)))
            {
                allProfiles.Add(new DeviceProfile(profileId, profileId, line is null ? string.Empty : LineCategory(line.DeviceType),
                    DefaultModbusPort, 0, 0));
            }

            var id = DeviceId(device.Id);
            var draft = new DeviceDraft(
                Name: device.Name.Trim(),
                ProfileId: profileId,
                Host: host,
                Port: port,
                UnitId: device.NodeId,
                SiteId: siteId,
                Enabled: enabled,
                PollIntervalMs: 500,
                Note: device.Description.Trim());
            // Không kết nối thiết bị (CMS cũ đang giữ kết nối) → trạng thái sống luôn "chưa rõ"
            deviceRecords.Add(new DeviceRecord(id, 1, draft, false, enabled ? DeviceConnectionState.Unknown : DeviceConnectionState.Disabled, null));

            foreach (var io in ios.Where(i => i.DeviceId == device.Id && i.IoType is 0 or 1).OrderBy(i => i.IoType).ThenBy(i => i.IoIndex))
            {
                channelRecords.Add(new ChannelRecord(
                    id,
                    io.IoType == 0 ? ChannelKind.DigitalInput : ChannelKind.DigitalOutput,
                    io.IoIndex,   // GD-02c: số kênh đếm từ 0 như ioindex của CMS cũ (trước đây + 1)
                    io.Name.Trim(),
                    io.NormalState == 1 ? ContactType.NormallyClosed : ContactType.NormallyOpen,
                    null,
                    null));
            }
        }

        return (deviceRecords, channelRecords, allProfiles, [.. sites.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)]);
    }

    /// <summary>Id site ổn định theo tên trạm (chữ thường) — giữ bộ lọc đang chọn khi đọc lại.</summary>
    public static Guid SiteId(string stationName)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("monitoringdb.tblstation:" + stationName.Trim().ToLowerInvariant()));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Chỉ số <c>devicetype</c> lạ (ngoài enum cũ) ⇒ hiện nguyên số, không đoán.</summary>
    public static string LineCategory(int deviceType) =>
        deviceType >= 0 && deviceType < LineDeviceTypes.Length ? LineDeviceTypes[deviceType] : deviceType.ToString(CultureInfo.InvariantCulture);

    /// <summary>Id ổn định theo id cũ — giữ dòng đang chọn khi đọc lại.</summary>
    public static Guid DeviceId(int legacyId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("monitoringdb.tbldevice:" + legacyId.ToString(CultureInfo.InvariantCulture)));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>"Adam6060" / "ADAM-6060" → hồ sơ ADAM-6060; model khác giữ nguyên chữ (trang hiện, chưa hỗ trợ).</summary>
    public static string ProfileId(string model, IReadOnlyList<DeviceProfile> profiles)
    {
        var key = Normalize(model);
        return profiles.FirstOrDefault(p => Normalize(p.Id) == key)?.Id ?? model.Trim();
    }

    private static string Normalize(string text) =>
        new string([.. text.Where(char.IsLetterOrDigit)]).ToUpperInvariant();
}
