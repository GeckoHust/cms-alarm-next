using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using GeoMercator = CmsAlarmNext.Core.Maps.Model.WebMercator;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// GIS-03b: thêm / sửa bản đồ GIS (tâm "vĩ độ, kinh độ", zoom), bố trí mục trên GIS (ô vĩ / kinh độ), liên kết bản đồ con gần tâm, thanh xem GIS (chép toạ độ, tìm mục),
/// hộp "Cài đặt nền GIS", dấu quả cầu trên cây (dữ liệu mẫu; ô nền giả — không gọi Map Server thật).
/// </summary>
public sealed class GeoMapPageTests : IDisposable
{
    private static readonly AdminUser Editor = User(Permissions.MapEdit);

    private readonly RecordingErrorReporter _errors = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;

    public GeoMapPageTests()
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

    [Fact]
    public void Geo_settings_need_the_map_permission_and_texts_exist()
    {
        Assert.Equal(Permissions.MapEdit, UiOperation.MapGeoSettings.Permission);
        Assert.Contains(UiOperation.MapGeoSettings, UiOperation.All);
        var keys = UiText.AllKeys();
        Assert.All(
            ["Op_MapGeoSettings", "Map_GeoSettings", "MapGeo_Title", "Map_KindFloor", "Map_KindGeo", "Map_SecGeoView", "Map_GeoCenter", "Map_PropLatLon", "Map_FindItem"],
            k => Assert.Contains(k, keys));
    }

    [Theory]
    [InlineData("21.0285, 105.8542", 21.0285, 105.8542)]
    [InlineData("21.0285,105.8542", 21.0285, 105.8542)]
    [InlineData(" 21.0285 105.8542 ", 21.0285, 105.8542)]
    [InlineData("21,0285; 105,8542", 21.0285, 105.8542)]
    [InlineData("21, 105", 21, 105)]
    [InlineData("-33.8688;151.2093", -33.8688, 151.2093)]
    public void Lat_lon_text_reads_common_forms(string text, double latitude, double longitude)
    {
        Assert.True(GeoText.TryParse(text, out var lat, out var lon));
        Assert.Equal(latitude, lat, 9);
        Assert.Equal(longitude, lon, 9);
        Assert.True(GeoText.TryParse(GeoText.Format(lat, lon), out var again, out var againLon));
        Assert.Equal((lat, lon), (again, againLon));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("21.0285")]
    [InlineData("abc, def")]
    [InlineData("21.0, 105.0, 3")]
    [InlineData("90, 105")]            // ngoài giới hạn Web Mercator
    [InlineData("21.0, 181.0")]
    public void Lat_lon_text_rejects_bad_input(string? text) => Assert.False(GeoText.TryParse(text, out _, out _));

    [Fact]
    public void Lat_lon_text_uses_a_dot_whatever_the_culture() => Assert.Equal("21.028500, 105.854200", GeoText.Format(21.0285, 105.8542));

    [Fact]
    public void Adding_a_geo_map_saves_kind_and_default_view_without_an_image_section() => Sta.Run(() =>
    {
        using var dialog = new MapEditDialog(null, MapDraft.CreateGeo(string.Empty), Maps.State, _demo.Services.Devices.GetSites(),
            (draft, image) => Maps.SaveAsync(null, 0, draft, image, Editor, default), _errors);
        Assert.Equal(GeoText.Format(GeoView.Vietnam.Latitude, GeoView.Vietnam.Longitude), dialog.CenterBox.Text);
        Assert.Null(dialog.UseViewButton.Parent);   // không xem bản đồ này ⇒ không có nút
        dialog.NameBox.Text = "Hà Nội";
        dialog.CenterBox.Text = "21,0285; 105,8542";
        dialog.ZoomBox.Value = 12;
        dialog.MaxZoomBox.Value = 18;
        Wait(dialog.SaveAsync());

        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        var saved = Maps.State.Maps[dialog.SavedId!.Value].Settings;
        Assert.Equal(MapKind.Geo, saved.Kind);
        Assert.Null(saved.Image);
        Assert.Equal(new GeoView(21.0285, 105.8542, 12, 18), saved.DefaultView);
        Assert.Equal(GeoBasemap.GoogleMap, saved.Basemap);   // VMC-2: mặc định Google
    });

