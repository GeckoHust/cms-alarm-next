using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;

namespace CmsAlarmNext.Server.Legacy;

internal sealed record LegacyStation(int Id, string Name);

/// <summary>Dòng <c>tblline</c>. Bản cũ dùng Line TCP: IP nằm ở <c>comport</c>, cổng ở <c>baudrate</c>.</summary>
internal sealed record LegacyLine(int Id, string Name, int StationId, string ComPort, int BaudRate, bool Deactive);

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
    internal const int DefaultModbusPort = 502;

    public static (IReadOnlyList<DeviceRecord> Devices, IReadOnlyList<ChannelRecord> Channels) Map(
        IReadOnlyList<LegacyStation> stations,
        IReadOnlyList<LegacyLine> lines,
        IReadOnlyList<LegacyDevice> devices,
        IReadOnlyList<LegacyInputOutput> ios,
        IReadOnlyList<DeviceProfile> profiles)
    {
        var stationNames = stations.ToDictionary(s => s.Id, s => s.Name.Trim());
        var lineById = lines.ToDictionary(l => l.Id);
        var deviceRecords = new List<DeviceRecord>();
        var channelRecords = new List<ChannelRecord>();

        foreach (var device in devices.OrderBy(d => d.Id))
        {
            lineById.TryGetValue(device.LineId, out var line);
            var isTcp = line is not null && DeviceBatchGenerator.TryParseIPv4(line.ComPort, out _);
            var host = line?.ComPort.Trim() ?? string.Empty;
            var port = isTcp ? (line!.BaudRate is >= 1 and <= 65535 ? line.BaudRate : DefaultModbusPort) : line?.BaudRate ?? 0;
            var enabled = !device.Deactive && line is { Deactive: false };
            var site = line is not null && stationNames.TryGetValue(line.StationId, out var name) ? name : string.Empty;

            var id = DeviceId(device.Id);
            var draft = new DeviceDraft(
                Code: DeviceCode(device.Id),
                Name: device.Name.Trim(),
                ProfileId: ProfileId(device.Model, profiles),
                Host: host,
                Port: port,
                UnitId: device.NodeId,
                Site: site,
                Area: string.Empty,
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
                    string.Empty,
                    null,
                    null));
            }
        }

        return (deviceRecords, channelRecords);
    }

    /// <summary>Bản cũ không có mã thiết bị → dùng id (mỗi Line hiện chỉ có một thiết bị).</summary>
    public static string DeviceCode(int legacyId) => "D" + legacyId.ToString("000", CultureInfo.InvariantCulture);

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
