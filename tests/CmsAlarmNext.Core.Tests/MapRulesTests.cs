using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>MAP-01: kiểm giá trị bản đồ, mục, hàng rào, icon; cây cha / con; "Cần xem lại".</summary>
public sealed class MapRulesTests
{
    private static readonly Guid Device = Guid.NewGuid();

    internal static MapItem Item(MapObject? item = null, double x = 0.5, double y = 0.5) => MapItem.Create(item ?? MapObject.Input(Device, 0), new MapPoint(x, y));

    internal static MapFence Fence(params (double X, double Y)[] points) =>
        new((points.Length == 0 ? [(0.1, 0.1), (0.9, 0.1)] : points).Select(p => new MapPoint(p.X, p.Y)).ToValueList(), MapFence.DefaultWidth, null);

    internal static MapDraft Draft(string name = "Tầng 1", params MapItem[] items) => MapDraft.Create(name) with { Items = items.ToValueList() };

    internal static MapRow Row(string name, Guid? parent = null, int order = 0, Guid? id = null, params MapItem[] items) =>
        new(id ?? Guid.NewGuid(), 1, Draft(name, items) with { ParentId = parent, SortOrder = order });

    internal static MapCatalogState State(params MapRow[] maps) => MapCatalogState.Create(maps, []);

    [Fact]
    public void A_new_map_and_a_new_item_are_valid()
    {
        Assert.Empty(MapRules.Validate(Draft("Tầng 1", Item(), Item(MapObject.Output(Device, 0)), Item(MapObject.Camera(Guid.NewGuid())), Item(MapObject.Map(Guid.NewGuid())))));
        Assert.Equal((24, "", 6.75, false), (Item().IconSize, Item().IconKey, Item().Label.FontSize, Item().Label.Hidden));   // như CMS cũ
    }

    [Fact]
    public void Map_text_and_ids_are_checked()
    {
        Assert.Equal(new MapProblem(MapIssue.NameRequired, MapField.Name), Assert.Single(MapRules.Validate(Draft(""))));
        Assert.Empty(MapRules.Validate(Draft(new string('x', 100))));
        Assert.Equal(new MapProblem(MapIssue.TextTooLong, MapField.Name), Assert.Single(MapRules.Validate(Draft(new string('x', 101)))));
        Assert.Empty(MapRules.Validate(Draft() with { Note = new string('x', 500) }));
        Assert.Equal(new MapProblem(MapIssue.TextTooLong, MapField.Note), Assert.Single(MapRules.Validate(Draft() with { Note = new string('x', 501) })));
        Assert.Equal(MapIssue.SiteNotFound, Assert.Single(MapRules.Validate(Draft() with { SiteId = Guid.Empty })).Issue);
        Assert.Equal(MapIssue.ParentNotFound, Assert.Single(MapRules.Validate(Draft() with { ParentId = Guid.Empty })).Issue);
        Assert.Equal(MapIssue.OrderInvalid, Assert.Single(MapRules.Validate(Draft() with { SortOrder = -1 })).Issue);
    }

    [Theory]
    [InlineData(MapObjectKind.Input, 0, true)]
    [InlineData(MapObjectKind.Output, 5, true)]
    [InlineData(MapObjectKind.Input, -1, false)]
    [InlineData(MapObjectKind.Camera, 0, true)]
    [InlineData(MapObjectKind.Camera, 1, false)]   // hai khoá khác nhau cùng trỏ một camera
    [InlineData(MapObjectKind.Map, 1, false)]
    [InlineData((MapObjectKind)99, 0, false)]
    public void Object_key_is_checked(MapObjectKind kind, int index, bool valid)
    {
        AssertItem(Item(new MapObject(kind, Guid.NewGuid(), index)), MapIssue.ObjectInvalid, valid);
        Assert.False(new MapObject(kind, Guid.Empty, 0).IsValid);
    }

