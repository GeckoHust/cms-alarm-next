using System.Collections.Immutable;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Trạng thái ARM mẫu cho <c>--no-db</c> (GD-05b), dựng trên site mẫu: site xen kẽ ARM / DISARM, site cuối để chưa rõ (không có dòng), nhóm "Chưa có site" ARM.
/// Chỉ là dữ liệu trong bộ nhớ — chưa tác động luật (G1-A4).
/// </summary>
internal static class DemoArms
{
    public static MemoryArmStateStore CreateStore(IDeviceCatalog devices, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetUtcNow();
        var sites = devices.GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Id).ToList();
        var groups = ImmutableDictionary.CreateBuilder<ArmGroup, ArmGroupState>();
        for (var i = 0; i < sites.Count - 1; i++)
        {
            var state = i % 2 == 0 ? ArmState.Armed : ArmState.Disarmed;
            groups[new ArmGroup(sites[i].Id)] = new ArmGroupState(state, 1, now.AddHours(-(i + 1)), "admin");
        }

        groups[new ArmGroup(null)] = new ArmGroupState(ArmState.Armed, 1, now.AddHours(-12), "admin");
        return new MemoryArmStateStore(new ArmCatalogState(groups.ToImmutable()));
    }
}
