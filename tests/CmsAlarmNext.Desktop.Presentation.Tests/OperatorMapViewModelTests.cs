using System.Drawing;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.MapView;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static CmsAlarmNext.Desktop.Presentation.Tests.MapFixture;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public sealed class OperatorMapViewModelTests : IDisposable
{
    private readonly ScriptedMapApi _api = new();
    private readonly FakePreferences _preferences = new();
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero));
    private readonly List<OperatorMapViewModel> _created = [];

    public void Dispose()
    {
        foreach (var vm in _created)
        {
            vm.Dispose();
        }
    }

    [Fact]
    public async Task First_refresh_builds_the_tree_and_opens_the_first_map_with_its_image()
    {
        var vm = Create();

        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(["A", "D"], vm.Nodes.Select(n => n.Name));
        Assert.Equal("B", vm.Nodes[0].Children.Single().Name);
        Assert.Equal("C", vm.Nodes[0].Children[0].Children.Single().Name);
        Assert.Equal(A, vm.Current?.Id);
        Assert.True(vm.Nodes[0].IsSelected);
        Assert.Equal("A", vm.PathText);
        Assert.False(vm.CanGoUp);
        Assert.Equal(2, vm.Scene.Items.Length);
        Assert.Equal(MapImageStatus.Ready, vm.ImageStatus);
        Assert.Equal(ScriptedMapApi.ImageBytes(ImageA), vm.ImageData);
        Assert.False(vm.IsLoading);
        Assert.False(vm.HasLoadError);
        Assert.Null(_preferences.Current.LastMapId);   // mở tự động không ghi nhớ
    }

    [Fact]
    public async Task Opens_the_remembered_map_and_remembers_what_the_user_opens()
    {
        _preferences.Update(p => p with { LastMapId = C });
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(C, vm.Current?.Id);
        Assert.Equal("A › B › C", vm.PathText);
        Assert.True(vm.Nodes[0].IsExpanded && vm.Nodes[0].Children[0].IsExpanded);
        Assert.Equal(MapImageStatus.None, vm.ImageStatus);

        vm.GoUpCommand.Execute(null);
        Assert.Equal(B, vm.Current?.Id);
        Assert.Equal(B, _preferences.Current.LastMapId);

        vm.Nodes[1].IsSelected = true;   // người dùng bấm trên cây
        Assert.Equal(D, vm.Current?.Id);
        Assert.Equal(D, _preferences.Current.LastMapId);

        vm.Open(A);
        vm.OpenItem(new SceneKey(SceneItemKind.Link, B, 0));   // bấm đúp liên kết
        Assert.Equal(B, vm.Current?.Id);
        vm.OpenItem(new SceneKey(SceneItemKind.Input, Device, 0));
        Assert.Equal(B, vm.Current?.Id);
    }

    [Fact]
    public async Task Alarms_present_at_start_do_not_jump_a_new_one_jumps_to_the_deepest_map()
    {
        _api.Live = Live((Z, 4));
        var vm = Create();
        var jumped = 0;
        var centered = new List<SceneKey>();
        vm.AutoJumped += (_, _) => jumped++;
        vm.CenterRequested += (_, key) => centered.Add(key);
        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(A, vm.Current?.Id);
        Assert.Equal(1, vm.AlarmCount);
        Assert.Equal(0, jumped);

        _api.Live = Live((Z, 4), (X, 2));
        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(C, vm.Current?.Id);   // X có trên A và C ⇒ C (sâu nhất)
        Assert.Equal(1, jumped);
        Assert.Equal([ClientSceneBuilder.ToKey(X)], centered);
        Assert.Equal(X, vm.ShowingAlarm);
        Assert.Null(_preferences.Current.LastMapId);   // tự chuyển không ghi "bản đồ mở gần nhất"
        Assert.Equal(SceneState.Alarm, vm.Scene.Items.Single().State);
    }

    [Fact]
    public async Task Lower_priority_alarm_does_not_take_the_screen_higher_one_does()
    {
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        _api.Live = Live((Y, 3));
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(B, vm.Current?.Id);

        _api.Live = Live((Y, 3), (Z, 1));
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(B, vm.Current?.Id);

        _api.Live = Live((Y, 3), (Z, 1), (X, 4));
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(C, vm.Current?.Id);
    }

    [Fact]
    public async Task Auto_jump_off_counts_alarms_as_seen_and_the_choice_is_saved()
    {
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);

        vm.AutoJump = false;
        Assert.False(_preferences.Current.MapAutoJump);
        _api.Live = Live((Y, 3));
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(A, vm.Current?.Id);

        vm.AutoJump = true;
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(A, vm.Current?.Id);   // báo động cũ không kéo đi khi bật lại

        vm.ShowTopAlarmCommand.Execute(null);   // người dùng bấm số báo động
        Assert.Equal(B, vm.Current?.Id);
        Assert.Equal(B, _preferences.Current.LastMapId);
        Assert.Equal("[vi] Map_AlarmCount", vm.AlarmText);
    }

    [Fact]
    public async Task Background_image_is_retried_with_backoff_then_reports_failure_and_can_be_retried()
    {
        SynchronousContinuations();
        _api.Images[ImageA] = new Queue<object>([new IOException("1"), new IOException("2"), new IOException("3"), new IOException("4")]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(MapImageStatus.Loading, vm.ImageStatus);
        Assert.Single(_api.ImageCalls);

        foreach (var delay in OperatorMapViewModel.ImageRetryDelays)
        {
            _time.Advance(delay - TimeSpan.FromMilliseconds(1));
            Assert.Equal(MapImageStatus.Loading, vm.ImageStatus);
            _time.Advance(TimeSpan.FromMilliseconds(1));
        }

        Assert.Equal(4, _api.ImageCalls.Count);
        Assert.Equal(MapImageStatus.Failed, vm.ImageStatus);
        Assert.Equal("[vi] Map_Image_Failed", vm.ImageErrorText);

        vm.RetryImageCommand.Execute(null);
        Assert.Equal(MapImageStatus.Ready, vm.ImageStatus);
        Assert.Equal(5, _api.ImageCalls.Count);
    }

    [Fact]
    public async Task Missing_image_is_not_retried_and_damaged_image_reports_invalid()
    {
        _api.Images[ImageA] = new Queue<object>([new MapResourceNotFoundException()]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Single(_api.ImageCalls);
        Assert.Equal("[vi] Map_Image_Missing", vm.ImageErrorText);

        vm.RetryImageCommand.Execute(null);
        Assert.Equal(MapImageStatus.Ready, vm.ImageStatus);
        vm.ReportImageInvalid(A, new InvalidDataException());
        Assert.Equal(MapImageStatus.Failed, vm.ImageStatus);
        Assert.Null(vm.ImageData);
        Assert.Equal("[vi] Map_Image_Invalid", vm.ImageErrorText);
        vm.ReportImageInvalid(B, new InvalidDataException());   // bản đồ khác: bỏ qua
    }

    [Fact]
    public async Task An_image_arriving_after_the_user_left_the_map_is_dropped_and_cached_images_are_reused()
    {
        var late = new TaskCompletionSource<byte[]>();
        _api.Images[ImageA] = new Queue<object>([late]);
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);

        vm.Open(B);
        Assert.Equal(ScriptedMapApi.ImageBytes(ImageB), vm.ImageData);
        late.SetResult([1, 2, 3]);
        Assert.Equal(ScriptedMapApi.ImageBytes(ImageB), vm.ImageData);

        vm.Open(A);
        vm.Open(B);
        Assert.Equal(3, _api.ImageCalls.Count);   // A (muộn), B, A lại; B lấy bộ nhớ đệm
    }

    [Fact]
    public async Task Decoded_size_replaces_the_server_size()
    {
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(new SizeF(800, 600), vm.Scene.ImageSize);

        vm.ReportImageDecoded(A, 600, 800);

        Assert.Equal(new SizeF(600, 800), vm.Scene.ImageSize);
    }

    [Fact]
    public async Task Load_failure_covers_the_tab_and_the_next_round_recovers()
    {
        _api.NextCatalogError = new HttpRequestException("mất mạng");
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);

        Assert.True(vm.HasLoadError);
        Assert.False(vm.IsLiveStale);
        Assert.Equal("[vi] Map_Error_Load", vm.ErrorText);
        Assert.Null(vm.Current);

        await vm.RefreshAsync(CancellationToken.None);
        Assert.False(vm.HasLoadError);
        Assert.Null(vm.ErrorText);
        Assert.Equal(A, vm.Current?.Id);
    }

    [Fact]
    public async Task Live_failure_keeps_the_last_states_and_says_since_when()
    {
        _api.Live = Live((Z, 1));
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        var scene = vm.Scene;

        _api.LiveError = new HttpRequestException("mất mạng");
        _time.Advance(TimeSpan.FromSeconds(10));
        await vm.RefreshAsync(CancellationToken.None);

        Assert.True(vm.IsLiveStale);
        Assert.False(vm.HasLoadError);
        Assert.Equal("[vi] Map_Error_Stale", vm.ErrorText);
        Assert.Same(scene, vm.Scene);
        Assert.Equal(1, vm.AlarmCount);

        _api.LiveError = null;
        await vm.RefreshAsync(CancellationToken.None);
        Assert.False(vm.IsLiveStale);
    }

    [Fact]
    public async Task Server_without_map_api_shows_not_supported()
    {
        var vm = Create(new UnsupportedMapApi());

        await vm.RefreshAsync(CancellationToken.None);

        Assert.True(vm.HasLoadError);
        Assert.Equal("[vi] Map_Error_NotSupported", vm.ErrorText);
        Assert.False(vm.CanTestAlarm);
    }

    [Fact]
    public async Task New_catalog_version_reloads_maps_and_a_deleted_current_map_falls_back()
    {
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        vm.Open(B);
        vm.Nodes[0].IsExpanded = false;

        _api.Catalog = new MapCatalogDto(2, [.. Catalog().Maps.Where(m => m.Id != B && m.Id != C)]);
        _api.Live = Live(2);
        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(2, _api.CatalogCalls);
        Assert.Equal(A, vm.Current?.Id);
        Assert.Empty(vm.Nodes[0].Children);

        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(2, _api.CatalogCalls);   // cùng phiên bản: không nạp lại
    }

    [Fact]
    public async Task Rounds_never_overlap()
    {
        var vm = Create();
        await vm.RefreshAsync(CancellationToken.None);
        _api.LiveGate = new TaskCompletionSource<MapLiveDto>();

        var first = vm.RefreshAsync(CancellationToken.None);
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(2, _api.LiveCalls);

        _api.LiveGate.SetResult(Live());
        await first;
        _api.LiveGate = null;
        await vm.RefreshAsync(CancellationToken.None);
        Assert.Equal(3, _api.LiveCalls);
    }

    [Fact]
    public void Polls_every_interval_until_disposed()
    {
        SynchronousContinuations();
        var vm = Create();
        vm.Start();
        vm.Start();
        Assert.Equal(1, _api.LiveCalls);

        _time.Advance(OperatorMapViewModel.RefreshInterval);
        _time.Advance(OperatorMapViewModel.RefreshInterval);
        Assert.Equal(3, _api.LiveCalls);

        vm.Dispose();
        _time.Advance(OperatorMapViewModel.RefreshInterval * 5);
        Assert.Equal(3, _api.LiveCalls);
    }

    [Fact]
    public async Task Custom_icons_are_fetched_once_under_their_renderer_key()
    {
        var icon = Id(300);
        _api.Icons[icon] = [9, 9];
        _api.Catalog = Catalog() with
        {
            Maps = [Map(A, null, "A", null, Item(X) with { IconKey = "custom:" + icon.ToString("N") }, Item(Y) with { IconKey = "custom:" + Id(301).ToString("N") })],
        };
        var vm = Create();

        await vm.RefreshAsync(CancellationToken.None);

        Assert.Equal(new byte[] { 9, 9 }, vm.CustomIcons["custom:" + icon.ToString("N")]);
        Assert.Single(vm.CustomIcons);   // icon không tải được: bộ vẽ dùng mặc định
    }

    [Fact]
    public async Task Operator_screen_marks_the_map_tab_when_it_jumped_out_of_sight()
    {
        using var screen = new OperatorViewModel(new StaticMonitorFeed(), _localizer, new UserSession("trucban1", "trucban1"), Create(), NullLogger<OperatorViewModel>.Instance);
        await screen.LoadAsync(CancellationToken.None);
        await screen.Map.RefreshAsync(CancellationToken.None);

        screen.CenterTab = CenterTab.Incident;
        _api.Live = Live((Y, 3));
        await screen.Map.RefreshAsync(CancellationToken.None);

        Assert.True(screen.MapAttention);
        Assert.Equal(CenterTab.Incident, screen.CenterTab);   // không chiếm vùng giữa
        Assert.Equal(B, screen.Map.Current?.Id);

        screen.CenterTab = CenterTab.Map;
        Assert.False(screen.MapAttention);

        _api.Live = Live((Y, 3), (X, 4));
        await screen.Map.RefreshAsync(CancellationToken.None);
        Assert.False(screen.MapAttention);   // đang xem bản đồ: không cần dấu
    }

    // Hẹn giờ giả chạy tiếp ngay trên luồng test (bỏ SynchronizationContext của xunit — nó đẩy phần sau await ra sau)
    private static void SynchronousContinuations() => SynchronizationContext.SetSynchronizationContext(null);

    private OperatorMapViewModel Create(IMapApi? api = null)
    {
        var vm = new OperatorMapViewModel(api ?? _api, _preferences, _localizer, _time, NullLogger<OperatorMapViewModel>.Instance);
        _created.Add(vm);
        return vm;
    }
}