    [Fact]
    public void The_same_object_is_placed_only_once_per_map()
    {
        var problem = Assert.Single(MapRules.Validate(Draft("A", Item(x: 0.1), Item(x: 0.2), Item(MapObject.Input(Device, 1)), Item(MapObject.Output(Device, 0)))));
        Assert.Equal(new MapProblem(MapIssue.ObjectDuplicate, MapField.Items, MapObject.Input(Device, 0)), problem);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 1, true)]
    [InlineData(-0.001, 0.5, false)]
    [InlineData(0.5, 1.001, false)]
    [InlineData(double.NaN, 0.5, false)]
    [InlineData(0.5, double.NaN, false)]
    [InlineData(double.PositiveInfinity, 0.5, false)]
    public void Position_must_be_inside_the_picture(double x, double y, bool valid)
    {
        AssertItem(Item(x: x, y: y), MapIssue.PositionInvalid, valid);
        AssertItem(Item() with { Fence = Fence((0.5, 0.5), (x, y)) }, MapIssue.FencePointsInvalid, valid);
    }

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(96, true)]
    [InlineData(97, false)]
    public void Icon_size_range(int size, bool valid) => AssertItem(Item() with { IconSize = size }, MapIssue.IconSizeInvalid, valid);

    [Theory]
    [InlineData(4.9, false)]
    [InlineData(5, true)]
    [InlineData(24, true)]
    [InlineData(24.1, false)]
    [InlineData(double.NaN, false)]
    public void Label_font_range(double size, bool valid) => AssertItem(Item() with { Label = new MapLabel(false, size, null) }, MapIssue.LabelInvalid, valid);

    [Theory]
    [InlineData(-1, 1, true)]
    [InlineData(1.01, 0, false)]
    [InlineData(0, -1.01, false)]
    [InlineData(double.NaN, 0, false)]
    public void Label_offset_range(double dx, double dy, bool valid)
    {
        AssertItem(Item() with { Label = MapLabel.Default with { Offset = new MapOffset(dx, dy) } }, MapIssue.LabelInvalid, valid);
        AssertItem(Item() with { Fence = Fence() with { LabelOffset = new MapOffset(dx, dy) } }, MapIssue.LabelInvalid, valid);
    }

    [Fact]
    public void Only_inputs_can_have_a_fence()
    {
        Assert.Empty(MapRules.Validate(Draft("A", Item() with { Fence = Fence() })));
        foreach (var item in new[] { MapObject.Output(Device, 0), MapObject.Camera(Device), MapObject.Map(Device) })
        {
            AssertItem(Item(item) with { Fence = Fence() }, MapIssue.FenceNotAllowed, false);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void Fence_point_count(int count, bool valid) =>
        AssertItem(Item() with { Fence = new MapFence(Enumerable.Repeat(new MapPoint(0.5, 0.5), count).ToValueList(), 4, null) }, MapIssue.FencePointsInvalid, valid);

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    public void Fence_width(int width, bool valid) => AssertItem(Item() with { Fence = Fence() with { Width = width } }, MapIssue.FenceWidthInvalid, valid);

    [Theory]
    [InlineData("", true)]
    [InlineData("builtin:sensor", true)]
    [InlineData(" BUILTIN:Camera ", true)]   // chuẩn hoá trước khi kiểm
    [InlineData("builtin:la", false)]
    [InlineData("builtin:", false)]
    [InlineData("custom:0123456789abcdef0123456789abcdef", true)]
    [InlineData("custom:00000000000000000000000000000000", false)]
    [InlineData("custom:01234567-89ab-cdef-0123-456789abcdef", false)]
    [InlineData("custom:../../x", false)]
    [InlineData("sensor", false)]
    public void Icon_key_format(string key, bool valid)
    {
        var draft = MapRules.Normalize(Draft("A", Item() with { IconKey = key }));
        Assert.Equal(!valid, MapRules.Validate(draft).Any(p => p.Issue == MapIssue.IconInvalid));
    }

    [Fact]
    public void Custom_icon_key_round_trips()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, MapIconKeys.CustomId(MapIconKeys.CustomKey(id)));
        Assert.Null(MapIconKeys.CustomId("builtin:sensor"));
        Assert.Equal(14, MapIconKeys.Builtin.Count);
        Assert.All(MapIconKeys.Builtin, n => Assert.True(MapIconKeys.IsBuiltin(MapIconKeys.BuiltinKey(n))));
    }

    [Fact]
    public void Too_many_items_is_one_problem_not_thousands()
    {
        var items = Enumerable.Range(0, MapDraft.MaxItems + 1).Select(i => Item(MapObject.Input(Device, i), x: 9)).ToValueList();
        Assert.Equal(new MapProblem(MapIssue.TooManyItems, MapField.Items), Assert.Single(MapRules.Validate(Draft() with { Items = items })));
        Assert.Empty(MapRules.Validate(Draft() with { Items = items.Take(MapDraft.MaxItems).Select(i => i with { Position = default }).ToValueList() }));
    }

    [Fact]
    public void Normalizing_trims_and_gives_items_a_fixed_order()
    {
        var items = new[] { Item(MapObject.Map(Device)), Item(MapObject.Input(Device, 2)), Item(MapObject.Camera(Device)), Item(MapObject.Input(Device, 1)) };
        var a = MapRules.Normalize(Draft("  Tầng 1 ", items) with { Note = " x " });
        var b = MapRules.Normalize(Draft("Tầng 1", [.. items.Reverse()]) with { Note = "x" });

        Assert.Equal(a, b);
        Assert.Equal([MapObjectKind.Input, MapObjectKind.Input, MapObjectKind.Camera, MapObjectKind.Map], a.Items.Select(i => i.Object.Kind));
        Assert.Equal(1, a.Items[0].Object.Index);
    }

    [Fact]
    public void Drafts_compare_by_content_down_to_fence_points()
    {
        MapDraft Build(double x) => Draft("A", Item() with { Fence = Fence((0.1, 0.1), (x, 0.2)) });
        Assert.Equal(Build(0.3), Build(0.3));
        Assert.NotEqual(Build(0.3), Build(0.4));
        Assert.Equal([MapField.Items], MapRules.ChangedFields(Build(0.3), Build(0.4)));
        Assert.Equal(
            [MapField.Name, MapField.Site, MapField.Parent, MapField.SortOrder, MapField.Note, MapField.Image],
            MapRules.ChangedFields(Draft("A"),
                Draft("B") with { SiteId = Device, ParentId = Device, SortOrder = 1, Note = "x", Image = new MapImageInfo(Device, MapImageFormat.Png, 1, 1, 1, "") }));
    }

    [Fact]
    public void Name_key_ignores_case_and_outer_spaces()
    {
        Assert.Equal("tầng 1", MapRules.NameKey("  TẦNG 1 "));
        Assert.NotEqual(MapRules.NameKey("Tầng 1"), MapRules.NameKey("Tầng  1"));
    }

    // ───────────── Cây

    [Fact]
    public void Tree_orders_children_by_position_then_name()
    {
        var root = Row("Toà A");
        var (f2, f1, b1) = (Row("tầng 2", root.Id, 1), Row("Tầng 1", root.Id, 1), Row("Hầm", root.Id, 0));
        var tree = new MapTree(State(root, f2, f1, b1, Row("Tổng thể", order: 5)));

        Assert.Equal(["Toà A", "Tổng thể"], tree.Roots.Select(m => m.Settings.Name));
        Assert.Equal(["Hầm", "Tầng 1", "tầng 2"], tree.Children(root.Id).Select(m => m.Settings.Name));
        Assert.Empty(tree.Children(Guid.NewGuid()));
    }

    [Fact]
    public void Path_depth_and_descendants_follow_the_parents()
    {
        var a = Row("A");
        var b = Row("B", a.Id);
        var c = Row("C", b.Id);
        var tree = new MapTree(State(a, b, c));

        Assert.Equal(["A", "B", "C"], tree.Path(c.Id).Select(m => m.Settings.Name));
        Assert.Equal((0, 2, -1), (tree.Depth(a.Id), tree.Depth(c.Id), tree.Depth(Guid.NewGuid())));
        Assert.Equal(["B", "C"], tree.Descendants(a.Id).Select(m => m.Settings.Name));
        Assert.Empty(tree.Descendants(c.Id));
    }

    [Fact]
    public void Broken_tree_data_never_hangs_and_hides_no_map()
    {
        var (idA, idB, idSelf) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var a = Row("A", idB, id: idA);          // vòng A ↔ B
        var b = Row("B", idA, id: idB);
        var child = Row("Con của A", idA);
        var self = Row("Tự trỏ", idSelf, id: idSelf);
        var orphan = Row("Mồ côi", Guid.NewGuid());
        var tree = new MapTree(State(a, b, child, self, orphan));

        Assert.Equal(["A", "B", "Mồ côi", "Tự trỏ"], tree.Roots.Select(m => m.Settings.Name));
        Assert.Equal(["Con của A"], tree.Descendants(idA).Select(m => m.Settings.Name));
        Assert.Equal(1, tree.Depth(child.Id));
    }

    [Fact]
    public void Cycle_check_covers_self_child_and_grandchild()
    {
        var a = Row("A");
        var b = Row("B", a.Id);
        var c = Row("C", b.Id);
        var state = State(a, b, c, Row("D"));

        Assert.True(MapTree.WouldCycle(state, a.Id, a.Id));
        Assert.True(MapTree.WouldCycle(state, a.Id, b.Id));
        Assert.True(MapTree.WouldCycle(state, a.Id, c.Id));
        Assert.False(MapTree.WouldCycle(state, c.Id, a.Id));
        Assert.False(MapTree.WouldCycle(state, a.Id, state.Maps.Values.Single(m => m.Settings.Name == "D").Id));
        Assert.False(MapTree.WouldCycle(state, a.Id, Guid.NewGuid()));
    }

    [Fact]
    public void Alarm_goes_to_the_deepest_map_then_by_name()
    {
        var input = MapObject.Input(Device, 0);
        var root = Row("Tổng thể", items: Item(input));
        // Id của "Tầng 1" nhỏ hơn: xếp theo id thì ra sai
        var floor = Row("Tầng 1", root.Id, id: new Guid(1, 0, 0, new byte[8]), items: Item(input));
        var other = Row("Sân", root.Id, id: new Guid(2, 0, 0, new byte[8]), items: Item(input));

        Assert.Equal("Tổng thể", new MapTree(State(root)).FindDeepest(input)?.Settings.Name);
        Assert.Equal("Tầng 1", new MapTree(State(root, floor)).FindDeepest(input)?.Settings.Name);
        Assert.Equal("Sân", new MapTree(State(root, floor, other)).FindDeepest(input)?.Settings.Name);
        Assert.Null(new MapTree(State(root)).FindDeepest(MapObject.Output(Device, 0)));

        // Chỉ trong các bản đồ được phép (site đang làm việc — MAP-06): sâu nhất trong số đó, không có thì null
        var tree = new MapTree(State(root, floor, other));
        Assert.Equal("Tầng 1", tree.FindDeepest(input, m => m.Settings.Name != "Sân")?.Settings.Name);
        Assert.Equal("Tổng thể", tree.FindDeepest(input, m => m.Id == root.Id)?.Settings.Name);
        Assert.Null(tree.FindDeepest(input, _ => false));
    }

    // ───────────── Cần xem lại

    [Fact]
    public void Review_reports_missing_picture_missing_and_deleted_objects()
    {
        var objects = new FakeMapObjects();
        var (ok, deleted, camera) = (objects.AddInput(), objects.AddInput(), objects.AddCamera());
        objects.Channels[deleted] = objects.Channels[deleted] with { DeviceDeleted = true };
        objects.Cameras[camera.Id] = objects.Cameras[camera.Id] with { Deleted = true };
        var missing = MapObject.Output(Guid.NewGuid(), 0);
        var deadLink = MapObject.Map(Guid.NewGuid());
        var target = Row("Tầng 2");

        var review = Review(objects, Draft("A", Item(ok), Item(deleted), Item(camera), Item(missing), Item(deadLink), Item(MapObject.Map(target.Id))), target);

        Assert.True(review is { Complete: true, NeedsReview: true });
        Assert.Equal(
            [
                new MapWarning(MapWarningKind.ImageMissing), new MapWarning(MapWarningKind.ObjectDeleted, deleted), new MapWarning(MapWarningKind.ObjectDeleted, camera),
                new MapWarning(MapWarningKind.ObjectMissing, missing), new MapWarning(MapWarningKind.ObjectMissing, deadLink),
            ],
            review.Warnings);
    }

    [Fact]
    public void Geo_map_without_a_picture_is_not_a_warning()
    {
        // Bản đồ GIS: nền là ô bản đồ, không có ảnh nền — không báo "chưa có ảnh nền" (mặt bằng thì vẫn báo)
        var objects = new FakeMapObjects();
        var geo = MapDraft.CreateGeo("GIS") with { Items = [Item(objects.AddInput())] };
        Assert.True(Review(objects, geo) is { Complete: true, NeedsReview: false });
        Assert.Equal([new MapWarning(MapWarningKind.ImageMissing)], Review(objects, Draft("A")).Warnings);
    }

    [Fact]
    public void Fence_without_a_flashing_rule_needs_review()
    {
        var objects = new FakeMapObjects();
        var (with, without, icon) = (objects.AddInput(), objects.AddInput(), objects.AddInput());
        objects.FlashInputs.Add(with);
        var draft = WithImage(Draft("A", Item(with) with { Fence = Fence() }, Item(without) with { Fence = Fence() }, Item(icon)));

        Assert.Equal([new MapWarning(MapWarningKind.FenceWithoutFlashRule, without)], Review(objects, draft).Warnings);

        objects.RulesLoaded = false;   // chưa rõ ≠ không có luật
        Assert.Equal((0, false), (Review(objects, draft).Warnings.Count, Review(objects, draft).Complete));
    }

    [Fact]
    public void Catalogs_not_loaded_is_incomplete_not_a_warning()
    {
        var objects = new FakeMapObjects();
        var draft = WithImage(Draft("A", Item(objects.AddInput()), Item(objects.AddCamera())));
        Assert.True(Review(objects, draft) is { Complete: true, NeedsReview: false });

        objects.Loaded = false;
        Assert.True(Review(objects, draft) is { Complete: false, NeedsReview: false });
    }

    [Theory]
    [InlineData(0, 10, true)]
    [InlineData(359, 180, true)]
    [InlineData(-1, 60, false)]
    [InlineData(360, 60, false)]
    [InlineData(90, 9, false)]
    [InlineData(90, 181, false)]
    public void Camera_view_range_is_checked(int direction, int angle, bool valid)
    {
        var camera = Item(MapObject.Camera(Guid.NewGuid())) with { CameraView = new MapCameraView(direction, angle) };
        AssertItem(camera, MapIssue.CameraViewInvalid, valid);
    }

    [Fact]
    public void Only_cameras_have_a_view_direction_and_it_defaults_to_none()
    {
        Assert.Null(Item(MapObject.Camera(Guid.NewGuid())).CameraView);
        AssertItem(Item() with { CameraView = new MapCameraView(0, 60) }, MapIssue.CameraViewNotAllowed, valid: false);
        AssertItem(Item(MapObject.Map(Guid.NewGuid())) with { CameraView = new MapCameraView(0, 60) }, MapIssue.CameraViewNotAllowed, valid: false);
        var camera = Item(MapObject.Camera(Guid.NewGuid()));
        Assert.NotEqual(camera, camera with { CameraView = new MapCameraView(0, 60) });   // so sánh bằng tính cả hướng
        Assert.Equal((359, 1, 0), (MapCameraView.NormalizeDirection(-1), MapCameraView.NormalizeDirection(361), MapCameraView.NormalizeDirection(359.6)));
    }

    [Fact]
    public void Sites_go_only_on_gis_maps()
    {
        // GIS-04: chủ dự án chốt 2026-12-06 — mặt bằng không đặt được site
        var site = MapObject.Site(Guid.NewGuid());
        AssertItem(Item(site), MapIssue.SiteItemNotAllowed, valid: false);
        Assert.Empty(MapRules.Validate(MapDraft.CreateGeo("GIS") with { Items = [Item(site)] }));
        Assert.True(site.IsValid);
        Assert.False(new MapObject(MapObjectKind.Site, site.Id, 1).IsValid);
        Assert.False(MapObject.Site(Guid.Empty).IsValid);
    }

    [Fact]
    public void A_site_on_a_map_is_checked_against_the_site_list_and_blocks_deleting_it()
    {
        var objects = new FakeMapObjects();
        var (site, gone) = (objects.AddSite(), Guid.NewGuid());
        var draft = MapDraft.CreateGeo("GIS") with { Items = [Item(MapObject.Site(site)), Item(MapObject.Site(gone), 0.4, 0.4)] };
        var references = new MapReferences(objects.FindChannel, objects.FindCamera, objects.SiteExists, objects.HasFlashRule) { Site = objects.FindSite };
        var review = MapWarnings.Review(draft, State(), references);
        Assert.Equal([new MapWarning(MapWarningKind.ObjectMissing, MapObject.Site(gone))], review.Warnings);
        Assert.True(review.Complete);

        objects.Loaded = false;
        Assert.False(MapWarnings.Review(draft, State(), references).Complete);   // chưa nạp site: "chưa kiểm hết", không báo thiếu

        // Site đang đặt trên bản đồ (không chỉ site của bản đồ) ⇒ không xoá được site
        var state = State(new MapRow(Guid.NewGuid(), 1, draft));
        Assert.Equal((true, true, false), (state.IsSiteInUse(site), state.IsSiteInUse(gone), state.IsSiteInUse(Guid.NewGuid())));
    }

    private static MapDraft WithImage(MapDraft draft) => draft with { Image = new MapImageInfo(Guid.NewGuid(), MapImageFormat.Png, 10, 10, 40, "x") };

    private static MapReview Review(FakeMapObjects objects, MapDraft draft, params MapRow[] maps) => MapWarnings.Review(draft, State(maps),
        new MapReferences(objects.FindChannel, objects.FindCamera, objects.SiteExists, objects.HasFlashRule));

    private static void AssertItem(MapItem item, MapIssue issue, bool valid)
    {
        var problems = MapRules.Validate(Draft("A", item));
        Assert.Equal(valid ? [] : [new MapProblem(issue, MapField.Items, item.Object)], problems);
    }
}
