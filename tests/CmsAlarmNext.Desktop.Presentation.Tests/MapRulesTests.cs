using System.Drawing;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>Cây bản đồ phía client — cùng luật <c>MapTree</c> của lõi.</summary>
public class MapCatalogTreeTests
{
    [Fact]
    public void Builds_parents_children_paths_and_depths()
    {
        var tree = new MapCatalogTree(Catalog().Maps);

        Assert.Equal([A, D], tree.Roots.Select(m => m.Id));
        Assert.Equal([B], tree.Children(A).Select(m => m.Id));
        Assert.Equal(["A", "B", "C"], tree.Path(C).Select(m => m.Name));
        Assert.Equal(2, tree.Depth(C));
        Assert.Equal(-1, tree.Depth(Id(99)));
        Assert.Empty(tree.Path(Id(99)));
        Assert.Equal(A, tree.First()?.Id);
    }

    [Fact]
    public void Broken_data_does_not_hang_maps_off_the_tree()
    {
        // Vòng A2 ↔ B2, cha không còn, id trùng
        var a2 = Map(Id(11), Id(12), "Vòng 1", null);
        var b2 = Map(Id(12), Id(11), "Vòng 2", null);
        var orphan = Map(Id(13), Id(77), "Mồ côi", null);
        var duplicate = Map(A, null, "Trùng", null);
        var tree = new MapCatalogTree([.. Catalog().Maps, a2, b2, orphan, duplicate]);

        Assert.Contains(tree.Roots, m => m.Id == Id(11));
        Assert.Contains(tree.Roots, m => m.Id == Id(12));
        Assert.Contains(tree.Roots, m => m.Id == Id(13));
        Assert.Equal("A", tree.Find(A)?.Name);   // id trùng: giữ bản đầu
        Assert.Single(tree.Path(Id(11)));
    }

    [Fact]
    public void Roots_are_ordered_by_sort_order_then_name()
    {
        var tree = new MapCatalogTree(
        [
            Map(Id(1), null, "b", null) with { SortOrder = 1 },
            Map(Id(2), null, "C", null),
            Map(Id(3), null, "a", null) with { SortOrder = 1 },
        ]);

        Assert.Equal(["C", "a", "b"], tree.Roots.Select(m => m.Name));
    }

    [Fact]
    public void Deepest_map_with_the_object_wins_then_name()
    {
        var tree = new MapCatalogTree(Catalog().Maps);

        Assert.Equal(C, tree.FindDeepest(X)?.Id);
        Assert.Equal(A, tree.FindDeepest(X, m => m.Id != C)?.Id);
        Assert.Equal(B, tree.FindDeepest(Y)?.Id);
        Assert.Null(tree.FindDeepest(MapObjectRef.Input(Device, 9)));

        var twins = new MapCatalogTree([Map(Id(21), null, "Zeta", null, Item(X)), Map(Id(22), null, " alpha", null, Item(X))]);
        Assert.Equal(Id(22), twins.FindDeepest(X)?.Id);
    }
}

/// <summary>Quy tắc nhảy — chép test <c>MapAlarmTests</c> của lõi (hai bên phải giữ giống nhau).</summary>
public class MapJumpRuleTests
{
    private static readonly MapObjectRef Door = X;
    private static readonly MapObjectRef Fence = Y;

    [Fact]
    public void Jumps_to_a_new_alarm_highest_priority_first()
    {
        var now = new[] { Alarm(Door, 1), Alarm(Fence, 3) };
        Assert.Equal(Fence, MapJumpRule.Choose([], now, null, true)?.Input);
        Assert.Null(MapJumpRule.Choose([], now, null, allowed: false));
        Assert.Null(MapJumpRule.Choose(now, now, null, true));
        Assert.Null(MapJumpRule.Choose(now, [], null, true));
    }

    [Fact]
    public void Lower_priority_does_not_take_the_screen_from_a_held_alarm()
    {
        MapAlarmDto[] before = [Alarm(Door, 3)];
        Assert.Null(MapJumpRule.Choose(before, [Alarm(Door, 3), Alarm(Fence, 2)], Door, true));
        Assert.Equal(Fence, MapJumpRule.Choose(before, [Alarm(Door, 3), Alarm(Fence, 3)], Door, true)?.Input);
        Assert.Equal(Fence, MapJumpRule.Choose(before, [Alarm(Door, 3), Alarm(Fence, 4)], Door, true)?.Input);
        Assert.Equal(Fence, MapJumpRule.Choose(before, [Alarm(Fence, 0)], Door, true)?.Input);
        Assert.Equal(Fence, MapJumpRule.Choose(before, [Alarm(Door, 3), Alarm(Fence, 0)], null, true)?.Input);
    }

    [Fact]
    public void A_bouncing_input_does_not_drag_the_screen_back()
    {
        MapAlarmDto[] before = [Alarm(Door, 3), Alarm(Fence, 3)];
        var bounced = Alarm(Fence, 3) with { At = DateTimeOffset.UnixEpoch.AddHours(1) };
        Assert.Null(MapJumpRule.Choose(before, [bounced, Alarm(Door, 3)], Door, true));
        Assert.Null(MapJumpRule.Choose(before, [bounced, Alarm(Door, 3)], null, true));
        Assert.Equal(Fence, MapJumpRule.Choose(before, [Alarm(Fence, 4), Alarm(Door, 3)], Door, true)?.Input);
        Assert.Null(MapJumpRule.Choose([Alarm(Door, 1)], [Alarm(Door, 4)], Door, true));
    }