/// <summary>Dữ liệu bản đồ mẫu (F5) phải khớp <see cref="SampleWorld"/> và đủ ca soát.</summary>
public class SampleMapApiTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Catalog_refers_only_to_sample_devices_sites_and_maps()
    {
        var catalog = await new SampleMapApi(_time, TimeSpan.Zero).GetCatalogAsync(CancellationToken.None);
        var world = SampleWorld.Create(_time.GetUtcNow());
        var devices = world.Devices.Select(d => d.DeviceId).ToHashSet();
        var sites = world.Sites.Select(s => s.Site.Value).ToHashSet();
        var maps = catalog.Maps.Select(m => m.Id).ToHashSet();

        Assert.All(catalog.Maps, m => Assert.True(m.SiteId is null || sites.Contains(m.SiteId.Value)));
        Assert.All(catalog.Maps, m => Assert.True(m.ParentId is null || maps.Contains(m.ParentId.Value)));
        var items = catalog.Maps.SelectMany(m => m.Items).ToList();
        Assert.All(items.Where(i => i.Object.Kind is MapObjectKind.Input or MapObjectKind.Output), i => Assert.Contains(i.Object.Id, devices));
        Assert.All(items.Where(i => i.Object.Kind == MapObjectKind.Map), i => Assert.Contains(i.Object.Id, maps));
        Assert.Equal(SampleMaps.Store1, new MapCatalogTree(catalog.Maps).FindDeepest(SampleMaps.RollerDoor1)?.Id);
    }

    [Fact]
    public async Task Images_are_png_and_the_flaky_one_fails_first()
    {
        var api = new SampleMapApi(_time, TimeSpan.Zero);
        var catalog = await api.GetCatalogAsync(CancellationToken.None);

        foreach (var image in catalog.Maps.Select(m => m.ImageId).OfType<Guid>().Where(i => i != SampleMaps.FlakyImage))
        {
            Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, (await api.GetImageAsync(image, CancellationToken.None))[..4]);
        }

        for (var i = 0; i < SampleMaps.FlakyImageFailures; i++)
        {
            await Assert.ThrowsAsync<IOException>(() => api.GetImageAsync(SampleMaps.FlakyImage, CancellationToken.None));
        }

        Assert.NotEmpty(await api.GetImageAsync(SampleMaps.FlakyImage, CancellationToken.None));
        await Assert.ThrowsAsync<MapResourceNotFoundException>(() => api.GetImageAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.NotEmpty(await api.GetIconAsync(SampleMaps.CustomIcon, CancellationToken.None));
    }

    [Fact]
    public async Task Test_alarm_is_held_then_expires_and_counts_on_parent_maps()
    {
        var api = new SampleMapApi(_time, TimeSpan.Zero);
        var motion = MapObjectRef.Input(SampleWorld.DeviceId(2), 2);
        var before = await api.GetLiveAsync(CancellationToken.None);
        Assert.Equal(SampleMaps.InitialAlarms().Count, before.Alarms.Count);
        Assert.DoesNotContain(before.Points, p => p.Object.Kind == MapObjectKind.Camera && p.State == MapPointState.Alarm);

        await api.TestAlarmAsync(motion, CancellationToken.None);
        var during = await api.GetLiveAsync(CancellationToken.None);
        Assert.Contains(during.Alarms, a => a.Input == motion && a.Priority == SampleMapApi.TestPriority);
        Assert.Equal(MapPointState.Alarm, during.Points.Single(p => p.Object == motion).State);
        Assert.True(during.Summaries.Single(s => s.MapId == SampleMaps.Overview).Abnormal
            > during.Summaries.Single(s => s.MapId == SampleMaps.Store2).Abnormal);
        Assert.Equal(MapPointState.Alarm, during.Points.Single(p => p.Object == MapObjectRef.Map(SampleMaps.Store1)).State);

        _time.Advance(SampleMapApi.Hold);
        var after = await api.GetLiveAsync(CancellationToken.None);
        Assert.Empty(after.Alarms);
        Assert.Equal(MapPointState.Normal, after.Points.Single(p => p.Object == motion).State);
        await Assert.ThrowsAsync<ArgumentException>(() => api.TestAlarmAsync(MapObjectRef.Camera(Guid.NewGuid()), CancellationToken.None));
    }
}
