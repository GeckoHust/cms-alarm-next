using System.Globalization;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Chữ hiển thị cho trang Luật cảnh báo. "Chưa đọc được" luôn khác "không còn".</summary>
internal static class RuleFormat
{
    public static string Problem(RuleProblem problem) =>
        problem.Field is { } field ? $"{UiText.Get("RuleField_" + field)}: {UiText.Get("RuleIssue_" + problem.Issue)}" : UiText.Get("RuleIssue_" + problem.Issue);

    /// <summary>Lỗi ghi theo dòng: "vị trí: lỗi; lỗi".</summary>
    public static IEnumerable<string> ProblemLines(CatalogWriteResult<RuleProblem> result, Func<int, string> describePosition) =>
        result.Problems.GroupBy(p => p.Position).Select(g =>
        {
            var position = describePosition(g.Key);
            var text = string.Join("; ", g.Select(p => Problem(p.Problem)));
            return position.Length == 0 ? text : $"{position}: {text}";
        });

    public static string Warning(RuleWarning warning) =>
        warning.Subject.Length == 0 ? UiText.Get("RuleWarning_" + warning.Kind) : $"{UiText.Get("RuleWarning_" + warning.Kind)}: {warning.Subject}";

    public static string Condition(ArmCondition condition) => UiText.Get("RuleCondition_" + condition);

    public static string Priority(int priority) => priority switch
    {
        0 => UiText.Get("Rule_PriorityLowest"),
        AlarmRuleDraft.MaxPriority => UiText.Get("Rule_PriorityHighest"),
        _ => priority.ToString(CultureInfo.InvariantCulture),
    };

    public static string Active(ActiveTime active) =>
        active is { From: { } from, To: { } to } ? $"{Time(from)} – {Time(to)}" : UiText.Get("Rule_AllDay");

    /// <summary>"22:00", có giây lẻ thì "22:00:15".</summary>
    public static string Time(TimeOnly time) => time.ToString(time.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture);

    public static string FullTime(TimeOnly time) => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>"Kho 1 / DI0 · Cửa chính"; kênh không còn và chưa đọc được thiết bị ghi khác nhau.</summary>
    public static string Input(InputRef input, Lookup<PointInfo> point) => Point($"DI{input.Index}", point);

    public static string Output(OutputRef output, Lookup<PointInfo> point) => Point($"DO{output.Index}", point);

    public static string Camera(Lookup<CameraInfo> camera) => camera.Value?.Name ?? UiText.Get(camera.State == LookupState.Missing ? "Rule_Gone" : "Rule_NotRead");

    public static string Contact(Lookup<ContactInfo> contact) => contact.Value?.Name ?? UiText.Get(contact.State == LookupState.Missing ? "Rule_Gone" : "Rule_NotRead");

    /// <summary>Tóm tắt hành động cho lưới; không có gì ⇒ "Chỉ ghi báo động".</summary>
    public static string Actions(RuleActions actions)
    {
        var parts = new List<string>();
        void Add(bool condition, Func<string> text)
        {
            if (condition)
            {
                parts.Add(text());
            }
        }

        Add(actions.FlashMap, () => UiText.Get("Rule_ActMap"));
        Add(actions.PlaySound, () => UiText.Get("Rule_ActSound"));
        Add(actions.Cameras.Count > 0, () => UiText.Format("Rule_ActCameras", actions.Cameras.Count));
        Add(actions.Preset is not null, () => UiText.Format("Rule_ActPreset", actions.Preset));
        Add(actions.Tour is not null, () => UiText.Format("Rule_ActTour", actions.Tour));
        Add(actions.Outputs.Count > 0, () => UiText.Format("Rule_ActOutputs", actions.Outputs.Count));
        Add(actions.Recipients.Count > 0, () => UiText.Format("Rule_ActRecipients", actions.Recipients.Count));
        return parts.Count == 0 ? UiText.Get("Rule_ActNone") : string.Join(", ", parts);
    }

    /// <summary>Trạng thái một dòng cho lưới: bật / tắt, rồi cảnh báo đầu tiên (+ số còn lại), rồi "chưa kiểm hết".</summary>
    public static string State(AlarmRuleDraft rule, RuleReview review)
    {
        var text = UiText.Get(rule.Enabled ? "RuleState_On" : "RuleState_Off");
        if (review.NeedsReview)
        {
            text += "  ▲ " + UiText.Get("RuleWarning_" + review.Warnings[0].Kind) + (review.Warnings.Count > 1 ? $" (+{review.Warnings.Count - 1})" : string.Empty);
        }

        return review.Complete ? text : text + "  ? " + UiText.Get("Rule_NotFullyChecked");
    }

    /// <summary>Đủ mọi cảnh báo, mỗi dòng một cái.</summary>
    public static IEnumerable<string> ReviewLines(RuleReview review)
    {
        foreach (var warning in review.Warnings)
        {
            yield return "▲ " + Warning(warning);
        }

        if (!review.Complete)
        {
            yield return "? " + UiText.Get("Rule_NotFullyCheckedHint");
        }
    }

    private static string Point(string channel, Lookup<PointInfo> point) => point switch
    {
        { Value: { } p } => p.ChannelName.Length == 0 || p.ChannelName == channel ? $"{p.DeviceName} / {channel}" : $"{p.DeviceName} / {channel} · {p.ChannelName}",
        { State: LookupState.Missing } => $"{channel} ({UiText.Get("Rule_Gone")})",
        _ => $"{channel} ({UiText.Get("Rule_DeviceNotRead")})",
    };
}
