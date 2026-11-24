using System.Globalization;
using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Luật kiểm luật cảnh báo (thuần, không đọc nơi lưu). Kiểm sau khi <see cref="Normalize"/>.</summary>
public static class RuleRules
{
    private const string NamePrefix = "AL_";

    /// <summary>
    /// Cắt khoảng trắng; bỏ trùng và xếp thứ tự cố định camera, output, người nhận (CSDL không giữ thứ tự — nếu không thì đọc lại đã thấy "khác"); cùng một người nhận
    /// khai hai lần thì gộp kênh gửi.
    /// </summary>
    public static AlarmRuleDraft Normalize(AlarmRuleDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var actions = draft.Actions;
        return draft with
        {
            Name = draft.Name.Trim(),
            Note = draft.Note.Trim(),
            Active = draft.Active.ToSeconds(),
            Actions = actions with
            {
                Cameras = actions.Cameras.Distinct().Order().ToValueList(),
                Outputs = actions.Outputs.Distinct().OrderBy(o => o.DeviceId).ThenBy(o => o.Index).ToValueList(),
                Recipients = Merge(actions.Recipients),
            },
        };
    }

    public static IReadOnlyList<RuleProblem> Validate(AlarmRuleDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var problems = new List<RuleProblem>();
        void Require(bool ok, RuleIssue issue, RuleField field)
        {
            if (!ok)
            {
                problems.Add(new RuleProblem(issue, field));
            }
        }

        var actions = draft.Actions;
        Require(draft.Name.Length > 0, RuleIssue.NameRequired, RuleField.Name);
        Require(draft.Name.Length <= AlarmRuleDraft.MaxNameLength, RuleIssue.TextTooLong, RuleField.Name);
        Require(draft.Note.Length <= AlarmRuleDraft.MaxNoteLength, RuleIssue.TextTooLong, RuleField.Note);
        Require(draft.Input.DeviceId != Guid.Empty && draft.Input.Index >= 0, RuleIssue.InputRequired, RuleField.Input);
        Require(draft.Priority is >= 0 and <= AlarmRuleDraft.MaxPriority, RuleIssue.PriorityInvalid, RuleField.Priority);
        Require(draft.Condition is ArmCondition.WhenArmed or ArmCondition.Always, RuleIssue.ConditionInvalid, RuleField.Condition);
        Require(draft.RearmSeconds is >= AlarmRuleDraft.MinRearmSeconds and <= AlarmRuleDraft.MaxRearmSeconds, RuleIssue.RearmInvalid, RuleField.Rearm);
        Require(draft.Active.IsValid, RuleIssue.ActiveTimeInvalid, RuleField.ActiveTime);
        Require(actions.Cameras.Count <= AlarmRuleDraft.MaxCameras, RuleIssue.TooManyCameras, RuleField.Cameras);
        Require(actions.Preset is null or (>= 1 and <= AlarmRuleDraft.MaxPreset), RuleIssue.PresetInvalid, RuleField.Preset);
        Require(actions.Tour is null or (>= 1 and <= AlarmRuleDraft.MaxTour), RuleIssue.TourInvalid, RuleField.Tour);
        Require(actions.Cameras.Count > 0 || (actions.Preset is null && actions.Tour is null), RuleIssue.CameraRequired, RuleField.Cameras);
        Require(actions.OutputMinSeconds is >= AlarmRuleDraft.MinOutputSeconds and <= AlarmRuleDraft.MaxOutputSeconds,
            RuleIssue.OutputTimeInvalid, RuleField.OutputTime);
        Require(actions.Recipients.All(r => r.HasChannel), RuleIssue.RecipientNoChannel, RuleField.Recipients);
        return problems;
    }

