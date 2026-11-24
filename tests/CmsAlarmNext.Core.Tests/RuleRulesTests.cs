using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>LCB-01: kiểm giá trị luật cảnh báo, chuẩn hoá, tên gợi ý, sửa hàng loạt, "Cần xem lại".</summary>
public sealed class RuleRulesTests
{
    private static readonly Guid CameraA = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid CameraB = new("00000000-0000-0000-0000-00000000000b");

    internal static AlarmRuleDraft Rule(InputRef input, string name = "AL_Cửa") =>
        new(name, input, 2, true, ArmCondition.WhenArmed, AlarmRuleDraft.DefaultRearmSeconds, ActiveTime.AllDay, RuleActions.None, string.Empty);

    private static AlarmRuleDraft Rule() => Rule(new InputRef(CameraA, 0));

    private static AlarmRuleDraft With(Func<RuleActions, RuleActions> change) => Rule() with { Actions = change(RuleActions.None) };

    [Fact]
    public void Default_rule_without_actions_is_valid() => Assert.Empty(RuleRules.Validate(Rule()));

    [Fact]
    public void Required_text_and_lengths()
    {
        AssertOnly(Rule() with { Name = "" }, RuleIssue.NameRequired, RuleField.Name);
        AssertOnly(Rule() with { Name = new string('x', 201) }, RuleIssue.TextTooLong, RuleField.Name);
        AssertOnly(Rule() with { Note = new string('x', 1001) }, RuleIssue.TextTooLong, RuleField.Note);
        AssertOnly(Rule() with { Input = default }, RuleIssue.InputRequired, RuleField.Input);
        AssertOnly(Rule() with { Input = new InputRef(CameraA, -1) }, RuleIssue.InputRequired, RuleField.Input);
        AssertOnly(Rule() with { Condition = (ArmCondition)9 }, RuleIssue.ConditionInvalid, RuleField.Condition);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(4, true)]     // CMS cũ có 5 mức 0–4 (KB-27 ghi 0–3)
    [InlineData(5, false)]
    public void Priority_range(int value, bool valid) => AssertValid(Rule() with { Priority = value }, RuleIssue.PriorityInvalid, valid);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Rearm_range(int value, bool valid) => AssertValid(Rule() with { RearmSeconds = value }, RuleIssue.RearmInvalid, valid);

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(86_400, true)]
    [InlineData(86_401, false)]
    public void Output_time_range(int value, bool valid) => AssertValid(With(a => a with { OutputMinSeconds = value }), RuleIssue.OutputTimeInvalid, valid);

    [Theory]
    [InlineData(null, null, true)]                 // cả ngày
    [InlineData("22:00:00", "06:00:00", true)]     // qua nửa đêm
    [InlineData("08:00:00", "17:00:00", true)]
    [InlineData("00:00:00", "00:00:00", false)]    // KB-30 / L-06: CMS cũ lưu được và luật im lặng vĩnh viễn
    [InlineData("08:00:00", "08:00:00", false)]
    [InlineData("08:00:00", null, false)]
    [InlineData(null, "08:00:00", false)]
    public void KB29_KB30_active_time_is_never_ambiguous(string? from, string? to, bool valid) =>
        AssertValid(Rule() with { Active = Time(from, to) }, RuleIssue.ActiveTimeInvalid, valid);

    [Fact]
    public void Active_time_is_compared_to_the_second()
    {
        var draft = RuleRules.Normalize(Rule() with { Active = new ActiveTime(new TimeOnly(8, 0, 0, 900), new TimeOnly(8, 0, 0, 100)) });

        AssertOnly(draft, RuleIssue.ActiveTimeInvalid, RuleField.ActiveTime);
        Assert.Equal("cả ngày", ActiveTime.AllDay.ToString());
        Assert.Equal("22:00:00 – 06:00:00", Time("22:00:00", "06:00:00").ToString());
    }

    [Fact]
    public void Cameras_presets_and_tours()
    {
        AssertOnly(With(a => a with { Cameras = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToValueList() }), RuleIssue.TooManyCameras, RuleField.Cameras);
        AssertOnly(With(a => a with { Preset = 1 }), RuleIssue.CameraRequired, RuleField.Cameras);
        AssertOnly(With(a => a with { Tour = 1 }), RuleIssue.CameraRequired, RuleField.Cameras);
        AssertOnly(With(a => a with { Cameras = [CameraA], Preset = 21 }), RuleIssue.PresetInvalid, RuleField.Preset);
        AssertOnly(With(a => a with { Cameras = [CameraA], Preset = 0 }), RuleIssue.PresetInvalid, RuleField.Preset);
        AssertOnly(With(a => a with { Cameras = [CameraA], Tour = 9 }), RuleIssue.TourInvalid, RuleField.Tour);
        Assert.Empty(RuleRules.Validate(With(a => a with { Cameras = [CameraA], Preset = 20, Tour = 8 })));
    }

    [Fact]
    public void Recipient_needs_a_channel() =>
        AssertOnly(With(a => a with { Recipients = [new RuleRecipient(CameraA, false, false, false)] }), RuleIssue.RecipientNoChannel, RuleField.Recipients);

    [Fact]
    public void Normalize_makes_equal_rules_equal()
    {
        var device = Guid.NewGuid();
        var one = RuleRules.Normalize(With(a => a with
        {
            Cameras = [CameraB, CameraA, CameraB],
            Outputs = [new OutputRef(device, 3), new OutputRef(device, 1), new OutputRef(device, 3)],
            Recipients = [new RuleRecipient(CameraB, true, false, false), new RuleRecipient(CameraA, false, true, false), new RuleRecipient(CameraB, false, false, true)],
        }) with { Name = "  AL_Cửa ", Note = " x " });
        var two = RuleRules.Normalize(With(a => a with
        {
            Cameras = [CameraA, CameraB],
            Outputs = [new OutputRef(device, 1), new OutputRef(device, 3)],
            Recipients = [new RuleRecipient(CameraA, false, true, false), new RuleRecipient(CameraB, true, false, true)],
        }) with { Note = "x" });

        Assert.Equal(two, one);
        Assert.Equal(two.GetHashCode(), one.GetHashCode());
        Assert.Equal([CameraA, CameraB], one.Actions.Cameras);
        Assert.Equal(new RuleRecipient(CameraB, true, false, true), one.Actions.Recipients[1]);   // khai hai lần ⇒ gộp kênh gửi
        Assert.Equal(one, RuleRules.Normalize(one));
    }

    [Fact]
    public void Suggested_name_follows_the_old_cms_but_is_never_taken()
    {
        var taken = new HashSet<string>();
        string Next(string device, string channel)
        {
            var name = RuleRules.SuggestName(device, channel, n => taken.Contains(RuleRules.NameKey(n)));
            taken.Add(RuleRules.NameKey(name));
            return name;
        }

        Assert.Equal(RuleRules.NameKey("AL_Cửa"), RuleRules.NameKey("  al_CỬA "));
        Assert.Equal("AL_DI0", Next("Kho 1", "DI0"));
        Assert.Equal("AL_Kho 2_di0", Next("Kho 2", "di0"));   // không phân biệt hoa / thường
        Assert.Equal("AL_Kho 2_DI0 (2)", Next("Kho 2", "DI0"));
        Assert.Equal("AL_Kho 2_DI0 (3)", Next("Kho 2", "DI0"));
    }

    [Fact]
    public void Long_suggested_names_fit_and_keep_the_counter()
    {
        var first = RuleRules.SuggestName("d", new string('x', 300), _ => false);
        var counted = RuleRules.SuggestName("d", new string('x', 300), n => !n.EndsWith(" (3)", StringComparison.Ordinal));
        var emoji = RuleRules.SuggestName("d", new string('x', 196) + "😀", _ => false);

        Assert.Equal(AlarmRuleDraft.MaxNameLength, first.Length);
        Assert.Equal(AlarmRuleDraft.MaxNameLength, counted.Length);
        Assert.False(char.IsHighSurrogate(emoji[^1]));
        Assert.Equal(AlarmRuleDraft.MaxNameLength - 1, emoji.Length);
    }

    [Fact]
    public void Patch_changes_only_given_fields_and_removes_recipients_before_adding()
    {
        var draft = RuleRules.Normalize(With(a => a with
        {
            FlashMap = true,
            Recipients = [new RuleRecipient(CameraA, true, true, true), new RuleRecipient(CameraB, false, true, false)],
        }));

        Assert.Equal(draft, RuleRules.Apply(draft, new AlarmRulePatch()));
        var patched = RuleRules.Apply(draft, new AlarmRulePatch(
            Enabled: false, Priority: 4, Condition: ArmCondition.Always, RearmSeconds: 30, Active: Time("22:00:00", "06:00:00"),
            RemoveRecipients: [CameraA], AddRecipients: [new RuleRecipient(CameraA, false, false, true), new RuleRecipient(CameraB, true, false, false)]));

        Assert.Equal(
            (false, 4, ArmCondition.Always, 30, true), (patched.Enabled, patched.Priority, patched.Condition, patched.RearmSeconds, patched.Actions.FlashMap));
        Assert.Equal([new RuleRecipient(CameraA, false, false, true), new RuleRecipient(CameraB, true, true, false)], patched.Actions.Recipients);
        Assert.Equal(
            [RuleField.Priority, RuleField.Enabled, RuleField.Condition, RuleField.Rearm, RuleField.ActiveTime, RuleField.Recipients],
            RuleRules.ChangedFields(draft, patched));
    }

    [Fact]
    public void Every_field_difference_is_reported()
    {
        var device = Guid.NewGuid();
        var before = Rule();
        var after = new AlarmRuleDraft("khác", new InputRef(device, 1), 4, false, ArmCondition.Always, 9, Time("01:00:00", "02:00:00"),
            new RuleActions(true, true, [CameraA], 1, 1, [new OutputRef(device, 0)], 99, true, [new RuleRecipient(CameraA, true, false, false)]), "x");

        Assert.Equal(Enum.GetValues<RuleField>().Order(), RuleRules.ChangedFields(before, after).Order());
        Assert.Empty(RuleRules.ChangedFields(before, before));
        Assert.Equal([RuleField.OutputTime], RuleRules.ChangedFields(before, With(a => a with { KeepOutputUntilNormal = true })));
    }

    [Fact]
    public void Review_lists_every_broken_reference()
    {
        var refs = new FakeReferences();
        var input = refs.AddInput("Kho", "Cửa");
        var outputs = new[] { refs.AddOutput("Kho", "Còi"), refs.AddOutput("Kho", "Đèn"), new OutputRef(Guid.NewGuid(), 0) };
        var cameras = new[] { refs.AddCamera("Cam 1"), refs.AddCamera("Cam 2"), Guid.NewGuid() };
        var contacts = new[] { refs.AddContact("An"), refs.AddContact("Bình"), refs.AddContact("Chi"), Guid.NewGuid() };
        var rule = Rule(input) with
        {
            Actions = RuleActions.None with
            {
                Outputs = [.. outputs],
                Cameras = [.. cameras],
                Recipients = [.. contacts.Select(c => new RuleRecipient(c, true, true, true))],
            },
        };
        Assert.Equal([RuleWarningKind.OutputMissing, RuleWarningKind.CameraMissing, RuleWarningKind.ContactMissing], Kinds());

        refs.Inputs[input] = refs.Inputs[input] with { DeviceEnabled = false };
        refs.Outputs[outputs[0]] = refs.Outputs[outputs[0]] with { DeviceDeleted = true, DeviceEnabled = false };
        refs.Outputs[outputs[1]] = refs.Outputs[outputs[1]] with { DeviceEnabled = false };
        refs.Cameras[cameras[0]] = refs.Cameras[cameras[0]] with { Deleted = true };
        refs.Cameras[cameras[1]] = refs.Cameras[cameras[1]] with { Enabled = false };
        refs.Contacts[contacts[0]] = refs.Contacts[contacts[0]] with { Deleted = true };
        refs.Contacts[contacts[1]] = refs.Contacts[contacts[1]] with { Enabled = false };
        refs.Contacts[contacts[2]] = new ContactInfo("Chi", true, false, false, false, false);

        Assert.Equal(
            [
                RuleWarningKind.InputDeviceDisabled, RuleWarningKind.OutputDeviceDeleted, RuleWarningKind.OutputDeviceDisabled, RuleWarningKind.OutputMissing,
                RuleWarningKind.CameraDeleted, RuleWarningKind.CameraDisabled, RuleWarningKind.CameraMissing, RuleWarningKind.ContactDeleted,
                RuleWarningKind.ContactDisabled, RuleWarningKind.ContactNoPhone, RuleWarningKind.ContactNoEmail, RuleWarningKind.ContactNoZalo,
                RuleWarningKind.ContactMissing,
            ],
            Kinds());
        Assert.Equal("Kho / Cửa", RuleWarnings.Review(rule, refs.ToReferences()).Warnings[0].Subject);

        refs.Inputs[input] = refs.Inputs[input] with { DeviceDeleted = true };
        Assert.Equal(RuleWarningKind.InputDeviceDeleted, Kinds()[0]);
        refs.Inputs.Clear();
        Assert.Equal(RuleWarningKind.InputMissing, Kinds()[0]);

        List<RuleWarningKind> Kinds() => [.. RuleWarnings.Review(rule, refs.ToReferences()).Warnings.Select(w => w.Kind)];
    }

    [Fact]
    public void Missing_addresses_matter_only_for_ticked_channels()
    {
        var refs = new FakeReferences();
        var input = refs.AddInput("Kho", "Cửa");
        var phoneOnly = refs.AddContact("An");
        var emailOnly = refs.AddContact("Bình");
        refs.Contacts[phoneOnly] = new ContactInfo("An", true, false, HasPhone: true, HasEmail: false, HasZalo: false);
        refs.Contacts[emailOnly] = new ContactInfo("Bình", true, false, HasPhone: false, HasEmail: true, HasZalo: false);
        var rule = Rule(input) with
        {
            Actions = RuleActions.None with { Recipients = [new RuleRecipient(phoneOnly, false, true, false), new RuleRecipient(emailOnly, true, false, false)] },
        };

        var review = RuleWarnings.Review(rule, refs.ToReferences());

        Assert.False(review.NeedsReview);
        Assert.True(review.Complete);
    }

    [Fact]
    public void Unloaded_catalogs_are_not_checked_rather_than_broken()
    {
        var refs = new FakeReferences();
        var input = refs.AddInput("Kho", "Cửa");
        var rule = Rule(input) with { Actions = RuleActions.None with { Cameras = [refs.AddCamera("Cam")] } };
        Assert.True(RuleWarnings.Review(rule, refs.ToReferences()).Complete);
        refs.Loaded = false;

        var review = RuleWarnings.Review(rule, refs.ToReferences());

        Assert.Empty(review.Warnings);
        Assert.False(review.Complete);
    }

    private static ActiveTime Time(string? from, string? to) => new(Parse(from), Parse(to));

    private static TimeOnly? Parse(string? value) => value is null ? null : TimeOnly.ParseExact(value, "HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    private static void AssertOnly(AlarmRuleDraft draft, RuleIssue issue, RuleField field) =>
        Assert.Equal([new RuleProblem(issue, field)], RuleRules.Validate(draft));

    private static void AssertValid(AlarmRuleDraft draft, RuleIssue issue, bool valid) =>
        Assert.Equal(valid ? [] : [issue], RuleRules.Validate(draft).Select(p => p.Issue));
}
