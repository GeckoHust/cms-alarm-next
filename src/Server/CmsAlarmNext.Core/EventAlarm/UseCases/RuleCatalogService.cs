using System.Globalization;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;

namespace CmsAlarmNext.Core.EventAlarm.UseCases;

/// <summary>
/// Danh mục luật cảnh báo (kế hoạch luật cảnh báo mục 3), dùng chung cho CSDL và chế độ mẫu. Mỗi luật một đầu vào. Tham chiếu chưa biết có hay không (danh mục chưa nạp) thì
/// để khoá ngoại ở CSDL quyết định, không coi là "không có".
/// </summary>
public sealed class RuleCatalogService : CatalogService<RuleCatalogState, RuleChangeSet, RuleProblem>
{
    private readonly IPointDirectory _points;
    private readonly RuleReferences _references;

    public RuleCatalogService(
        IRuleStore store,
        IPointDirectory points,
        ICameraDirectory cameras,
        IContactDirectory contacts,
        Action<string, CatalogAuditEntry>? audited = null,
        Action<string, Exception>? warning = null)
        : base(store, RuleCatalogState.Empty, Permissions.RulesManage, "danh mục luật cảnh báo", audited, warning)
    {
        ArgumentNullException.ThrowIfNull(cameras);
        ArgumentNullException.ThrowIfNull(contacts);
        _points = points ?? throw new ArgumentNullException(nameof(points));
        _references = new RuleReferences(points.FindInput, points.FindOutput, cameras.FindCamera, contacts.FindContact);
    }

    protected override RuleProblem PermissionDenied { get; } = new(RuleIssue.PermissionDenied);

    protected override RuleProblem SourceUnavailable { get; } = new(RuleIssue.SourceUnavailable);

    /// <summary>Tra kênh, camera, người nhận (trả ngay từ bộ nhớ).</summary>
    public RuleReferences References => _references;

    /// <summary>"Cần xem lại" của một luật, theo danh mục thiết bị / camera / danh bạ hiện tại.</summary>
    public RuleReview Review(AlarmRuleDraft rule) => RuleWarnings.Review(rule, _references);

    /// <summary>Tên gợi ý cho luật mới của một đầu vào; null = chưa biết tên kênh.</summary>
    public string? SuggestName(InputRef input) =>
        _points.FindInput(input).Value is { } point ? RuleRules.SuggestName(point.DeviceName, point.ChannelName, NameKeys(State).ContainsName) : null;

    /// <summary>
    /// Tên sẽ đặt nếu tạo / sao chép cho các đầu vào này ngay lúc này (cùng cách với <see cref="CreateForInputsAsync"/>); null = chưa biết tên kênh, đầu vào không còn, hoặc đã có
    /// luật.
    /// </summary>
    public IReadOnlyList<string?> PreviewNames(IReadOnlyList<InputRef> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var state = State;
        var names = NameKeys(state);
        var covered = state.Rules.Values.Select(r => r.Settings.Input).ToHashSet();
        var result = new List<string?>(inputs.Count);
        foreach (var input in inputs)
        {
            if (_points.FindInput(input).Value is not { DeviceDeleted: false } point || !covered.Add(input))
            {
                result.Add(null);
                continue;
            }

            var name = RuleRules.SuggestName(point.DeviceName, point.ChannelName, names.ContainsName);
            names.Add(RuleRules.NameKey(name));
            result.Add(name);
        }

        return result;
    }

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa, kèm <paramref name="expectedRevision"/>.</summary>
    public Task<CatalogWriteResult<RuleProblem>> SaveAsync(
        Guid? id, long expectedRevision, AlarmRuleDraft draft, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var normalized = RuleRules.Normalize(draft);
        return RunAsync(actor, state => id is { } existing ? Update(state, existing, expectedRevision, normalized) : Create(state, normalized), cancellationToken);
    }

    /// <summary>
    /// Tạo mỗi đầu vào một luật cùng nội dung <paramref name="template"/> (tên và đầu vào của mẫu bị bỏ qua, tên tự đặt). Đầu vào đã có luật ⇒ lỗi. Một dòng lỗi ⇒ không tạo gì.
    /// </summary>
    public Task<CatalogWriteResult<RuleProblem>> CreateForInputsAsync(
        AlarmRuleDraft template, IReadOnlyList<InputRef> inputs, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(inputs);
        return RunAsync(actor, state => CreateForInputs(state, template, inputs, "rules_created", "Tạo luật cho nhiều đầu vào", string.Empty), cancellationToken);
    }

