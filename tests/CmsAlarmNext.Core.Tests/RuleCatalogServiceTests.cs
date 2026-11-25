using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>LCB-01: danh mục luật cảnh báo — quyền, nguyên khối, revision, tên, tham chiếu, tạo / sao chép cho nhiều đầu vào, sửa hàng loạt, xoá hẳn, lỗi lưu.</summary>
public sealed class RuleCatalogServiceTests
{
    private static readonly CatalogActor Manager = CatalogActors.With("admin", Permissions.RulesManage);
    private static readonly CatalogActor DeviceManager = CatalogActors.With("kt", Permissions.DevicesManage);

    private readonly FakeRuleStore _store = new();
    private readonly FakeReferences _refs = new();
    private readonly List<(string Login, CatalogAuditEntry Entry)> _audited = [];

    [Fact]
    public async Task Every_write_needs_permission_and_a_loaded_catalog()
    {
        var service = NewService();
        var input = _refs.AddInput("Kho", "DI0");
        var id = Guid.NewGuid();
        Func<CatalogActor, Task<CatalogWriteResult<RuleProblem>>>[] writes =
        [
            a => service.SaveAsync(null, 0, RuleRulesTests.Rule(input), a, default),
            a => service.CreateForInputsAsync(RuleRulesTests.Rule(input), [input], a, default),
            a => service.CopyAsync(id, [input], a, default),
            a => service.UpdateManyAsync([id], new AlarmRulePatch(Enabled: false), a, default),
            a => service.DeleteAsync([id], a, default),
        ];

        foreach (var write in writes)
        {
            Assert.Equal(RuleIssue.PermissionDenied, Only(await write(DeviceManager)));
            Assert.Equal(RuleIssue.SourceUnavailable, Only(await write(Manager)));
        }

        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Adding_a_rule_publishes_after_saving_and_audits_the_input()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho 1", "Cửa chính");
        var version = service.Version;

        var result = await service.SaveAsync(null, 0, RuleRulesTests.Rule(input, " AL_Cửa "), Manager, default);

        var row = service.State.Rules[Assert.Single(result.Ids)];
        Assert.Equal(("AL_Cửa", 1L, input), (row.Settings.Name, row.Revision, row.Settings.Input));
        Assert.True(service.Version > version);
        Assert.Equal([row], Assert.Single(_store.Saved).Changes.Added);
        var (login, entry) = Assert.Single(_audited);
        Assert.Equal(("admin", "rule_created", "AL_Cửa (Kho 1 / Cửa chính)"), (login, entry.Code, entry.Detail));
        Assert.Equal(("admin", entry), (_store.Saved[0].Login, Assert.Single(_store.Saved[0].Audit)));
    }

    [Fact]
    public async Task KB27_one_input_may_have_several_rules()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        await AddAsync(service, RuleRulesTests.Rule(input, "Ban ngày"));
        await AddAsync(service, RuleRulesTests.Rule(input, "Ban đêm"));

        Assert.Equal(["Ban ngày", "Ban đêm"], service.State.RulesOf(input).Select(r => r.Settings.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Names_are_unique_ignoring_case_and_spaces()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var first = await AddAsync(service, RuleRulesTests.Rule(input, "AL_Cửa"));
        var second = await AddAsync(service, RuleRulesTests.Rule(input, "AL_Sân"));

        Assert.Equal(RuleIssue.NameDuplicate, Only(await service.SaveAsync(null, 0, RuleRulesTests.Rule(input, " al_CỬA "), Manager, default)));
        Assert.Equal(RuleIssue.NameDuplicate, Only(await service.SaveAsync(second, 1, RuleRulesTests.Rule(input, "AL_cửa"), Manager, default)));
        Assert.True((await service.SaveAsync(first, 1, RuleRulesTests.Rule(input, "AL_CỬA"), Manager, default)).Succeeded);   // chính nó
    }

    [Fact]
    public async Task Editing_checks_revision_and_records_what_changed()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var id = await AddAsync(service, RuleRulesTests.Rule(input));

        Assert.Equal(RuleIssue.ModifiedElsewhere, Only(await service.SaveAsync(id, 9, RuleRulesTests.Rule(input), Manager, default)));
        Assert.Equal(RuleIssue.NotFound, Only(await service.SaveAsync(Guid.NewGuid(), 1, RuleRulesTests.Rule(input), Manager, default)));
        var edited = RuleRulesTests.Rule(input, "AL_Mới") with { Enabled = false, Priority = 4 };
        Assert.True((await service.SaveAsync(id, 1, edited, Manager, default)).Succeeded);

        Assert.Equal(2, service.State.Rules[id].Revision);
        Assert.Equal((1L, 2L), (_store.Saved[^1].Changes.Changed[0].Old.Revision, _store.Saved[^1].Changes.Changed[0].New.Revision));
        Assert.Equal("AL_Cửa → AL_Mới (Kho / DI0) · đổi ưu tiên, tắt", _audited[^1].Entry.Detail);
    }

