using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;
using CmsAlarmNext.Core.Notification.UseCases;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Notification;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.EventAlarm;

/// <summary>
/// Danh mục luật cảnh báo và danh bạ của tiến trình Server (LCB-03): dựng hai danh mục trên nơi lưu đã chọn, nối với thiết bị / camera, nạp ở nền, và trả lời danh mục thiết bị
/// về luật dùng kênh. Không chứa luật nghiệp vụ — luật ở <see cref="RuleCatalogService"/>, <see cref="ContactCatalogService"/>.
/// </summary>
internal sealed class AlarmCatalogs : IDeviceRuleUsage, IAsyncDisposable
{
    private readonly IUiErrorReporter _errors;
    private readonly MemoryRuleStore? _memoryRules;
    private readonly CatalogLoader _ruleLoader;
    private readonly CatalogLoader _contactLoader;

    /// <param name="ruleStore">null = bộ nhớ (chế độ mẫu), nạp xong ngay.</param>
    /// <param name="contactStore">null = bộ nhớ (chế độ mẫu), nạp xong ngay.</param>
    /// <param name="audited">Gọi sau khi đã lưu — để hiện lên trang Nhật ký thao tác.</param>
    public AlarmCatalogs(
        IRuleStore? ruleStore,
        IContactStore? contactStore,
        IPointDirectory points,
        ICameraDirectory cameras,
        Action<string, CatalogAuditEntry> audited,
        IUiErrorReporter errors,
        TimeProvider time)
    {
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
        if (ruleStore is null)
        {
            ruleStore = _memoryRules = new MemoryRuleStore(RuleCatalogState.Empty);
        }

        var memoryContacts = contactStore is null;
        contactStore ??= new MemoryContactStore(ContactCatalogState.Empty);
        Contacts = new ContactCatalogService(contactStore, new RuleContactUsage(() => Rules), audited, errors.Report);
        Rules = new RuleCatalogService(ruleStore, points, cameras, new RuleContactDirectory(Contacts), audited, errors.Report);
        _ruleLoader = new CatalogLoader($"Đọc danh mục luật cảnh báo từ {ruleStore.Name}", Rules.ReloadAsync, errors, time);
        _contactLoader = new CatalogLoader($"Đọc danh bạ từ {contactStore.Name}", Contacts.ReloadAsync, errors, time);

        // Nơi lưu trong bộ nhớ: nạp xong ngay, trang mở ra là có dữ liệu
        if (_memoryRules is not null)
        {
            Rules.ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        if (memoryContacts)
        {
            Contacts.ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    public RuleCatalogService Rules { get; }

    public ContactCatalogService Contacts { get; }

    /// <summary>Nạp hai danh mục ở nền.</summary>
    public void Start()
    {
        _contactLoader.Start();
        _ruleLoader.Start();
    }

    public async ValueTask DisposeAsync()
    {
        await _ruleLoader.DisposeAsync().ConfigureAwait(false);
        await _contactLoader.DisposeAsync().ConfigureAwait(false);
    }

    public int? CountRules(IReadOnlyCollection<Guid> deviceIds)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);
        if (!Rules.IsLoaded)
        {
            return null;
        }

        var ids = deviceIds.ToHashSet();
        return Rules.State.Rules.Values.Count(r =>
            ids.Contains(r.Settings.Input.DeviceId) || r.Settings.Actions.Outputs.Any(o => ids.Contains(o.DeviceId)));
    }

    public IReadOnlyList<ChannelRuleUsage>? FindRules(IReadOnlyCollection<ChannelKey> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        if (!Rules.IsLoaded)
        {
            return null;
        }

        var (inputs, outputs) = Split(channels);
        return
        [
            .. Rules.State.Rules.Values
                .Select(r => r.Settings)
                .Select(s => new ChannelRuleUsage(
                    s.Name,
                    inputs.Contains(s.Input) ? new ChannelKey(s.Input.DeviceId, ChannelKind.DigitalInput, s.Input.Index) : null,
                    [.. s.Actions.Outputs.Where(outputs.Contains).Select(o => new ChannelKey(o.DeviceId, ChannelKind.DigitalOutput, o.Index))]))
                .Where(u => u.Input is not null || u.Outputs.Count > 0)
                .OrderBy(u => u.RuleName, StringComparer.Ordinal),
        ];
    }

    public async Task OnChannelsDeletedAsync(IReadOnlyCollection<ChannelKey> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);

        // CSDL: khoá ngoại CASCADE đã xoá trong giao dịch xoá kênh; bộ nhớ: tự làm
        var (inputs, outputs) = Split(channels);
        _memoryRules?.RemoveChannels(inputs, outputs);
        try
        {
            await Rules.ReloadAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Bản nhớ còn giữ luật đã mất: lần ghi sau tự đọc lại trước, và nạp lại ở nền tới khi được
            _errors.Report("Đọc lại danh mục luật sau khi xoá kênh", ex);
            _ruleLoader.Start();
        }
    }

    private static (HashSet<InputRef> Inputs, HashSet<OutputRef> Outputs) Split(IReadOnlyCollection<ChannelKey> channels) =>
        (channels.Where(c => c.Kind == ChannelKind.DigitalInput).Select(c => new InputRef(c.DeviceId, c.Index)).ToHashSet(),
            channels.Where(c => c.Kind == ChannelKind.DigitalOutput).Select(c => new OutputRef(c.DeviceId, c.Index)).ToHashSet());
}