    /// <summary>Sao chép luật sang các đầu vào <b>chưa có luật</b> (như CMS cũ, kể cả thiết bị khác). Một dòng lỗi ⇒ không tạo gì.</summary>
    public Task<CatalogWriteResult<RuleProblem>> CopyAsync(
        Guid sourceId, IReadOnlyList<InputRef> inputs, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return RunAsync(actor, state => state.Rules.TryGetValue(sourceId, out var source)
            ? CreateForInputs(state, source.Settings, inputs, "rules_copied", "Sao chép luật", source.Settings.Name + " → ")
            : Failed(new RuleProblem(RuleIssue.NotFound)), cancellationToken);
    }

    public Task<CatalogWriteResult<RuleProblem>> UpdateManyAsync(
        IReadOnlyList<Guid> ids, AlarmRulePatch patch, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(patch);
        return RunAsync(actor, state => Patch(state, ids, patch), cancellationToken);
    }

    /// <summary>Xoá hẳn (như CMS cũ).</summary>
    public Task<CatalogWriteResult<RuleProblem>> DeleteAsync(IReadOnlyList<Guid> ids, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => Delete(state, ids), cancellationToken);
    }

    protected override RuleChangeSet? Diff(RuleCatalogState before, RuleCatalogState after) =>
        RuleChangeSet.Diff(before, after) is { IsEmpty: false } changes ? changes : null;

    // ───────────── Luật (hàm trên trạng thái)

    private Applied Create(RuleCatalogState state, AlarmRuleDraft draft)
    {
        var problems = Check(draft, previous: null, NameKeys(state));
        if (problems.Count > 0)
        {
            return Failed([.. problems.Select(p => (0, p))]);
        }

        var row = new AlarmRuleRow(Guid.NewGuid(), 1, draft);
        return new Applied(state with { Rules = state.Rules.Add(row.Id, row) }, [row.Id],
            [new CatalogAuditEntry("rule_created", "Thêm luật", Describe(draft))], []);
    }

    private Applied Update(RuleCatalogState state, Guid id, long expectedRevision, AlarmRuleDraft draft)
    {
        if (!state.Rules.TryGetValue(id, out var row))
        {
            return Failed(new RuleProblem(RuleIssue.NotFound));
        }

        if (row.Revision != expectedRevision)
        {
            return Failed(new RuleProblem(RuleIssue.ModifiedElsewhere));
        }

        var problems = Check(draft, row.Settings, NameKeys(state, except: id));
        if (problems.Count > 0)
        {
            return Failed([.. problems.Select(p => (0, p))]);
        }

        var updated = row with { Settings = draft };
        if (updated != row)
        {
            updated = updated with { Revision = row.Revision + 1 };
        }

        var name = row.Settings.Name == draft.Name ? string.Empty : row.Settings.Name + " → ";
        return new Applied(state with { Rules = state.Rules.SetItem(id, updated) }, [id],
            [new CatalogAuditEntry("rule_updated", "Sửa luật", name + Describe(draft) + ChangeDetail(row.Settings, draft))], []);
    }

    private Applied CreateForInputs(
        RuleCatalogState state, AlarmRuleDraft template, IReadOnlyList<InputRef> inputs, string code, string text, string detailPrefix)
    {
        var names = NameKeys(state);
        var covered = state.Rules.Values.Select(r => r.Settings.Input).ToHashSet();
        var problems = new List<(int, RuleProblem)>();
        var rules = state.Rules.ToBuilder();
        var added = new List<AlarmRuleRow>();
        for (var i = 0; i < inputs.Count; i++)
        {
            var lookup = _points.FindInput(inputs[i]);
            if (lookup.State == LookupState.Unknown)
            {
                // Chưa biết tên kênh thì không đặt được tên luật
                problems.Add((i, SourceUnavailable));
                continue;
            }

            if (lookup.Value is not { } point)
            {
                problems.Add((i, new RuleProblem(RuleIssue.InputNotFound, RuleField.Input)));
                continue;
            }

            if (!covered.Add(inputs[i]))
            {
                problems.Add((i, new RuleProblem(RuleIssue.InputHasRule, RuleField.Input)));
                continue;
            }

            var draft = RuleRules.Normalize(template with
            {
                Name = RuleRules.SuggestName(point.DeviceName, point.ChannelName, names.ContainsName),
                Input = inputs[i],
            });
            var found = Check(draft, previous: null, names);
            if (found.Count > 0)
            {
                problems.AddRange(found.Select(p => (i, p)));
                continue;
            }

            var row = new AlarmRuleRow(Guid.NewGuid(), 1, draft);
            names.Add(RuleRules.NameKey(draft.Name));
            rules[row.Id] = row;
            added.Add(row);
        }

        return problems.Count > 0
            ? Failed(problems)
            : new Applied(state with { Rules = rules.ToImmutable() }, [.. added.Select(r => r.Id)],
                [new CatalogAuditEntry(code, text, detailPrefix + Summary(added.Select(r => r.Settings)))], []);
    }

    private Applied Patch(RuleCatalogState state, IReadOnlyList<Guid> ids, AlarmRulePatch patch)
    {
        var problems = new List<(int, RuleProblem)>();
        var rules = state.Rules.ToBuilder();
        var touched = new List<AlarmRuleDraft>();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!state.Rules.TryGetValue(ids[i], out var row))
            {
                problems.Add((i, new RuleProblem(RuleIssue.NotFound)));
                continue;
            }

            var draft = RuleRules.Apply(row.Settings, patch);
            var found = Check(draft, row.Settings, names: null);
            if (found.Count > 0)
            {
                problems.AddRange(found.Select(p => (i, p)));
            }
            else if (draft != row.Settings)
            {
                rules[row.Id] = row with { Settings = draft, Revision = row.Revision + 1 };
                touched.Add(draft);
            }
        }

        return problems.Count > 0
            ? Failed(problems)
            : new Applied(state with { Rules = rules.ToImmutable() }, [.. ids],
                [new CatalogAuditEntry("rules_updated", "Sửa hàng loạt luật", Summary(touched) + PatchDetail(patch))], []);
    }

    private Applied Delete(RuleCatalogState state, IReadOnlyList<Guid> ids)
    {
        var problems = new List<(int, RuleProblem)>();
        var removed = new List<AlarmRuleDraft>();
        var rules = state.Rules.ToBuilder();
        for (var i = 0; i < ids.Count; i++)
        {
            if (!state.Rules.TryGetValue(ids[i], out var row))
            {
                problems.Add((i, new RuleProblem(RuleIssue.NotFound)));
            }
            else if (rules.Remove(ids[i]))
            {
                removed.Add(row.Settings);
            }
        }

        return problems.Count > 0
            ? Failed(problems)
            : new Applied(state with { Rules = rules.ToImmutable() }, [.. ids],
                [new CatalogAuditEntry("rules_deleted", "Xoá luật", Summary(removed))], []);
    }

    /// <param name="previous">
    /// Cấu hình đang lưu: tham chiếu đã có sẵn trong luật mà nay đã xoá mềm thì giữ được (luật hiện "Cần xem lại"), chỉ chặn <b>thêm mới</b> tham chiếu đã xoá.
    /// </param>
    /// <param name="names">Tên đã dùng; null = không xét trùng tên (tên không đổi).</param>
    private List<RuleProblem> Check(AlarmRuleDraft draft, AlarmRuleDraft? previous, NameSet? names)
    {
        var problems = RuleRules.Validate(draft).ToList();
        if (names?.ContainsName(draft.Name) == true)
        {
            problems.Add(new RuleProblem(RuleIssue.NameDuplicate, RuleField.Name));
        }

        var (before, after) = (previous?.Actions, draft.Actions);
        if (!problems.Any(p => p.Field == RuleField.Input)
            && IsUnusable(_references.Input(draft.Input), p => p.DeviceDeleted, known: previous?.Input == draft.Input))
        {
            problems.Add(new RuleProblem(RuleIssue.InputNotFound, RuleField.Input));
        }

        if (after.Outputs.Any(o => IsUnusable(_references.Output(o), p => p.DeviceDeleted, before?.Outputs.Contains(o) == true)))
        {
            problems.Add(new RuleProblem(RuleIssue.OutputNotFound, RuleField.Outputs));
        }

        if (after.Cameras.Any(c => IsUnusable(_references.Camera(c), i => i.Deleted, before?.Cameras.Contains(c) == true)))
        {
            problems.Add(new RuleProblem(RuleIssue.CameraNotFound, RuleField.Cameras));
        }

        if (after.Recipients.Any(r => IsUnusable(_references.Contact(r.ContactId), i => i.Deleted, before?.Recipients.Any(x => x.ContactId == r.ContactId) == true)))
        {
            problems.Add(new RuleProblem(RuleIssue.RecipientNotFound, RuleField.Recipients));
        }

        return problems;
    }

    private static bool IsUnusable<T>(Lookup<T> lookup, Func<T, bool> isDeleted, bool known)
        where T : class => lookup.State == LookupState.Missing || (!known && lookup.Value is { } value && isDeleted(value));

    private static NameSet NameKeys(RuleCatalogState state, Guid? except = null) =>
        new(state.Rules.Values.Where(r => r.Id != except).Select(r => RuleRules.NameKey(r.Settings.Name)));

    // ───────────── Chữ cho nhật ký thao tác

    /// <summary>"AL_Cửa kho (Kho 1 / DI0)" — chưa biết tên kênh thì ghi số kênh.</summary>
    private string Describe(AlarmRuleDraft draft)
    {
        var point = _points.FindInput(draft.Input).Value;
        return point is null
            ? string.Create(CultureInfo.InvariantCulture, $"{draft.Name} (DI{draft.Input.Index})")
            : $"{draft.Name} ({point.DeviceName} / {point.ChannelName})";
    }

    private string Summary(IEnumerable<AlarmRuleDraft> drafts)
    {
        var list = drafts.ToList();
        return string.Join(", ", list.Take(5).Select(Describe))
            + (list.Count > 5 ? string.Create(CultureInfo.InvariantCulture, $" và {list.Count - 5} luật khác") : string.Empty);
    }

    private static string ChangeDetail(AlarmRuleDraft before, AlarmRuleDraft after)
    {
        var parts = RuleRules.ChangedFields(before, after).Where(f => f != RuleField.Name)
            .Select(f => f == RuleField.Enabled ? (after.Enabled ? "bật" : "tắt") : "đổi " + FieldText(f)).ToList();
        return parts.Count == 0 ? string.Empty : " · " + string.Join(", ", parts);
    }

    private static string PatchDetail(AlarmRulePatch patch)
    {
        var parts = new List<string>();
        if (patch.Enabled is { } enabled)
        {
            parts.Add(enabled ? "bật" : "tắt");
        }

        void Add(bool changed, RuleField field)
        {
            if (changed)
            {
                parts.Add("đổi " + FieldText(field));
            }
        }

        Add(patch.Priority is not null, RuleField.Priority);
        Add(patch.Condition is not null, RuleField.Condition);
        Add(patch.RearmSeconds is not null, RuleField.Rearm);
        Add(patch.Active is not null, RuleField.ActiveTime);
        Add(patch.AddRecipients is { Count: > 0 } || patch.RemoveRecipients is { Count: > 0 }, RuleField.Recipients);
        return parts.Count == 0 ? string.Empty : " · " + string.Join(", ", parts);
    }

    private static string FieldText(RuleField field) => field switch
    {
        RuleField.Name => "tên",
        RuleField.Input => "đầu vào",
        RuleField.Priority => "ưu tiên",
        RuleField.Enabled => "bật / tắt",
        RuleField.Condition => "điều kiện ARM",
        RuleField.Rearm => "thời gian tối thiểu giữa hai lần",
        RuleField.ActiveTime => "thời gian có hiệu lực",
        RuleField.Map => "bản đồ",
        RuleField.Sound => "âm thanh",
        RuleField.Cameras => "camera",
        RuleField.Preset => "preset",
        RuleField.Tour => "tour",
        RuleField.Outputs => "output",
        RuleField.OutputTime => "thời gian output",
        RuleField.Recipients => "người nhận",
        _ => "ghi chú",
    };

    private sealed class NameSet(IEnumerable<string> keys)
    {
        private readonly HashSet<string> _keys = new(keys, StringComparer.Ordinal);

        public bool ContainsName(string name) => _keys.Contains(RuleRules.NameKey(name));

        public void Add(string key) => _keys.Add(key);
    }
}