    [Fact]
    public async Task Saving_without_changes_writes_nothing()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var (a, b) = (_refs.AddCamera("1"), _refs.AddCamera("2"));
        var id = await AddAsync(service, RuleRulesTests.Rule(input) with { Actions = RuleActions.None with { Cameras = [a, b] } });
        var (writes, version) = (_store.Saved.Count, service.Version);

        // Cùng nội dung, thứ tự camera khác
        Assert.True((await service.SaveAsync(id, 1, RuleRulesTests.Rule(input) with { Actions = RuleActions.None with { Cameras = [b, a] } }, Manager, default)).Succeeded);
        Assert.True((await service.UpdateManyAsync([id], new AlarmRulePatch(Enabled: true), Manager, default)).Succeeded);

        Assert.Equal((writes, version, 1L), (_store.Saved.Count, service.Version, service.State.Rules[id].Revision));
        Assert.Single(_audited);
    }

    [Fact]
    public async Task Invalid_values_are_rejected_before_saving()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");

        Assert.Equal(RuleIssue.RearmInvalid, Only(await service.SaveAsync(null, 0, RuleRulesTests.Rule(input) with { RearmSeconds = 0 }, Manager, default)));
        Assert.Equal(RuleIssue.InputRequired, Only(await service.SaveAsync(null, 0, RuleRulesTests.Rule(default), Manager, default)));
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Missing_references_are_rejected_by_field()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var bad = RuleRulesTests.Rule(new InputRef(Guid.NewGuid(), 0)) with
        {
            Actions = RuleActions.None with
            {
                Outputs = [new OutputRef(Guid.NewGuid(), 0)],
                Cameras = [Guid.NewGuid()],
                Recipients = [new RuleRecipient(Guid.NewGuid(), true, false, false)],
            },
        };

        var result = await service.SaveAsync(null, 0, bad, Manager, default);

        Assert.Equal(
            [
                new RuleProblem(RuleIssue.InputNotFound, RuleField.Input), new RuleProblem(RuleIssue.OutputNotFound, RuleField.Outputs),
                new RuleProblem(RuleIssue.CameraNotFound, RuleField.Cameras), new RuleProblem(RuleIssue.RecipientNotFound, RuleField.Recipients),
            ],
            result.Problems.Select(p => p.Problem));
        // Kênh DI không dùng được làm output và ngược lại: hai danh mục riêng
        Assert.Equal(RuleIssue.OutputNotFound, Only(await service.SaveAsync(
            null, 0, RuleRulesTests.Rule(input) with { Actions = RuleActions.None with { Outputs = [new OutputRef(input.DeviceId, input.Index)] } }, Manager, default)));
    }

    [Fact]
    public async Task Unloaded_reference_catalogs_are_left_to_the_database()
    {
        var service = await LoadedAsync();
        _refs.Loaded = false;
        var draft = RuleRulesTests.Rule(new InputRef(Guid.NewGuid(), 3)) with { Actions = RuleActions.None with { Cameras = [Guid.NewGuid()] } };

        var id = await AddAsync(service, draft);

        Assert.Equal("AL_Cửa (DI3)", _audited[^1].Entry.Detail);   // chưa biết tên kênh
        Assert.False(service.Review(service.State.Rules[id].Settings).Complete);
        Assert.Null(service.SuggestName(draft.Input));
    }

    [Fact]
    public async Task Deleted_references_cannot_be_added_but_do_not_block_editing_the_rest()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var output = _refs.AddOutput("Kho", "DO0");
        var camera = _refs.AddCamera("Cam");
        var contact = _refs.AddContact("An");
        var draft = RuleRulesTests.Rule(input) with
        {
            Actions = RuleActions.None with { Outputs = [output], Cameras = [camera], Recipients = [new RuleRecipient(contact, true, false, false)] },
        };
        var id = await AddAsync(service, draft);
        _refs.Inputs[input] = _refs.Inputs[input] with { DeviceDeleted = true };
        _refs.Outputs[output] = _refs.Outputs[output] with { DeviceDeleted = true };
        _refs.Cameras[camera] = _refs.Cameras[camera] with { Deleted = true };
        _refs.Contacts[contact] = _refs.Contacts[contact] with { Deleted = true };

        // Luật đang có: tắt, đổi ưu tiên vẫn được; luật hiện "Cần xem lại"
        Assert.True((await service.SaveAsync(id, 1, draft with { Enabled = false }, Manager, default)).Succeeded);
        Assert.True((await service.UpdateManyAsync([id], new AlarmRulePatch(Priority: 4), Manager, default)).Succeeded);
        Assert.Equal(4, service.Review(service.State.Rules[id].Settings).Warnings.Count);

        // Luật mới: không thêm được tham chiếu đã xoá
        var again = await service.SaveAsync(null, 0, draft with { Name = "Khác" }, Manager, default);
        Assert.Equal(
            [RuleIssue.InputNotFound, RuleIssue.OutputNotFound, RuleIssue.CameraNotFound, RuleIssue.RecipientNotFound], again.Problems.Select(p => p.Problem.Issue));
    }

    [Fact]
    public async Task Creating_for_many_inputs_makes_one_rule_each()
    {
        var service = await LoadedAsync();
        var a = _refs.AddInput("Kho 1", "DI0");
        var b = _refs.AddInput("Kho 2", "DI0");
        var template = RuleRulesTests.Rule(default, "bỏ qua") with { Priority = 3, Condition = ArmCondition.Always };

        var result = await service.CreateForInputsAsync(template, [a, b], Manager, default);

        Assert.True(result.Succeeded);
        var rows = result.Ids.Select(id => service.State.Rules[id]).ToList();
        Assert.Equal([(a, "AL_DI0"), (b, "AL_Kho 2_DI0")], rows.Select(r => (r.Settings.Input, r.Settings.Name)));
        Assert.All(rows, r => Assert.Equal((3, ArmCondition.Always), (r.Settings.Priority, r.Settings.Condition)));
        Assert.Equal("AL_DI0 (Kho 1 / DI0), AL_Kho 2_DI0 (Kho 2 / DI0)", Assert.Single(_audited).Entry.Detail);
    }

    [Fact]
    public async Task Copying_goes_only_to_inputs_without_rules_and_is_all_or_nothing()
    {
        var service = await LoadedAsync();
        var source = _refs.AddInput("Kho", "DI0");
        var target = _refs.AddInput("Kho", "DI1", 1);
        var id = await AddAsync(service, RuleRulesTests.Rule(source, "AL_Gốc") with { Priority = 4 });
        var writes = _store.Saved.Count;

        var result = await service.CopyAsync(id, [target, source, target, new InputRef(Guid.NewGuid(), 0)], Manager, default);
        Assert.Equal([(1, RuleIssue.InputHasRule), (2, RuleIssue.InputHasRule), (3, RuleIssue.InputNotFound)], result.Problems.Select(p => (p.Position, p.Problem.Issue)));
        Assert.Equal(writes, _store.Saved.Count);
        Assert.Empty(service.State.RulesOf(target));

        Assert.Equal(RuleIssue.NotFound, Only(await service.CopyAsync(Guid.NewGuid(), [target], Manager, default)));
        var copied = await service.CopyAsync(id, [target], Manager, default);
        var row = service.State.Rules[Assert.Single(copied.Ids)];
        Assert.Equal((target, "AL_DI1", 4, 1L), (row.Settings.Input, row.Settings.Name, row.Settings.Priority, row.Revision));
        Assert.Equal("AL_Gốc → AL_DI1 (Kho / DI1)", _audited[^1].Entry.Detail);
    }

    [Fact]
    public async Task Creating_for_inputs_needs_the_device_catalog_to_name_the_rules()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        _refs.Loaded = false;

        Assert.Equal(RuleIssue.SourceUnavailable, Only(await service.CreateForInputsAsync(RuleRulesTests.Rule(input), [input], Manager, default)));
        _refs.Loaded = true;
        _refs.Inputs[input] = _refs.Inputs[input] with { DeviceDeleted = true };
        Assert.Equal(RuleIssue.InputNotFound, Only(await service.CreateForInputsAsync(RuleRulesTests.Rule(input), [input], Manager, default)));
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Previewed_names_are_the_names_that_will_be_given()
    {
        var service = await LoadedAsync();
        var first = _refs.AddInput("Kho 1", "Cửa");
        var second = _refs.AddInput("Kho 2", "Cửa");
        var third = _refs.AddInput("Kho 3", "cửa");
        var deleted = _refs.AddInput("Kho 4", "Cửa");
        _refs.Inputs[deleted] = _refs.Inputs[deleted] with { DeviceDeleted = true };
        var covered = _refs.AddInput("Kho 5", "Cửa");
        var id = await AddAsync(service, RuleRulesTests.Rule(covered, "AL_Cửa"));

        // Trùng với luật đang có và trùng nhau trong cùng lô; chọn hai lần, đã có luật, đã xoá, không còn ⇒ chưa có tên
        var names = service.PreviewNames([first, second, third, first, covered, deleted, new InputRef(Guid.NewGuid(), 0)]);
        Assert.Equal(["AL_Kho 1_Cửa", "AL_Kho 2_Cửa", "AL_Kho 3_cửa", null, null, null, null], names);

        var created = await service.CopyAsync(id, [first, second, third], Manager, default);
        Assert.Equal(names.Take(3), created.Ids.Select(i => service.State.Rules[i].Settings.Name));
        _refs.Loaded = false;
        Assert.Equal([null], service.PreviewNames([_refs.AddInput("Kho 6", "Cửa")]));
    }

    [Fact]
    public async Task References_are_the_ones_used_to_check_rules()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho 1", "Cửa");
        var contact = _refs.AddContact("An");

        Assert.Equal("Cửa", service.References.Input(input).Value!.ChannelName);
        Assert.Equal("An", service.References.Contact(contact).Value!.Name);
        Assert.Equal(LookupState.Missing, service.References.Camera(Guid.NewGuid()).State);
        _refs.Loaded = false;
        Assert.Equal(LookupState.Unknown, service.References.Input(input).State);
    }

    [Fact]
    public async Task Bulk_edit_is_all_or_nothing_and_checks_new_recipients()
    {
        var service = await LoadedAsync();
        var a = await AddAsync(service, RuleRulesTests.Rule(_refs.AddInput("Kho", "DI0"), "A"));
        var b = await AddAsync(service, RuleRulesTests.Rule(_refs.AddInput("Kho", "DI1"), "B") with { Priority = 4 });
        var contact = _refs.AddContact("An");
        var recipient = new RuleRecipient(contact, false, true, false);

        var missing = await service.UpdateManyAsync([a, Guid.NewGuid()], new AlarmRulePatch(Enabled: false), Manager, default);
        Assert.Equal((1, RuleIssue.NotFound), (Assert.Single(missing.Problems).Position, missing.Problems[0].Problem.Issue));
        Assert.True(service.State.Rules[a].Settings.Enabled);
        Assert.Equal(RuleIssue.RecipientNotFound, Only(await service.UpdateManyAsync(
            [a], new AlarmRulePatch(AddRecipients: [new RuleRecipient(Guid.NewGuid(), true, false, false)]), Manager, default)));
        Assert.Equal(RuleIssue.PriorityInvalid, Only(await service.UpdateManyAsync([a], new AlarmRulePatch(Priority: 7), Manager, default)));

        Assert.True((await service.UpdateManyAsync([a, b], new AlarmRulePatch(Priority: 4, AddRecipients: [recipient]), Manager, default)).Succeeded);
        Assert.All([a, b], id => Assert.Equal(
            (4, recipient, 2L), (service.State.Rules[id].Settings.Priority, Assert.Single(service.State.Rules[id].Settings.Actions.Recipients), service.State.Rules[id].Revision)));
        Assert.Equal("A (Kho / DI0), B (Kho / DI1) · đổi ưu tiên, đổi người nhận", _audited[^1].Entry.Detail);

        Assert.True((await service.UpdateManyAsync([a, b], new AlarmRulePatch(Enabled: false, RemoveRecipients: [contact]), Manager, default)).Succeeded);
        Assert.Empty(service.State.RulesUsingContact(contact));
        Assert.EndsWith(" · tắt, đổi người nhận", _audited[^1].Entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_is_permanent_and_all_or_nothing()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var id = await AddAsync(service, RuleRulesTests.Rule(input));
        Assert.False((await service.DeleteAsync([id, Guid.NewGuid()], Manager, default)).Succeeded);
        Assert.Single(service.State.Rules);

        Assert.True((await service.DeleteAsync([id, id], Manager, default)).Succeeded);

        Assert.Empty(service.State.Rules);
        Assert.Equal(id, Assert.Single(_store.Saved[^1].Changes.Removed).Id);
        Assert.Equal("AL_Cửa (Kho / DI0)", _audited[^1].Entry.Detail);
        Assert.Equal(RuleIssue.NotFound, Only(await service.DeleteAsync([id], Manager, default)));
        await AddAsync(service, RuleRulesTests.Rule(input));   // tên dùng lại được
    }

    [Fact]
    public async Task Usage_queries_find_rules_by_device_output_camera_and_contact()
    {
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var output = _refs.AddOutput("Tủ còi", "DO0");
        var camera = _refs.AddCamera("Cam");
        var contact = _refs.AddContact("An");
        var id = await AddAsync(service, RuleRulesTests.Rule(input) with
        {
            Actions = RuleActions.None with { Outputs = [output], Cameras = [camera], Recipients = [new RuleRecipient(contact, true, false, false)] },
        });
        await AddAsync(service, RuleRulesTests.Rule(_refs.AddInput("Khác", "DI0"), "Khác"));
        var state = service.State;

        Assert.All(
            [state.RulesOf(input), state.RulesUsing(output), state.RulesUsingDevice(input.DeviceId), state.RulesUsingDevice(output.DeviceId),
                state.RulesUsingCamera(camera), state.RulesUsingContact(contact)],
            rules => Assert.Equal(id, Assert.Single(rules).Id));
        Assert.Empty(state.RulesUsingDevice(Guid.NewGuid()));
    }

    [Fact]
    public async Task Suggested_name_avoids_existing_rules()
    {
        var service = await LoadedAsync();
        var first = _refs.AddInput("Kho", "DI0");
        Assert.Equal("AL_DI0", service.SuggestName(first));
        await AddAsync(service, RuleRulesTests.Rule(first, "al_di0"));

        Assert.Equal("AL_Kho_DI0", service.SuggestName(first));
    }

    [Fact]
    public async Task Store_conflict_reloads_and_returns_the_problem()
    {
        var service = await LoadedAsync();
        _store.NextProblem = new RuleProblem(RuleIssue.NameDuplicate, RuleField.Name);
        var loads = _store.Loads;

        Assert.Equal(RuleIssue.NameDuplicate, Only(await service.SaveAsync(null, 0, RuleRulesTests.Rule(_refs.AddInput("Kho", "DI0")), Manager, default)));

        Assert.Equal(loads + 1, _store.Loads);
        Assert.Empty(service.State.Rules);
        Assert.Empty(_audited);
    }

    [Fact]
    public async Task Store_failure_leaves_memory_unchanged_and_the_next_write_reloads_first()
    {
        var service = await LoadedAsync();
        var draft = RuleRulesTests.Rule(_refs.AddInput("Kho", "DI0"));
        _store.NextFailure = new TimeoutException("mất kết nối lúc commit");
        await Assert.ThrowsAsync<TimeoutException>(() => service.SaveAsync(null, 0, draft, Manager, default));
        Assert.Empty(service.State.Rules);
        Assert.Empty(_audited);
        var loads = _store.Loads;

        // Lần trước thật ra đã lưu (chỉ mất phản hồi): lần ghi sau đọc lại nên thấy trùng tên, không thêm bản thứ hai
        _store.Current = RuleCatalogState.Create([new AlarmRuleRow(Guid.NewGuid(), 1, RuleRules.Normalize(draft))]);
        Assert.Equal(RuleIssue.NameDuplicate, Only(await service.SaveAsync(null, 0, draft, Manager, default)));
        Assert.Equal(loads + 1, _store.Loads);
    }

    [Fact]
    public async Task Failed_reload_after_a_conflict_is_reported_and_retried_before_the_next_write()
    {
        var warnings = new List<string>();
        var service = new RuleCatalogService(_store, _refs, _refs, _refs, warning: (context, _) => warnings.Add(context));
        await service.ReloadAsync(default);
        var draft = RuleRulesTests.Rule(_refs.AddInput("Kho", "DI0"));
        _store.NextProblem = new RuleProblem(RuleIssue.ModifiedElsewhere);
        _store.LoadFailure = new TimeoutException();

        Assert.Equal(RuleIssue.ModifiedElsewhere, Only(await service.SaveAsync(null, 0, draft, Manager, default)));
        Assert.Equal(["Đọc lại danh mục luật cảnh báo sau xung đột"], warnings);
        await Assert.ThrowsAsync<TimeoutException>(() => service.SaveAsync(null, 0, draft, Manager, default));
        _store.LoadFailure = null;
        Assert.True((await service.SaveAsync(null, 0, draft, Manager, default)).Succeeded);
    }

    [Fact]
    public async Task Failed_requested_reload_makes_the_next_write_reload_first()
    {
        // LCB-03: xoá kênh xong yêu cầu đọc lại mà CSDL lỗi ⇒ bản nhớ có thể còn luật đã mất
        var service = await LoadedAsync();
        var input = _refs.AddInput("Kho", "DI0");
        var id = await AddAsync(service, RuleRulesTests.Rule(input));
        _store.Current = RuleCatalogState.Empty;
        _store.LoadFailure = new TimeoutException();
        await Assert.ThrowsAsync<TimeoutException>(() => service.ReloadAsync(default));
        Assert.True(service.IsLoaded);
        _store.LoadFailure = null;

        Assert.Equal(RuleIssue.NotFound, Only(await service.SaveAsync(id, 1, RuleRulesTests.Rule(input, "Mới"), Manager, default)));
        Assert.Empty(service.State.Rules);
    }

    [Fact]
    public async Task Cancelled_wait_does_not_release_the_gate_for_others()
    {
        var service = await LoadedAsync();
        var draft = RuleRulesTests.Rule(_refs.AddInput("Kho", "DI0"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SaveAsync(null, 0, draft, Manager, new CancellationToken(canceled: true)));
        Assert.True((await service.SaveAsync(null, 0, draft, Manager, default)).Succeeded);
    }

    private static RuleIssue Only(CatalogWriteResult<RuleProblem> result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem.Issue;
    }

    private static async Task<Guid> AddAsync(RuleCatalogService service, AlarmRuleDraft draft)
    {
        var result = await service.SaveAsync(null, 0, draft, Manager, default);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private RuleCatalogService NewService() => new(_store, _refs, _refs, _refs, (login, entry) => _audited.Add((login, entry)));

    private async Task<RuleCatalogService> LoadedAsync()
    {
        var service = NewService();
        await service.ReloadAsync(default);
        return service;
    }
}