    [Fact]
    public void Duplicate_rows_from_the_server_count_once_at_their_highest_priority()
    {
        MapAlarmDto[] before = [Alarm(Door, 1), Alarm(Door, 3)];
        Assert.Null(MapJumpRule.Choose(before, [Alarm(Door, 2)], null, true));
    }
}

public class ClientSceneBuilderTests
{
    [Fact]
    public void Missing_or_unknown_states_show_as_unknown_never_normal()
    {
        var map = Map(A, null, "A", null, Item(X), Item(Y), Item(Z));
        var live = new MapLiveDto(1, [new(X, MapPointState.Normal), new(Y, (MapPointState)99)], [], []);

        var states = ClientSceneBuilder.Build(map, live).Items.ToDictionary(i => ClientSceneBuilder.ToRef(i.Key), i => i.State);

        Assert.Equal(SceneState.Normal, states[X]);
        Assert.Equal(SceneState.Unknown, states[Y]);
        Assert.Equal(SceneState.Unknown, states[Z]);
        Assert.All(ClientSceneBuilder.Build(map, null).Items, i => Assert.Equal(SceneState.Unknown, i.State));
    }

    [Fact]
    public void Alarms_are_drawn_on_top_and_links_carry_the_abnormal_count()
    {
        var map = Map(A, null, "A", null, Item(X), Item(MapObjectRef.Map(B)), Item(Y));
        var live = new MapLiveDto(1, [new(X, MapPointState.Alarm), new(Y, MapPointState.Normal)], [new(B, 3)], []);

        var items = ClientSceneBuilder.Build(map, live).Items;

        Assert.Equal(SceneState.Alarm, items[^1].State);
        Assert.Equal(3, items.Single(i => i.Key.Kind == SceneItemKind.Link).Badge);
        Assert.All(items.Where(i => i.Key.Kind != SceneItemKind.Link), i => Assert.Equal(0, i.Badge));
    }

    [Fact]
    public void Icons_names_and_limits_are_made_safe_for_the_renderer()
    {
        var custom = Guid.NewGuid();
        MapItemDto[] items =
        [
            Item(X) with { IconKey = "builtin:door" },
            Item(Y) with { IconKey = "builtin:không-có", IconSize = 500, Label = new MapLabelDto(false, double.NaN, null) },
            Item(Z) with { IconKey = "custom:" + custom.ToString("N"), Name = "Cửa kho" },
            Item(MapObjectRef.Output(Device, 3)) with { IconKey = "custom:hỏng", Fence = new([new(0, 0)], 4, null) },
            Item(MapObjectRef.Camera(Id(50))) with { CameraView = new(-90, 500) },
            Item(new MapObjectRef(MapObjectKind.Site, Id(60), 0)),
        ];

        var scene = ClientSceneBuilder.Build(Map(A, null, "A", null, items), null);

        Assert.Equal(5, scene.Items.Length);   // mục Site chỉ có trên GIS
        var byRef = scene.Items.ToDictionary(i => ClientSceneBuilder.ToRef(i.Key));
        Assert.Equal(IconShapes.Names.Contains("door") ? "door" : "sensor", byRef[X].Icon);
        Assert.Equal("sensor", byRef[Y].Icon);
        Assert.Equal(MapLimits.MaxIconSize, byRef[Y].IconSize);
        Assert.Equal(MapLimits.DefaultFontSize, byRef[Y].Label.FontSize);
        Assert.Equal("DI1", byRef[Y].Label.Text);
        Assert.Equal("custom:" + custom.ToString("N"), byRef[Z].Icon);
        Assert.Equal("Cửa kho", byRef[Z].Label.Text);
        var output = byRef[MapObjectRef.Output(Device, 3)];
        Assert.Equal("relay", output.Icon);
        Assert.Null(output.Fence);   // một điểm không thành hàng rào
        Assert.Equal(new SceneCone(270, MapLimits.MaxViewAngle), byRef[MapObjectRef.Camera(Id(50))].Cone);
    }

    [Fact]
    public void Image_size_comes_from_the_decoded_image_then_the_server_then_the_default()
    {
        var map = Map(A, null, "A", ImageA);

        Assert.Equal(new SizeF(800, 600), ClientSceneBuilder.Build(map, null).ImageSize);
        Assert.Equal(new SizeF(600, 800), ClientSceneBuilder.Build(map, null, new SizeF(600, 800)).ImageSize);
        Assert.False(ClientSceneBuilder.Build(Map(C, null, "C", null), null).HasImage);
    }

    [Fact]
    public void Keys_round_trip()
    {
        foreach (var target in new[] { X, MapObjectRef.Output(Device, 2), MapObjectRef.Camera(Id(5)), MapObjectRef.Map(B), new MapObjectRef(MapObjectKind.Site, Id(6), 0) })
        {
            Assert.Equal(target, ClientSceneBuilder.ToRef(ClientSceneBuilder.ToKey(target)));
        }
    }
}
