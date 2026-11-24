namespace CmsAlarmNext.Core.Media.Model;

public enum VmsChannelAvailability
{
    /// <summary>Chưa có trong CMS — thêm được (camera đã xoá mềm sẽ được khôi phục).</summary>
    New,

    /// <summary>Đã là camera của CMS — không thêm lại.</summary>
    Added,

    /// <summary>Trùng IP một camera trực tiếp — thêm được nhưng camera sẽ bị hai kết nối (VMS Pro và VMS Core của CMS).</summary>
    SameIpAsDirect,

    /// <summary>CMS có camera này nhưng VMS không liệt kê (đã xoá bên VMS hoặc tài khoản mất quyền).</summary>
    MissingOnVms,
}

/// <summary>Một dòng trong ô Kênh / hộp Thêm nhiều kênh.</summary>
/// <param name="CameraId">Camera của CMS đang dùng kênh này (Added, MissingOnVms).</param>
/// <param name="OtherCameraName">Camera trực tiếp trùng IP (SameIpAsDirect).</param>
public sealed record VmsChannelChoice(
    Guid ChannelId,
    string Name,
    string IpAddress,
    string Codec,
    VmsChannelState State,
    VmsChannelAvailability Availability,
    Guid? CameraId = null,
    string? OtherCameraName = null)
{
    public bool CanAdd => Availability is VmsChannelAvailability.New or VmsChannelAvailability.SameIpAsDirect;
}

/// <summary>Đối chiếu danh sách kênh VMS Pro với danh mục camera (thuần).</summary>
public static class VmsChannelPlanner
{
    public static IReadOnlyList<VmsChannelChoice> Plan(CameraCatalogState catalog, Guid serverId, IReadOnlyList<VmsProChannel> channels)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(channels);
        var added = new Dictionary<Guid, CameraRow>();
        var directByHost = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var camera in catalog.Cameras.Values.Where(c => !c.Deleted))
        {
            if (camera.Settings.Connection is VmsProConnection vms)
            {
                if (vms.ServerId == serverId)
                {
                    added.TryAdd(vms.ChannelId, camera);
                }

                continue;
            }

            foreach (var (host, _) in RtspUrls.Endpoints(camera.Settings))
            {
                directByHost.TryAdd(host, camera.Settings.Name);
            }
        }

        var choices = new List<VmsChannelChoice>();
        var seen = new HashSet<Guid>();
        foreach (var channel in channels)
        {
            if (!seen.Add(channel.Id))
            {
                continue;   // VMS trả lặp id (hai controller cùng camera lúc kết nối lại)
            }

            var choice = new VmsChannelChoice(channel.Id, channel.Name, channel.IpAddress, channel.Codec, channel.State, VmsChannelAvailability.New);
            if (added.TryGetValue(channel.Id, out var camera))
            {
                choice = choice with { Availability = VmsChannelAvailability.Added, CameraId = camera.Id };
            }
            else if (channel.IpAddress.Length > 0 && directByHost.TryGetValue(channel.IpAddress, out var other))
            {
                choice = choice with { Availability = VmsChannelAvailability.SameIpAsDirect, OtherCameraName = other };
            }

            choices.Add(choice);
        }

        choices.AddRange(added.Where(a => !seen.Contains(a.Key)).Select(a => new VmsChannelChoice(
            a.Key, a.Value.Settings.Name, string.Empty, string.Empty, VmsChannelState.Unknown, VmsChannelAvailability.MissingOnVms, a.Value.Id)));
        return [.. choices.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.ChannelId)];
    }

    /// <summary>Camera mới từ một kênh: lấy tên kênh (cắt cho vừa), không có tài khoản riêng.</summary>
    public static CameraDraft ToDraft(Guid serverId, VmsChannelChoice choice, Guid? siteId)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var name = choice.Name.Trim();
        if (name.Length == 0)
        {
            name = choice.IpAddress.Length > 0 ? choice.IpAddress : choice.ChannelId.ToString();
        }

        return new CameraDraft(
            name.Length > CameraDraft.MaxNameLength ? name[..CameraDraft.MaxNameLength] : name,
            CameraType.VmsPro,
            new VmsProConnection(serverId, choice.ChannelId),
            string.Empty,
            siteId,
            Enabled: true,
            string.Empty);
    }
}
