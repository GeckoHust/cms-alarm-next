using System.Drawing.Imaging;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Core.Maps.UseCases;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>MAP-04b: trang Bản đồ — cây, mở bản đồ, ảnh nền tải ở nền, chữ giải thích, thông tin mục, hộp thêm / sửa bản đồ (dữ liệu mẫu, không mở kết nối nào).</summary>
public sealed class MapPageTests : IDisposable
{
    private static readonly AdminUser Editor = User(Permissions.MapEdit);

    private readonly RecordingErrorReporter _errors = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;

    public MapPageTests()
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

    // ───────────── Chữ, quyền

    [Fact]
    public void Every_map_code_has_text()
    {
        var keys = UiText.AllKeys();
        var expected = Enum.GetNames<MapIssue>().Select(n => "MapIssue_" + n)
            .Concat(Enum.GetNames<MapField>().Select(n => "MapField_" + n))
            .Concat(Enum.GetNames<MapVisual>().Select(n => "MapVisual_" + n))
            .Concat(Enum.GetNames<MapObjectKind>().Select(n => "MapKind_" + n));

        Assert.All(expected, k => Assert.Contains(k, keys));
    }

    [Fact]
    public void Operations_need_the_map_permission()
    {
        foreach (var operation in new[] { UiOperation.MapAdd, UiOperation.MapEdit, UiOperation.MapDelete })
        {
            Assert.Equal(Permissions.MapEdit, operation.Permission);
            Assert.Contains(operation, UiOperation.All);
            Assert.False(operation.IsAllowedFor(User(Permissions.DevicesManage)));
            Assert.True(operation.IsAllowedFor(Editor));
        }
    }

    [Fact]
    public void Map_page_is_a_real_page_not_the_placeholder() => Sta.Run(() =>
    {
        using var page = PageCatalog.All.Single(p => p.Key == PageCatalog.Map).Create(Context());
        Assert.IsType<MapPage>(page);
    });

    [Fact]
    public void Summary_lists_only_kinds_that_have_items_and_never_calls_unknown_normal()
    {
        Assert.Equal("5 mục · 1 báo động · 2 chưa rõ", MapFormat.Summary(new MapSummary(5, 1, 0, 0, 2, 0)));
        Assert.Equal("0 mục", MapFormat.Summary(MapSummary.None));
        Assert.NotEqual(MapFormat.Visual(MapVisual.Normal), MapFormat.Visual(MapVisual.Unknown));
        Assert.NotEqual(MapFormat.Visual(MapVisual.Normal), MapFormat.Visual(MapVisual.NotLoaded));
    }

    // ───────────── Xem

    [Fact]
    public void Opens_the_first_shared_map_and_shows_tree_path_and_status() => WithPage(page =>
    {
        Assert.Equal(Id("Tổng thể"), page.CurrentMap);
        Assert.Equal(6, page.TreePanel.VisibleMapCount);
        var groups = page.TreePanel.Tree.Nodes.Cast<TreeNode>().ToList();
        Assert.Equal(2, groups.Count);
        Assert.Equal("(Chung)", groups[0].Text);   // bản đồ chung đứng trước nhóm site
        Assert.Equal(["Tổng thể"], page.PathTexts);
        Assert.Empty(page.NoticeText);   // dữ liệu mẫu, có ảnh, đã nạp
        WaitImage(page);
        Assert.Equal(MapFormat.Summary(Maps.CreateStateView().Summary(Id("Tổng thể"))), page.StatusText);
    });

    [Fact]
    public void Opening_a_child_map_shows_the_path_and_remembers_it_without_losing_other_preferences() => WithPage(page =>
    {
        _demo.Services.Preferences.Save(UiPreferences.Default with { Rules = new RulesPagePreferences(SortColumn: "name") });
        page.OpenMap(Id("Tầng 2"));
        Assert.Equal(["Toà A", "›", "Tầng 2"], page.PathTexts);
        Assert.Equal(Id("Tầng 2"), page.TreePanel.SelectedMap);
        var saved = _demo.Services.Preferences.Load();
        Assert.Equal((Id("Tầng 2"), "name"), (saved.Map?.LastMap, saved.Rules?.SortColumn));

        using var again = NewPage();
        Assert.Equal(Id("Tầng 2"), again.CurrentMap);
    });

