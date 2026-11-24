using System.Collections.Immutable;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>LCB-02: bộ quyết định luật cảnh báo — bảng kịch bản theo mã KB của CMS cũ (docs/Kich-ban-nghiep-vu-ban-cu.md).</summary>
public sealed class RuleEngineTests
{
    private static readonly InputRef Door = new(new Guid("00000000-0000-0000-0000-00000000000a"), 0);
    private static readonly OutputRef Siren = new(new Guid("00000000-0000-0000-0000-00000000000b"), 0);
    private static readonly OutputRef Lamp = new(new Guid("00000000-0000-0000-0000-00000000000b"), 1);

    /// <summary>Giờ Việt Nam, không phụ thuộc múi giờ máy chạy test.</summary>
    private static readonly TimeZoneInfo Vietnam = TimeZoneInfo.CreateCustomTimeZone("VN", TimeSpan.FromHours(7), "VN", "VN");

    /// <summary>12:00:00 giờ Việt Nam.</summary>
    private static readonly DateTimeOffset Noon = new(2026, 11, 24, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public void KB01_abnormal_and_back_to_normal_are_told_apart_even_without_rules()
    {
        var abnormal = Decide([], Abnormal());
        var normal = Decide([], Normal());

        Assert.Equal((SignalKind.Abnormal, 0, 0), (abnormal.Kind, abnormal.Verdicts.Count, abnormal.Cleared.Count));
        Assert.Equal((SignalKind.BackToNormal, 0, 0), (normal.Kind, normal.Verdicts.Count, normal.Cleared.Count));
    }

    [Fact]
    public void KB02_disarmed_records_the_event_but_runs_only_24_hour_rules()
    {
        var decision = Decide([Rule("Khi ARM"), Rule("Luôn báo", r => r with { Condition = ArmCondition.Always })], Abnormal(), ArmState.Disarmed);

        Assert.Equal(SignalKind.Abnormal, decision.Kind);
        Assert.Equal([RuleBlock.Disarmed], Verdict(decision, "Khi ARM").Blocks);
        Assert.Equal(["Luôn báo"], Names(decision.Runs));
        Assert.Equal([(false, false)], decision.Runs.Select(v => (v.ArmUnknown, v.Blocks.Count > 0)));
    }

    [Fact]
    public void KB03_armed_runs_the_rule()
    {
        var rule = Rule("AL");

        var decision = Decide([rule], Abnormal());

        Assert.Equal([new RuleVerdict(rule, [], false)], decision.Verdicts);
        Assert.Equal([KeyValuePair.Create(rule.Id, Noon)], decision.NewRuns);
    }

    [Fact]
    public void Unknown_arm_state_is_not_disarmed_and_the_run_is_labelled()
    {
        var decision = Decide(
            [
                Rule("Khi ARM"),
                Rule("Luôn báo", r => r with { Condition = ArmCondition.Always }),
                Rule("Tắt", r => r with { Enabled = false }),
            ],
            Abnormal(),
            ArmState.Unknown);

        Assert.Equal([("Khi ARM", true), ("Luôn báo", false)], decision.Runs.Select(v => (v.Rule.Settings.Name, v.ArmUnknown)));
        Assert.False(Verdict(decision, "Tắt").ArmUnknown);
    }

    [Fact]
    public void Input_without_site_has_its_own_arm_group_which_is_not_unknown()
    {
        var site = Guid.NewGuid();
        var states = new ArmStates(ImmutableDictionary<ArmGroup, ArmState>.Empty
            .Add(new ArmGroup(site), ArmState.Armed)
            .Add(new ArmGroup(null), ArmState.Disarmed));

        Assert.Equal(ArmState.Armed, states.Of(Point(site)));
        Assert.Equal(ArmState.Disarmed, states.Of(Point(null)));
        Assert.Equal(ArmState.Unknown, states.Of(Point(Guid.NewGuid())));       // site chưa nạp trạng thái ARM
        Assert.Equal(ArmState.Unknown, states.Of(Lookup<PointInfo>.Unknown));   // danh mục thiết bị chưa nạp
        Assert.Equal(ArmState.Unknown, states.Of(Lookup<PointInfo>.Missing));
        Assert.Equal(ArmState.Unknown, ArmStates.None.Of(new ArmGroup(null)));
        Assert.Equal(ArmState.Unknown, default(ArmState));

        static Lookup<PointInfo> Point(Guid? siteId) => Lookup<PointInfo>.Found(new PointInfo("TB", "Cửa", siteId, true, false));
    }

    [Theory]
    [InlineData(ArmState.Armed)]
    [InlineData(ArmState.Disarmed)]
    [InlineData(ArmState.Unknown)]
    public void KB06_back_to_normal_runs_nothing(ArmState arm)
    {
        var decision = Decide([Rule("A", WithSiren), Rule("B", r => r with { Condition = ArmCondition.Always })], Normal(), arm);

        Assert.Equal(SignalKind.BackToNormal, decision.Kind);
        Assert.All(decision.Verdicts, v => Assert.Equal([RuleBlock.InputNormal], v.Blocks));
        Assert.Equal(2, decision.Verdicts.Count);
        Assert.Empty(decision.NewRuns);
        Assert.Empty(decision.Cleared);   // không tích giữ ⇒ không báo hết tín hiệu, không tắt còi
    }

    [Fact]
    public void KB07_baseline_reading_runs_nothing_even_24_hour_rules()
    {
        AlarmRuleRow[] rules = [Rule("Khi ARM"), Rule("Luôn báo", r => r with { Condition = ArmCondition.Always })];

        var abnormal = Decide(rules, Abnormal() with { IsBaseline = true });
        var normal = Decide(rules, Normal() with { IsBaseline = true });

        Assert.Equal(SignalKind.AbnormalAtStartup, abnormal.Kind);
        Assert.All(abnormal.Verdicts, v => Assert.Equal([RuleBlock.Baseline], v.Blocks));
        Assert.Equal(SignalKind.NormalAtStartup, normal.Kind);
        Assert.All(normal.Verdicts, v => Assert.Equal([RuleBlock.InputNormal], v.Blocks));
        Assert.Empty(abnormal.NewRuns.Concat(normal.NewRuns));
    }

    [Fact]
    public void KB07_KB08_first_change_after_the_baseline_runs_including_changes_seen_on_reconnect()
    {
        var rules = State(Rule("AL"));
        var lastRuns = ImmutableDictionary<Guid, DateTimeOffset>.Empty;
        var kinds = new List<(SignalKind Kind, int Runs)>();
        foreach (var signal in new[]
        {
            Abnormal() with { IsBaseline = true },   // mở sẵn lúc khởi động
            Normal(1),
            Abnormal(2),                             // đóng rồi mở lại, hoặc đổi trong lúc mất kết nối: như thay đổi thường
        })
        {
            var decision = RuleEngine.Decide(rules, signal, Context(lastRuns: lastRuns));
            lastRuns = lastRuns.SetItems(decision.NewRuns);
            kinds.Add((decision.Kind, decision.Runs.Count()));
        }

        Assert.Equal([(SignalKind.AbnormalAtStartup, 0), (SignalKind.BackToNormal, 0), (SignalKind.Abnormal, 1)], kinds);
    }

    [Fact]
    public void KB27_rules_run_by_priority_then_name_each_with_its_own_actions()
    {
        AlarmRuleRow[] rules =
        [
            Rule("B", r => r with { Priority = 1 }),
            Rule("a", r => r with { Priority = 1 }),
            Rule("Thấp", r => WithSiren(r) with { Priority = 0 }),
            Rule("Cao", r => r with { Priority = 4, Actions = r.Actions with { PlaySound = true } }),
            Rule("Tắt", r => r with { Priority = 3, Enabled = false }),
            Rule("Kênh khác", r => r with { Input = r.Input with { Index = 1 } }),
            Rule("Thiết bị khác", r => r with { Input = r.Input with { DeviceId = Guid.NewGuid() } }),
        ];

        var decision = Decide(rules, Abnormal());

        Assert.Equal(["Cao", "Tắt", "a", "B", "Thấp"], Names(decision.Verdicts));
        Assert.Equal(["Cao", "a", "B", "Thấp"], Names(decision.Runs));
        Assert.Equal([(true, 0), (false, 0), (false, 0), (false, 1)],
            decision.Runs.Select(v => (v.Rule.Settings.Actions.PlaySound, v.Rule.Settings.Actions.Outputs.Count)));
    }

    [Fact]
    public void KB27_order_does_not_depend_on_storage_order()
    {
        // Cùng ưu tiên, cùng tên (danh mục không cho trùng, nhưng thứ tự vẫn phải cố định): theo id. Id ngẫu nhiên vì danh mục trả luật theo mã băm —
        // id liên tiếp có mã băm cũng liên tiếp nên không lộ ra việc thiếu bước xếp.
        var rules = Enumerable.Range(0, 20).Select(_ => Rule("AL")).ToArray();

        Assert.Equal(rules.Select(r => r.Id).Order(), Decide(rules, Abnormal()).Verdicts.Select(v => v.Rule.Id));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(4.999, true)]
    [InlineData(5, true)]        // đúng N giây: CMS cũ so "lớn hơn" nên vẫn bỏ qua
    [InlineData(5.001, false)]
    [InlineData(86_400, false)]
    [InlineData(-0.001, false)]  // đồng hồ lùi: không bỏ qua, nếu không luật im tới khi đồng hồ đuổi kịp
    [InlineData(-3600, false)]
    public void KB28_rearm_boundary(double secondsSinceLastRun, bool skipped)
    {
        var rule = Rule("AL");
        var lastRuns = ImmutableDictionary<Guid, DateTimeOffset>.Empty.Add(rule.Id, Noon.AddSeconds(-secondsSinceLastRun));

        var decision = RuleEngine.Decide(State(rule), Abnormal(), Context(lastRuns: lastRuns));

        Assert.Equal(skipped ? [RuleBlock.Rearm] : [], Assert.Single(decision.Verdicts).Blocks);
        Assert.Equal(skipped ? 0 : 1, decision.NewRuns.Count());
    }

    [Fact]
    public void KB28_skipped_signals_do_not_extend_the_wait_and_each_rule_has_its_own()
    {
        var rules = State(Rule("5s"), Rule("100s", r => r with { RearmSeconds = 100 }));
        var lastRuns = ImmutableDictionary<Guid, DateTimeOffset>.Empty;
        var ran = new List<string>();
        foreach (var second in new[] { 0, 3, 5, 6, 12, 100, 101 })
        {
            var decision = RuleEngine.Decide(rules, Abnormal(second), Context(lastRuns: lastRuns));
            lastRuns = lastRuns.SetItems(decision.NewRuns);
            ran.Add($"{second}: {string.Join(", ", Names(decision.Runs))}");
        }

        Assert.Equal(["0: 100s, 5s", "3: ", "5: ", "6: 5s", "12: 5s", "100: 5s", "101: 100s"], ran);
    }

    [Fact]
    public void KB28_only_a_real_run_starts_the_wait()
    {
        AlarmRuleRow[] rules = [Rule("AL", r => r with { Active = Window("08:00:00", "17:00:00") })];

        Assert.Empty(Decide(rules, Abnormal(), ArmState.Disarmed).NewRuns);
        Assert.Empty(Decide(rules, Abnormal(), bypassed: true).NewRuns);
        Assert.Empty(Decide(rules, Abnormal(12 * 3600)).NewRuns);   // 24:00
        Assert.Empty(Decide(rules, Normal()).NewRuns);
        Assert.Single(Decide(rules, Abnormal()).NewRuns);
    }

    [Theory]
    [InlineData("08:00:00", "17:00:00", "07:59:59.999", false)]
    [InlineData("08:00:00", "17:00:00", "08:00:00", true)]
    [InlineData("08:00:00", "17:00:00", "12:00:00", true)]
    [InlineData("08:00:00", "17:00:00", "17:00:00.999", true)]    // trọn giây cuối
    [InlineData("08:00:00", "17:00:00", "17:00:01", false)]
    [InlineData("22:00:00", "06:00:00", "21:59:59.999", false)]   // qua nửa đêm
    [InlineData("22:00:00", "06:00:00", "22:00:00", true)]
    [InlineData("22:00:00", "06:00:00", "23:59:59.999", true)]
    [InlineData("22:00:00", "06:00:00", "00:00:00", true)]
    [InlineData("22:00:00", "06:00:00", "06:00:00.999", true)]
    [InlineData("22:00:00", "06:00:00", "06:00:01", false)]
    [InlineData("22:00:00", "06:00:00", "12:00:00", false)]
    [InlineData("00:00:00", "23:59:59", "23:59:59.999", true)]    // mặc định CMS cũ: hụt giây cuối ngày
    [InlineData(null, null, "03:00:00", true)]
    [InlineData("08:00:00", "08:00:00", "03:00:00", true)]        // KB-30 / L-06: khung hỏng không làm luật im lặng
    [InlineData("08:00:00", null, "03:00:00", true)]
    [InlineData(null, "08:00:00", "12:00:00", true)]
    public void KB29_KB30_active_time(string? from, string? to, string at, bool active)
    {
        var signal = Abnormal() with { At = new DateTimeOffset(2026, 11, 24, 0, 0, 0, TimeSpan.FromHours(7)) + TimeSpan.Parse(at, null) };

        var decision = Decide([Rule("AL", r => r with { Active = Window(from, to), Condition = ArmCondition.Always })], signal, ArmState.Disarmed);

        Assert.Equal(active ? [] : [RuleBlock.OutsideActiveTime], Assert.Single(decision.Verdicts).Blocks);
    }

    [Fact]
    public void KB29_active_time_is_local_time_of_the_server_whatever_the_offset_of_the_signal()
    {
        AlarmRuleRow[] rules = [Rule("AL", r => r with { Active = Window("11:59:00", "12:01:00") })];

        foreach (var offset in new[] { 0, 7, -5 })
        {
            Assert.Single(Decide(rules, Abnormal() with { At = Noon.ToOffset(TimeSpan.FromHours(offset)) }).Runs);
        }

        var utc = RuleEngine.Decide(State(rules), Abnormal(), Context() with { Zone = TimeZoneInfo.Utc });
        Assert.Equal([RuleBlock.OutsideActiveTime], Assert.Single(utc.Verdicts).Blocks);
    }

    [Fact]
    public void KB29_disabled_rule_does_not_run() =>
        Assert.Equal([RuleBlock.RuleDisabled], Assert.Single(Decide([Rule("AL", r => r with { Enabled = false })], Abnormal()).Verdicts).Blocks);

    [Fact]
    public void KB43_back_to_normal_reports_every_output_the_rules_keep()
    {
        var keep = Rule("Giữ", Keeping);
        var other = Rule("Giữ chung còi", r => r with { Actions = r.Actions with { Outputs = [Siren], KeepOutputUntilNormal = true } });
        AlarmRuleRow[] rules = [keep, other, Rule("Không giữ", WithSiren), Rule("Kênh khác", r => Keeping(r) with { Input = r.Input with { Index = 1 } })];

        Assert.Equal(
            [new HeldOutput(keep.Id, Siren), new HeldOutput(keep.Id, Lamp), new HeldOutput(other.Id, Siren)],
            Decide(rules, Normal()).Cleared);
        Assert.Empty(Decide(rules, Abnormal()).Cleared);
        Assert.Empty(Decide(rules, Abnormal() with { IsBaseline = true }).Cleared);
    }

    [Fact]
    public void KB43_held_outputs_are_reported_whatever_stops_the_rule_from_running()
    {
        // CMS cũ nhả output qua bộ chọn luật: luật đang rearm / ngoài khung giờ thì không nhả (L-02)
        var rule = Rule("AL", r => Keeping(r) with { Enabled = false, Active = Window("22:00:00", "06:00:00") });
        var context = Context(ArmState.Disarmed, true, ImmutableDictionary<Guid, DateTimeOffset>.Empty.Add(rule.Id, Noon));

        Assert.Equal(2, RuleEngine.Decide(State(rule), Normal(), context).Cleared.Count);
        Assert.Equal(2, RuleEngine.Decide(State(rule), Normal() with { IsBaseline = true }, context).Cleared.Count);
    }

    [Fact]
    public void KB48_bypassed_input_only_records_the_event()
    {
        var decision = Decide([Rule("Khi ARM"), Rule("Luôn báo", r => r with { Condition = ArmCondition.Always })], Abnormal(), bypassed: true);

        Assert.Equal(SignalKind.Abnormal, decision.Kind);
        Assert.Equal(2, decision.Verdicts.Count);
        Assert.All(decision.Verdicts, v => Assert.Equal([RuleBlock.Bypassed], v.Blocks));
    }

    [Fact]
    public void Every_reason_is_given_at_once()
    {
        var rule = Rule("AL", r => r with { Enabled = false, Active = Window("22:00:00", "06:00:00") });
        var context = Context(ArmState.Disarmed, true, ImmutableDictionary<Guid, DateTimeOffset>.Empty.Add(rule.Id, Noon));

        var decision = RuleEngine.Decide(State(rule), Abnormal() with { IsBaseline = true }, context);

        Assert.Equal(
            [RuleBlock.Baseline, RuleBlock.Bypassed, RuleBlock.RuleDisabled, RuleBlock.Disarmed, RuleBlock.OutsideActiveTime, RuleBlock.Rearm],
            Assert.Single(decision.Verdicts).Blocks);
    }

    [Fact]
    public void L02_L08_asking_changes_nothing()
    {
        var rules = State(Rule("A", Keeping), Rule("B", r => r with { Priority = 4 }));
        var lastRuns = new Dictionary<Guid, DateTimeOffset>();
        var context = Context(lastRuns: lastRuns);

        var first = RuleEngine.Decide(rules, Abnormal(), context);
        var second = RuleEngine.Decide(rules, Abnormal(), context);

        Assert.Equal(first, second);
        Assert.Equal(2, second.Runs.Count());
        Assert.Empty(lastRuns);
    }

    private static AlarmRuleRow Rule(string name, Func<AlarmRuleDraft, AlarmRuleDraft>? change = null)
    {
        var draft = RuleRulesTests.Rule(Door, name);
        return new AlarmRuleRow(Guid.NewGuid(), 1, change?.Invoke(draft) ?? draft);
    }

    private static AlarmRuleDraft WithSiren(AlarmRuleDraft draft) => draft with { Actions = draft.Actions with { Outputs = [Siren] } };

    private static AlarmRuleDraft Keeping(AlarmRuleDraft draft) =>
        draft with { Actions = draft.Actions with { Outputs = [Siren, Lamp], KeepOutputUntilNormal = true } };

    private static ActiveTime Window(string? from, string? to) => new(Time(from), Time(to));

    private static TimeOnly? Time(string? text) => text is null ? null : TimeOnly.Parse(text, null);

    private static RuleCatalogState State(params AlarmRuleRow[] rules) => RuleCatalogState.Create(rules);

    private static InputSignal Abnormal(double afterSeconds = 0) => new(Door, true, false, Noon.AddSeconds(afterSeconds));

    private static InputSignal Normal(double afterSeconds = 0) => new(Door, false, false, Noon.AddSeconds(afterSeconds));

    private static RuleContext Context(
        ArmState arm = ArmState.Armed, bool bypassed = false, IReadOnlyDictionary<Guid, DateTimeOffset>? lastRuns = null) =>
        new(arm, bypassed, Vietnam, lastRuns ?? ImmutableDictionary<Guid, DateTimeOffset>.Empty);

    private static RuleDecision Decide(AlarmRuleRow[] rules, InputSignal signal, ArmState arm = ArmState.Armed, bool bypassed = false) =>
        RuleEngine.Decide(State(rules), signal, Context(arm, bypassed));

    private static RuleVerdict Verdict(RuleDecision decision, string name) => decision.Verdicts.Single(v => v.Rule.Settings.Name == name);

    private static IEnumerable<string> Names(IEnumerable<RuleVerdict> verdicts) => verdicts.Select(v => v.Rule.Settings.Name);
}