    /// <summary>Khoá so tên luật (cùng quy tắc với cột <c>name_normalized</c> chữ thường ở CSDL).</summary>
    public static string NameKey(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Tên gợi ý như CMS cũ: <c>AL_&lt;tên kênh&gt;</c>; đã có thì thêm tên thiết bị, vẫn trùng thì thêm số (CMS cũ không kiểm trùng nên sửa / xoá nhầm luật cùng tên — L-14).
    /// </summary>
    public static string SuggestName(string deviceName, string channelName, Func<string, bool> isTaken)
    {
        ArgumentNullException.ThrowIfNull(deviceName);
        ArgumentNullException.ThrowIfNull(channelName);
        ArgumentNullException.ThrowIfNull(isTaken);
        var name = Fit(NamePrefix + channelName.Trim(), string.Empty);
        if (!isTaken(name))
        {
            return name;
        }

        var withDevice = $"{NamePrefix}{deviceName.Trim()}_{channelName.Trim()}";
        name = Fit(withDevice, string.Empty);
        for (var n = 2; isTaken(name); n++)
        {
            name = Fit(withDevice, string.Create(CultureInfo.InvariantCulture, $" ({n})"));
        }

        return name;
    }

    public static AlarmRuleDraft Apply(AlarmRuleDraft draft, AlarmRulePatch patch)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(patch);
        var recipients = draft.Actions.Recipients.Where(r => patch.RemoveRecipients?.Contains(r.ContactId) != true).Concat(patch.AddRecipients ?? []);
        return Normalize(draft with
        {
            Enabled = patch.Enabled ?? draft.Enabled,
            Priority = patch.Priority ?? draft.Priority,
            Condition = patch.Condition ?? draft.Condition,
            RearmSeconds = patch.RearmSeconds ?? draft.RearmSeconds,
            Active = patch.Active ?? draft.Active,
            Actions = draft.Actions with { Recipients = recipients.ToValueList() },
        });
    }

    /// <summary>Các trường khác nhau (để ghi nhật ký thao tác).</summary>
    public static IReadOnlyList<RuleField> ChangedFields(AlarmRuleDraft before, AlarmRuleDraft after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var (a, b) = (before.Actions, after.Actions);
        var changes = new (RuleField Field, bool Changed)[]
        {
            (RuleField.Name, before.Name != after.Name),
            (RuleField.Input, before.Input != after.Input),
            (RuleField.Priority, before.Priority != after.Priority),
            (RuleField.Enabled, before.Enabled != after.Enabled),
            (RuleField.Condition, before.Condition != after.Condition),
            (RuleField.Rearm, before.RearmSeconds != after.RearmSeconds),
            (RuleField.ActiveTime, before.Active != after.Active),
            (RuleField.Map, a.FlashMap != b.FlashMap),
            (RuleField.Sound, a.PlaySound != b.PlaySound),
            (RuleField.Cameras, !a.Cameras.Equals(b.Cameras)),
            (RuleField.Preset, a.Preset != b.Preset),
            (RuleField.Tour, a.Tour != b.Tour),
            (RuleField.Outputs, !a.Outputs.Equals(b.Outputs)),
            (RuleField.OutputTime, a.OutputMinSeconds != b.OutputMinSeconds || a.KeepOutputUntilNormal != b.KeepOutputUntilNormal),
            (RuleField.Recipients, !a.Recipients.Equals(b.Recipients)),
            (RuleField.Note, before.Note != after.Note),
        };
        return [.. changes.Where(c => c.Changed).Select(c => c.Field)];
    }

    private static ValueList<RuleRecipient> Merge(IEnumerable<RuleRecipient> recipients) => recipients
        .GroupBy(r => r.ContactId)
        .OrderBy(g => g.Key)
        .Select(g => new RuleRecipient(g.Key, g.Any(r => r.Email), g.Any(r => r.Sms), g.Any(r => r.Zalo)))
        .ToValueList();

    private static string Fit(string name, string suffix)
    {
        var room = AlarmRuleDraft.MaxNameLength - suffix.Length;
        if (name.Length > room)
        {
            // Không cắt đôi cặp surrogate
            name = name[..(char.IsHighSurrogate(name[room - 1]) ? room - 1 : room)];
        }

        return name.TrimEnd() + suffix;
    }
}