    [Fact]
    public void Background_loads_off_the_ui_thread_and_items_use_the_decoded_size() => Sta.Run(() =>
    {
        var catalog = new FakeMaps(Maps) { ImageGate = new TaskCompletionSource() };
        using var page = new MapPage(Context(catalog));
        page.Localize();
        page.OpenMap(Id("Tầng 1"));
        Assert.Empty(page.Canvas.Scene.Items);   // chưa giải mã: chưa đặt mục
        Assert.Contains(UiText.Get("Map_ImageLoading"), page.StatusText);
        catalog.ImageGate.SetResult();
        WaitImage(page);
        Assert.True(page.Canvas.Scene.HasImage);
        Assert.Equal(new SizeF(1600, 1000), page.Canvas.Scene.ImageSize);
        Assert.NotEmpty(page.Canvas.Scene.Items);
        Assert.DoesNotContain(UiText.Get("Map_ImageLoading"), page.StatusText);
    });

    [Fact]
    public void Switching_maps_many_times_keeps_at_most_two_backgrounds() => WithPage(page =>
    {
        var ids = new[] { Id("Tổng thể"), Id("Tầng 1"), Id("Tầng 2"), Id("Kho (chưa có ảnh)") };
        for (var i = 0; i < 200; i++)
        {
            page.OpenMap(ids[i % ids.Length]);
            if (i % 7 == 0)
            {
                WaitImage(page);   // có lần chờ xong, có lần chuyển giữa chừng (huỷ)
            }
        }

        WaitImage(page);
        Assert.InRange(page.BackgroundCount, 0, 2);
        page.OpenMap(Id("Tầng 2"));
        WaitImage(page);
        Assert.True(page.Canvas.Scene.HasImage);
        Assert.InRange(page.BackgroundCount, 1, 2);
    });

    [Fact]
    public void Map_without_image_says_so_and_still_shows_items() => WithPage(page =>
    {
        page.OpenMap(Id("Kho (chưa có ảnh)"));
        Assert.Contains(UiText.Get("Map_NoImage"), page.NoticeText);
        Assert.False(page.Canvas.Scene.HasImage);
        Assert.Equal(3, page.Canvas.Scene.Items.Length);
    });

    [Fact]
    public void Links_open_the_child_map_and_show_a_badge_of_abnormal_items() => WithPage(page =>
    {
        page.OpenMap(Id("Toà A"));
        var link = Assert.Single(page.Canvas.Scene.Items, i => i.Key.Kind == SceneItemKind.Link && i.Key.Id == Id("Tầng 1"));
        Assert.Equal(Maps.CreateStateView().Summary(Id("Tầng 1")).Abnormal, link.Badge);
        page.Info.ShowItem(MapSceneBuilder.ToObject(link.Key), Maps.State, Maps.CreateStateView(), Maps.References, null);
        Assert.Equal(UiText.Get("Map_OpenMap"), page.Info.OpenText);
    });

    [Fact]
    public void Info_shows_device_channel_rules_and_state_for_an_input() => WithPage(page =>
    {
        page.OpenMap(Id("Tầng 1"));
        var input = Maps.State.Maps[Id("Tầng 1")].Settings.Items.First(i => i.Object.Kind == MapObjectKind.Input).Object;
        var channel = Maps.References.Channel(input).Value!;
        page.Info.ShowItem(input, Maps.State, Maps.CreateStateView(), Maps.References, 3);
        Assert.Equal(channel.ChannelName, page.Info.TitleText);
        Assert.Contains(channel.DeviceName, page.Info.DetailText);
        Assert.Contains($"DI{input.Index}", page.Info.DetailText);
        Assert.Contains(UiText.Get("Map_InfoRules") + ": 3", page.Info.DetailText);
        Assert.StartsWith(UiText.Get("Map_InfoState"), page.Info.StateText);

        // Danh mục luật chưa nạp ⇒ "?", không phải 0
        page.Info.ShowItem(input, Maps.State, Maps.CreateStateView(), Maps.References, null);
        Assert.Contains(UiText.Get("Map_InfoRules") + ": ?", page.Info.DetailText);

        // Trang tự đếm luật; chưa nạp luật thì trang cũng ghi "?"
        page.ShowInfo(MapSceneBuilder.ToKey(input));
        Assert.Contains(UiText.Get("Map_InfoRules") + ": " + UiFormat.Number(_demo.Services.Rules.State.Rules.Values.Count(r => r.Settings.Input.DeviceId == input.Id && r.Settings.Input.Index == input.Index)), page.Info.DetailText);
        using var noRules = new MapPage(Context(new FakeMaps(Maps) { RulesLoaded = false }));
        noRules.Localize();
        noRules.OpenMap(Id("Tầng 1"));
        noRules.ShowInfo(MapSceneBuilder.ToKey(input));
        Assert.Contains(UiText.Get("Map_InfoRules") + ": ?", noRules.Info.DetailText);
    });

