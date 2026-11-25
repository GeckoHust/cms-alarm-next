using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;
using static CmsAlarmNext.Core.Tests.MapRulesTests;

namespace CmsAlarmNext.Core.Tests;

/// <summary>MAP-01: danh mục bản đồ — quyền, revision, tên, cây, tham chiếu, ảnh nền, liên kết, thứ tự, icon, lỗi lưu, nhật ký.</summary>
public sealed class MapCatalogServiceTests
{
    private static readonly CatalogActor Editor = CatalogActors.With("admin", Permissions.MapEdit);
    private static readonly CatalogActor RuleManager = CatalogActors.With("kt", Permissions.RulesManage);

    private readonly FakeMapStore _store = new();
    private readonly FakeMapObjects _objects = new();
    private readonly List<(string Login, CatalogAuditEntry Entry)> _audited = [];

    [Fact]
    public async Task Every_write_needs_permission_and_a_loaded_catalog()
    {
        var service = NewService();
        Func<CatalogActor, Task<CatalogWriteResult<MapProblem>>>[] writes =
        [
            a => service.SaveAsync(null, 0, Draft(), MapImageChange.Keep, a, default),
            a => service.DeleteAsync(Guid.NewGuid(), a, default),
            a => service.ReorderAsync([Guid.NewGuid()], a, default),
            a => service.AddIconAsync("x", ImageBytes.Png(16, 16), a, default),
            a => service.DeleteIconAsync(Guid.NewGuid(), a, default),
        ];

        foreach (var write in writes)
        {
            Assert.Equal(MapIssue.PermissionDenied, Only(await write(RuleManager)));
            Assert.Equal(MapIssue.SourceUnavailable, Only(await write(Editor)));
        }

        Assert.Empty(_store.Saved);
        Assert.Equal((null, null), (service.CountItems([]), service.CountItemsOfDevices([])));   // chưa nạp ≠ 0
    }

    [Fact]
    public async Task Adding_a_map_publishes_after_saving_and_audits_the_items()
    {
        var service = await LoadedAsync();
        var (input, camera) = (_objects.AddInput("Kho 1", "Cửa chính"), _objects.AddCamera("Cam sảnh"));
        var version = service.Version;

        var result = await service.SaveAsync(null, 0, Draft(" Tầng 1 ", Item(camera), Item(input)), MapImageChange.Keep, Editor, default);

        var row = service.State.Maps[Assert.Single(result.Ids)];
        Assert.Equal(("Tầng 1", 1L, 2), (row.Settings.Name, row.Revision, row.Settings.Items.Count));
        Assert.True(service.Version > version);
        Assert.Equal([row], Assert.Single(_store.Saved).Changes.MapsAdded);
        var (login, entry) = Assert.Single(_audited);
        Assert.Equal(("admin", "map_created", "Tầng 1 · thêm Kho 1 / Cửa chính, Cam sảnh"), (login, entry.Code, entry.Detail));
    }

