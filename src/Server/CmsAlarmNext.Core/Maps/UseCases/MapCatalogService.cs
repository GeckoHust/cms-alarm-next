using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;

namespace CmsAlarmNext.Core.Maps.UseCases;

/// <summary>Ảnh hưởng khi xoá bản đồ — hiện trong hộp xác nhận.</summary>
/// <param name="Items">Số mục mất theo bản đồ.</param>
/// <param name="Links">Số liên kết ở bản đồ khác trỏ tới nó — bị gỡ theo.</param>
/// <param name="Children">Số bản đồ con; khác 0 thì không xoá được.</param>
public sealed record MapDeleteImpact(int Items, int Links, int Children);

/// <summary>
/// Danh mục bản đồ (kế hoạch bản đồ mục 3), dùng chung cho CSDL và chế độ mẫu. Một lần lưu là cả bản đồ. Tham chiếu chưa biết có hay không (danh mục chưa nạp) thì để khoá ngoại
/// ở CSDL quyết định, không coi là "không có".
/// </summary>
public sealed class MapCatalogService : CatalogService<MapCatalogState, MapChangeSet, MapProblem>
{
    private const int MaxNames = 5;

    private readonly MapReferences _references;

    // Dữ liệu ảnh của thao tác đang chạy: hàm áp luật đặt, Diff (chạy ngay sau, cùng khoá ghi) lấy ra rồi bỏ — không nằm trong trạng thái, không giữ lại trong bộ nhớ
    private MapImageContent? _newImage;

