using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Maps;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// MAP-06: báo động trên trang Bản đồ — dải, tự chuyển, thời gian giữ, lệnh thử (dữ liệu mẫu), DISARM bỏ giữ, số mục bản đồ khi xoá, xoá kênh gỡ mục bản đồ. Dữ liệu mẫu, không mở kết nối
/// nào.
/// </summary>
public sealed class MapAlarmPageTests : IDisposable
{
    private static readonly AdminUser Admin = new("kt", "Kỹ thuật")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.MapEdit, Permissions.DevicesManage, Permissions.ArmingControl])]),
    };

    private readonly RecordingErrorReporter _errors = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;

    public MapAlarmPageTests()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);
    }

    public void Dispose()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo.Dispose();
        _temp.Dispose();
        Assert.Empty(_errors.Reports);
    }

    private IMapCatalog Maps => _demo.Services.Maps;

    // ───────────── Dải, tự chuyển

    [Fact]
    public void Test_alarm_jumps_to_the_deepest_map_centres_it_and_shows_in_the_band() => WithPage(page =>
    {
        var input = InputsOn("Tầng 1")[0];
        var channel = Maps.References.Channel(input).Value!;
        Assert.NotEqual(Id("Tầng 1"), page.CurrentMap);
        Assert.Equal("Không có báo động", page.AlarmBar.CaptionText);

        Assert.True(page.TestAlarm(MapSceneBuilder.ToKey(input)));

        Assert.Equal(Id("Tầng 1"), page.CurrentMap);
        Assert.Equal(input, page.ShowingAlarm);
        Assert.Equal("1 báo động:", page.AlarmBar.CaptionText);
        Assert.StartsWith($"{channel.DeviceName} / {channel.ChannelName} (", Assert.Single(page.AlarmBar.ShownTexts), StringComparison.Ordinal);
        Assert.Null(page.AlarmBar.MoreText);
        Assert.Null(Preferences().LastMap);   // tự chuyển không phải người dùng chọn

        // Ảnh nền tải xong ⇒ đưa mục vào giữa; mục nhấp nháy (bộ đếm nhịp chỉ chạy khi khung vẽ đang hiện)
        WaitImage(page);
        Assert.False(page.CenterPending);
        Assert.Contains(page.Canvas.Scene.Items, i => i.Key == MapSceneBuilder.ToKey(input) && MapStyle.Of(i.State).Blink);

        UiText.SetCulture(UiText.English);
        page.Localize();
        Assert.Equal("Alarms (1):", page.AlarmBar.CaptionText);
        Assert.Equal("Jump to alarms", page.AlarmBar.AutoJumpBox.Text);
    });

    [Fact]
    public void Alarms_present_when_the_page_opens_stay_in_the_band_until_clicked() => Sta.Run(() =>
    {
        var input = InputsOn("Tầng 1")[0];
        Assert.True(Maps.TestAlarm(input));

        using var page = NewPage();
        Assert.NotEqual(Id("Tầng 1"), page.CurrentMap);
        Assert.Null(page.ShowingAlarm);
        Assert.Equal("1 báo động:", page.AlarmBar.CaptionText);

        page.AlarmBar.ClickEntry(0);
        Assert.Equal(Id("Tầng 1"), page.CurrentMap);
        Assert.Equal(input, page.ShowingAlarm);
        Assert.Equal(Id("Tầng 1"), Preferences().LastMap);   // bấm là người dùng chọn
    });

    [Fact]
    public void Lower_priority_never_pulls_the_screen_away_higher_does_and_leaving_the_map_frees_it() => WithPage(page =>
    {
        var floor2 = InputsOn("Tầng 2");
        Raise(InputsOn("Tầng 1")[0], 3);
        page.Poll();
        Assert.Equal(Id("Tầng 1"), page.CurrentMap);

        Raise(floor2[0], 1);
        page.Poll();
        Assert.Equal(Id("Tầng 1"), page.CurrentMap);   // thấp hơn cái đang xem: chỉ vào dải

        Raise(InputsOn("Kho (chưa có ảnh)")[0], 4);
        page.Poll();
        Assert.Equal(Id("Kho (chưa có ảnh)"), page.CurrentMap);
        Assert.Equal("3 báo động:", page.AlarmBar.CaptionText);

        // Báo lại cùng ưu tiên: không phải báo động mới, không kéo đi
        Raise(InputsOn("Tầng 1")[0], 3);
        page.Poll();
        Assert.Equal(Id("Kho (chưa có ảnh)"), page.CurrentMap);

        // Người dùng tự sang bản đồ khác ⇒ thôi theo; báo động mới ưu tiên thấp vẫn được chuyển tới
        page.OpenMap(Id("Tổng thể"));
        Assert.Null(page.ShowingAlarm);
        Raise(floor2[1], 0);
        page.Poll();
        Assert.Equal(Id("Tầng 2"), page.CurrentMap);
        Assert.Equal(floor2[1], page.ShowingAlarm);
    });

    [Fact]
    public void Auto_jump_stays_within_the_working_site_but_a_click_opens_any_map() => Sta.Run(() =>
    {
        var context = Context();
        context.Scope.Select(SiteSelection.Local);
        using var page = new MapPage(context);
        page.Localize();
        var start = page.CurrentMap;

        Raise(InputsOn("Tầng 1")[0], 4);   // bản đồ của một site, không phải site đang làm việc
        page.Poll();
        Assert.Equal(start, page.CurrentMap);

        Raise(InputsOn("Kho (chưa có ảnh)")[0], 1);   // bản đồ chung: luôn được
        page.Poll();
        Assert.Equal(Id("Kho (chưa có ảnh)"), page.CurrentMap);

        page.AlarmBar.ClickEntry(0);   // ưu tiên 4 đứng đầu dải; người dùng tự bấm thì mở dù khác site
        Assert.Equal(Id("Tầng 1"), page.CurrentMap);
    });

    [Fact]
    public void No_jump_when_switched_off_or_while_editing_and_seen_alarms_do_not_jump_later() => Sta.Run(() =>
    {
        using var page = new MapPage(Context(), _ => Admin) { Confirm = _ => false };
        page.Localize();
        var start = page.CurrentMap;

        page.AlarmBar.AutoJumpBox.Checked = false;
        Assert.False(Preferences().AutoJump);
        Assert.True(page.TestAlarm(MapSceneBuilder.ToKey(InputsOn("Tầng 1")[0])));
        Assert.Equal(start, page.CurrentMap);
        Assert.Equal("1 báo động:", page.AlarmBar.CaptionText);

        page.AlarmBar.AutoJumpBox.Checked = true;
        Assert.True(Preferences().AutoJump);
        page.Poll();
        Assert.Equal(start, page.CurrentMap);   // đã thấy lúc tắt: bật lại không kéo màn hình

        // Đang sửa: báo động mới chỉ vào dải, thôi sửa cũng không bị kéo đi
        WaitImage(page);
        Assert.True(page.EnterEdit());
        Raise(InputsOn("Tầng 2")[0], 4);
        page.Poll();
        Assert.Equal(start, page.CurrentMap);
        page.CancelEdit();
        page.Poll();
        Assert.Equal(start, page.CurrentMap);
        Assert.Equal("2 báo động:", page.AlarmBar.CaptionText);
    });

    [Fact]
    public void Clicking_while_editing_asks_first_and_staying_keeps_the_map() => Sta.Run(() =>
    {
        var asked = 0;
        using var page = new MapPage(Context(), _ => Admin) { Confirm = _ => ++asked < 0 };
        page.Localize();
        WaitImage(page);
        var start = page.CurrentMap;
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        editor.SelectOnly(editor.Items.Keys.First());
        Assert.True(editor.Nudge(new MapView.MapVec(0.01, 0.01)));   // có thay đổi chưa lưu ⇒ đổi bản đồ phải hỏi
        Raise(InputsOn("Tầng 1")[0], 2);
        page.Poll();

        page.AlarmBar.ClickEntry(0);

        Assert.Equal(1, asked);
        Assert.Equal(start, page.CurrentMap);
        Assert.Null(page.ShowingAlarm);
    });

    [Fact]
    public void Input_not_on_any_map_still_shows_and_clicking_does_nothing() => WithPage(page =>
    {
        var placed = Maps.State.Maps.Values.SelectMany(m => m.Settings.Items).Select(i => i.Object).ToHashSet();
        var channel = _demo.Services.Devices.GetChannels()
            .First(c => c.Kind == ChannelKind.DigitalInput && !placed.Contains(MapObject.Input(c.DeviceId, c.Index)));
        var start = page.CurrentMap;

        Assert.True(Maps.TestAlarm(MapObject.Input(channel.DeviceId, channel.Index)));
        page.Poll();

        Assert.EndsWith("— chưa có trên bản đồ", Assert.Single(page.AlarmBar.ShownTexts), StringComparison.Ordinal);
        Assert.Equal(start, page.CurrentMap);
        page.AlarmBar.ClickEntry(0);
        Assert.Equal(start, page.CurrentMap);
        Assert.Null(page.ShowingAlarm);
    });

    // ───────────── Thời gian giữ

    [Fact]
    public void Hold_is_applied_to_the_board_kept_in_range_and_remembered() => Sta.Run(() =>
    {
        var store = _demo.Services.Preferences;
        store.Save(store.Load() with { Map = new MapPagePreferences(HoldSeconds: 300) });
        using (var page = NewPage())
        {
            Assert.Equal(TimeSpan.FromSeconds(300), Maps.AlarmHold);
            Assert.Equal(300, page.AlarmBar.HoldSeconds);

            page.AlarmBar.ChooseHold(90);
            Assert.Equal(TimeSpan.FromSeconds(90), Maps.AlarmHold);
            Assert.Equal(90, Preferences().HoldSeconds);

            page.AlarmBar.ChooseHold(1);
            Assert.Equal(TimeSpan.FromSeconds(5), Maps.AlarmHold);
            Assert.Equal(5, Preferences().HoldSeconds);
        }

        store.Save(store.Load() with { Map = new MapPagePreferences(HoldSeconds: 99999) });
        using var clamped = NewPage();
        Assert.Equal(TimeSpan.FromSeconds(3600), Maps.AlarmHold);
        Assert.Equal(3600, clamped.AlarmBar.HoldSeconds);
    });

    // ───────────── Lệnh thử, DISARM

    [Fact]
    public void Test_command_only_with_sample_data_and_only_for_existing_inputs() => Sta.Run(() =>
    {
        var input = InputsOn("Tầng 1")[0];
        using var page = new MapPage(Context(new MapPageTests.FakeMaps(Maps) { Source = "cmsnext" }));
        page.Localize();

        Assert.False(page.TestAlarm(MapSceneBuilder.ToKey(input)));
        Assert.Empty(Maps.Alarms.GetActive());

        Assert.True(Maps.CanTestAlarm);
        Assert.False(Maps.TestAlarm(MapObject.Output(input.Id, 0)));
        Assert.False(Maps.TestAlarm(MapObject.Input(Guid.NewGuid(), 0)));   // kênh không còn
        Assert.Empty(Maps.Alarms.GetActive());
    });

    [Fact]
    public void Test_alarm_takes_the_highest_flash_rule_priority_or_the_default()
    {
        var rules = _demo.AlarmCatalogs.Rules.State.Rules.Values.Select(r => r.Settings).Where(s => s.Enabled && s.Actions.FlashMap).ToList();
        foreach (var input in InputsOn("Tầng 1").Concat(InputsOn("Tầng 2")))
        {
            var own = rules.Where(s => s.Input == new InputRef(input.Id, input.Index)).ToList();
            var expected = own.Count == 0 ? MapCatalogs.TestPriority : own.Max(s => s.Priority);

            Assert.True(Maps.TestAlarm(input));
            Assert.Equal(expected, Maps.Alarms.GetActive().Single(a => a.Input == input).Priority);
        }
    }

    [Fact]
    public async Task Disarm_drops_when_armed_alarms_of_the_site_and_keeps_always_alarms()
    {
        var arms = _demo.Services.Arms;
        var site = _demo.Services.Devices.GetSites().First(s => arms.States.Of(new ArmGroup(s.Id)) == ArmState.Armed);
        var other = Guid.NewGuid();
        var (door, panic, elsewhere) = (InputsOn("Tầng 1")[0], InputsOn("Tầng 1")[1], InputsOn("Tầng 2")[0]);
        Raise(door, 2, site.Id);
        Raise(panic, 4, site.Id, always: true);
        Raise(elsewhere, 1, other);

        Assert.Null(await arms.SetAsync(new ArmGroup(site.Id), ArmState.Disarmed, arms.States.RevisionOf(new ArmGroup(site.Id)), Admin, default));

        Assert.Equal(new HashSet<MapObject> { panic, elsewhere }, Maps.Alarms.GetActive().Select(a => a.Input).ToHashSet());

        // Lệnh bị từ chối (sai revision) ⇒ không bỏ gì
        Raise(door, 2, site.Id);
        Assert.NotNull(await arms.SetAsync(new ArmGroup(site.Id), ArmState.Disarmed, 999, Admin, default));
        Assert.Contains(Maps.Alarms.GetActive(), a => a.Input == door);
    }

    // ───────────── Hộp xoá, xoá kênh

    [Fact]
    public void Delete_previews_count_the_real_map_items()
    {
        var input = InputsOn("Tầng 1")[0];
        var onDevice = Maps.State.Maps.Values.Sum(m => m.Settings.Items.Count(i => i.Object.IsChannel && i.Object.Id == input.Id));
        Assert.True(onDevice > 1);

        Assert.Equal(onDevice, _demo.DeviceCatalog.PreviewDelete([input.Id]).MapItems);
        Assert.Equal(1, _demo.DeviceCatalog.PreviewDeleteChannels([new ChannelKey(input.Id, ChannelKind.DigitalInput, input.Index)]).MapItems);
        Assert.Equal(Maps.CountItems([MapObject.Output(input.Id, 0)]), _demo.DeviceCatalog.PreviewDeleteChannels([new ChannelKey(input.Id, ChannelKind.DigitalOutput, 0)]).MapItems);

        var parking = _demo.Services.Cameras.GetCameras().First(c => c.Settings.Name == "Bãi xe").Id;
        Assert.Equal(2, Maps.CountItems([MapObject.Camera(parking)]));   // trên Tổng thể và Tầng 2
        Assert.Null(new MapPageTests.FakeMaps(Maps) { Loaded = false }.CountItems([MapObject.Camera(parking)]));   // chưa nạp ≠ 0
    }

    [Fact]
    public async Task Deleting_a_channel_removes_its_map_items_like_cascade_and_reloads_the_maps()
    {
        var input = InputsOn("Tầng 1")[0];
        var floor = Maps.State.Maps[Id("Tầng 1")];
        var version = Maps.Versions.Maps;

        Assert.True((await _demo.DeviceCatalog.DeleteChannelsAsync([new ChannelKey(input.Id, ChannelKind.DigitalInput, input.Index)], Admin, default)).Succeeded);

        Assert.Equal(0, Maps.CountItems([input]));
        Assert.Equal(floor.Settings.Items.Count - 1, Maps.State.Maps[floor.Id].Settings.Items.Count);
        Assert.Equal(floor.Revision, Maps.State.Maps[floor.Id].Revision);   // như CASCADE ở CSDL: revision không đổi
        Assert.NotEqual(version, Maps.Versions.Maps);
    }

    // ───────────── Dải: không đủ chỗ

    [Fact]
    public void Band_shows_what_fits_and_lists_the_rest_under_more() => Sta.Run(() =>
    {
        using var form = new Form { Width = 640, Height = 200 };
        using var bar = new MapAlarmBar();
        form.Controls.Add(bar);
        var clicked = new List<MapObject>();
        bar.AlarmClicked += (_, input) => clicked.Add(input);
        var entries = Enumerable.Range(0, 20)
            .Select(i => new MapAlarmEntry(MapObject.Input(Guid.NewGuid(), i), $"Thiết bị số {i} / DI{i} (3)", "gợi ý", OnMap: i != 1))
            .ToList();

        bar.Show(entries);
        form.PerformLayout();
        bar.Show(entries);

        Assert.Equal("20 báo động:", bar.CaptionText);
        Assert.InRange(bar.ShownTexts.Count, 1, 19);
        Assert.Equal($"+{20 - bar.ShownTexts.Count} khác", bar.MoreText);
        bar.ClickEntry(1);   // chưa có trên bản đồ: không mở
        bar.ClickEntry(15);
        Assert.Equal([entries[15].Input], clicked);

        bar.Show(entries.Take(1).ToList());
        Assert.Null(bar.MoreText);
        bar.Show([]);
        Assert.Equal("Không có báo động", bar.CaptionText);
        Assert.Empty(bar.ShownTexts);
    });

    // ───────────── Ảnh harness

    [Theory]
    [InlineData("vi", 1280)]
    [InlineData("en", 1920)]
    public void Map_page_with_alarms_and_the_delete_dialogs_render(string language, int width) => Sta.Run(() =>
    {
        // Ảnh harness: đặt CMS_UI_PREVIEW_DIR để lưu; không đặt thì chỉ kiểm trang và hộp thoại dựng được. Dữ liệu mẫu, không mở kết nối nào.
        using var form = new PreviewMainForm(_demo.Services)
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(width, width * 5 / 8),
        };
        try
        {
            form.Show();
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            var tabs = (TabControl)All(form).Single(c => c.Name == "tabControl");
            tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.Map];
            var page = Assert.Single(form.Pages.OfType<MapPage>());

            var floor1 = InputsOn("Tầng 1");
            var floor2 = InputsOn("Tầng 2");
            Raise(floor2[0], 1);
            Raise(floor2[1], 2);
            _demo.MapCatalogs.Alarms.Raise(new MapAlarmSignal(floor1[1], Guid.NewGuid(), 3, false, null, true, DateTimeOffset.UtcNow));
            Raise(floor1[0], 4);
            page.Poll();
            WaitImage(page);
            page.Poll();
            Assert.Equal(Id("Tầng 1"), page.CurrentMap);
            Assert.Equal(4, page.AlarmBar.ShownTexts.Count + MoreCount(page));
            Save(form, $"map06-page-{language}");

            using var channels = new DeleteChannelsDialog(new ChannelDeleteImpact(2, 1, 0, 3), ["ADAM-6060 Kho / DI 0", "ADAM-6060 Kho / DI 1"], ["Cửa kho mở"], _errors);
            Save(channels, $"map06-delete-channels-{language}");
            using var unknown = new DeleteChannelsDialog(new ChannelDeleteImpact(1, 0, 0, null), ["ADAM-6060 Kho / DI 0"], [], _errors);
            Save(unknown, $"map06-delete-channels-unknown-{language}");
            using var cameras = new DeleteCamerasDialog(["Cổng chính", "Bãi xe"], 1, 2, _errors);
            Save(cameras, $"map06-delete-cameras-{language}");
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    private static int MoreCount(MapPage page) =>
        page.AlarmBar.MoreText is { } more ? int.Parse(new string([.. more.Where(char.IsDigit)]), System.Globalization.CultureInfo.InvariantCulture) : 0;

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

    private static void Save(Form form, string name)
    {
        var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var shown = form.Visible;
        if (!shown)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-20000, -20000);
            form.ShowInTaskbar = false;
            form.Show();
        }

        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        if (!shown)
        {
            form.Hide();
        }
    }

    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }

    // ───────────── Trợ giúp

    private Guid Id(string name) => Maps.State.Maps.Values.Single(m => m.Settings.Name == name).Id;

    private List<MapObject> InputsOn(string map) =>
        [.. Maps.State.Maps[Id(map)].Settings.Items.Select(i => i.Object).Where(o => o.Kind == MapObjectKind.Input).OrderBy(o => o.Index)];

    private void Raise(MapObject input, int priority, Guid? site = null, bool always = false) =>
        _demo.MapCatalogs.Alarms.Raise(new MapAlarmSignal(input, Guid.NewGuid(), priority, always, site, false, DateTimeOffset.UtcNow));

    private MapPagePreferences Preferences() => _demo.Services.Preferences.Load().Map ?? new MapPagePreferences();

    private PageContext Context(IMapCatalog? catalog = null)
    {
        var session = new AdminSession(new FakeAuthService(), _errors);
        return new PageContext(_demo.Services with { Errors = _errors, Maps = catalog ?? Maps }, session, new AdminGate(session), _ => { });
    }

    private MapPage NewPage()
    {
        var page = new MapPage(Context());
        page.Localize();
        return page;
    }

    private void WithPage(Action<MapPage> action) => Sta.Run(() =>
    {
        using var page = NewPage();
        action(page);
    });

    private static void WaitImage(MapPage page)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (page.ImageLoad is { IsCompleted: false } && DateTime.UtcNow < until)
        {
            Application.DoEvents();
        }

        page.ImageLoad?.GetAwaiter().GetResult();
        Application.DoEvents();
    }
}
