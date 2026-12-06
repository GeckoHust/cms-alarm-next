using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>MAP-01: bảng trạng thái (kế hoạch bản đồ 3.4), đếm, trạng thái bản đồ con.</summary>
public sealed class MapStatesTests
{
    private static readonly MapChannelLive Connected = new(true, false, MapConnection.Connected, false, false);

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]    // NO: mức 1 là bất thường
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]    // NC: mức 0 là bất thường
    public void Contact_type_decides_what_is_abnormal(bool normallyClosed, bool level, bool abnormal)
    {
        Assert.Equal(abnormal, InputLevel.IsAbnormal(normallyClosed, level));
        Assert.Equal(abnormal ? MapVisual.Active : MapVisual.Normal, Input(Connected with { NormallyClosed = normallyClosed, Level = level }));
    }

    [Fact]
    public void Unknown_disconnected_disabled_and_normal_are_four_different_things()
    {
        Assert.Equal(MapVisual.Normal, Input(Connected));
        Assert.Equal(MapVisual.Unknown, Input(Connected with { Connection = MapConnection.Unknown }));
        Assert.Equal(MapVisual.Unknown, Input(Connected with { Level = null }));
        Assert.Equal(MapVisual.Disconnected, Input(Connected with { Connection = MapConnection.Disconnected }));
        Assert.Equal(MapVisual.Disabled, Input(Connected with { DeviceEnabled = false }));
        Assert.Equal(MapVisual.Bypassed, Input(Connected with { Bypassed = true }));
        Assert.Equal(MapConnection.Unknown, default);
    }

    [Theory]
    [InlineData(MapConnection.Disconnected, MapVisual.Disconnected)]
    [InlineData(MapConnection.Unknown, MapVisual.Unknown)]
    public void A_stale_value_is_never_shown(MapConnection connection, MapVisual expected)
    {
        foreach (var level in new bool?[] { true, false, null })
        {
            Assert.Equal(expected, Input(Connected with { Connection = connection, Level = level }));
            Assert.Equal(expected, MapStates.ForOutput(Found(Connected with { Connection = connection, Level = level })));
        }
    }

    [Fact]
    public void KB52_a_held_alarm_beats_disconnected_unknown_and_not_loaded()
    {
        Assert.Equal(MapVisual.Alarm, Input(Connected, alarm: true));
        Assert.Equal(MapVisual.Alarm, Input(Connected with { Level = true }, alarm: true));
        Assert.Equal(MapVisual.Alarm, Input(Connected with { Connection = MapConnection.Disconnected }, alarm: true));
        Assert.Equal(MapVisual.Alarm, Input(Connected with { Connection = MapConnection.Unknown, Level = null }, alarm: true));
        Assert.Equal(MapVisual.Alarm, MapStates.ForInput(Lookup<MapChannelLive>.Unknown, alarmHeld: true));
        // Bỏ qua và đã tắt thì không nháy (như CMS cũ)
        Assert.Equal(MapVisual.Bypassed, Input(Connected with { Bypassed = true }, alarm: true));
        Assert.Equal(MapVisual.Disabled, Input(Connected with { DeviceEnabled = false }, alarm: true));
    }

    [Fact]
    public void Not_loaded_is_not_gone()
    {
        Assert.Equal(MapVisual.NotLoaded, MapStates.ForInput(Lookup<MapChannelLive>.Unknown, false));
        Assert.Equal(MapVisual.NotLoaded, MapStates.ForOutput(Lookup<MapChannelLive>.Unknown));
        Assert.Equal(MapVisual.NotLoaded, MapStates.ForCamera(Lookup<MapCameraLive>.Unknown));
        Assert.Equal(MapVisual.Gone, MapStates.ForInput(Lookup<MapChannelLive>.Missing, false));
        Assert.Equal(MapVisual.Gone, MapStates.ForOutput(Lookup<MapChannelLive>.Missing));
        Assert.Equal(MapVisual.Gone, MapStates.ForCamera(Lookup<MapCameraLive>.Missing));
        Assert.Equal(MapVisual.Gone, Input(Connected with { DeviceDeleted = true }));
        Assert.Equal(MapVisual.Gone, Input(Connected with { DeviceDeleted = true, DeviceEnabled = false }));
    }

    [Fact]
    public void Output_shows_on_or_off_only_when_surely_read()
    {
        Assert.Equal(MapVisual.On, MapStates.ForOutput(Found(Connected with { Level = true })));
        Assert.Equal(MapVisual.On, MapStates.ForOutput(Found(Connected with { Level = true, NormallyClosed = true })));   // NO / NC không áp cho đầu ra
        Assert.Equal(MapVisual.Off, MapStates.ForOutput(Found(Connected)));
        Assert.Equal(MapVisual.Unknown, MapStates.ForOutput(Found(Connected with { Level = null })));
        Assert.Equal(MapVisual.Disabled, MapStates.ForOutput(Found(Connected with { DeviceEnabled = false })));
        Assert.Equal(MapVisual.Gone, MapStates.ForOutput(Found(Connected with { DeviceDeleted = true })));
    }

    [Theory]
    [InlineData(true, false, MapConnection.Connected, MapVisual.Normal)]
    [InlineData(true, false, MapConnection.Disconnected, MapVisual.Disconnected)]
    [InlineData(true, false, MapConnection.Unknown, MapVisual.Unknown)]
    [InlineData(false, false, MapConnection.Connected, MapVisual.Disabled)]
    [InlineData(true, true, MapConnection.Connected, MapVisual.Gone)]
    public void Camera_states(bool enabled, bool deleted, MapConnection connection, MapVisual expected) =>
        Assert.Equal(expected, MapStates.ForCamera(Lookup<MapCameraLive>.Found(new MapCameraLive(enabled, deleted, connection))));

    [Fact]
    public void Summary_counts_and_finds_the_worst()
    {
        var summary = MapSummary.Of(Enum.GetValues<MapVisual>());
        Assert.Equal(new MapSummary(Total: 10, Alarm: 1, Active: 1, Disconnected: 1, Unknown: 2, Disabled: 2), summary);
        Assert.Equal(2, summary.Abnormal);

        MapVisual Worst(params MapVisual[] visuals) => MapSummary.Of(visuals).Worst;
        Assert.Equal(MapVisual.Alarm, Worst(MapVisual.Normal, MapVisual.Active, MapVisual.Alarm, MapVisual.Disconnected));
        Assert.Equal(MapVisual.Active, Worst(MapVisual.Unknown, MapVisual.Active, MapVisual.Disconnected));
        Assert.Equal(MapVisual.Disconnected, Worst(MapVisual.Unknown, MapVisual.Disconnected, MapVisual.Normal));
        Assert.Equal(MapVisual.Unknown, Worst(MapVisual.Normal, MapVisual.NotLoaded));   // chưa đọc được ≠ bình thường
        Assert.Equal(MapVisual.Normal, Worst(MapVisual.Off, MapVisual.Disabled));
        Assert.Equal(MapVisual.Disabled, Worst(MapVisual.Disabled, MapVisual.Bypassed));
        Assert.Equal(MapVisual.Empty, Worst());   // không có mục nào ≠ bình thường
        Assert.Equal(MapVisual.Empty, Worst(MapVisual.Gone));
    }

    [Fact]
    public void Link_shows_the_worst_of_the_target_and_everything_below_it()
    {
        var live = new FakeMapObjects();
        var (input, camera) = (Live(live, Connected), MapObject.Camera(Guid.NewGuid()));
        live.LiveCameras[camera.Id] = new MapCameraLive(true, false, MapConnection.Disconnected);
        var root = MapRulesTests.Row("Tổng thể");
        var building = MapRulesTests.Row("Toà A", root.Id, items: MapRulesTests.Item(input));
        var floor = MapRulesTests.Row("Tầng 1", building.Id, items: [MapRulesTests.Item(camera), MapRulesTests.Item(input)]);
        var view = new MapStateView(MapRulesTests.State(root, building, floor), live, []);

        Assert.Equal(MapVisual.Disconnected, view.Of(MapObject.Map(building.Id)));
        Assert.Equal(MapVisual.Normal, view.OwnSummary(building.Id).Worst);
        Assert.Equal(new MapSummary(2, 0, 0, 1, 0, 0), view.Summary(root.Id));   // đầu vào đặt hai nơi đếm một lần
        Assert.Equal(MapVisual.Gone, view.Of(MapObject.Map(Guid.NewGuid())));

        var alarmed = new MapStateView(MapRulesTests.State(root, building, floor), live, [new MapAlarm(input, 3, false, default)]);
        Assert.Equal(MapVisual.Alarm, alarmed.Of(MapObject.Map(root.Id)));
        Assert.Equal(MapVisual.Alarm, alarmed.Of(input));
    }

    [Fact]
    public void View_keeps_the_alarm_list_it_was_built_from_in_order()
    {
        // MAP-06: dải báo động đọc từ cùng ảnh chụp với màu trên bản đồ — không hỏi lại nguồn (có thể đã đổi giữa hai lần đọc)
        var live = new FakeMapObjects();
        var (a, b) = (Live(live, Connected), MapObject.Input(Guid.NewGuid(), 1));
        var source = new List<MapAlarm> { new(b, 4, false, default), new(a, 1, true, default) };
        var view = new MapStateView(MapRulesTests.State(MapRulesTests.Row("Tổng thể", items: MapRulesTests.Item(a))), live, source);
        source.Clear();

        Assert.Equal([b, a], view.Alarms.Select(x => x.Input));
        Assert.Equal(MapVisual.Alarm, view.Of(a));
        Assert.Empty(new MapStateView(MapCatalogState.Empty, live, []).Alarms);
    }

    [Fact]
    public void Links_pointing_at_each_other_do_not_loop()
    {
        var live = new FakeMapObjects();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var state = MapRulesTests.State(
            MapRulesTests.Row("A", id: a, items: MapRulesTests.Item(MapObject.Map(b))), MapRulesTests.Row("B", id: b, items: MapRulesTests.Item(MapObject.Map(a))));
        Assert.Equal(MapVisual.Empty, new MapStateView(state, live, []).Of(MapObject.Map(a)));
    }

    [Fact]
    public void Each_object_is_read_once_per_view()
    {
        var live = new FakeMapObjects();
        var input = Live(live, Connected);
        var root = MapRulesTests.Row("A", items: MapRulesTests.Item(input));
        var view = new MapStateView(MapRulesTests.State(root, MapRulesTests.Row("B", root.Id, items: MapRulesTests.Item(input))), live, []);
        _ = (view.Of(input), view.OwnSummary(root.Id), view.Summary(root.Id), view.Summary(root.Id));
        Assert.Equal(1, live.LiveReads);
    }

    [Fact]
    public void Site_shows_alarm_then_disconnected_then_unknown_and_never_guesses()
    {
        // GIS-04: báo động > mất kết nối (xám nét đứt như mục khác — chủ dự án chốt 2026-12-06) > chưa rõ > bình thường
        static Lookup<MapSiteLive> Site(int disconnected = 0, int unknown = 0, int devices = 1) => Lookup<MapSiteLive>.Found(
            new MapSiteLive(Enumerable.Range(0, devices).Select(_ => Guid.NewGuid()).ToHashSet(), disconnected, unknown, MapArm.Unknown));
        Assert.Equal(MapVisual.Normal, MapStates.ForSite(Site(), 0));
        Assert.Equal(MapVisual.Alarm, MapStates.ForSite(Site(disconnected: 1, unknown: 1), 2));
        Assert.Equal(MapVisual.Disconnected, MapStates.ForSite(Site(disconnected: 1, unknown: 1), 0));
        Assert.Equal(MapVisual.Unknown, MapStates.ForSite(Site(unknown: 1), 0));
        Assert.Equal(MapVisual.Empty, MapStates.ForSite(Site(devices: 0), 0));
        Assert.Equal(MapVisual.NotLoaded, MapStates.ForSite(Lookup<MapSiteLive>.Unknown, 0));
        Assert.Equal(MapVisual.Alarm, MapStates.ForSite(Lookup<MapSiteLive>.Unknown, 1));
        Assert.Equal(MapVisual.Gone, MapStates.ForSite(Lookup<MapSiteLive>.Missing, 0));
    }

    [Fact]
    public void Site_counts_only_its_own_alarms_and_stays_out_of_summaries()
    {
        var live = new FakeMapObjects();
        var input = Live(live, Connected);
        var site = Guid.NewGuid();
        live.LiveSites[site] = new MapSiteLive(new HashSet<Guid> { input.Id }, 1, 0, MapArm.Disarmed);
        var root = MapRulesTests.Row("GIS", items: [MapRulesTests.Item(MapObject.Site(site)), MapRulesTests.Item(input)]);
        var alarms = new[] { new MapAlarm(input, 1, false, default), new MapAlarm(MapObject.Input(Guid.NewGuid(), 0), 1, false, default) };
        var view = new MapStateView(MapRulesTests.State(root), live, alarms);

        Assert.Equal((1, MapVisual.Alarm, MapArm.Disarmed, 1), (view.SiteAlarms(site), view.Of(MapObject.Site(site)), view.SiteArm(site), view.SiteDevices(site)));
        Assert.Null(view.SiteDevices(Guid.NewGuid()));
        Assert.Equal(1, view.Summary(root.Id).Total);   // đầu vào của site đã đếm riêng: mục site không đếm lần nữa
        Assert.Equal(1, view.OwnSummary(root.Id).Total);
        Assert.Equal((0, MapArm.Unknown, MapVisual.Gone), (view.SiteAlarms(Guid.NewGuid()), view.SiteArm(Guid.NewGuid()), view.Of(MapObject.Site(Guid.NewGuid()))));
    }

    private static MapObject Live(FakeMapObjects live, MapChannelLive state)
    {
        var input = MapObject.Input(Guid.NewGuid(), 0);
        live.LiveChannels[input] = state;
        return input;
    }

    private static Lookup<MapChannelLive> Found(MapChannelLive live) => Lookup<MapChannelLive>.Found(live);

    private static MapVisual Input(MapChannelLive live, bool alarm = false) => MapStates.ForInput(Found(live), alarm);
}
