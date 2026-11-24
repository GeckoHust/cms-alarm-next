using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;
using CmsAlarmNext.Core.Notification.UseCases;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.EventAlarm;
using CmsAlarmNext.Infrastructure.Media;
using CmsAlarmNext.Infrastructure.Notification;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>LCB-03: đổi qua lại dòng CSDL ↔ luật / người nhận, mã điều kiện, lỗi CSDL → lỗi nghiệp vụ, ràng buộc khớp giới hạn của lõi (không cần PostgreSQL).</summary>
public sealed class RuleStoreTests
{
    public static TheoryData<AlarmRuleDraft> Drafts() => new(
        RuleSamples.Rule(Guid.NewGuid()),
        RuleSamples.Full(Guid.NewGuid(), Guid.NewGuid(), [Guid.NewGuid(), Guid.NewGuid()], [Guid.NewGuid(), Guid.NewGuid()]),
        RuleSamples.Rule(Guid.NewGuid()) with { Active = new ActiveTime(new TimeOnly(22, 0, 0), new TimeOnly(6, 0, 0)), Condition = ArmCondition.Always, Enabled = false });

    [Theory]
    [MemberData(nameof(Drafts))]
    public void Rule_survives_the_round_trip_through_the_tables(AlarmRuleDraft draft)
    {
        var row = new AlarmRuleRow(Guid.NewGuid(), 7, RuleRules.Normalize(draft));

        Assert.Equal(row, EfRuleStore.ToRow(EfRuleStore.ToRows(row, DateTimeOffset.UtcNow)));
    }

    [Fact]
    public void Child_rows_may_come_back_in_any_order()
    {
        var row = new AlarmRuleRow(Guid.NewGuid(), 1, RuleRules.Normalize(RuleSamples.Full(
            Guid.NewGuid(), Guid.NewGuid(), [.. Enumerable.Range(0, 4).Select(_ => Guid.NewGuid())], [.. Enumerable.Range(0, 4).Select(_ => Guid.NewGuid())])));
        var rows = EfRuleStore.ToRows(row, DateTimeOffset.UtcNow);

        var reversed = rows with { Outputs = [.. rows.Outputs.Reverse()], Cameras = [.. rows.Cameras.Reverse()], Recipients = [.. rows.Recipients.Reverse()] };

        Assert.Equal(row, EfRuleStore.ToRow(reversed));
        Assert.All(rows.Outputs, o => Assert.Equal((row.Id, "DO"), (o.RuleId, o.Kind)));
        Assert.Equal(("DI", RuleRules.NameKey(row.Settings.Name)), (rows.Rule.Kind, rows.Rule.NameNormalized));
    }

    [Fact]
    public void Condition_codes_are_stable_and_unknown_codes_are_not_guessed()
    {
        Assert.Equal(["when_armed", "always"], Enum.GetValues<ArmCondition>().Select(ArmConditionCodes.Code));
        Assert.All(Enum.GetValues<ArmCondition>(), c => Assert.Equal(c, ArmConditionCodes.Parse(ArmConditionCodes.Code(c))));
        Assert.Contains("kieu_moi", Assert.Throws<InvalidOperationException>(() => ArmConditionCodes.Parse("kieu_moi")).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, AlarmRuleEntity.NameUniqueIndex, RuleIssue.NameDuplicate, RuleField.Name)]
    [InlineData(true, AlarmRuleEntity.InputForeignKey, RuleIssue.InputNotFound, RuleField.Input)]
    [InlineData(true, AlarmRuleOutputEntity.ChannelForeignKey, RuleIssue.OutputNotFound, RuleField.Outputs)]
    [InlineData(true, AlarmRuleCameraEntity.CameraForeignKey, RuleIssue.CameraNotFound, RuleField.Cameras)]
    [InlineData(true, AlarmRuleRecipientEntity.ContactForeignKey, RuleIssue.RecipientNotFound, RuleField.Recipients)]
    [InlineData(true, "fk_alarm_rule_outputs_alarm_rules", RuleIssue.ModifiedElsewhere, null)]   // luật vừa mất theo kênh
    [InlineData(false, "pk_alarm_rules", RuleIssue.ModifiedElsewhere, null)]
    [InlineData(true, null, RuleIssue.ModifiedElsewhere, null)]
    public void Constraint_violations_become_business_problems(bool foreignKey, string? constraint, RuleIssue issue, RuleField? field) =>
        Assert.Equal(new RuleProblem(issue, field), EfRuleStore.ToProblem(new PostgresViolation(foreignKey, constraint)));