    [Fact]
    public void Geo_map_dialog_offers_every_basemap_and_saves_the_choice() => Sta.Run(() =>
    {
        using var dialog = new MapEditDialog(null, MapDraft.CreateGeo(string.Empty), Maps.State, [],
            (draft, image) => Maps.SaveAsync(null, 0, draft, image, Editor, default), _errors);
        Assert.Equal(GeoBasemap.GoogleMap, dialog.SelectedBasemap);
        dialog.NameBox.Text = "Nền OSM";
        dialog.SelectedBasemap = GeoBasemap.OpenStreetMap;
        Wait(dialog.SaveAsync());

        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        Assert.Equal(GeoBasemap.OpenStreetMap, Maps.State.Maps[dialog.SavedId!.Value].Settings.Basemap);
        Assert.All(Enum.GetValues<GeoBasemap>(), b => Assert.False(string.IsNullOrEmpty(MapPage.BasemapName(b))));
        Assert.NotEqual("Map_Basemap_MapServer", MapPage.BasemapName(GeoBasemap.MapServer));
    });

    [Fact]
    public void A_bad_center_or_zoom_keeps_the_dialog_open() => Sta.Run(() =>
    {
        var calls = 0;
        using var dialog = new MapEditDialog(null, MapDraft.CreateGeo(string.Empty), Maps.State, [],
            (draft, image) =>
            {
                calls++;
                return Maps.SaveAsync(null, 0, draft, image, Editor, default);
            },
            _errors);
        dialog.NameBox.Text = "Sai";
        dialog.CenterBox.Text = "21.0285";
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.None, dialog.DialogResult);
        Assert.Equal(UiText.Get("Map_GeoCenterInvalid"), dialog.ProblemText);
        Assert.Equal(0, calls);

        // Zoom mặc định vượt zoom tối đa: lõi báo, hộp vẫn mở
        dialog.CenterBox.Text = "21.0285, 105.8542";
        dialog.ZoomBox.Value = 19;
        dialog.MaxZoomBox.Value = 15;
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.None, dialog.DialogResult);
        Assert.Equal(1, calls);
        Assert.NotEmpty(dialog.ProblemText);
    });

    [Fact]
    public void Editing_a_geo_map_keeps_its_kind_items_and_can_take_the_current_view() => Sta.Run(() =>
    {
        var row = Maps.State.Maps[Id("Toàn quốc")];
        var view = new GeoView(10.7769, 106.7009, 13.4, 18);
        using var dialog = new MapEditDialog(row, MapDraft.Create(string.Empty), Maps.State, _demo.Services.Devices.GetSites(),
            (draft, image) => Maps.SaveAsync(row.Id, row.Revision, draft, image, Editor, default), _errors, currentView: () => view);
        Assert.Equal(GeoText.Format(row.Settings.DefaultView!.Latitude, row.Settings.DefaultView.Longitude), dialog.CenterBox.Text);
        dialog.NameBox.Text = "Cả nước";
        dialog.UseCurrentView();
        Assert.Equal(GeoText.Format(10.7769, 106.7009), dialog.CenterBox.Text);
        Assert.Equal(13, dialog.ZoomBox.Value);   // làm tròn: ô nền nét ở mức nguyên
        Wait(dialog.SaveAsync());

        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        var saved = Maps.State.Maps[row.Id].Settings;
        Assert.Equal(("Cả nước", MapKind.Geo, row.Settings.Items.Count, row.Settings.SortOrder), (saved.Name, saved.Kind, saved.Items.Count, saved.SortOrder));
        Assert.Equal(new GeoView(10.7769, 106.7009, 13, row.Settings.DefaultView.MaxZoom), saved.DefaultView);
    });

    [Fact]
    public void A_child_link_on_a_geo_parent_lands_near_the_default_view()
    {
        var parent = MapDraft.CreateGeo("GIS") with { DefaultView = new GeoView(21.0285, 105.8542, 12, 18) };
        var first = MapEditBridge.WithLink(parent, Guid.NewGuid());
        var second = MapEditBridge.WithLink(first, Guid.NewGuid());
        var center = GeoMercator.ToPoint(21.0285, 105.8542);
        var a = first.Items[0].Position;
        var b = second.Items.Single(i => i.Position != a).Position;
        Assert.Equal(center, a);
        // Cách tâm ≈ 40 px ở zoom 12, không chồng mục đầu
        var step = 40 / (256 * Math.Pow(2, 12));
        Assert.True(GeoMercator.Distance(a, b) < GeoMercator.MetersPerUnit(center.Y) * step * 2);
        Assert.True(Math.Abs(a.X - b.X) >= step - 1e-12 || Math.Abs(a.Y - b.Y) >= step - 1e-12);
    }

    [Fact]
    public void Layout_on_a_geo_map_moves_one_icon_by_lat_lon_and_undoes() => WithGeo(page =>
    {
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        // Không chọn mục đã nằm sẵn ở điểm đích (dữ liệu mẫu có đầu vào ở TP.HCM; thứ tự theo Guid ngẫu nhiên ⇒ test chập chờn)
        var target = CmsAlarmNext.MapView.WebMercator.ToVec(10.7769, 106.7009);
        var key = editor.Items.Values.First(i => i.Fence is null && i.Key.Kind == SceneItemKind.Input && Math.Abs(i.Position.X - target.X) + Math.Abs(i.Position.Y - target.Y) > 1e-6).Key;
        var before = editor.Items[key].Position;
        editor.SelectOnly(key);
        var box = page.EditPanel.LatLonBox;
        Assert.True(box.Enabled);
        Assert.True(GeoText.TryParse(box.Text, out var lat, out var lon));
        var (expectedLat, expectedLon) = CmsAlarmNext.MapView.WebMercator.ToLatLon(before);
        Assert.Equal(expectedLat, lat, 6);
        Assert.Equal(expectedLon, lon, 6);

        box.Text = "bad";
        page.EditPanel.ApplyLatLon();
        Assert.Equal(before, editor.Items[key].Position);

        box.Text = "10.7769, 106.7009";
        page.EditPanel.ApplyLatLon();
        var moved = editor.Items[key].Position;
        Assert.True(Math.Abs(moved.X - target.X) < 1e-12 && Math.Abs(moved.Y - target.Y) < 1e-12, $"{moved} != {target}");
        Assert.True(editor.IsDirty);
        editor.Undo();
        Assert.Equal(before, editor.Items[key].Position);
        page.EditPanel.ApplyLatLon();   // rời ô sau Hoàn tác: chữ là vị trí hiện tại, không dời lại
        Assert.Equal(before, editor.Items[key].Position);
        Assert.True(editor.CanRedo);

        // Chọn hai mục: ô tắt
        editor.SelectOnly(key);
        editor.Select(editor.Items.Keys.First(k => k != key), toggle: true);
        Assert.False(box.Enabled);
    });

    [Fact]
    public void Geo_view_bar_copies_lat_lon_and_finds_items() => WithGeo(page =>
    {
        var copied = new List<string>();
        page.CopyText = copied.Add;
        var view = Maps.State.Maps[Id("Toàn quốc")].Settings.DefaultView!;
        var center = new Point(page.Canvas.ClientSize.Width / 2, page.Canvas.ClientSize.Height / 2);
        page.CopyLatLon(center);
        var text = Assert.Single(copied);
        Assert.True(GeoText.TryParse(text, out var lat, out var lon));
        Assert.InRange(lat, view.Latitude - 0.05, view.Latitude + 0.05);
        Assert.InRange(lon, view.Longitude - 0.05, view.Longitude + 0.05);
        Assert.Equal(UiText.Format("Map_Copied", text), page.CursorText);

        // Tìm theo tên (không dấu); Enter lại ⇒ mục khớp tiếp theo
        var row = Maps.State.Maps[Id("Toàn quốc")];
        var names = row.Settings.Items.Select(i => MapSceneBuilder.NameOf(i.Object, Maps.State, Maps.References)).ToList();
        var name = names.First(n => n.Length > 0);
        Assert.True(page.FindItem(name));
        Assert.True(page.FindItem(name));
        Assert.False(page.FindItem("không có mục này zzz"));
        Assert.Contains(UiText.Format("Map_FindNone", "không có mục này zzz"), page.StatusText);
    });

    [Fact]
    public void Tile_style_and_cache_clearing_are_per_machine() => WithGeo(page =>
    {
        var cleared = 0;
        page.ClearDiskTiles = () => ++cleared * 7;
        Assert.Equal(7, page.ClearTileCache());

        page.ApplyTileStyle(bright: true);
        Assert.True(Preferences().BrightTiles);
        Assert.True(page.Canvas.IsGeo);
        page.ApplyTileStyle(bright: false);
        Assert.False(Preferences().BrightTiles);
    });

    [Fact]
    public void Geo_settings_dialog_checks_saves_and_clears_without_the_network() => Sta.Run(() =>
    {
        var checkedUrls = new List<string>();
        var current = Maps.State.Geo;
        var saves = 0;
        var cleared = 0;
        using var dialog = new MapGeoSettingsDialog(MapGeoSettings.Default, bright: false,
            url =>
            {
                saves++;
                return Maps.SaveGeoSettingsAsync(current.Revision, url, Editor, default);
            },
            (url, _) =>
            {
                checkedUrls.Add(url);
                return Task.FromResult<string?>(url.Contains("bad", StringComparison.Ordinal) ? "HTTP 500" : null);
            },
            () => ++cleared * 3,
            _errors);
        Assert.Equal(MapGeoSettings.SuggestedUrl, dialog.UrlBox.Text);   // chưa cấu hình: gợi ý Map Server cùng máy
        Assert.False(dialog.Bright);

        dialog.UrlBox.Text = "http://bad:1/";
        Wait(dialog.CheckAsync());
        Assert.Equal(["http://bad:1"], checkedUrls);
        Assert.Equal(UiText.Format("MapGeo_CheckFailed", "http://bad:1", "HTTP 500"), dialog.CheckText);

        dialog.UrlBox.Text = "ftp://x";
        Wait(dialog.CheckAsync());
        Assert.Single(checkedUrls);   // địa chỉ sai dạng: không gọi

        dialog.UrlBox.Text = "http://maps.local:15020/";
        Wait(dialog.CheckAsync());
        Assert.Equal(UiText.Get("MapGeo_CheckOk"), dialog.CheckText);

        dialog.ClearCache();
        Assert.Equal(UiText.Format("MapGeo_CacheCleared", UiFormat.Number(3)), dialog.ClearText);

        dialog.BrightBox.Checked = true;
        Assert.True(dialog.Bright);
        Wait(dialog.SaveAsync());
        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        Assert.Equal(1, saves);
        Assert.Equal("http://maps.local:15020", Maps.State.Geo.TileBaseUrl);
    });

    [Fact]
    public void Geo_settings_dialog_closes_without_saving_when_the_address_is_unchanged_and_reports_conflicts() => Sta.Run(() =>
    {
        var geo = Maps.State.Geo;
        var saves = 0;
        using (var same = new MapGeoSettingsDialog(geo, bright: true, _ => { saves++; return null; }, (_, _) => Task.FromResult<string?>(null), () => 0, _errors))
        {
            Assert.True(same.Bright);
            Wait(same.SaveAsync());
            Assert.Equal(DialogResult.OK, same.DialogResult);
            Assert.Equal(0, saves);
        }

        // Nơi khác vừa đổi địa chỉ: revision cũ ⇒ báo, hộp vẫn mở
        Assert.True(Wait(Maps.SaveGeoSettingsAsync(geo.Revision, "http://other:1", Editor, default)).Succeeded);
        using var stale = new MapGeoSettingsDialog(geo, bright: false, url => Maps.SaveGeoSettingsAsync(geo.Revision, url, Editor, default),
            (_, _) => Task.FromResult<string?>(null), () => 0, _errors);
        stale.UrlBox.Text = "http://mine:1";
        Wait(stale.SaveAsync());
        Assert.Equal(DialogResult.None, stale.DialogResult);
        Assert.NotEmpty(stale.ProblemText);
        Assert.Equal("http://other:1", Maps.State.Geo.TileBaseUrl);
    });

    [Fact]
    public void Tree_marks_geo_maps_with_a_globe() => WithGeo(page =>
    {
        var nodes = Flatten(page.TreePanel.Tree.Nodes).Where(n => n.Tag is Guid).ToDictionary(n => (Guid)n.Tag!);
        Assert.Equal(1, nodes[Id("Toàn quốc")].ImageIndex);
        Assert.Equal(1, nodes[Id("Toàn quốc")].SelectedImageIndex);
        Assert.Equal(0, nodes[Id("Tổng thể")].ImageIndex);
    });

    [Theory]
    [InlineData("vi", 1024)]
    [InlineData("vi", 1280)]
    [InlineData("en", 1024)]
    [InlineData("en", 1280)]
    public void Header_keeps_the_title_on_one_line_and_wraps_buttons_when_narrow(string language, int width) => Sta.Run(() =>
    {
        // Lỗi F5 2026-12-06: thêm nút "Nền GIS" làm hàng nút chiếm hết chỗ, tiêu đề bẻ dọc từng chữ. Ảnh: đặt CMS_UI_PREVIEW_DIR.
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
            page.OpenMap(Id("Toàn quốc"));
            form.PerformLayout();
            Application.DoEvents();

            Save(form, $"gis03b-header-{language}-{width}");
            var title = All(page).OfType<Label>().Single(l => l.Text == UiText.Get("Page_Map"));
            Assert.True(title.Height < title.Font.Height * 2, $"tiêu đề cao {title.Height}px");
            var geo = All(page).OfType<Button>().Single(b => b.Text == UiText.Get("Map_GeoSettings"));
            Assert.True(geo.Visible);
            // Thanh xem: tên bản đồ không bị ô tìm đè
            var name = All(page).OfType<Control>().First(c => c is Label or LinkLabel && c.Text == "Toàn quốc" && c.Parent is FlowLayoutPanel);
            Assert.False(name.RectangleToScreen(name.ClientRectangle).IntersectsWith(page.FindBox.RectangleToScreen(page.FindBox.ClientRectangle)));
            Assert.True(page.Canvas.Height > page.Height / 3, $"khung bản đồ cao {page.Canvas.Height}px / trang {page.Height}px");
            Save(form, $"gis03b-header-{language}-{width}");
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Camera_views_show_on_floor_and_geo_maps_and_the_selected_one_gets_a_rotate_handle(string language) => Sta.Run(() =>
    {
        // MAP-07, ảnh harness: đặt CMS_UI_PREVIEW_DIR. Dữ liệu mẫu có camera có hướng trên "Tầng 1" và "Toàn quốc"; nền GIS giả (không gọi Map Server)
        UiText.SetCulture(UiText.FromLanguageCode(language));
        // Trang là một Form: hiện riêng ngoài màn hình
        using var page = new MapPage(Context(), _ => Editor, new FakeTileLoader { NotFound = true })
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(1200, 760), Notify = _ => { },
        };
        var form = page;
        try
        {
            form.Show();
            page.Localize();
            foreach (var name in new[] { "Tầng 1", "Toàn quốc" })
            {
                page.OpenMap(Id(name));
                form.PerformLayout();
                var tag = name == "Tầng 1" ? "floor" : "geo";
                // Mặt bằng: chờ giải mã ảnh nền (sửa chỉ vào được khi đã có ảnh)
                var until = DateTime.UtcNow.AddSeconds(15);
                while (!page.EnterEdit() && DateTime.UtcNow < until)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }

                Assert.NotNull(page.Editor);
                page.CancelEdit();
                Application.DoEvents();
                Save(form, $"map07-{tag}-{language}");

                Assert.True(page.EnterEdit());
                var camera = page.Editor!.Items.Values.First(i => i.Cone is not null).Key;
                page.Editor.SelectOnly(camera);
                Application.DoEvents();
                Assert.True(page.Canvas.SceneLayout.Find(camera)!.ConeRadius > 0);   // sửa không gom cụm: nón luôn hiện
                Assert.Equal(camera, page.Canvas.EditInput!.Paint(blinkOn: true).SelectedCone);
                Assert.True(page.EditPanel.ConeBox.Checked && page.EditPanel.DirectionBox.Enabled);
                Save(form, $"map07-{tag}-edit-{language}");
                page.CancelEdit();
            }
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Sites_show_on_the_geo_map_with_arm_badges_alarm_counts_and_an_info_card(string language) => Sta.Run(() =>
    {
        // GIS-04, ảnh harness: đặt CMS_UI_PREVIEW_DIR. Dữ liệu mẫu có site ở Hải Phòng / Nha Trang / Cần Thơ; nền GIS giả (không gọi Map Server)
        UiText.SetCulture(UiText.FromLanguageCode(language));
        using var page = new MapPage(Context(), _ => Editor, new FakeTileLoader { NotFound = true })
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(1200, 760), Notify = _ => { },
        };
        try
        {
            page.Show();
            page.Localize();
            var siteId = Maps.State.Maps[Id("Toà A")].Settings.SiteId!.Value;
            var site = MapSceneBuilder.ToKey(MapObject.Site(siteId));
            page.OpenMap(Id("Toàn quốc"));
            page.PerformLayout();
            Application.DoEvents();
            var item = page.Canvas.Scene.Items.Single(i => i.Key == site);
            Assert.NotEqual(SceneArm.None, item.Arm);
            Assert.Equal(3, page.Canvas.Scene.Items.Count(i => i.Key.Kind == SceneItemKind.Site));
            Save(page, $"gis04-geo-{language}");

            // Báo động trên một đầu vào của site ⇒ mục site đỏ, đếm 1
            var device = _demo.Services.Devices.GetDevices().First(d => !d.Deleted && d.Settings.Enabled && d.Settings.SiteId == siteId);
            Assert.True(page.TestAlarm(MapSceneBuilder.ToKey(MapObject.Input(device.Id, 0))));
            page.OpenMap(Id("Toàn quốc"));
            Application.DoEvents();
            item = page.Canvas.Scene.Items.Single(i => i.Key == site);
            Assert.Equal((SceneState.Alarm, 1), (item.State, item.Badge));

            page.ShowInfo(site);
            Application.DoEvents();
            Assert.Equal(UiText.Get("Map_OpenSiteMap"), page.Info.OpenText);
            Assert.Contains(UiText.Get("MapKind_Site"), page.Info.DetailText, StringComparison.Ordinal);
            Save(page, $"gis04-geo-alarm-info-{language}");
        }
        finally
        {
            page.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    // Đóng thật khi test xong (cửa sổ chính mặc định ẩn xuống khay)
    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

    private static void Save(Form form, string name)
    {
        var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    // ───────────── Hỗ trợ

    private static AdminUser User(params string[] permissions) => new("kt", "Kỹ thuật")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, permissions)]),
    };

    private static IEnumerable<TreeNode> Flatten(TreeNodeCollection nodes) =>
        nodes.Cast<TreeNode>().SelectMany(n => Flatten(n.Nodes).Prepend(n));

    private Guid Id(string name) => Maps.State.Maps.Values.Single(m => m.Settings.Name == name).Id;

    private MapPagePreferences Preferences() => _demo.Services.Preferences.Load().Map ?? new MapPagePreferences();

    private PageContext Context()
    {
        var session = new AdminSession(new FakeAuthService(), _errors);
        return new PageContext(_demo.Services with { Errors = _errors }, session, new AdminGate(session), _ => { });
    }

    /// <summary>Trang có kích thước, đã mở "Toàn quốc" (ô nền giả).</summary>
    private void WithGeo(Action<MapPage> action) => Sta.Run(() =>
    {
        using var page = new MapPage(Context(), _ => Editor, new FakeTileLoader { NotFound = true }) { Size = new Size(1200, 800), Notify = _ => { } };
        page.Localize();
        _ = page.Handle;
        page.OpenMap(Id("Toàn quốc"));
        page.PerformLayout();
        page.Canvas.FitToView();
        action(page);
    });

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
}
