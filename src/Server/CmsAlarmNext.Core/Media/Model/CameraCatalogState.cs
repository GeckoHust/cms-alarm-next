using System.Collections.Immutable;

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Toàn bộ danh mục camera và máy chủ VMS Pro (kể cả đã xoá mềm). Bất biến: mọi thay đổi tạo trạng thái mới.</summary>
public sealed record CameraCatalogState(ImmutableDictionary<Guid, CameraRow> Cameras, ImmutableDictionary<Guid, VmsServerRow> Servers)
{
    public static CameraCatalogState Empty { get; } =
        new(ImmutableDictionary<Guid, CameraRow>.Empty, ImmutableDictionary<Guid, VmsServerRow>.Empty);

    public static CameraCatalogState Create(IEnumerable<CameraRow> cameras, IEnumerable<VmsServerRow> servers) =>
        new(cameras.ToImmutableDictionary(c => c.Id), servers.ToImmutableDictionary(s => s.Id));

    /// <summary>Site còn camera, kể cả camera đã xoá mềm (khôi phục được) — như khoá ngoại RESTRICT ở CSDL.</summary>
    public bool IsSiteInUse(Guid siteId) => Cameras.Values.Any(c => c.Settings.SiteId == siteId);

    /// <summary>Số camera chưa xoá đang dùng máy chủ VMS.</summary>
    public int CountCamerasOf(Guid vmsServerId) =>
        Cameras.Values.Count(c => !c.Deleted && c.Settings.Connection is VmsProConnection vms && vms.ServerId == vmsServerId);
}

/// <summary>
/// Thay đổi cần lưu, tính bằng so trạng thái trước / sau. <c>Old</c> mang số phiên bản lúc đọc — nơi lưu chỉ cập nhật khi bản ghi còn đúng phiên bản đó.
/// Camera và máy chủ chỉ xoá mềm nên không có "bị bỏ".
/// </summary>
public sealed record CameraChangeSet(
    IReadOnlyList<VmsServerRow> ServersAdded,
    IReadOnlyList<(VmsServerRow Old, VmsServerRow New)> ServersChanged,
    IReadOnlyList<CameraRow> CamerasAdded,
    IReadOnlyList<(CameraRow Old, CameraRow New)> CamerasChanged)
{
    public bool IsEmpty => ServersAdded.Count + ServersChanged.Count + CamerasAdded.Count + CamerasChanged.Count == 0;

    public static CameraChangeSet Diff(CameraCatalogState before, CameraCatalogState after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (before.Cameras.Keys.Any(id => !after.Cameras.ContainsKey(id)) || before.Servers.Keys.Any(id => !after.Servers.ContainsKey(id)))
        {
            throw new InvalidOperationException("Danh mục camera chỉ xoá mềm — không được bỏ hẳn bản ghi");
        }

        return new CameraChangeSet(
            [.. after.Servers.Values.Where(s => !before.Servers.ContainsKey(s.Id))],
            [.. after.Servers.Values.Where(s => before.Servers.TryGetValue(s.Id, out var old) && old != s).Select(s => (before.Servers[s.Id], s))],
            [.. after.Cameras.Values.Where(c => !before.Cameras.ContainsKey(c.Id))],
            [.. after.Cameras.Values.Where(c => before.Cameras.TryGetValue(c.Id, out var old) && old != c).Select(c => (before.Cameras[c.Id], c))]);
    }
}