    [Fact]
    public void Contact_survives_the_round_trip()
    {
        var row = new ContactRow(Guid.NewGuid(), 3, new ContactDraft("Nguyễn Văn A", "+84901234567", "a@b.vn", "55501", false, "ca đêm"), true);

        Assert.Equal(row, EfContactStore.ToRow(EfContactStore.ToEntity(row, DateTimeOffset.UtcNow)));
    }

    [Fact]
    public void Check_constraints_match_the_limits_of_the_core()
    {
        var checks = Model().FindEntityType(typeof(AlarmRuleEntity))!.GetCheckConstraints().ToDictionary(c => c.Name!, c => c.Sql);

        Assert.Equal($"priority BETWEEN 0 AND {AlarmRuleDraft.MaxPriority}", checks["ck_alarm_rules_priority"]);
        Assert.Equal($"rearm_seconds BETWEEN {AlarmRuleDraft.MinRearmSeconds} AND {AlarmRuleDraft.MaxRearmSeconds}", checks["ck_alarm_rules_rearm"]);
        Assert.Equal($"preset IS NULL OR preset BETWEEN 1 AND {AlarmRuleDraft.MaxPreset}", checks["ck_alarm_rules_preset"]);
        Assert.Equal($"tour IS NULL OR tour BETWEEN 1 AND {AlarmRuleDraft.MaxTour}", checks["ck_alarm_rules_tour"]);
        Assert.Equal($"output_min_seconds BETWEEN {AlarmRuleDraft.MinOutputSeconds} AND {AlarmRuleDraft.MaxOutputSeconds}", checks["ck_alarm_rules_output_time"]);
        Assert.Equal($"arm_condition IN ({string.Join(", ", Enum.GetValues<ArmCondition>().Select(c => $"'{ArmConditionCodes.Code(c)}'"))})",
            checks["ck_alarm_rules_arm_condition"]);
    }

    [Fact]
    public void Deleting_a_channel_takes_its_rules_while_cameras_and_contacts_are_protected()
    {
        var expected = new Dictionary<string, DeleteBehavior>
        {
            [AlarmRuleEntity.InputForeignKey] = DeleteBehavior.Cascade,
            [AlarmRuleOutputEntity.ChannelForeignKey] = DeleteBehavior.Cascade,
            ["fk_alarm_rule_outputs_alarm_rules"] = DeleteBehavior.Cascade,
            ["fk_alarm_rule_cameras_alarm_rules"] = DeleteBehavior.Cascade,
            ["fk_alarm_rule_recipients_alarm_rules"] = DeleteBehavior.Cascade,
            [AlarmRuleCameraEntity.CameraForeignKey] = DeleteBehavior.Restrict,
            [AlarmRuleRecipientEntity.ContactForeignKey] = DeleteBehavior.Restrict,
        };

        var actual = new[] { typeof(AlarmRuleEntity), typeof(AlarmRuleOutputEntity), typeof(AlarmRuleCameraEntity), typeof(AlarmRuleRecipientEntity) }
            .SelectMany(t => Model().FindEntityType(t)!.GetForeignKeys())
            .ToDictionary(f => f.GetConstraintName()!, f => f.DeleteBehavior);

        Assert.Equal(expected.OrderBy(e => e.Key), actual.OrderBy(a => a.Key));
    }

    private static IModel Model()
    {
        var options = DatabaseOptions.Create("Host=localhost;Database=cmsnext_test_model;Username=postgres");
        using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));
        return context.GetService<IDesignTimeModel>().Model;
    }
}