    [Fact]
    public void Search_filters_the_tree_and_keeps_parents_of_matches() => WithPage(page =>
    {
        page.TreePanel.SearchBox.Text = "tầng 2";
        Assert.Equal(2, page.TreePanel.VisibleMapCount);   // "Toà A" (cha) + "Tầng 2"
        page.TreePanel.SearchBox.Text = "khong co";
        Assert.Equal(0, page.TreePanel.VisibleMapCount);

        // Mở bản đồ đang bị lọc mất: bỏ lọc để chọn được
        page.OpenMap(Id("Tổng thể"));
        Assert.Equal(Id("Tổng thể"), page.TreePanel.SelectedMap);
        Assert.Empty(page.TreePanel.SearchBox.Text);
    });

    [Fact]
    public void Map_deleted_elsewhere_moves_the_page_to_another_map() => WithPage(page =>
    {
        page.OpenMap(Id("Kho (chưa có ảnh)"));
        Assert.True(Run(Maps.DeleteAsync(Id("Kho (chưa có ảnh)"), Editor, default)).Succeeded);
        page.Poll();
        Assert.NotNull(page.CurrentMap);
        Assert.True(Maps.State.Maps.ContainsKey(page.CurrentMap!.Value));
        Assert.Equal(5, page.TreePanel.VisibleMapCount);
    });

    [Fact]
    public void Live_changes_do_not_rebuild_the_tree() => Sta.Run(() =>
    {
        var catalog = new FakeMaps(Maps) { Live = 1 };
        using var fake = new MapPage(Context(catalog));
        fake.Localize();
        var node = fake.TreePanel.Tree.Nodes.Cast<TreeNode>().First();
        catalog.Live++;
        fake.Poll();
        Assert.Same(node, fake.TreePanel.Tree.Nodes.Cast<TreeNode>().First());
        catalog.MapsVersion++;
        fake.Poll();
        Assert.NotSame(node, fake.TreePanel.Tree.Nodes.Cast<TreeNode>().First());
    });

    // ───────────── Bản đồ GIS (GIS-03a)

    [Fact]
    public void Geo_map_opens_in_geo_mode_without_image_notes_and_can_be_edited() => WithPage(page =>
    {
        page.OpenMap(Id("Toàn quốc"));
        Assert.True(page.Canvas.IsGeo);
        Assert.NotNull(page.Canvas.Tiles);
        Assert.Empty(page.NoticeText);   // có địa chỉ Map Server mẫu, nền không lỗi
        Assert.True(page.CanEdit);       // GIS-03b: sửa / bố trí bản đồ GIS
        Assert.True(page.CanEnterLayout);
        Assert.True(page.GeoToolsVisible);

        page.OpenMap(Id("Tổng thể"));
        Assert.False(page.Canvas.IsGeo);
        Assert.True(page.CanEdit);
        Assert.False(page.GeoToolsVisible);
    });

    // ───────────── Mục Site (GIS-04)