    public MapCatalogService(
        IMapStore store,
        IMapObjectDirectory objects,
        IMapRuleUsage rules,
        Action<string, CatalogAuditEntry>? audited = null,
        Action<string, Exception>? warning = null)
        : base(store, MapCatalogState.Empty, Permissions.MapEdit, "danh mục bản đồ", audited, warning)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(rules);
        _references = new MapReferences(objects.FindChannel, objects.FindCamera, objects.SiteExists, rules.HasFlashRule) { Site = objects.FindSite };
    }

    protected override MapProblem PermissionDenied { get; } = new(MapIssue.PermissionDenied);

    protected override MapProblem SourceUnavailable { get; } = new(MapIssue.SourceUnavailable);

    /// <summary>Tra kênh, camera, site, luật (trả ngay từ bộ nhớ).</summary>
    public MapReferences References => _references;

    /// <summary>"Cần xem lại" của một bản đồ theo các danh mục hiện tại.</summary>
    public MapReview Review(MapDraft map) => MapWarnings.Review(map, State, _references);

    /// <summary>Số mục của các thiết bị này; null = chưa biết (chưa nạp), không phải 0.</summary>
    public int? CountItemsOfDevices(IReadOnlyCollection<Guid> deviceIds)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);
        return IsLoaded ? State.CountItemsOfDevices(deviceIds.ToHashSet()) : null;
    }

    /// <summary>Số mục của các đối tượng này; null = chưa biết (chưa nạp), không phải 0.</summary>
    public int? CountItems(IReadOnlyCollection<MapObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        return IsLoaded ? State.CountItems(objects.ToHashSet()) : null;
    }

    /// <summary>null = bản đồ không còn.</summary>
    public MapDeleteImpact? PreviewDelete(Guid id)
    {
        var state = State;
        return state.Maps.TryGetValue(id, out var map)
            ? new MapDeleteImpact(map.Settings.Items.Count, state.CountItems(new HashSet<MapObject> { MapObject.Map(id) }), Children(state, id))
            : null;
    }

    /// <summary>
    /// Thêm (<paramref name="id"/> null) hoặc sửa, kèm <paramref name="expectedRevision"/>. Ảnh nền theo <paramref name="image"/>; thứ tự do <see cref="ReorderAsync"/> đặt — bản đồ
    /// mới hoặc vừa đổi chỗ đứng cuối.
    /// </summary>
    public Task<CatalogWriteResult<MapProblem>> SaveAsync(
        Guid? id, long expectedRevision, MapDraft draft, MapImageChange image, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(image);
        var normalized = MapRules.Normalize(draft);
        return RunAsync(actor, state => id is { } existing ? Update(state, existing, expectedRevision, normalized, image) : Create(state, normalized, image),
            cancellationToken);
    }

    /// <summary>Xoá hẳn (như CMS cũ), gỡ mọi liên kết trỏ tới. Còn bản đồ con thì không xoá.</summary>
    public Task<CatalogWriteResult<MapProblem>> DeleteAsync(Guid id, CatalogActor actor, CancellationToken cancellationToken) =>
        RunAsync(actor, state => Delete(state, id), cancellationToken);

    /// <summary>Đặt thứ tự cho <b>đủ</b> các bản đồ anh em (cùng cha; bản đồ gốc thì cùng site).</summary>
    public Task<CatalogWriteResult<MapProblem>> ReorderAsync(IReadOnlyList<Guid> ids, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return RunAsync(actor, state => Reorder(state, ids), cancellationToken);
    }

    /// <summary>Thêm icon PNG (≤ 128 px — giao diện thu nhỏ trước).</summary>
    public Task<CatalogWriteResult<MapProblem>> AddIconAsync(string name, ReadOnlyMemory<byte> png, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        return RunAsync(actor, state => AddIcon(state, name.Trim(), png), cancellationToken);
    }

    /// <summary>Xoá icon tự thêm; mục đang dùng về icon mặc định.</summary>
    public Task<CatalogWriteResult<MapProblem>> DeleteIconAsync(Guid id, CatalogActor actor, CancellationToken cancellationToken) =>
        RunAsync(actor, state => DeleteIcon(state, id), cancellationToken);

    /// <summary>Đặt địa chỉ Map Server mặc định (GIS-02); trống = bỏ cấu hình. <paramref name="expectedRevision"/> 0 = chưa lưu lần nào.</summary>
    public Task<CatalogWriteResult<MapProblem>> SaveGeoSettingsAsync(long expectedRevision, string tileBaseUrl, CatalogActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tileBaseUrl);
        var url = MapGeoSettings.NormalizeUrl(tileBaseUrl);
        return RunAsync(actor, state => SaveGeoSettings(state, expectedRevision, url), cancellationToken);
    }

    protected override MapChangeSet? Diff(MapCatalogState before, MapCatalogState after)
    {
        var image = _newImage;
        _newImage = null;
        return MapChangeSet.Diff(before, after, image) is { IsEmpty: false } changes ? changes : null;
    }

    // ───────────── Luật (hàm trên trạng thái)

    private Applied Create(MapCatalogState state, MapDraft draft, MapImageChange change)
    {
        var problems = Check(state, draft, id: null, previous: null);
        var image = PrepareImage(change, current: null, draft.Kind, problems);
        if (problems.Count > 0)
        {
            return Failed([.. problems.Select(p => (0, p))]);
        }

        _newImage = image.New;
        var row = new MapRow(Guid.NewGuid(), 1, draft with { Image = image.Info, SortOrder = NextOrder(state, draft) });
        return new Applied(state with { Maps = state.Maps.Add(row.Id, row) }, [row.Id],
            [new CatalogAuditEntry("map_created", "Thêm bản đồ", draft.Name + ItemDetail(state, [], draft.Items))], []);
    }

    private Applied Update(MapCatalogState state, Guid id, long expectedRevision, MapDraft draft, MapImageChange change)
    {
        if (!state.Maps.TryGetValue(id, out var row))
        {
            return Failed(new MapProblem(MapIssue.NotFound));
        }

        if (row.Revision != expectedRevision)
        {
            return Failed(new MapProblem(MapIssue.ModifiedElsewhere));
        }

        var before = row.Settings;
        var problems = Check(state, draft, id, before);
        if (before.Kind != draft.Kind)
        {
            problems.Add(new MapProblem(MapIssue.KindChangeNotAllowed, MapField.Kind));
        }

        var image = PrepareImage(change, before.Image, draft.Kind, problems);
        if (problems.Count > 0)
        {
            return Failed([.. problems.Select(p => (0, p))]);
        }

        _newImage = image.New;
        var after = draft with { Image = image.Info, SortOrder = AreSiblings(before, draft) ? before.SortOrder : NextOrder(state, draft) };
        var updated = row with { Settings = after };
        if (updated != row)
        {
            updated = updated with { Revision = row.Revision + 1 };
        }

        var name = before.Name == after.Name ? after.Name : $"{before.Name} → {after.Name}";
        return new Applied(state with { Maps = state.Maps.SetItem(id, updated) }, [id],
            [new CatalogAuditEntry("map_updated", "Sửa bản đồ", name + ChangeDetail(before, after) + ItemDetail(state, before.Items, after.Items))], []);
    }

    private static Applied Delete(MapCatalogState state, Guid id)
    {
        if (!state.Maps.TryGetValue(id, out var row))
        {
            return Failed(new MapProblem(MapIssue.NotFound));
        }

        if (Children(state, id) > 0)
        {
            return Failed(new MapProblem(MapIssue.HasChildren));
        }

        var maps = state.Maps.Remove(id).ToBuilder();
        var link = MapObject.Map(id);
        var linking = new List<string>();
        foreach (var other in state.MapsWith(link).Where(m => m.Id != id))
        {
            maps[other.Id] = WithItems(other, other.Settings.Items.Where(i => i.Object != link));
            linking.Add(other.Settings.Name);
        }

        var detail = string.Create(CultureInfo.InvariantCulture, $"{row.Settings.Name} · {row.Settings.Items.Count} mục");
        return new Applied(state with { Maps = maps.ToImmutable() }, [id],
            [new CatalogAuditEntry("map_deleted", "Xoá bản đồ", linking.Count == 0 ? detail : $"{detail} · gỡ liên kết ở {Names(linking)}")], []);
    }

    private static Applied Reorder(MapCatalogState state, IReadOnlyList<Guid> ids)
    {
        var rows = ids.Select(id => state.Maps.GetValueOrDefault(id)).OfType<MapRow>().ToList();
        if (rows.Count == 0 || rows.Count != ids.Count)
        {
            return Failed(new MapProblem(MapIssue.NotFound));
        }

        var siblings = state.Maps.Values.Where(m => AreSiblings(m.Settings, rows[0].Settings)).Select(m => m.Id).ToHashSet();
        if (!siblings.SetEquals(ids) || siblings.Count != ids.Count)
        {
            return Failed(new MapProblem(MapIssue.OrderInvalid, MapField.SortOrder));
        }

        var maps = state.Maps.ToBuilder();
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Settings.SortOrder != i)
            {
                maps[rows[i].Id] = rows[i] with { Revision = rows[i].Revision + 1, Settings = rows[i].Settings with { SortOrder = i } };
            }
        }

        return new Applied(state with { Maps = maps.ToImmutable() }, [.. ids],
            [new CatalogAuditEntry("maps_reordered", "Đổi thứ tự bản đồ", Names([.. rows.Select(r => r.Settings.Name)]))], []);
    }

    private static Applied AddIcon(MapCatalogState state, string name, ReadOnlyMemory<byte> png)
    {
        if (name.Length == 0)
        {
            return Failed(new MapProblem(MapIssue.NameRequired, MapField.Name));
        }

        if (name.Length > MapIconRow.MaxNameLength)
        {
            return Failed(new MapProblem(MapIssue.TextTooLong, MapField.Name));
        }

        if (state.Icons.Count >= MapIconRow.MaxIcons)
        {
            return Failed(new MapProblem(MapIssue.TooManyIcons));
        }

        if (MapIconImage.TryCreate(png) is not { } image)
        {
            return Failed(new MapProblem(MapIssue.IconImageInvalid, MapField.Image));
        }

        var icon = new MapIconRow(Guid.NewGuid(), name, image);
        return new Applied(state with { Icons = state.Icons.Add(icon.Id, icon) }, [icon.Id], [new CatalogAuditEntry("map_icon_added", "Thêm icon bản đồ", name)], []);
    }

    private static Applied DeleteIcon(MapCatalogState state, Guid id)
    {
        if (!state.Icons.TryGetValue(id, out var icon))
        {
            return Failed(new MapProblem(MapIssue.NotFound));
        }

        var key = MapIconKeys.CustomKey(id);
        var maps = state.Maps.ToBuilder();
        foreach (var map in state.Maps.Values.Where(m => m.Settings.Items.Any(i => i.IconKey == key)))
        {
            maps[map.Id] = WithItems(map, map.Settings.Items.Select(i => i.IconKey == key ? i with { IconKey = string.Empty } : i));
        }

        var detail = string.Create(CultureInfo.InvariantCulture, $"{icon.Name} · {state.CountIconUses(id)} mục về icon mặc định");
        return new Applied(state with { Maps = maps.ToImmutable(), Icons = state.Icons.Remove(id) }, [id],
            [new CatalogAuditEntry("map_icon_deleted", "Xoá icon bản đồ", detail)], []);
    }

    private static Applied SaveGeoSettings(MapCatalogState state, long expectedRevision, string url)
    {
        if (!MapGeoSettings.IsValidUrl(url))
        {
            return Failed(new MapProblem(MapIssue.TileUrlInvalid, MapField.TileServer));
        }

        var current = state.Geo;
        if (current.Revision != expectedRevision)
        {
            return Failed(new MapProblem(MapIssue.ModifiedElsewhere));
        }

        if (current.TileBaseUrl == url)
        {
            return new Applied(state, [], [], []);
        }

        var detail = (current.IsConfigured ? current.TileBaseUrl : "(chưa có)") + " → " + (url.Length > 0 ? url : "(bỏ cấu hình)");
        return new Applied(state with { Geo = new MapGeoSettings(url, checked(current.Revision + 1)) }, [],
            [new CatalogAuditEntry("map_settings_updated", "Sửa địa chỉ Map Server", detail)], []);
    }

    /// <param name="previous">Bản đang lưu: mục đã có sẵn mà nay đối tượng đã xoá mềm thì giữ được (hiện "Cần xem lại"), chỉ chặn <b>thêm mới</b>.</param>
    private List<MapProblem> Check(MapCatalogState state, MapDraft draft, Guid? id, MapDraft? previous)
    {
        var problems = MapRules.Validate(draft).ToList();
        var key = MapRules.NameKey(draft.Name);
        if (state.Maps.Values.Any(m => m.Id != id && m.Settings.SiteId == draft.SiteId && m.Settings.ParentId == draft.ParentId && MapRules.NameKey(m.Settings.Name) == key))
        {
            problems.Add(new MapProblem(MapIssue.NameDuplicate, MapField.Name));
        }

        if (draft.SiteId is { } site && site != Guid.Empty && _references.SiteExists(site) == false)
        {
            problems.Add(new MapProblem(MapIssue.SiteNotFound, MapField.Site));
        }

        if (draft.ParentId is { } parent && parent != Guid.Empty)
        {
            if (!state.Maps.ContainsKey(parent))
            {
                problems.Add(new MapProblem(MapIssue.ParentNotFound, MapField.Parent));
            }
            else if (id is { } self && MapTree.WouldCycle(state, self, parent))
            {
                problems.Add(new MapProblem(MapIssue.ParentCycle, MapField.Parent));
            }
        }

        if (draft.Items.Count > MapDraft.MaxItems)
        {
            return problems;
        }

        var known = previous?.Items.Select(i => i.Object).ToHashSet() ?? [];
        foreach (var item in draft.Items.Where(i => i.Object.IsValid))
        {
            var target = item.Object;
            if (target.Kind == MapObjectKind.Map && target.Id == id)
            {
                problems.Add(new MapProblem(MapIssue.ObjectInvalid, MapField.Items, target));
            }
            else if (MapWarnings.Find(target, state, _references) is var found
                && (found == MapReferenceState.Missing || (found == MapReferenceState.Deleted && !known.Contains(target))))
            {
                problems.Add(new MapProblem(MapIssue.ObjectNotFound, MapField.Items, target));
            }

            if (MapIconKeys.CustomId(item.IconKey) is { } icon && !state.Icons.ContainsKey(icon))
            {
                problems.Add(new MapProblem(MapIssue.IconInvalid, MapField.Items, target));
            }
        }

        return problems;
    }

    /// <summary>Ảnh của bản sau khi lưu, và dữ liệu nếu là ảnh mới. Thay bằng đúng ảnh đang có thì coi như giữ.</summary>
    private static (MapImageInfo? Info, MapImageContent? New) PrepareImage(MapImageChange change, MapImageInfo? current, MapKind kind, List<MapProblem> problems)
    {
        if (kind == MapKind.Geo)
        {
            // Bản đồ GIS: nền là ô của Map Server, không có ảnh
            if (change.Action == MapImageAction.Replace)
            {
                problems.Add(new MapProblem(MapIssue.GeoImageNotAllowed, MapField.Image));
            }

            return (null, null);
        }

        switch (change.Action)
        {
            case MapImageAction.Keep:
                return (current, null);
            case MapImageAction.Remove:
                return (null, null);
        }

        if (MapRules.CheckImage(change.Data.Span, out var header) is { } problem)
        {
            problems.Add(problem);
            return (current, null);
        }

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(change.Data.Span));
        if (current?.Sha256 == sha256)
        {
            return (current, null);
        }

        var info = new MapImageInfo(Guid.NewGuid(), header.Format, header.Width, header.Height, change.Data.Length, sha256);
        return (info, new MapImageContent(info, change.Data));
    }

    private static int Children(MapCatalogState state, Guid id) => state.Maps.Values.Count(m => m.Settings.ParentId == id);

    private static bool AreSiblings(MapDraft a, MapDraft b) => a.ParentId == b.ParentId && (a.ParentId is not null || a.SiteId == b.SiteId);

    private static int NextOrder(MapCatalogState state, MapDraft draft) =>
        state.Maps.Values.Where(m => AreSiblings(m.Settings, draft)).Select(m => m.Settings.SortOrder + 1).DefaultIfEmpty(0).Max();

    private static MapRow WithItems(MapRow map, IEnumerable<MapItem> items) =>
        map with { Revision = map.Revision + 1, Settings = map.Settings with { Items = MapRules.Sort(items) } };

    // ───────────── Chữ cho nhật ký thao tác

    /// <summary>"Kho 1 / Cửa chính" — chưa biết tên thì ghi loại và số kênh.</summary>
    private string Describe(MapCatalogState state, MapObject item)
    {
        switch (item.Kind)
        {
            case MapObjectKind.Input or MapObjectKind.Output:
                return _references.Channel(item).Value is { } channel
                    ? $"{channel.DeviceName} / {channel.ChannelName}"
                    : string.Create(CultureInfo.InvariantCulture, $"{(item.Kind == MapObjectKind.Input ? "DI" : "DO")}{item.Index}");
            case MapObjectKind.Camera:
                return _references.Camera(item.Id).Value?.Name ?? "camera";
            case MapObjectKind.Site:
                return _references.Site(item.Id).Value?.Name ?? "site";
            default:
                return state.Maps.GetValueOrDefault(item.Id)?.Settings.Name ?? "bản đồ";
        }
    }

    private string ItemDetail(MapCatalogState state, IEnumerable<MapItem> before, IEnumerable<MapItem> after)
    {
        var changes = MapItemChanges.Between(before, after);
        var parts = new List<string>();
        if (changes.Added.Count > 0)
        {
            parts.Add("thêm " + Names([.. changes.Added.Select(o => Describe(state, o))]));
        }

        if (changes.Removed.Count > 0)
        {
            parts.Add("gỡ " + Names([.. changes.Removed.Select(o => Describe(state, o))]));
        }

        if (changes.Changed.Count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"sửa {changes.Changed.Count} mục"));
        }

        return parts.Count == 0 ? string.Empty : " · " + string.Join("; ", parts);
    }

    private static string ChangeDetail(MapDraft before, MapDraft after)
    {
        var parts = MapRules.ChangedFields(before, after)
            .Where(f => f is not (MapField.Name or MapField.Items or MapField.SortOrder))   // đổi chỗ thì thứ tự đổi theo
            .Select(f => "đổi " + FieldText(f))
            .ToList();
        return parts.Count == 0 ? string.Empty : " · " + string.Join(", ", parts);
    }

    private static string FieldText(MapField field) => field switch
    {
        MapField.Site => "site",
        MapField.Parent => "bản đồ cha",
        MapField.Image => "ảnh nền",
        MapField.View => "khung mặc định",
        MapField.Kind => "loại bản đồ",
        _ => "ghi chú",
    };

    private static string Names(List<string> names) =>
        string.Join(", ", names.Take(MaxNames)) + (names.Count > MaxNames ? string.Create(CultureInfo.InvariantCulture, $" và {names.Count - MaxNames} mục khác") : string.Empty);
}
