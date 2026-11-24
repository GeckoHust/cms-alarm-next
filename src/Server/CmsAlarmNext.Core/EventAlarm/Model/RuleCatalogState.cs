using System.Collections.Immutable;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Toàn bộ luật cảnh báo. Bất biến: mọi thay đổi tạo trạng thái mới.</summary>
public sealed record RuleCatalogState(ImmutableDictionary<Guid, AlarmRuleRow> Rules)
{
    public static RuleCatalogState Empty { get; } = new(ImmutableDictionary<Guid, AlarmRuleRow>.Empty);

    public static RuleCatalogState Create(IEnumerable<AlarmRuleRow> rules) => new(rules.ToImmutableDictionary(r => r.Id));

    /// <summary>Luật của một đầu vào (một đầu vào có thể có nhiều luật).</summary>
    public IEnumerable<AlarmRuleRow> RulesOf(InputRef input) => Rules.Values.Where(r => r.Settings.Input == input);

    /// <summary>Luật bật output này.</summary>
    public IEnumerable<AlarmRuleRow> RulesUsing(OutputRef output) => Rules.Values.Where(r => r.Settings.Actions.Outputs.Contains(output));

    /// <summary>Luật có đầu vào hoặc output thuộc thiết bị (hộp xoá thiết bị).</summary>
    public IEnumerable<AlarmRuleRow> RulesUsingDevice(Guid deviceId) => Rules.Values.Where(r =>
        r.Settings.Input.DeviceId == deviceId || r.Settings.Actions.Outputs.Any(o => o.DeviceId == deviceId));

    public IEnumerable<AlarmRuleRow> RulesUsingCamera(Guid cameraId) => Rules.Values.Where(r => r.Settings.Actions.Cameras.Contains(cameraId));

    public IEnumerable<AlarmRuleRow> RulesUsingContact(Guid contactId) =>
        Rules.Values.Where(r => r.Settings.Actions.Recipients.Any(x => x.ContactId == contactId));
}

/// <summary>
/// Thay đổi cần lưu, tính bằng so trạng thái trước / sau. <c>Old</c> và <see cref="Removed"/> mang số phiên bản lúc đọc — nơi lưu chỉ sửa / xoá khi bản ghi còn đúng phiên bản đó.
/// </summary>
public sealed record RuleChangeSet(
    IReadOnlyList<AlarmRuleRow> Added,
    IReadOnlyList<(AlarmRuleRow Old, AlarmRuleRow New)> Changed,
    IReadOnlyList<AlarmRuleRow> Removed)
{
    public bool IsEmpty => Added.Count + Changed.Count + Removed.Count == 0;

    public static RuleChangeSet Diff(RuleCatalogState before, RuleCatalogState after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return new RuleChangeSet(
            [.. after.Rules.Values.Where(r => !before.Rules.ContainsKey(r.Id))],
            [.. after.Rules.Values.Where(r => before.Rules.TryGetValue(r.Id, out var old) && old != r).Select(r => (before.Rules[r.Id], r))],
            [.. before.Rules.Values.Where(r => !after.Rules.ContainsKey(r.Id))]);
    }
}
