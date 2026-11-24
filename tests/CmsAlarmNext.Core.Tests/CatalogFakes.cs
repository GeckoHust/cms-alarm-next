using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;

namespace CmsAlarmNext.Core.Tests;

/// <summary>Nơi lưu giả dùng chung cho danh mục luật và danh bạ: ghi lại từng lần lưu, giả lỗi nghiệp vụ / lỗi hạ tầng / lỗi đọc.</summary>
internal abstract class FakeCatalogStore<TState, TChanges, TProblem>(TState empty) : ICatalogStore<TState, TChanges, TProblem>
    where TState : class
    where TChanges : class
    where TProblem : class
{
    public TState Current { get; set; } = empty;

    public List<(TChanges Changes, string Login, IReadOnlyList<CatalogAuditEntry> Audit)> Saved { get; } = [];

    public int Loads { get; private set; }

    public TProblem? NextProblem { get; set; }

    public Exception? NextFailure { get; set; }

    public Exception? LoadFailure { get; set; }

    public string Name => "fake";

    public Task<TState> LoadAsync(CancellationToken cancellationToken)
    {
        Loads++;
        return LoadFailure is null ? Task.FromResult(Current) : Task.FromException<TState>(LoadFailure);
    }

    public Task<TProblem?> SaveAsync(TChanges changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        if (NextFailure is { } failure)
        {
            NextFailure = null;
            return Task.FromException<TProblem?>(failure);
        }

        if (NextProblem is { } problem)
        {
            NextProblem = null;
            return Task.FromResult<TProblem?>(problem);
        }

        Saved.Add((changes, actorLogin, audit));
        Current = Apply(Current, changes);
        return Task.FromResult<TProblem?>(null);
    }

    protected abstract TState Apply(TState state, TChanges changes);
}

internal sealed class FakeContactStore() : FakeCatalogStore<ContactCatalogState, ContactChangeSet, ContactProblem>(ContactCatalogState.Empty), IContactStore
{
    protected override ContactCatalogState Apply(ContactCatalogState state, ContactChangeSet changes) => ContactCatalogState.Create(
        state.Contacts.SetItems(changes.Added.Concat(changes.Changed.Select(c => c.New)).Select(c => KeyValuePair.Create(c.Id, c))).Values);
}

internal sealed class FakeRuleStore() : FakeCatalogStore<RuleCatalogState, RuleChangeSet, RuleProblem>(RuleCatalogState.Empty), IRuleStore
{
    protected override RuleCatalogState Apply(RuleCatalogState state, RuleChangeSet changes) => RuleCatalogState.Create(
        state.Rules.RemoveRange(changes.Removed.Select(r => r.Id))
            .SetItems(changes.Added.Concat(changes.Changed.Select(c => c.New)).Select(r => KeyValuePair.Create(r.Id, r))).Values);
}

internal sealed class FakeContactUsage : IContactUsage
{
    public bool Loaded { get; set; } = true;

    public Dictionary<Guid, int> Rules { get; } = [];

    public int? CountRules(Guid contactId) => Loaded ? Rules.GetValueOrDefault(contactId) : null;
}

/// <summary>Danh mục thiết bị / camera / danh bạ giả. <see cref="Loaded"/> false = chưa nạp ⇒ "chưa rõ".</summary>
internal sealed class FakeReferences : IPointDirectory, ICameraDirectory, IContactDirectory
{
    public bool Loaded { get; set; } = true;

    public Dictionary<InputRef, PointInfo> Inputs { get; } = [];

    public Dictionary<OutputRef, PointInfo> Outputs { get; } = [];

    public Dictionary<Guid, CameraInfo> Cameras { get; } = [];

    public Dictionary<Guid, ContactInfo> Contacts { get; } = [];

    public InputRef AddInput(string device, string channel, int index = 0, Guid? deviceId = null)
    {
        var input = new InputRef(deviceId ?? Guid.NewGuid(), index);
        Inputs[input] = Point(device, channel);
        return input;
    }

    public OutputRef AddOutput(string device, string channel)
    {
        var output = new OutputRef(Guid.NewGuid(), 0);
        Outputs[output] = Point(device, channel);
        return output;
    }

    public Guid AddCamera(string name)
    {
        var id = Guid.NewGuid();
        Cameras[id] = new CameraInfo(name, true, false);
        return id;
    }

    public Guid AddContact(string name)
    {
        var id = Guid.NewGuid();
        Contacts[id] = new ContactInfo(name, true, false, true, true, true);
        return id;
    }

    public RuleReferences ToReferences() => new(FindInput, FindOutput, FindCamera, FindContact);

    public Lookup<PointInfo> FindInput(InputRef input) => Find(Inputs, input);

    public Lookup<PointInfo> FindOutput(OutputRef output) => Find(Outputs, output);

    public Lookup<CameraInfo> FindCamera(Guid cameraId) => Find(Cameras, cameraId);

    public Lookup<ContactInfo> FindContact(Guid contactId) => Find(Contacts, contactId);

    private static PointInfo Point(string device, string channel) => new(device, channel, null, true, false);

    private Lookup<TValue> Find<TKey, TValue>(Dictionary<TKey, TValue> items, TKey key)
        where TKey : notnull
        where TValue : class =>
        !Loaded ? Lookup<TValue>.Unknown : items.TryGetValue(key, out var value) ? Lookup<TValue>.Found(value) : Lookup<TValue>.Missing;
}

internal static class CatalogActors
{
    public static CatalogActor With(string login, string permission) =>
        new(login, PermissionSet.FromRoles([new RoleGrant("Vai trò", false, [permission])]));
}
