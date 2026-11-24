using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>
/// Bộ quyết định luật cảnh báo (kế hoạch mục 3.3). Hàm thuần: không đọc đồng hồ, không giữ trạng thái — hỏi bao nhiêu lần cũng ra một kết quả
/// (CMS cũ hỏi luật là mất lượt rearm: L-02, L-08). Chỉ xét <b>lúc chuyển trạng thái</b>: đầu vào đã bất thường từ trước khung giờ, trước khi ARM hoặc trước khi bật
/// luật thì không báo tới lần chuyển kế tiếp.
/// </summary>
public static class RuleEngine
{
    /// <param name="rules">Danh mục luật <b>đã nạp</b>. Chưa nạp thì nơi gọi phải chờ: danh mục trống ở đây nghĩa là chưa có luật.</param>
    public static RuleDecision Decide(RuleCatalogState rules, InputSignal signal, RuleContext context)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(context);
        var localTime = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(signal.At, context.Zone).DateTime);
        var ordered = rules.RulesOf(signal.Input)
            .OrderByDescending(r => r.Settings.Priority)
            .ThenBy(r => RuleRules.NameKey(r.Settings.Name), StringComparer.Ordinal)
            .ThenBy(r => r.Id)
            .ToList();
        return new RuleDecision(
            signal,
            KindOf(signal),
            ordered.Select(r => Judge(r, signal, context, localTime)).ToValueList(),
            signal.Abnormal ? [] : HeldBy(ordered));
    }

    private static SignalKind KindOf(InputSignal signal) => (signal.IsBaseline, signal.Abnormal) switch
    {
        (true, true) => SignalKind.AbnormalAtStartup,
        (true, false) => SignalKind.NormalAtStartup,
        (false, true) => SignalKind.Abnormal,
        (false, false) => SignalKind.BackToNormal,
    };

    private static RuleVerdict Judge(AlarmRuleRow rule, InputSignal signal, RuleContext context, TimeOnly localTime)
    {
        var blocks = Blocks(rule, signal, context, localTime).ToValueList();
        var armUnknown = blocks.Count == 0 && rule.Settings.Condition == ArmCondition.WhenArmed && context.Arm != ArmState.Armed;
        return new RuleVerdict(rule, blocks, armUnknown);
    }

    private static IEnumerable<RuleBlock> Blocks(AlarmRuleRow rule, InputSignal signal, RuleContext context, TimeOnly localTime)
    {
        if (!signal.Abnormal)
        {
            yield return RuleBlock.InputNormal;
            yield break;
        }

        var settings = rule.Settings;
        if (signal.IsBaseline)
        {
            yield return RuleBlock.Baseline;
        }

        if (context.Bypassed)
        {
            yield return RuleBlock.Bypassed;
        }

        if (!settings.Enabled)
        {
            yield return RuleBlock.RuleDisabled;
        }

        // Chỉ DISARM chắc chắn mới chặn; chưa rõ ⇒ vẫn chạy, kèm nhãn
        if (settings.Condition == ArmCondition.WhenArmed && context.Arm == ArmState.Disarmed)
        {
            yield return RuleBlock.Disarmed;
        }

        if (!settings.Active.Contains(localTime))
        {
            yield return RuleBlock.OutsideActiveTime;
        }

        if (context.LastRuns.TryGetValue(rule.Id, out var last) && IsTooSoon(signal.At - last, settings.RearmSeconds))
        {
            yield return RuleBlock.Rearm;
        }
    }

    // Đúng N giây vẫn bỏ qua (CMS cũ so "lớn hơn"). Âm = đồng hồ lùi: bỏ qua thì luật im tới khi đồng hồ đuổi kịp mốc cũ.
    private static bool IsTooSoon(TimeSpan sinceLastRun, int rearmSeconds) =>
        sinceLastRun >= TimeSpan.Zero && sinceLastRun <= TimeSpan.FromSeconds(rearmSeconds);

    // Không lọc theo bật / tắt, khung giờ, ARM, bỏ qua: luật vừa bị tắt vẫn có thể đang giữ output (CMS cũ nhả qua bộ chọn luật nên sót — L-02)
    private static ValueList<HeldOutput> HeldBy(IEnumerable<AlarmRuleRow> rules) => rules
        .Where(r => r.Settings.Actions.KeepOutputUntilNormal)
        .SelectMany(r => r.Settings.Actions.Outputs.Select(o => new HeldOutput(r.Id, o)))
        .ToValueList();
}
