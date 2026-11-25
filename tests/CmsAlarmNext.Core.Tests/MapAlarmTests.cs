using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.UseCases;

namespace CmsAlarmNext.Core.Tests;

/// <summary>MAP-01: giữ nhấp nháy (KB-50), DISARM (KB-51, B2), chỉnh giờ máy, chọn báo động để nhảy tới.</summary>
public sealed class MapAlarmTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly MapObject Door = MapObject.Input(Guid.NewGuid(), 0);
    private static readonly MapObject Fence = MapObject.Input(Guid.NewGuid(), 4);

    private readonly SplitClock _clock = new();
    private readonly MapAlarmBoard _board;

    public MapAlarmTests() => _board = new MapAlarmBoard(_clock);

    [Fact]
    public void KB50_a_short_pulse_is_held_for_the_whole_time()
    {
        Raise(Fence);
        _clock.Advance(59.9);
        Assert.Equal(Fence, Assert.Single(_board.GetActive()).Input);
        _clock.Advance(0.1);
        Assert.Empty(_board.GetActive());
    }

    [Fact]
    public void Hold_ends_exactly_on_time()
    {
        var hold = TimeSpan.FromSeconds(60);
        var state = MapAlarmState.Empty.Raise(new MapAlarmSignal(Fence, Guid.NewGuid(), 1, false, Site, false, _clock.Wall), TimeSpan.Zero);
        Assert.Single(state.Active(hold - TimeSpan.FromTicks(1), hold));
        Assert.Empty(state.Active(hold, hold));
        Assert.Same(state, state.Prune(hold - TimeSpan.FromTicks(1), hold));
        Assert.Empty(state.Prune(hold, hold).Held);
    }

    [Fact]
    public void Raising_again_restarts_the_hold()
    {
        Raise(Fence);
        _clock.Advance(50);
        Raise(Fence);
        _clock.Advance(50);
        Assert.Single(_board.GetActive());
        _clock.Advance(10);
        Assert.Empty(_board.GetActive());
    }

    [Theory]
    [InlineData(-3600)]
    [InlineData(3600)]
    [InlineData(-86400 * 400)]
    public void Changing_the_machine_clock_neither_sticks_nor_drops_an_alarm(int seconds)
    {
        Raise(Fence);
        _clock.Wall += TimeSpan.FromSeconds(seconds);
        _clock.Advance(59);
        Assert.Single(_board.GetActive());
        _clock.Advance(1);
        Assert.Empty(_board.GetActive());
    }

    [Fact]
    public void KB51_disarm_clears_armed_rules_of_that_site_only()
    {
        var other = Guid.NewGuid();
        Raise(Door, site: Site);
        Raise(Fence, site: other);
        Raise(MapObject.Input(Door.Id, 1), site: null);

        _board.Disarm(Site);
        Assert.DoesNotContain(_board.GetActive(), a => a.Input == Door);
        Assert.Equal(2, _board.GetActive().Count);

        _board.Disarm(null);   // nhóm "Chưa có site", không phải "mọi site"
        Assert.Equal(Fence, Assert.Single(_board.GetActive()).Input);
    }

    [Fact]
    public void B2_disarm_keeps_always_rules_even_on_the_same_input()
    {
        Raise(Door, priority: 4, always: false);
        Raise(Door, priority: 2, always: true);
        Assert.Equal(4, Assert.Single(_board.GetActive()).Priority);

        _board.Disarm(Site);
        Assert.Equal(new MapAlarm(Door, 2, false, _clock.Wall), Assert.Single(_board.GetActive()));
    }

    [Fact]
    public void One_line_per_input_highest_priority_then_newest_first()
    {
        Raise(Door, priority: 1);
        _clock.Advance(1);
        Raise(Fence, priority: 3);
        _clock.Advance(1);
        var third = MapObject.Input(Guid.NewGuid(), 0);
        Raise(third, priority: 3);

        Assert.Equal([third, Fence, Door], _board.GetActive().Select(a => a.Input));
        _clock.Advance(1);
        Raise(Door, priority: 4);
        Assert.Equal([Door, third, Fence], _board.GetActive().Select(a => a.Input));
        Assert.Equal(_clock.Wall, _board.GetActive()[0].At);
    }

    [Fact]
    public void Unknown_arm_label_only_when_every_held_rule_is_unsure()
    {
        Raise(Door, armUnknown: true);
        Assert.True(Assert.Single(_board.GetActive()).ArmUnknown);
        Raise(Door, always: true);
        Assert.False(Assert.Single(_board.GetActive()).ArmUnknown);
    }

    [Fact]
    public void Version_moves_on_every_visible_change_including_expiry()
    {
        var start = _board.Version;
        Assert.Equal(start, _board.Version);
        Raise(Fence);
        var raised = _board.Version;
        Assert.True(raised > start);
        _board.Disarm(Guid.NewGuid());   // không bỏ gì
        Assert.Equal(raised, _board.Version);
        _clock.Advance(60);
        Assert.True(_board.Version > raised);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(90, 90)]
    [InlineData(99999, 3600)]
    public void Hold_time_is_clamped(int seconds, int expected)
    {
        _board.Hold = TimeSpan.FromSeconds(seconds);
        Assert.Equal(TimeSpan.FromSeconds(expected), _board.Hold);
        Raise(Fence);
        _clock.Advance(expected - 0.5);
        Assert.Single(_board.GetActive());
        _clock.Advance(0.5);
        Assert.Empty(_board.GetActive());
    }

    [Fact]
    public async Task Signals_from_many_threads_are_all_kept()
    {
        var inputs = Enumerable.Range(0, 200).Select(i => MapObject.Input(Site, i)).ToList();
        await Parallel.ForEachAsync(inputs, async (input, _) =>
        {
            await Task.Yield();
            Raise(input);
            Assert.NotEmpty(_board.GetActive());
        });
        Assert.Equal(200, _board.GetActive().Count);
    }

    // ───────────── Nhảy bản đồ

    [Fact]
    public void Jumps_to_a_new_alarm_highest_priority_first()
    {
        var now = new[] { Alarm(Door, 1), Alarm(Fence, 3) };
        Assert.Equal(Fence, MapJump.Choose([], now, null, true)?.Input);
        Assert.Null(MapJump.Choose([], now, null, allowed: false));   // đang sửa, hoặc tắt tự chuyển
        Assert.Null(MapJump.Choose(now, now, null, true));
        Assert.Null(MapJump.Choose(now, [], null, true));
    }

    [Fact]
    public void Lower_priority_does_not_take_the_screen_from_a_held_alarm()
    {
        MapAlarm[] before = [Alarm(Door, 3)];
        Assert.Null(MapJump.Choose(before, [Alarm(Door, 3), Alarm(Fence, 2)], Door, true));
        Assert.Equal(Fence, MapJump.Choose(before, [Alarm(Door, 3), Alarm(Fence, 3)], Door, true)?.Input);
        Assert.Equal(Fence, MapJump.Choose(before, [Alarm(Door, 3), Alarm(Fence, 4)], Door, true)?.Input);
        Assert.Equal(Fence, MapJump.Choose(before, [Alarm(Fence, 0)], Door, true)?.Input);                       // cái đang xem đã hết giữ
        Assert.Equal(Fence, MapJump.Choose(before, [Alarm(Door, 3), Alarm(Fence, 0)], null, true)?.Input);       // người dùng đã tự chuyển đi
    }

    [Fact]
    public void A_bouncing_input_does_not_drag_the_screen_back()
    {
        MapAlarm[] before = [Alarm(Door, 3), Alarm(Fence, 3)];
        var bounced = Alarm(Fence, 3) with { At = DateTimeOffset.UnixEpoch.AddHours(1) };
        Assert.Null(MapJump.Choose(before, [bounced, Alarm(Door, 3)], Door, true));
        Assert.Null(MapJump.Choose(before, [bounced, Alarm(Door, 3)], null, true));
        Assert.Equal(Fence, MapJump.Choose(before, [Alarm(Fence, 4), Alarm(Door, 3)], Door, true)?.Input);       // tăng ưu tiên là chuyện mới
        Assert.Null(MapJump.Choose([Alarm(Door, 1)], [Alarm(Door, 4)], Door, true));                             // đang ở đó rồi
    }

    private static MapAlarm Alarm(MapObject input, int priority) => new(input, priority, false, DateTimeOffset.UnixEpoch);

    private void Raise(MapObject input, int priority = 0, bool always = false, bool armUnknown = false) => Raise(input, Site, priority, always, armUnknown);

    private void Raise(MapObject input, Guid? site, int priority = 0, bool always = false, bool armUnknown = false) =>
        // Mỗi (đầu vào, luôn báo hay không) là một luật
        _board.Raise(new MapAlarmSignal(input, new Guid(always ? 1 : 2, 0, 0, new byte[8]), priority, always, site, armUnknown, _clock.Wall));
}
