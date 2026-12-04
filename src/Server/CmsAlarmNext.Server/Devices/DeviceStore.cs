using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Devices;

/// <summary>Toàn bộ danh mục thiết bị đọc từ nơi lưu (không có trạng thái sống).</summary>
/// <param name="Local">Site Local (GD-05g); null = chưa từng đặt tên (<see cref="DeviceSite.DefaultLocal"/>).</param>
internal sealed record DeviceCatalogState(
    IReadOnlyList<DeviceSite> Sites, IReadOnlyList<DeviceRecord> Devices, IReadOnlyList<ChannelRecord> Channels, DeviceSite? Local = null)
{
    public static DeviceCatalogState Empty { get; } = new([], [], []);

    public DeviceSite LocalSite => Local ?? DeviceSite.DefaultLocal;
}

/// <summary>Một dòng nhật ký thao tác của lần ghi (mã ổn định lưu CSDL + chữ hiện trên trang Nhật ký thao tác).</summary>
internal sealed record DeviceAuditEntry(string Code, string Text, string Detail);

/// <summary>
/// Thay đổi cần lưu của một thao tác ghi, tính bằng so trạng thái trước / sau (<see cref="Diff"/>). <c>Old</c> mang số phiên bản lúc đọc —
/// nơi lưu chỉ cập nhật / xoá khi bản ghi trong CSDL còn đúng phiên bản đó (phát hiện nơi khác đã sửa).
/// </summary>
internal sealed record DeviceChangeSet(
    IReadOnlyList<DeviceSite> SitesAdded,
    IReadOnlyList<(DeviceSite Old, DeviceSite New)> SitesChanged,
    IReadOnlyList<DeviceSite> SitesRemoved,
    IReadOnlyList<DeviceRecord> DevicesAdded,
    IReadOnlyList<(DeviceRecord Old, DeviceRecord New)> DevicesChanged,
    IReadOnlyList<ChannelRecord> ChannelsAdded,
    IReadOnlyList<ChannelRecord> ChannelsChanged,
    IReadOnlyList<ChannelKey> ChannelsRemoved,
    (DeviceSite Old, DeviceSite New)? LocalChanged = null)
{
    public bool IsEmpty =>
        SitesAdded.Count + SitesChanged.Count + SitesRemoved.Count + DevicesAdded.Count + DevicesChanged.Count
        + ChannelsAdded.Count + ChannelsChanged.Count + ChannelsRemoved.Count == 0 && LocalChanged is null;

    /// <summary>
    /// So trạng thái trước / sau. Thiết bị chỉ tính phần được lưu (cấu hình, phiên bản, xoá mềm) — trạng thái sống không lưu.
    /// Thiết bị không bị xoá hẳn khỏi danh mục (xoá = xoá mềm) nên không có "thiết bị bị bỏ".
    /// </summary>
    public static DeviceChangeSet Diff(DeviceCatalogState before, DeviceCatalogState after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var oldSites = before.Sites.ToDictionary(s => s.Id);
        var newSites = after.Sites.ToDictionary(s => s.Id);
        var oldDevices = before.Devices.ToDictionary(d => d.Id);
        var oldChannels = before.Channels.ToDictionary(ChannelKey.Of);
        var newChannels = after.Channels.ToDictionary(ChannelKey.Of);

        var devicesChanged = new List<(DeviceRecord, DeviceRecord)>();
        var devicesAdded = new List<DeviceRecord>();
        foreach (var device in after.Devices)
        {
            if (!oldDevices.TryGetValue(device.Id, out var old))
            {
                devicesAdded.Add(device);
            }
            else if (old.Settings != device.Settings || old.Revision != device.Revision || old.Deleted != device.Deleted)
            {
                devicesChanged.Add((old, device));
            }
        }

        var newDeviceIds = after.Devices.Select(d => d.Id).ToHashSet();
        if (before.Devices.FirstOrDefault(d => !newDeviceIds.Contains(d.Id)) is { } missing)
        {
            throw new InvalidOperationException($"Thiết bị {missing.Id} bị bỏ khỏi danh mục — danh mục chỉ xoá mềm thiết bị");
        }

        return new DeviceChangeSet(
            [.. after.Sites.Where(s => !oldSites.ContainsKey(s.Id))],
            [.. after.Sites.Where(s => oldSites.TryGetValue(s.Id, out var o) && o != s).Select(s => (oldSites[s.Id], s))],
            [.. before.Sites.Where(s => !newSites.ContainsKey(s.Id))],
            devicesAdded,
            devicesChanged,
            [.. after.Channels.Where(c => !oldChannels.ContainsKey(ChannelKey.Of(c)))],
            [.. after.Channels.Where(c => oldChannels.TryGetValue(ChannelKey.Of(c), out var o) && (o.Name != c.Name || o.Contact != c.Contact))],
            [.. before.Channels.Select(ChannelKey.Of).Where(k => !newChannels.ContainsKey(k))],
            before.LocalSite != after.LocalSite ? (before.LocalSite, after.LocalSite) : null);
    }
}

/// <summary>
/// Nơi lưu danh mục thiết bị (DB-02: PostgreSQL — <see cref="EfDeviceStore"/>). Ghi nguyên khối: mọi thay đổi + nhật ký trong một giao dịch.
/// </summary>
internal interface IDeviceStore
{
    /// <summary>Tên hiện trên giao diện (tên CSDL).</summary>
    string Name { get; }

    Task<DeviceCatalogState> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Lưu nguyên khối. Trả null = đã lưu; trả lỗi nghiệp vụ = không lưu gì (bản ghi đã đổi ở nơi khác, trùng địa chỉ / tên, site còn thiết bị…).
    /// Lỗi hạ tầng (mất kết nối, hết giờ) ném ngoại lệ — cũng không lưu gì (giao dịch bị huỷ).
    /// </summary>
    Task<DeviceProblem?> SaveAsync(DeviceChangeSet changes, string actorLogin, IReadOnlyList<DeviceAuditEntry> audit, CancellationToken cancellationToken);
}