    [Fact]
    public async Task Editing_audits_what_changed_and_raises_the_revision()
    {
        var service = await LoadedAsync();
        var (a, b) = (_objects.AddInput("Kho 1", "Cửa chính"), _objects.AddInput("Kho 1", "Cửa phụ", 1));
        var removed = Enumerable.Range(0, 7).Select(i => _objects.AddOutput("Tủ", $"Đèn {i}")).ToList();
        var untouched = _objects.AddCamera();
        var id = await AddAsync(service, Draft("Tầng 1", [Item(a), Item(untouched), .. removed.Select(o => Item(o))]));

        var draft = Draft("Tầng trệt", Item(a, x: 0.9), Item(b), Item(untouched)) with { Note = "mới" };
        Assert.True((await service.SaveAsync(id, 1, draft, MapImageChange.Keep, Editor, default)).Succeeded);

        Assert.Equal(2, service.State.Maps[id].Revision);
        var entry = _audited[^1].Entry;
        Assert.Equal("map_updated", entry.Code);
        Assert.StartsWith("Tầng 1 → Tầng trệt · đổi ghi chú · thêm Kho 1 / Cửa phụ; gỡ Tủ / Đèn", entry.Detail, StringComparison.Ordinal);
        Assert.EndsWith(" và 2 mục khác; sửa 1 mục", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_without_changes_writes_nothing()
    {
        var service = await LoadedAsync();
        var (a, b) = (_objects.AddInput(), _objects.AddCamera());
        var id = await AddAsync(service, Draft("Tầng 1", Item(a), Item(b)));
        var (writes, entries) = (_store.Saved.Count, _audited.Count);

        Assert.True((await service.SaveAsync(id, 1, Draft(" Tầng 1", Item(b), Item(a)), MapImageChange.Keep, Editor, default)).Succeeded);

        Assert.Equal((writes, entries, 1L), (_store.Saved.Count, _audited.Count, service.State.Maps[id].Revision));
    }

    [Fact]
    public async Task Stale_revision_or_missing_map_is_reported()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Draft());

        Assert.Equal(MapIssue.ModifiedElsewhere, Only(await service.SaveAsync(id, 9, Draft("B"), MapImageChange.Keep, Editor, default)));
        Assert.Equal(MapIssue.NotFound, Only(await service.SaveAsync(Guid.NewGuid(), 1, Draft("B"), MapImageChange.Keep, Editor, default)));
        Assert.Equal(MapIssue.NotFound, Only(await service.DeleteAsync(Guid.NewGuid(), Editor, default)));
        Assert.Equal("Tầng 1", service.State.Maps[id].Settings.Name);
    }

    [Fact]
    public async Task Name_is_unique_within_the_same_site_and_parent()
    {
        var service = await LoadedAsync();
        var (site, other) = (_objects.AddSite(), _objects.AddSite());
        var root = await AddAsync(service, Draft("Toà A") with { SiteId = site });
        await AddAsync(service, Draft("Tầng 1") with { SiteId = site, ParentId = root });

        Assert.Equal(new MapProblem(MapIssue.NameDuplicate, MapField.Name), Single(await SaveNewAsync(service, Draft(" TOÀ a ") with { SiteId = site })));
        Assert.Equal(MapIssue.NameDuplicate, Only(await SaveNewAsync(service, Draft("tầng 1") with { SiteId = site, ParentId = root })));
        Assert.True((await SaveNewAsync(service, Draft("Toà A") with { SiteId = other })).Succeeded);
        Assert.True((await SaveNewAsync(service, Draft("Toà A"))).Succeeded);                                // chung
        Assert.True((await SaveNewAsync(service, Draft("Tầng 1") with { SiteId = site })).Succeeded);        // khác cha
        Assert.True((await service.SaveAsync(root, 1, Draft("toà A") with { SiteId = site }, MapImageChange.Keep, Editor, default)).Succeeded);   // chính nó
    }

    [Fact]
    public async Task Parent_must_exist_and_never_form_a_cycle()
    {
        var service = await LoadedAsync();
        var a = await AddAsync(service, Draft("A"));
        var b = await AddAsync(service, Draft("B") with { ParentId = a });
        var c = await AddAsync(service, Draft("C") with { ParentId = b });

        foreach (var parent in new[] { a, b, c })
        {
            Assert.Equal(new MapProblem(MapIssue.ParentCycle, MapField.Parent),
                Single(await service.SaveAsync(a, 1, Draft("A") with { ParentId = parent }, MapImageChange.Keep, Editor, default)));
        }

        Assert.Equal(MapIssue.ParentNotFound, Only(await SaveNewAsync(service, Draft("D") with { ParentId = Guid.NewGuid() })));
        Assert.True((await service.SaveAsync(c, 1, Draft("C") with { ParentId = a }, MapImageChange.Keep, Editor, default)).Succeeded);
    }