    [Fact]
    public void Site_on_the_geo_map_opens_the_site_floor_plan_or_says_there_is_none() => WithPage(page =>
    {
        var notes = new List<string>();
        page.Notify = notes.Add;
        var geo = Maps.State.Maps[Id("Toàn quốc")].Settings;
        var sites = geo.Items.Select(i => i.Object).Where(o => o.Kind == MapObjectKind.Site).ToList();
        Assert.NotEmpty(sites);   // dữ liệu mẫu có site trên bản đồ toàn quốc

        // Site của "Toà A" đặt trước: mở mặt bằng nông nhất của site (Toà A, không phải Tầng 1)
        var buildingSite = Maps.State.Maps[Id("Toà A")].Settings.SiteId!.Value;
        Assert.Contains(MapObject.Site(buildingSite), sites);
        page.OpenMap(Id("Toàn quốc"));
        page.OpenSiteMap(buildingSite);
        Assert.Equal(Id("Toà A"), page.CurrentMap);
        Assert.Empty(notes);

        // Site chưa có mặt bằng: báo, không đổi bản đồ đang xem
        page.OpenMap(Id("Toàn quốc"));
        page.OpenSiteMap(Guid.NewGuid());
        Assert.Equal(Id("Toàn quốc"), page.CurrentMap);
        Assert.Single(notes);
    });

    [Fact]
    public void Site_root_map_is_the_shallowest_floor_plan_of_the_site()
    {
        var site = Guid.NewGuid();
        MapRow Row(string name, Guid? parent = null, Guid? siteId = null, int order = 0, bool geo = false) =>
            new(Guid.NewGuid(), 1, (geo ? MapDraft.CreateGeo(name, siteId) : MapDraft.Create(name, siteId)) with { ParentId = parent, SortOrder = order });
        var nation = Row("GIS", siteId: site, geo: true);                 // GIS cùng site: không phải mặt bằng
        var campus = Row("Tổng thể");
        var building = Row("Toà B", campus.Id, site, order: 1);
        var annex = Row("Nhà phụ", campus.Id, site, order: 0);
        var floor = Row("Tầng 1", annex.Id, site);
        var state = MapCatalogState.Create([nation, campus, building, annex, floor], []);

        Assert.Equal(annex.Id, MapPage.SiteRootMap(state, site)?.Id);
        Assert.Null(MapPage.SiteRootMap(state, Guid.NewGuid()));
        Assert.Null(MapPage.SiteRootMap(MapCatalogState.Create([nation], []), site));
    }

    [Fact]
    public void Geo_map_notes_a_missing_address_and_a_failing_background() => Sta.Run(() =>
    {
        // VMC-2: nền Google (mặc định) không cần Map Server; bản đồ chọn Map Server mà chưa có địa chỉ ⇒ báo, vẽ Google
        var google = new FakeMaps(Maps) { StateOverride = Maps.State with { Geo = MapGeoSettings.Default } };
        using (var page = new MapPage(Context(google)))
        {
            page.Localize();
            page.OpenMap(Id("Toàn quốc"));
            Assert.DoesNotContain(UiText.Get("Map_GeoNoServer"), page.NoticeText);
        }

        var row = Maps.State.Maps[Id("Toàn quốc")];
        Assert.True(Wait(Maps.SaveAsync(row.Id, row.Revision, row.Settings with { Basemap = GeoBasemap.MapServer }, MapImageChange.Keep, Editor, default)).Succeeded);
        var unset = new FakeMaps(Maps) { StateOverride = Maps.State with { Geo = MapGeoSettings.Default } };
        using (var page = new MapPage(Context(unset)))
        {
            page.Localize();
            page.OpenMap(Id("Toàn quốc"));
            Assert.Contains(UiText.Get("Map_GeoNoServer"), page.NoticeText);
            Assert.Equal(GeoBasemap.GoogleMap, page.Canvas.Tiles?.Basemap);
        }

        using var failing = new MapPage(Context(), tileLoader: new FakeTileLoader { Fail = true }) { Size = new Size(1200, 800) };
        failing.Localize();
        _ = failing.Handle;
        failing.OpenMap(Id("Toàn quốc"));
        failing.PerformLayout();
        using (var bitmap = new Bitmap(Math.Max(1, failing.Canvas.Width), Math.Max(1, failing.Canvas.Height)))
        {
            failing.Canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));   // vẽ ⇒ tải ô ⇒ ô lỗi
        }