/// <summary>
/// LCB-03 với PostgreSQL thật — chỉ chạy khi đặt <c>CMSNEXT_TEST_DB</c> hoặc <c>CMSNEXT_TEST_DBCONFIG</c> (CSDL <c>cmsnext_test_*</c>, bị xoá sạch), xem
/// <see cref="DatabaseIntegrationTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RuleStoreIntegrationTests
{
    private static readonly CatalogActor Manager = new("admin", PermissionSet.FromRoles(
        [new RoleGrant("Kỹ thuật", false, [Permissions.RulesManage, Permissions.NotificationsManage])]));

    [Fact]
    public async Task Rules_and_contacts_round_trip_and_audit_has_no_personal_data()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var contacts = await ContactsAsync(options);
        var contact = Id(await contacts.SaveAsync(null, 0, new ContactDraft("Nguyễn Văn A", "0901234567", "a@b.vn", "55501", true, "ca đêm"), Manager, default));
        var other = Id(await contacts.SaveAsync(null, 0, new ContactDraft("B", "", "b@b.vn", "", true, ""), Manager, default));
        Assert.True((await contacts.SaveAsync(contact, 1, new ContactDraft("Nguyễn Văn B", "0907654321", "c@d.vn", "55502", false, "ca ngày"), Manager, default)).Succeeded);
        Assert.True((await contacts.DeleteAsync([other], Manager, default)).Succeeded);
        Assert.True((await contacts.RestoreAsync([other], Manager, default)).Succeeded);
        var gone = Id(await contacts.SaveAsync(null, 0, new ContactDraft("C", "", "", "z9", true, ""), Manager, default));
        Assert.True((await contacts.DeleteAsync([gone], Manager, default)).Succeeded);

        var rules = await RulesAsync(options);
        var full = Id(await rules.SaveAsync(null, 0, RuleSamples.Full(site.Device, site.Device, [site.Camera], [contact, other]), Manager, default));
        var second = Id(await rules.SaveAsync(null, 0, RuleSamples.Full(site.Device, site.Device, [site.Camera], [contact]) with
        {
            Name = "Luôn báo", Input = new InputRef(site.Device, 1), Condition = ArmCondition.Always,
        }, Manager, default));
        Assert.True((await rules.UpdateManyAsync([full, second], new AlarmRulePatch(
            Priority: 4, Active: new ActiveTime(new TimeOnly(22, 0), new TimeOnly(6, 0)), RemoveRecipients: [other]), Manager, default)).Succeeded);

        // Đổi mọi trường của một luật; luật kia (kể cả bảng con) phải nguyên
        var edited = rules.State.Rules[full].Settings;
        Assert.True((await rules.SaveAsync(full, 2, edited with
        {
            Name = "AL_Mới", Input = new InputRef(site.Device, 1), Enabled = false, Condition = ArmCondition.Always, RearmSeconds = 99, Active = ActiveTime.AllDay, Note = "mới",
            Actions = new RuleActions(false, false, [site.Camera], 3, null, [new OutputRef(site.Device, 1)], 600, false, [new RuleRecipient(other, true, false, true)]),
        }, Manager, default)).Succeeded);

        // Một tiến trình khác đọc lại thấy đúng như vậy
        var freshRules = await RulesAsync(options);
        Assert.Equal(rules.State.Rules.OrderBy(r => r.Key), freshRules.State.Rules.OrderBy(r => r.Key));
        Assert.Equal((3L, 4, 1), (freshRules.State.Rules[full].Revision, freshRules.State.Rules[full].Settings.Priority,
            freshRules.State.Rules[full].Settings.Actions.Recipients.Count));
        Assert.Equal(contacts.State.Contacts.OrderBy(c => c.Key), (await ContactsAsync(options)).State.Contacts.OrderBy(c => c.Key));
        Assert.True((await rules.DeleteAsync([second], Manager, default)).Succeeded);
        Assert.Equal([full], (await RulesAsync(options)).State.Rules.Keys);

        await using var db = NewContext(options);
        var stored = await db.AlarmRules.SingleAsync();
        Assert.Equal(("AL_Mới", "al_mới"), (stored.Name, stored.NameNormalized));   // đổi tên thì cột unique đổi theo
        var audit = await db.AuditLog.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(
            ["contact_created", "contact_created", "contact_updated", "contacts_deleted", "contacts_restored", "contact_created", "contacts_deleted",
                "rule_created", "rule_created", "rules_updated", "rule_updated", "rules_deleted"],
            audit.Select(a => a.Action));
        Assert.All(audit, a => Assert.Equal(("admin", "server_console"), (a.ActorLogin, a.Source)));
        foreach (var secret in new[] { "0901234567", "0907654321", "a@b.vn", "b@b.vn", "c@d.vn", "55501", "55502" })
        {
            Assert.DoesNotContain(audit, a => $"{a.Target} {a.Detail}".Contains(secret, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Database_catches_what_a_stale_instance_cannot_see()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var a = await RulesAsync(options);
        var b = await RulesAsync(options);
        var id = Id(await a.SaveAsync(null, 0, RuleSamples.Rule(site.Device, "AL_Cửa"), Manager, default));

        // B chưa thấy luật A vừa thêm: lõi cho qua, CSDL chặn rồi B đọc lại
        Assert.Equal(new RuleProblem(RuleIssue.NameDuplicate, RuleField.Name), Only(await b.SaveAsync(null, 0, RuleSamples.Rule(site.Device, "al_CỬA"), Manager, default)));
        Assert.True(b.State.Rules.ContainsKey(id));

        // Hai nơi cùng sửa: nơi sau bị từ chối và thấy bản của nơi trước; xoá bản cũ cũng vậy
        Assert.True((await b.SaveAsync(id, 1, RuleSamples.Rule(site.Device, "B sửa"), Manager, default)).Succeeded);
        Assert.Equal(RuleIssue.ModifiedElsewhere, Only(await a.SaveAsync(id, 1, RuleSamples.Rule(site.Device, "A sửa"), Manager, default)).Issue);
        Assert.Equal("B sửa", a.State.Rules[id].Settings.Name);
        Assert.True((await b.SaveAsync(id, 2, RuleSamples.Rule(site.Device, "B sửa nữa"), Manager, default)).Succeeded);
        Assert.Equal(RuleIssue.ModifiedElsewhere, Only(await a.DeleteAsync([id], Manager, default)).Issue);
        Assert.Equal("B sửa nữa", Assert.Single((await RulesAsync(options)).State.Rules.Values).Settings.Name);
    }

    [Fact]
    public async Task References_that_do_not_exist_are_refused_by_field()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var rules = await RulesAsync(options);
        var rule = RuleSamples.Rule(site.Device);
        var missing = Guid.NewGuid();
        async Task AssertRefused(AlarmRuleDraft draft, RuleIssue issue, RuleField field) =>
            Assert.Equal(new RuleProblem(issue, field), Only(await rules.SaveAsync(null, 0, draft, Manager, default)));

        await AssertRefused(rule with { Input = new InputRef(site.Device, 5) }, RuleIssue.InputNotFound, RuleField.Input);          // kênh chưa thêm
        await AssertRefused(rule with { Input = new InputRef(missing, 0) }, RuleIssue.InputNotFound, RuleField.Input);
        await AssertRefused(rule with { Actions = rule.Actions with { Outputs = [new OutputRef(site.Device, 3)] } }, RuleIssue.OutputNotFound, RuleField.Outputs);
        await AssertRefused(rule with { Actions = rule.Actions with { Cameras = [missing] } }, RuleIssue.CameraNotFound, RuleField.Cameras);
        await AssertRefused(rule with { Actions = rule.Actions with { Recipients = [new RuleRecipient(missing, true, false, false)] } },
            RuleIssue.RecipientNotFound, RuleField.Recipients);
        Assert.Empty((await RulesAsync(options)).State.Rules);   // nguyên khối: luật không được lưu dở
    }

    [Fact]
    public async Task Deleting_an_input_channel_deletes_its_rules_and_a_stale_instance_cannot_bring_them_back()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var contact = Id(await (await ContactsAsync(options)).SaveAsync(null, 0, new ContactDraft("A", "0901234567", "", "", true, ""), Manager, default));
        var rules = await RulesAsync(options);
        var lost = Id(await rules.SaveAsync(null, 0, RuleSamples.Full(site.Device, site.Device, [site.Camera], [contact]), Manager, default));
        var kept = Id(await rules.SaveAsync(null, 0, RuleSamples.Rule(site.Device, "Kênh khác", 1), Manager, default));

        await DeleteChannelAsync(options, site.Device, "DI", 0);

        Assert.Equal([kept], (await RulesAsync(options)).State.Rules.Keys);
        await using (var db = NewContext(options))
        {
            Assert.Equal((0, 0, 0), (await db.AlarmRuleOutputs.CountAsync(), await db.AlarmRuleCameras.CountAsync(), await db.AlarmRuleRecipients.CountAsync()));
            Assert.Equal((1, 1), (await db.Cameras.CountAsync(), await db.Contacts.CountAsync()));
        }

        // Bản nhớ chưa đọc lại: sửa, sửa hàng loạt, xoá luật đã mất đều báo lỗi, không tạo lại
        var stale = rules.State.Rules[lost];
        Assert.Equal(RuleIssue.ModifiedElsewhere, Only(await rules.SaveAsync(lost, 1, stale.Settings with { Name = "Sống lại" }, Manager, default)).Issue);
        Assert.Equal([kept], rules.State.Rules.Keys);
        Assert.Equal([kept], (await RulesAsync(options)).State.Rules.Keys);
    }

    [Fact]
    public async Task Deleting_an_output_channel_removes_it_from_rules_and_a_stale_instance_cannot_put_it_back()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var rules = await RulesAsync(options);
        var id = Id(await rules.SaveAsync(null, 0, RuleSamples.Full(site.Device, site.Device, [site.Camera], []), Manager, default));
        Assert.Equal(2, rules.State.Rules[id].Settings.Actions.Outputs.Count);

        await DeleteChannelAsync(options, site.Device, "DO", 1);

        var reloaded = (await RulesAsync(options)).State.Rules[id];
        Assert.Equal([new OutputRef(site.Device, 0)], reloaded.Settings.Actions.Outputs);
        Assert.Equal(1L, reloaded.Revision);   // mất output theo kênh không tăng phiên bản

        // Sửa thứ khác trên bản nhớ cũ (còn giữ output đã mất): khoá ngoại chặn, không lưu nửa vời
        var draft = rules.State.Rules[id].Settings with { Note = "đổi ghi chú" };
        Assert.Equal(new RuleProblem(RuleIssue.OutputNotFound, RuleField.Outputs), Only(await rules.SaveAsync(id, 1, draft, Manager, default)));
        Assert.Equal(reloaded, rules.State.Rules[id]);   // đã đọc lại
        Assert.True((await rules.SaveAsync(id, 1, reloaded.Settings with { Note = "đổi ghi chú" }, Manager, default)).Succeeded);
    }

    [Fact]
    public async Task Soft_deleting_device_camera_or_contact_keeps_the_rule()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var contact = Id(await (await ContactsAsync(options)).SaveAsync(null, 0, new ContactDraft("A", "0901234567", "", "", true, ""), Manager, default));
        var rules = await RulesAsync(options);
        var id = Id(await rules.SaveAsync(null, 0, RuleSamples.Full(site.Device, site.Device, [site.Camera], [contact]), Manager, default));

        await using (var db = NewContext(options))
        {
            await db.Devices.ExecuteUpdateAsync(u => u.SetProperty(d => d.Deleted, true));
            await db.Cameras.ExecuteUpdateAsync(u => u.SetProperty(c => c.Deleted, true));
            await db.Contacts.ExecuteUpdateAsync(u => u.SetProperty(c => c.Deleted, true));
            Assert.Equal(new PostgresViolation(true, AlarmRuleRecipientEntity.ContactForeignKey),
                PostgresViolation.Find(await Assert.ThrowsAnyAsync<Exception>(() => db.Contacts.ExecuteDeleteAsync())));
        }

        Assert.Equal(rules.State.Rules[id], Assert.Single((await RulesAsync(options)).State.Rules.Values));
    }

    [Fact]
    public async Task Save_is_all_or_nothing()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var store = new EfRuleStore(options);
        var row = new AlarmRuleRow(Guid.NewGuid(), 1, RuleSamples.Rule(site.Device));
        var changes = RuleChangeSet.Diff(RuleCatalogState.Empty, RuleCatalogState.Create([row]));
        CatalogAuditEntry[] tooLong = [new CatalogAuditEntry(new string('x', 60), "t", "d")];   // nhật ký không ghi được (mã quá dài) ⇒ dữ liệu cũng không được lưu

        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(changes, "admin", tooLong, default));
        Assert.Empty((await store.LoadAsync(default)).Rules);
        Assert.Null(await store.SaveAsync(changes, "admin", [new CatalogAuditEntry("rule_created", "t", "d")], default));
        Assert.Equal(row, Assert.Single((await store.LoadAsync(default)).Rules.Values));

        // Sửa luật thứ hai trong cùng lô không khớp phiên bản ⇒ luật thứ nhất cũng không đổi
        var wrong = new AlarmRuleRow(Guid.NewGuid(), 1, RuleSamples.Rule(site.Device, "Không có"));
        var both = new RuleChangeSet([], [(row, row with { Revision = 2, Settings = row.Settings with { Note = "x" } }), (wrong, wrong with { Revision = 2 })], []);
        Assert.Equal(RuleIssue.ModifiedElsewhere, (await store.SaveAsync(both, "admin", [], default))!.Issue);
        Assert.Equal(row, Assert.Single((await store.LoadAsync(default)).Rules.Values));

        var contacts = new EfContactStore(options);
        var person = new ContactRow(Guid.NewGuid(), 1, new ContactDraft("A", "0901234567", "", "", true, ""), false);
        var added = ContactChangeSet.Diff(ContactCatalogState.Empty, ContactCatalogState.Create([person]));
        await Assert.ThrowsAnyAsync<Exception>(() => contacts.SaveAsync(added, "admin", tooLong, default));
        Assert.Empty((await contacts.LoadAsync(default)).Contacts);
        Assert.Null(await contacts.SaveAsync(added, "admin", [], default));
        Assert.Equal(ContactIssue.ModifiedElsewhere, (await contacts.SaveAsync(added, "admin", [], default))!.Issue);   // id đã có
        var stale = new ContactChangeSet([], [(person with { Revision = 9 }, person with { Revision = 10, Deleted = true })]);
        Assert.Equal(ContactIssue.ModifiedElsewhere, (await contacts.SaveAsync(stale, "admin", [], default))!.Issue);
        Assert.Equal(person, Assert.Single((await contacts.LoadAsync(default)).Contacts.Values));
    }

    [Theory]
    [InlineData("kind", "'DO'")]
    [InlineData("priority", "5")]
    [InlineData("priority", "-1")]
    [InlineData("arm_condition", "'khac'")]
    [InlineData("rearm_seconds", "0")]
    [InlineData("rearm_seconds", "101")]
    [InlineData("active_from", "'08:00:00'")]            // thiếu Đến
    [InlineData("active_to", "'08:00:00'")]              // thiếu Từ
    [InlineData("active_from, active_to", "'08:00:00', '08:00:00'")]   // L-06
    [InlineData("preset", "21")]
    [InlineData("tour", "9")]
    [InlineData("output_min_seconds", "29")]
    public async Task Database_refuses_rules_outside_the_limits(string column, string value)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        await (await RulesAsync(options)).SaveAsync(null, 0, RuleSamples.Rule(site.Device), Manager, default);

        // Tên cột và giá trị là hằng của test, không phải dữ liệu ngoài
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAsync(options, $"UPDATE alarm_rules SET ({column}) = ROW({value})"))).SqlState);
    }

    [Fact]
    public async Task Database_refuses_recipients_without_channel_and_contacts_without_address()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedAsync(options);
        var contact = Id(await (await ContactsAsync(options)).SaveAsync(null, 0, new ContactDraft("A", "0901234567", "", "", true, ""), Manager, default));
        await (await RulesAsync(options)).SaveAsync(null, 0, RuleSamples.Full(site.Device, site.Device, [site.Camera], [contact]), Manager, default);

        foreach (var sql in new[] { "UPDATE alarm_rule_recipients SET email = false, sms = false, zalo = false", "UPDATE contacts SET phone = ''", "UPDATE alarm_rule_outputs SET kind = 'DI'" })
        {
            Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options, sql))).SqlState);
        }
    }

    private sealed record Seeded(Guid Device, Guid Camera);

    /// <summary>Một thiết bị có DI0, DI1, DO0, DO1 và một camera.</summary>
    private static async Task<Seeded> SeedAsync(DatabaseOptions options)
    {
        await using var db = NewContext(options);
        var now = DateTimeOffset.UtcNow;
        var device = new DeviceEntity
        {
            Id = Guid.NewGuid(), Name = "Kho 1", ProfileId = "ADAM-6060", Host = "10.1.0.1", Port = 502, UnitId = 1, Enabled = true, PollIntervalMs = 500, Note = string.Empty,
            Revision = 1, CreatedAt = now, UpdatedAt = now,
        };
        db.Devices.Add(device);
        foreach (var (kind, index) in new[] { ("DI", 0), ("DI", 1), ("DO", 0), ("DO", 1) })
        {
            db.DeviceChannels.Add(new DeviceChannelEntity { DeviceId = device.Id, Kind = kind, ChannelIndex = index, Name = $"{kind}{index}", Contact = "NO" });
        }

        var camera = EfCameraStore.ToEntity(new CameraRow(Guid.NewGuid(), 1, CameraSamples.Vendor(CameraType.Hikvision, "10.0.0.1"), null, false), now);
        db.Cameras.Add(camera);
        await db.SaveChangesAsync();
        return new Seeded(device.Id, camera.Id);
    }

    private static async Task DeleteChannelAsync(DatabaseOptions options, Guid device, string kind, int index)
    {
        await using var db = NewContext(options);
        Assert.Equal(1, await db.DeviceChannels.Where(c => c.DeviceId == device && c.Kind == kind && c.ChannelIndex == index).ExecuteDeleteAsync());
    }

    private static async Task ExecuteAsync(DatabaseOptions options, string sql)
    {
        await using var connection = new NpgsqlConnection(options.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<RuleCatalogService> RulesAsync(DatabaseOptions options)
    {
        var unknown = new UnknownReferences();
        var service = new RuleCatalogService(new EfRuleStore(options), unknown, unknown, unknown);
        await service.ReloadAsync(default);
        return service;
    }

    private static async Task<ContactCatalogService> ContactsAsync(DatabaseOptions options)
    {
        var service = new ContactCatalogService(new EfContactStore(options), new UnknownReferences());
        await service.ReloadAsync(default);
        return service;
    }

    private static CmsDbContext NewContext(DatabaseOptions options) =>
        new(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));

    private static Guid Id<TProblem>(CatalogWriteResult<TProblem> result)
        where TProblem : class
    {
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private static TProblem Only<TProblem>(CatalogWriteResult<TProblem> result)
        where TProblem : class
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem;
    }

    /// <summary>Danh mục tham chiếu "chưa nạp" ⇒ để khoá ngoại ở CSDL quyết định; người nhận chưa luật nào dùng.</summary>
    private sealed class UnknownReferences : IPointDirectory, ICameraDirectory, IContactDirectory, IContactUsage
    {
        public Lookup<PointInfo> FindInput(InputRef input) => Lookup<PointInfo>.Unknown;

        public Lookup<PointInfo> FindOutput(OutputRef output) => Lookup<PointInfo>.Unknown;

        public Lookup<CameraInfo> FindCamera(Guid cameraId) => Lookup<CameraInfo>.Unknown;

        public Lookup<ContactInfo> FindContact(Guid contactId) => Lookup<ContactInfo>.Unknown;

        public int? CountRules(Guid contactId) => 0;
    }
}

internal static class RuleSamples
{
    public static AlarmRuleDraft Rule(Guid device, string name = "AL_Cửa", int input = 0) =>
        new(name, new InputRef(device, input), 2, true, ArmCondition.WhenArmed, AlarmRuleDraft.DefaultRearmSeconds, ActiveTime.AllDay, RuleActions.None, string.Empty);

    /// <summary>Luật đủ mọi trường: hai output DO0, DO1 của <paramref name="outputDevice"/>.</summary>
    public static AlarmRuleDraft Full(Guid device, Guid outputDevice, Guid[] cameras, Guid[] contacts) => Rule(device, "AL_Đủ") with
    {
        Priority = 3,
        RearmSeconds = 30,
        Active = new ActiveTime(new TimeOnly(8, 0, 0), new TimeOnly(17, 30, 15)),
        Note = "ghi chú",
        Actions = new RuleActions(
            true, true, [.. cameras], 20, 8, [new OutputRef(outputDevice, 0), new OutputRef(outputDevice, 1)], 120, true,
            [.. contacts.Select((c, i) => new RuleRecipient(c, i % 2 == 0, true, i % 2 == 1))]),
    };
}
