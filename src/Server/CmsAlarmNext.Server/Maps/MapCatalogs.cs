using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Maps;

/// <summary>
/// Danh mục bản đồ của tiến trình Server (MAP-04): dựng trên nơi lưu đã chọn, nối với thiết bị / camera / site / luật, nạp ở nền, giữ bảng báo động. Không chứa luật nghiệp vụ — luật ở
/// <see cref="MapCatalogService"/>.
/// </summary>
internal sealed class MapCatalogs : IDeviceMapUsage, IAsyncDisposable
{
    /// <summary>Luật của báo động thử (MAP-06) — không phải luật thật; DISARM / hết giờ bỏ như mọi báo động.</summary>
    internal static readonly Guid TestRuleId = new("6d1c3f5e-2a47-4b8e-9c61-0f3e7a2d5b94");

    /// <summary>Ưu tiên của báo động thử khi đầu vào chưa có luật nào tích nhấp nháy (0 thấp … 4 cao).</summary>
    internal const int TestPriority = 2;

    private readonly CatalogLoader _loader;
    private readonly MemoryMapStore? _memory;
    private readonly RuleCatalogService _rules;
    private readonly IUiErrorReporter _errors;
    private readonly TimeProvider _time;

    /// <param name="stores">null = bộ nhớ, trống. Nơi lưu trong bộ nhớ (chế độ mẫu) nạp xong ngay.</param>
    /// <param name="audited">Gọi sau khi đã lưu — để hiện lên trang Nhật ký thao tác.</param>
    public MapCatalogs(
        MapStores? stores,
        IDeviceCatalog devices,
        Func<bool> devicesLoaded,
        ICameraCatalog cameras,
        ISiteDirectory sites,
        RuleCatalogService rules,
        Action<string, CatalogAuditEntry> audited,
        IUiErrorReporter errors,
        TimeProvider time)
    {
        _errors = errors ?? throw new ArgumentNullException(nameof(errors));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        if (stores is null)
        {
            var empty = new MemoryMapStore(MapCatalogState.Empty, []);
            stores = new MapStores(empty, empty);
        }

        Images = stores.Images;
        _memory = stores.Catalog as MemoryMapStore;
        IsSample = _memory is not null;
        Live = new MapLiveSource(devices, devicesLoaded, cameras);
        Alarms = new MapAlarmBoard(time);
        Maps = new MapCatalogService(stores.Catalog, new MapObjectDirectory(devices, devicesLoaded, cameras, sites), new MapRuleUsage(rules), audited, errors.Report);
        _loader = new CatalogLoader($"Đọc danh mục bản đồ từ {stores.Catalog.Name}", Maps.ReloadAsync, errors, time);

        // Nơi lưu trong bộ nhớ: nạp xong ngay, trang mở ra là có dữ liệu
        if (IsSample)
        {
            Maps.ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    public MapCatalogService Maps { get; }

    public IMapImageStore Images { get; }

    public MapLiveSource Live { get; }

    /// <summary>Báo động đang giữ trên bản đồ. Chưa có nguồn thật (G1-A4): trống cho tới khi lõi đưa tín hiệu vào (dữ liệu mẫu: lệnh thử).</summary>
    public MapAlarmBoard Alarms { get; }

    /// <summary>true = lưu trong bộ nhớ, mất khi tắt.</summary>
    public bool IsSample { get; }

    /// <summary>Nạp danh mục ở nền.</summary>
    public void Start() => _loader.Start();

    public ValueTask DisposeAsync() => _loader.DisposeAsync();

    /// <summary>
    /// Site còn bản đồ ⇒ không xoá được. Đọc ảnh chụp, không lấy khoá — gọi được trong khoá của danh mục thiết bị. Chưa nạp ⇒ false: khoá ngoại ở CSDL quyết định.
    /// </summary>
    public bool IsSiteInUse(Guid siteId) => Maps.State.IsSiteInUse(siteId);

    public int? CountItemsOfDevices(IReadOnlyCollection<Guid> deviceIds) => Maps.CountItemsOfDevices(deviceIds);

    public int? CountItems(IReadOnlyCollection<ChannelKey> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        return Maps.CountItems(ToObjects(channels));
    }

    public async Task OnChannelsDeletedAsync(IReadOnlyCollection<ChannelKey> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);

        // CSDL: khoá ngoại CASCADE đã gỡ mục trong giao dịch xoá kênh; bộ nhớ: tự làm
        _memory?.RemoveObjects(ToObjects(channels));
        try
        {
            await Maps.ReloadAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Bản nhớ còn giữ mục đã mất (trang hiện "cần xem lại"): nạp lại ở nền tới khi được
            _errors.Report("Đọc lại danh mục bản đồ sau khi xoá kênh", ex);
            _loader.Start();
        }
    }

    /// <summary>
    /// Báo động thử cho một đầu vào (chỉ dữ liệu mẫu — MAP-06): ưu tiên cao nhất trong các luật đang bật có tích nhấp nháy của đầu vào (không có ⇒ <see cref="TestPriority"/>),
    /// Luôn báo nếu một luật như vậy là Luôn báo, site của kênh lúc thử. false = không phải dữ liệu mẫu, không phải đầu vào, hoặc kênh không còn.
    /// </summary>
    public bool RaiseTest(MapObject input)
    {
        if (!IsSample || input.Kind != MapObjectKind.Input || !input.IsValid)
        {
            return false;
        }

        var channel = Maps.References.Channel(input);
        if (channel.State == LookupState.Missing)
        {
            return false;
        }

        var reference = new InputRef(input.Id, input.Index);
        var flashing = _rules.IsLoaded
            ? _rules.State.Rules.Values.Select(r => r.Settings).Where(s => s.Enabled && s.Actions.FlashMap && s.Input == reference).ToList()
            : [];
        var priority = flashing.Count == 0 ? TestPriority : flashing.Max(s => s.Priority);
        var always = flashing.Any(s => s.Condition == ArmCondition.Always);
        Alarms.Raise(new MapAlarmSignal(input, TestRuleId, priority, always, channel.Value?.SiteId, ArmUnknown: false, _time.GetUtcNow()));
        return true;
    }

    private static HashSet<MapObject> ToObjects(IReadOnlyCollection<ChannelKey> channels) =>
    [
        .. channels.Select(c => c.Kind == ChannelKind.DigitalInput ? MapObject.Input(c.DeviceId, c.Index) : MapObject.Output(c.DeviceId, c.Index)),
    ];
}