        var expected = UiText.Format("Map_GeoTilesFailed", MapGeoSettings.SuggestedUrl);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!failing.NoticeText.Contains(expected, StringComparison.Ordinal) && DateTime.UtcNow < until)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }

        Assert.Contains(expected, failing.NoticeText);
    });

    // ───────────── Chữ giải thích

    [Fact]
    public void Explains_not_loaded_no_maps_and_database_without_gateway() => Sta.Run(() =>
    {
        var notLoaded = new FakeMaps(Maps) { Loaded = false, StateOverride = MapCatalogState.Empty };
        using (var page = new MapPage(Context(notLoaded)))
        {
            page.Localize();
            Assert.Contains(UiText.Get("Map_NotLoaded"), page.NoticeText);
            Assert.False(page.CanEdit);
        }

        // Chưa nạp mà còn giữ bản đồ cũ: vẫn xem được, chưa cho sửa
        using (var page = new MapPage(Context(new FakeMaps(Maps) { Loaded = false })))
        {
            page.Localize();
            Assert.NotNull(page.CurrentMap);
            Assert.False(page.CanEdit);
        }

        var empty = new FakeMaps(Maps) { StateOverride = MapCatalogState.Empty };
        using (var page = new MapPage(Context(empty)))
        {
            page.Localize();
            Assert.Contains(UiText.Get("Map_NoMaps"), page.NoticeText);
            Assert.Null(page.CurrentMap);
            Assert.Empty(page.PathTexts);
        }

        var database = new FakeMaps(Maps) { Source = "cmsnext" };
        using (var page = new MapPage(Context(database)))
        {
            page.Localize();
            Assert.Contains(UiText.Format("Map_NoGateway", "cmsnext"), page.NoticeText);
        }

        UiText.SetCulture(UiText.English);
        using (var page = new MapPage(Context(database)))
        {
            page.Localize();
            Assert.Contains("Device Gateway", page.NoticeText);
            Assert.Contains("(Shared)", page.TreePanel.Tree.Nodes.Cast<TreeNode>().Select(n => n.Text));
        }
    });

    [Fact]
    public void Label_switch_is_remembered() => WithPage(page =>
    {
        var box = All(page).OfType<CheckBox>().Single(c => c.Text == UiText.Get("Map_Labels"));
        box.Checked = false;
        Assert.False(page.Canvas.ShowLabels);
        Assert.False(_demo.Services.Preferences.Load().Map!.ShowLabels);
        using var again = NewPage();
        Assert.False(again.Canvas.ShowLabels);
    });

    // ───────────── Hộp thêm / sửa bản đồ

    [Fact]
    public void Dialog_rejects_bad_images_with_the_reason() => Sta.Run(() =>
    {
        using var dialog = Dialog(null, (_, _) => null);
        Assert.False(dialog.SetImage([1, 2, 3, 4, 5, 6, 7, 8]));
        Assert.Contains(UiText.Get("MapIssue_ImageUnsupported"), dialog.ProblemText);
        Assert.False(dialog.SetImage(new byte[(int)MapImageInfo.MaxBytes + 1]));
        Assert.Contains(UiText.Get("MapIssue_ImageTooLarge"), dialog.ProblemText);

        // Đầu tệp đúng nhưng hỏng giữa chừng: giải mã thử bắt được
        var png = Png(40, 20);
        Assert.False(dialog.SetImage(png[..(png.Length / 2)]));
        Assert.Contains(UiText.Get("MapIssue_ImageUnsupported"), dialog.ProblemText);

        Assert.True(dialog.SetImage(png));
        Assert.Empty(dialog.ProblemText);
        Assert.Contains("40 × 20", dialog.ImageText);
    });

    [Fact]
    public void Dialog_adds_a_map_with_an_image_through_the_core() => Sta.Run(() =>
    {
        using var dialog = Dialog(null, (draft, image) => Maps.SaveAsync(null, 0, draft, image, Editor, default));
        dialog.NameBox.Text = "Tầng hầm";
        SitePickerSelect(dialog.ParentBox, Id("Toà A"));
        Assert.True(dialog.SetImage(Png(80, 50)));
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        var saved = Maps.State.Maps[dialog.SavedId!.Value];
        Assert.Equal(("Tầng hầm", Id("Toà A"), 80, 50), (saved.Settings.Name, saved.Settings.ParentId, saved.Settings.Image!.Width, saved.Settings.Image.Height));
    });

    [Fact]
    public void Dialog_keeps_everything_when_sign_in_is_cancelled_or_the_core_refuses() => Sta.Run(() =>
    {
        var row = Maps.State.Maps[Id("Tầng 1")];
        var calls = 0;
        using var dialog = Dialog(row, (draft, image) => ++calls == 1 ? null : Maps.SaveAsync(row.Id, row.Revision, draft, image, User(), default));
        dialog.NameBox.Text = "Tầng một";

        // Phiên hết hạn, huỷ đăng nhập: hộp vẫn mở, không mất gì
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.None, dialog.DialogResult);
        Assert.Equal("Tầng một", dialog.NameBox.Text);

        // Lõi kiểm lại quyền
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.None, dialog.DialogResult);
        Assert.Contains(UiText.Get("MapIssue_PermissionDenied"), dialog.ProblemText);
        Assert.Equal("Tầng 1", Maps.State.Maps[row.Id].Settings.Name);
    });

    [Fact]
    public void Editing_keeps_items_and_parent_list_excludes_itself_and_its_children() => Sta.Run(() =>
    {
        var building = Maps.State.Maps[Id("Toà A")];
        using var dialog = Dialog(building, (draft, image) => Maps.SaveAsync(building.Id, building.Revision, draft, image, Editor, default));
        var parents = dialog.ParentBox.Items.Cast<object>().Select(i => i.ToString()!.Trim()).ToList();
        Assert.DoesNotContain("Toà A", parents);
        Assert.DoesNotContain("Tầng 1", parents);
        Assert.Contains("Tổng thể", parents);

        dialog.NameBox.Text = "Toà A (mới)";
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        var saved = Maps.State.Maps[building.Id].Settings;
        Assert.Equal(("Toà A (mới)", building.Settings.Items), (saved.Name, saved.Items));
    });

    [Fact]
    public void Removing_the_image_is_sent_as_remove_and_warns_about_aspect_changes() => Sta.Run(() =>
    {
        var floor = Maps.State.Maps[Id("Tầng 1")];
        MapImageChange? sent = null;
        using var dialog = Dialog(floor, (draft, image) =>
        {
            sent = image;
            return Maps.SaveAsync(floor.Id, floor.Revision, draft, image, Editor, default);
        });
        Assert.True(dialog.SetImage(Png(100, 100)));
        Assert.NotEmpty(dialog.ImageWarningText);   // 1600 × 1000 ⇒ vuông: biểu tượng có thể lệch
        dialog.RemoveImage();
        Assert.Empty(dialog.ImageWarningText);
        Assert.Equal(UiText.Get("Map_ImageRemoved"), dialog.ImageText);
        Wait(dialog.SaveAsync());
        Assert.Equal(MapImageAction.Remove, sent!.Action);
        Assert.Null(Maps.State.Maps[floor.Id].Settings.Image);
    });

    // ───────────── Hỗ trợ

    private static AdminUser User(params string[] permissions) => new("kt", "Kỹ thuật")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, permissions)]),
    };

    private Guid Id(string name) => Maps.State.Maps.Values.Single(m => m.Settings.Name == name).Id;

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

    private MapEditDialog Dialog(MapRow? row, Func<MapDraft, MapImageChange, Task<CatalogWriteResult<MapProblem>>?> save) =>
        new(row, MapDraft.Create(string.Empty), Maps.State, _demo.Services.Devices.GetSites(), save, _errors);

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

    private static void SitePickerSelect(ComboBox combo, Guid id) => SitePicker.Select(combo, id);

    private static void WaitImage(MapPage page)
    {
        if (page.ImageLoad is { } load)
        {
            Wait(load);
        }

        Application.DoEvents();
    }

    private static void Wait(Task task)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted && DateTime.UtcNow < until)
        {
            Application.DoEvents();
        }

        task.GetAwaiter().GetResult();
    }

    private static T Wait<T>(Task<T> task)
    {
        Wait((Task)task);
        return task.Result;
    }

    private static T Run<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new Bitmap(width, height);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>Bọc danh mục mẫu, thay phần cần thử: chưa nạp, CSDL, phiên bản.</summary>
    internal sealed class FakeMaps(IMapCatalog inner) : IMapCatalog
    {
        public bool Loaded { get; init; } = true;

        public string? Source { get; init; }

        public MapCatalogState? StateOverride { get; init; }

        public long Live { get; set; }

        public long MapsVersion { get; set; }

        public string? SourceName => Source;

        public bool RulesLoaded { get; init; } = true;

        public bool DevicesLoaded { get; init; } = true;

        /// <summary>Chặn tải ảnh nền tới khi mở cổng (thử nhánh "đang tải" không phụ thuộc tốc độ máy).</summary>
        public TaskCompletionSource? ImageGate { get; set; }

        public MapVersions Versions => inner.Versions with
        {
            MapsLoaded = Loaded, RulesLoaded = RulesLoaded && inner.Versions.RulesLoaded, DevicesLoaded = DevicesLoaded && inner.Versions.DevicesLoaded, DeviceLive = Live,
            Maps = inner.Versions.Maps + MapsVersion,
        };

        public MapCatalogState State => StateOverride ?? inner.State;

        public MapReferences References => inner.References;

        public IMapAlarmSource Alarms => inner.Alarms;

        public TimeSpan AlarmHold
        {
            get => inner.AlarmHold;
            set => inner.AlarmHold = value;
        }

        public bool CanTestAlarm => Source is null && inner.CanTestAlarm;

        public bool TestAlarm(MapObject input) => CanTestAlarm && inner.TestAlarm(input);

        public int? CountItems(IReadOnlyCollection<MapObject> objects) => Loaded ? inner.CountItems(objects) : null;

        public MapReview Review(MapDraft map) => inner.Review(map);

        public MapStateView CreateStateView() => StateOverride is { } state ? new MapStateView(state, new NoLive(), []) : inner.CreateStateView();

        public MapDeleteImpact? PreviewDelete(Guid id) => inner.PreviewDelete(id);

        public async Task<MapImageContent?> LoadImageAsync(Guid imageId, CancellationToken cancellationToken)
        {
            if (ImageGate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            return await inner.LoadImageAsync(imageId, cancellationToken);
        }

        /// <summary>Chặn lưu tới khi mở cổng (thử sửa tiếp trong lúc đang lưu).</summary>
        public TaskCompletionSource? SaveGate { get; set; }

        public async Task<CatalogWriteResult<MapProblem>> SaveAsync(
            Guid? id, long expectedRevision, MapDraft draft, MapImageChange image, AdminUser actor, CancellationToken cancellationToken)
        {
            if (SaveGate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            return await inner.SaveAsync(id, expectedRevision, draft, image, actor, cancellationToken);
        }

        public Task<CatalogWriteResult<MapProblem>> DeleteAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) => inner.DeleteAsync(id, actor, cancellationToken);

        public Task<CatalogWriteResult<MapProblem>> ReorderAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) =>
            inner.ReorderAsync(ids, actor, cancellationToken);

        public Task<CatalogWriteResult<MapProblem>> AddIconAsync(string name, ReadOnlyMemory<byte> png, AdminUser actor, CancellationToken cancellationToken) =>
            inner.AddIconAsync(name, png, actor, cancellationToken);

        public Task<CatalogWriteResult<MapProblem>> DeleteIconAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) => inner.DeleteIconAsync(id, actor, cancellationToken);

        public Task<CatalogWriteResult<MapProblem>> SaveGeoSettingsAsync(long expectedRevision, string tileBaseUrl, AdminUser actor, CancellationToken cancellationToken) =>
            inner.SaveGeoSettingsAsync(expectedRevision, tileBaseUrl, actor, cancellationToken);
    }

    internal sealed class NoLive : IMapLiveSource
    {
        public Lookup<MapChannelLive> FindChannel(MapObject channel) => Lookup<MapChannelLive>.Unknown;

        public Lookup<MapCameraLive> FindCamera(Guid cameraId) => Lookup<MapCameraLive>.Unknown;

        public Lookup<MapSiteLive> FindSite(Guid siteId) => Lookup<MapSiteLive>.Unknown;
    }
}