    [Fact]
    public async Task Site_must_exist_unless_unknown()
    {
        var service = await LoadedAsync();
        Assert.Equal(new MapProblem(MapIssue.SiteNotFound, MapField.Site), Single(await SaveNewAsync(service, Draft() with { SiteId = Guid.NewGuid() })));

        _objects.Loaded = false;
        Assert.True((await SaveNewAsync(service, Draft() with { SiteId = Guid.NewGuid() })).Succeeded);   // khoá ngoại quyết định
    }

    [Fact]
    public async Task Missing_objects_are_rejected_with_the_item_named()
    {
        var service = await LoadedAsync();
        var ok = _objects.AddInput();
        var (channel, camera, map) = (MapObject.Output(Guid.NewGuid(), 0), MapObject.Camera(Guid.NewGuid()), MapObject.Map(Guid.NewGuid()));

        var result = await SaveNewAsync(service, Draft("A", Item(ok), Item(channel), Item(camera), Item(map)));

        Assert.Equal(new[] { channel, camera, map }.Select(o => new MapProblem(MapIssue.ObjectNotFound, MapField.Items, o)), result.Problems.Select(p => p.Problem));
        Assert.Empty(service.State.Maps);
    }

    [Fact]
    public async Task Soft_deleted_objects_stay_but_cannot_be_added()
    {
        var service = await LoadedAsync();
        var (input, camera) = (_objects.AddInput(), _objects.AddCamera());
        var id = await AddAsync(service, Draft("A", Item(input), Item(camera)));
        _objects.Channels[input] = _objects.Channels[input] with { DeviceDeleted = true };
        _objects.Cameras[camera.Id] = _objects.Cameras[camera.Id] with { Deleted = true };

        Assert.True((await service.SaveAsync(id, 1, Draft("A", Item(input, x: 0.1), Item(camera)), MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(2, service.Review(service.State.Maps[id].Settings).Warnings.Count(w => w.Kind == MapWarningKind.ObjectDeleted));
        var added = await SaveNewAsync(service, Draft("B", Item(input), Item(camera)));
        Assert.Equal([MapIssue.ObjectNotFound, MapIssue.ObjectNotFound], added.Problems.Select(p => p.Problem.Issue));
    }

    [Fact]
    public async Task Catalogs_not_loaded_do_not_block_saving()
    {
        var service = await LoadedAsync();
        _objects.Loaded = false;
        Assert.True((await SaveNewAsync(service, Draft("A", Item(MapObject.Input(Guid.NewGuid(), 3)), Item(MapObject.Camera(Guid.NewGuid()))))).Succeeded);
        Assert.Equal("A · thêm DI3, camera", _audited[^1].Entry.Detail);
        // Bản đồ đích thuộc chính danh mục này nên luôn biết
        Assert.Equal(MapIssue.ObjectNotFound, Only(await SaveNewAsync(service, Draft("B", Item(MapObject.Map(Guid.NewGuid()))))));
    }

    [Fact]
    public async Task A_map_cannot_link_to_itself()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Draft("A"));
        var problem = Single(await service.SaveAsync(id, 1, Draft("A", Item(MapObject.Map(id))), MapImageChange.Keep, Editor, default));
        Assert.Equal(new MapProblem(MapIssue.ObjectInvalid, MapField.Items, MapObject.Map(id)), problem);
    }

    // ───────────── Ảnh nền

    [Fact]
    public async Task Picture_bytes_go_to_the_store_but_not_into_the_state()
    {
        var service = await LoadedAsync();
        var png = ImageBytes.Png(4000, 3000);

        var id = Assert.Single((await service.SaveAsync(null, 0, Draft(), MapImageChange.Replace(png), Editor, default)).Ids);

        var info = service.State.Maps[id].Settings.Image!;
        Assert.Equal((MapImageFormat.Png, 4000, 3000, 40L), (info.Format, info.Width, info.Height, info.ByteLength));
        var changes = Assert.Single(_store.Saved).Changes;
        var content = Assert.Single(changes.ImagesAdded);
        Assert.Equal(info, content.Info);
        Assert.Equal(png, content.Data.ToArray());
        Assert.Empty(changes.ImagesRemoved);
    }

    [Fact]
    public async Task Replacing_and_removing_a_picture_removes_the_old_one()
    {
        var service = await LoadedAsync();
        var id = Assert.Single((await service.SaveAsync(null, 0, Draft(), MapImageChange.Replace(ImageBytes.Png(10, 10)), Editor, default)).Ids);
        var first = service.State.Maps[id].Settings.Image!;

        Assert.True((await service.SaveAsync(id, 1, Draft(), MapImageChange.Replace(ImageBytes.Jpeg(20, 10)), Editor, default)).Succeeded);
        var second = service.State.Maps[id].Settings.Image!;
        Assert.Equal((MapImageFormat.Jpeg, 20), (second.Format, second.Width));
        Assert.Equal([first.Id], _store.Saved[^1].Changes.ImagesRemoved);
        Assert.Equal(second.Id, Assert.Single(_store.Saved[^1].Changes.ImagesAdded).Info.Id);
        Assert.Equal("Tầng 1 · đổi ảnh nền", _audited[^1].Entry.Detail);

        Assert.True((await service.SaveAsync(id, 2, Draft("Tầng 2"), MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(second, service.State.Maps[id].Settings.Image);
        Assert.Empty(_store.Saved[^1].Changes.ImagesAdded);

        Assert.True((await service.SaveAsync(id, 3, Draft("Tầng 2"), MapImageChange.Remove, Editor, default)).Succeeded);
        Assert.Null(service.State.Maps[id].Settings.Image);
        Assert.Equal([second.Id], _store.Saved[^1].Changes.ImagesRemoved);
    }

    [Fact]
    public async Task The_same_picture_again_changes_nothing()
    {
        var service = await LoadedAsync();
        var id = Assert.Single((await service.SaveAsync(null, 0, Draft(), MapImageChange.Replace(ImageBytes.Png(10, 10)), Editor, default)).Ids);
        Assert.True((await service.SaveAsync(id, 1, Draft(), MapImageChange.Replace(ImageBytes.Png(10, 10)), Editor, default)).Succeeded);
        Assert.Single(_store.Saved);
    }

    [Fact]
    public async Task Bad_picture_is_rejected_with_every_other_problem()
    {
        var service = await LoadedAsync();
        var result = await service.SaveAsync(null, 0, Draft(""), MapImageChange.Replace("GIF89a"u8.ToArray()), Editor, default);
        Assert.Equal([MapIssue.NameRequired, MapIssue.ImageUnsupported], result.Problems.Select(p => p.Problem.Issue));
        Assert.Equal(MapIssue.ImageUnsupported, Only(await service.SaveAsync(null, 0, Draft(), MapImageChange.Replace(default), Editor, default)));   // tệp trống ≠ bỏ ảnh
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Picture_info_sent_by_the_caller_is_ignored()
    {
        var service = await LoadedAsync();
        var forged = new MapImageInfo(Guid.NewGuid(), MapImageFormat.Png, 1, 1, 1, "x");
        var id = await AddAsync(service, Draft() with { Image = forged });
        Assert.Null(service.State.Maps[id].Settings.Image);
    }

    [Fact]
    public async Task A_failed_write_with_a_picture_does_not_leak_into_the_next_one()
    {
        var service = await LoadedAsync();
        _store.NextFailure = new TimeoutException();
        await Assert.ThrowsAsync<TimeoutException>(() => service.SaveAsync(null, 0, Draft("A"), MapImageChange.Replace(ImageBytes.Png(10, 10)), Editor, default));
        Assert.Empty(service.State.Maps);

        Assert.True((await SaveNewAsync(service, Draft("B"))).Succeeded);
        Assert.Empty(Assert.Single(_store.Saved).Changes.ImagesAdded);
        Assert.Equal(2, _store.Loads);   // không rõ đã lưu hay chưa ⇒ đọc lại trước lần ghi sau
    }

    [Fact]
    public async Task Concurrent_writes_each_keep_their_own_picture()
    {
        var service = await LoadedAsync();
        await Task.WhenAll(Enumerable.Range(1, 20).Select(i => Task.Run(() =>
            service.SaveAsync(null, 0, Draft($"Tầng {i}"), i % 2 == 0 ? MapImageChange.Replace(ImageBytes.Png(i, i)) : MapImageChange.Keep, Editor, default))));

        Assert.Equal(20, service.State.Maps.Count);
        foreach (var (changes, _, _) in _store.Saved)
        {
            var map = Assert.Single(changes.MapsAdded);
            Assert.Equal(map.Settings.Image is { } image ? [image] : [], changes.ImagesAdded.Select(c => c.Info));
        }
    }

    // ───────────── Xoá, thứ tự

    [Fact]
    public async Task Deleting_removes_links_and_the_picture_and_names_what_was_lost()
    {
        var service = await LoadedAsync();
        var target = Assert.Single((await service.SaveAsync(null, 0, Draft("Tầng 1", Item(_objects.AddInput())), MapImageChange.Replace(ImageBytes.Png(9, 9)), Editor, default)).Ids);
        var image = service.State.Maps[target].Settings.Image!.Id;
        var link = MapObject.Map(target);
        var kept = _objects.AddInput();
        var from = await AddAsync(service, Draft("Tổng thể", Item(link), Item(kept)));
        Assert.Equal(new MapDeleteImpact(1, 1, 0), service.PreviewDelete(target));

        Assert.True((await service.DeleteAsync(target, Editor, default)).Succeeded);

        Assert.Equal([kept], service.State.Maps[from].Settings.Items.Select(i => i.Object));
        Assert.Equal(2, service.State.Maps[from].Revision);   // ai đang sửa bản đồ này phải biết nó vừa đổi
        var changes = _store.Saved[^1].Changes;
        Assert.Equal([target], changes.MapsRemoved.Select(m => m.Id));
        Assert.Equal([from], changes.MapsChanged.Select(c => c.New.Id));
        Assert.Equal([image], changes.ImagesRemoved);
        Assert.Equal(("map_deleted", "Tầng 1 · 1 mục · gỡ liên kết ở Tổng thể"), (_audited[^1].Entry.Code, _audited[^1].Entry.Detail));
        Assert.Null(service.PreviewDelete(target));
    }

    [Fact]
    public async Task A_map_with_children_cannot_be_deleted()
    {
        var service = await LoadedAsync();
        var a = await AddAsync(service, Draft("A"));
        var b = await AddAsync(service, Draft("B") with { ParentId = a });
        Assert.Equal(new MapDeleteImpact(0, 0, 1), service.PreviewDelete(a));
        Assert.Equal(MapIssue.HasChildren, Only(await service.DeleteAsync(a, Editor, default)));
        Assert.True((await service.DeleteAsync(b, Editor, default)).Succeeded);
        Assert.True((await service.DeleteAsync(a, Editor, default)).Succeeded);
        Assert.Empty(service.State.Maps);
    }

    [Fact]
    public async Task New_and_moved_maps_go_last_among_their_siblings()
    {
        var service = await LoadedAsync();
        var site = _objects.AddSite();
        var a = await AddAsync(service, Draft("A") with { SortOrder = 50 });   // thứ tự gửi lên bị bỏ qua
        var b = await AddAsync(service, Draft("B"));
        var elsewhere = await AddAsync(service, Draft("C") with { SiteId = site });
        Assert.Equal([0, 1, 0], new[] { a, b, elsewhere }.Select(Order));

        Assert.True((await service.SaveAsync(elsewhere, 1, Draft("C"), MapImageChange.Keep, Editor, default)).Succeeded);   // chuyển về nhóm chung
        Assert.Equal(2, Order(elsewhere));
        Assert.Equal("C · đổi site", _audited[^1].Entry.Detail);
        Assert.True((await service.SaveAsync(a, 1, Draft("A2") with { SortOrder = 9 }, MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.Equal(0, Order(a));

        int Order(Guid id) => service.State.Maps[id].Settings.SortOrder;
    }

    [Fact]
    public async Task Reordering_needs_exactly_the_siblings()
    {
        var service = await LoadedAsync();
        var (a, b, c) = (await AddAsync(service, Draft("A")), await AddAsync(service, Draft("B")), await AddAsync(service, Draft("C")));
        var child = await AddAsync(service, Draft("Con") with { ParentId = a });

        Assert.Equal(MapIssue.OrderInvalid, Only(await service.ReorderAsync([a, b], Editor, default)));
        Assert.Equal(MapIssue.OrderInvalid, Only(await service.ReorderAsync([a, b, child], Editor, default)));
        Assert.Equal(MapIssue.OrderInvalid, Only(await service.ReorderAsync([a, b, c, c], Editor, default)));
        Assert.Equal(MapIssue.NotFound, Only(await service.ReorderAsync([a, b, Guid.NewGuid()], Editor, default)));
        Assert.Equal(MapIssue.NotFound, Only(await service.ReorderAsync([], Editor, default)));

        Assert.True((await service.ReorderAsync([c, b, a], Editor, default)).Succeeded);
        Assert.Equal(["C", "B", "A"], new MapTree(service.State).Roots.Select(m => m.Settings.Name));
        Assert.Equal((2L, 1L, 2L), (service.State.Maps[a].Revision, service.State.Maps[b].Revision, service.State.Maps[c].Revision));   // B không đổi chỗ
        Assert.Equal(("maps_reordered", "C, B, A"), (_audited[^1].Entry.Code, _audited[^1].Entry.Detail));
    }

    // ───────────── Icon, đếm

    [Fact]
    public async Task Custom_icons_are_checked_used_and_deleted()
    {
        var service = await LoadedAsync();
        Assert.Equal(MapIssue.NameRequired, Only(await service.AddIconAsync("  ", ImageBytes.Png(16, 16), Editor, default)));
        Assert.Equal(MapIssue.TextTooLong, Only(await service.AddIconAsync(new string('x', 101), ImageBytes.Png(16, 16), Editor, default)));
        Assert.Equal(MapIssue.IconImageInvalid, Only(await service.AddIconAsync("a", ImageBytes.Jpeg(16, 16), Editor, default)));
        var icon = Assert.Single((await service.AddIconAsync(" Van ", ImageBytes.Png(16, 16), Editor, default)).Ids);
        Assert.Equal("Van", service.State.Icons[icon].Name);
        Assert.Equal([service.State.Icons[icon]], _store.Saved[^1].Changes.IconsAdded);

        var (a, b) = (_objects.AddInput(), _objects.AddInput());
        var id = await AddAsync(service, Draft("A", Item(a) with { IconKey = MapIconKeys.CustomKey(icon) }, Item(b)));
        Assert.Equal(1, service.State.CountIconUses(icon));
        var bad = await service.SaveAsync(id, 1, Draft("A", Item(a) with { IconKey = MapIconKeys.CustomKey(Guid.NewGuid()) }), MapImageChange.Keep, Editor, default);
        Assert.Equal(new MapProblem(MapIssue.IconInvalid, MapField.Items, a), Single(bad));

        Assert.True((await service.DeleteIconAsync(icon, Editor, default)).Succeeded);
        Assert.All(service.State.Maps[id].Settings.Items, i => Assert.Equal("", i.IconKey));
        Assert.Equal((2L, 0), (service.State.Maps[id].Revision, service.State.Icons.Count));
        Assert.Equal([icon], _store.Saved[^1].Changes.IconsRemoved.Select(i => i.Id));
        Assert.Equal("Van · 1 mục về icon mặc định", _audited[^1].Entry.Detail);
        Assert.Equal(MapIssue.NotFound, Only(await service.DeleteIconAsync(icon, Editor, default)));
    }

    [Fact]
    public async Task Icon_library_is_limited()
    {
        var image = MapIconImage.TryCreate(ImageBytes.Png(8, 8))!;
        _store.Current = MapCatalogState.Create([], Enumerable.Range(0, MapIconRow.MaxIcons).Select(i => new MapIconRow(Guid.NewGuid(), $"{i}", image)));
        var service = await LoadedAsync();
        Assert.Equal(MapIssue.TooManyIcons, Only(await service.AddIconAsync("x", ImageBytes.Png(8, 8), Editor, default)));
    }

    [Fact]
    public async Task Counts_for_delete_dialogs_cover_every_map()
    {
        var service = await LoadedAsync();
        var device = Guid.NewGuid();
        var (di, dout) = (MapObject.Input(device, 0), MapObject.Output(device, 0));
        _objects.Channels[di] = _objects.Channels[dout] = new MapChannelInfo("Kho", "x", null, false);
        var camera = _objects.AddCamera();
        var site = _objects.AddSite();
        await AddAsync(service, Draft("A", Item(di), Item(dout), Item(camera)) with { SiteId = site });
        await AddAsync(service, Draft("B", Item(di)));

        Assert.Equal((3, 0), (service.CountItemsOfDevices([device]), service.CountItemsOfDevices([camera.Id])));   // id camera không phải id thiết bị
        Assert.Equal((2, 1, 3), (service.CountItems([di]), service.CountItems([camera]), service.CountItems([di, dout])));
        Assert.Equal((true, false), (service.State.IsSiteInUse(site), service.State.IsSiteInUse(Guid.NewGuid())));
    }

    [Fact]
    public async Task Store_conflict_reloads_and_is_reported()
    {
        var service = await LoadedAsync();
        var id = await AddAsync(service, Draft("A"));
        _store.Current = State(service.State.Maps[id] with { Revision = 7 });
        _store.NextProblem = new MapProblem(MapIssue.ModifiedElsewhere);

        Assert.Equal(MapIssue.ModifiedElsewhere, Only(await service.SaveAsync(id, 1, Draft("B"), MapImageChange.Keep, Editor, default)));
        Assert.Equal(7, service.State.Maps[id].Revision);
        Assert.Single(_audited);   // không ghi nhật ký cho lần không lưu được
    }

    [Fact]
    public void Diff_refuses_a_picture_without_data_and_an_edited_icon()
    {
        var map = Row("A");
        var withImage = map with { Settings = map.Settings with { Image = new MapImageInfo(Guid.NewGuid(), MapImageFormat.Png, 1, 1, 1, "x") } };
        Assert.Throws<InvalidOperationException>(() => MapChangeSet.Diff(State(map), State(withImage), null));

        var icon = new MapIconRow(Guid.NewGuid(), "a", MapIconImage.TryCreate(ImageBytes.Png(8, 8))!);
        Assert.Throws<InvalidOperationException>(() =>
            MapChangeSet.Diff(MapCatalogState.Create([], [icon]), MapCatalogState.Create([], [icon with { Name = "b" }]), null));
    }

    private static MapIssue Only(CatalogWriteResult<MapProblem> result) => Single(result).Issue;

    private static MapProblem Single(CatalogWriteResult<MapProblem> result)
    {
        Assert.False(result.Succeeded);
        return Assert.Single(result.Problems).Problem;
    }

    private static Task<CatalogWriteResult<MapProblem>> SaveNewAsync(MapCatalogService service, MapDraft draft) =>
        service.SaveAsync(null, 0, draft, MapImageChange.Keep, Editor, default);

    private static async Task<Guid> AddAsync(MapCatalogService service, MapDraft draft)
    {
        var result = await SaveNewAsync(service, draft);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return Assert.Single(result.Ids);
    }

    private MapCatalogService NewService() => new(_store, _objects, _objects, (login, entry) => _audited.Add((login, entry)));

    private async Task<MapCatalogService> LoadedAsync()
    {
        var service = NewService();
        await service.ReloadAsync(default);
        return service;
    }
}
