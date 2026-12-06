using System.Drawing.Imaging;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.MapView;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>MAP-05: chế độ Sửa trên trang Bản đồ — vào / thoát, đặt mục, thuộc tính, lưu, xung đột phiên bản, huỷ đăng nhập, hỏi khi bỏ thay đổi, thư viện icon (dữ liệu mẫu).</summary>
public sealed class MapEditPageTests : IDisposable
{
    private static readonly AdminUser Editor = User(Permissions.MapEdit);

    private readonly RecordingErrorReporter _errors = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;
    private readonly List<UiOperation> _asked = [];
    private readonly List<string> _questions = [];
    private readonly List<string> _notes = [];
    private AdminUser? _actor = Editor;
    private bool _answer;

    public MapEditPageTests()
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
    public void Operations_need_the_map_permission()
    {
        foreach (var operation in new[] { UiOperation.MapLayout, UiOperation.MapIcons })
        {
            Assert.Equal(Permissions.MapEdit, operation.Permission);
            Assert.Contains(operation, UiOperation.All);
        }

        var keys = UiText.AllKeys();
        Assert.All(Enum.GetNames<MapWarningKind>(), n => Assert.Contains("MapWarning_" + n, keys));
        Assert.All(MapIconKeys.Builtin, n => Assert.Contains("MapIcon_" + n, keys));
    }

    [Fact]
    public void Entering_needs_sign_in_and_a_decoded_background() => Sta.Run(() =>
    {
        var catalog = new MapPageTests.FakeMaps(Maps);
        using var page = new MapPage(Context(catalog), Ask) { Confirm = Answer, Notify = _notes.Add };
        page.Localize();
        page.OpenMap(Id("Tầng 1"));
        WaitImage(page);

        _actor = null;
        Assert.False(page.EnterEdit());
        Assert.Null(page.Editor);
        Assert.Contains(UiOperation.MapLayout, _asked);

        _actor = Editor;
        catalog.ImageGate = new TaskCompletionSource();
        page.OpenMap(Id("Tầng 2"));
        Assert.False(page.CanEnterEdit);                            // ảnh chưa giải mã: chưa biết kích thước để đặt mục
        Assert.False(page.EnterEdit());
        catalog.ImageGate.SetResult();
        WaitImage(page);
        Assert.True(page.EnterEdit());
        Assert.NotNull(page.Canvas.EditInput);
        Assert.Same(page.Editor, page.Canvas.EditInput!.Editor);
    });

    [Fact]
    public void Unplaced_lists_objects_not_on_the_map_and_placing_moves_them_onto_it() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        var panel = page.EditPanel;
        var onMap = Maps.State.Maps[Id("Tầng 1")].Settings.Items.Select(i => i.Object).ToHashSet();
        Assert.NotEmpty(panel.Candidates);
        Assert.DoesNotContain(panel.Candidates, c => onMap.Contains(c.Object));
        Assert.DoesNotContain(panel.Candidates, c => c.Object == MapObject.Map(Id("Tầng 1")));   // không tự liên kết chính nó

        // Mặc định lọc theo site của bản đồ; "(Mọi site)" thì nhiều hơn hoặc bằng
        var bySite = panel.Candidates.Count;
        panel.SiteBox.SelectedIndex = 0;
        Assert.True(panel.Candidates.Count >= bySite);

        var before = page.Editor!.Items.Count;
        var chosen = panel.Candidates.Take(3).Select(c => MapSceneBuilder.ToKey(c.Object)).ToList();
        panel.SelectCandidates(chosen);
        panel.PlaceSelected();
        Assert.Equal(before + 3, page.Editor.Items.Count);
        Assert.DoesNotContain(panel.Candidates, c => chosen.Contains(MapSceneBuilder.ToKey(c.Object)));
        Assert.True(page.Editor.Selection.SetEquals(chosen));
        Assert.True(page.CanSave);

        page.Editor.Undo();
        Assert.Contains(panel.Candidates, c => chosen.Contains(MapSceneBuilder.ToKey(c.Object)));
    });

    [Fact]
    public void Saving_writes_the_whole_map_with_its_revision_and_leaves_edit_mode() => WithFloor(page =>
    {
        var before = Maps.State.Maps[Id("Tầng 1")];
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        var input = editor.Items.Keys.First(k => k.Kind == SceneItemKind.Input);
        editor.SelectOnly(input);
        editor.Nudge(new MapVec(0.05, 0));
        page.EditPanel.IconBox.SelectedIndex = 4;                  // icon có sẵn thứ tư
        var icon = ((MapEditPanel.IconChoice)page.EditPanel.IconBox.SelectedItem!).Key;
        Assert.Equal(icon, editor.Items[input].Icon);

        Wait(page.SaveEditAsync());
        Assert.Null(page.Editor);
        var after = Maps.State.Maps[Id("Tầng 1")];
        Assert.True(after.Revision > before.Revision);
        var saved = after.Settings.Items.Single(i => MapSceneBuilder.ToKey(i.Object) == input);
        var old = before.Settings.Items.Single(i => MapSceneBuilder.ToKey(i.Object) == input);
        Assert.Equal((old.Position.X + 0.05, icon), (saved.Position.X, saved.IconKey));
        Assert.Equal((before.Settings.Name, before.Settings.Image), (after.Settings.Name, after.Settings.Image));   // thuộc tính bản đồ giữ nguyên
        Assert.Equal(before.Settings.Items.Count, after.Settings.Items.Count);
    });

    [Fact]
    public void Cancelled_sign_in_at_save_keeps_every_change() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        editor.SelectAll();
        editor.RemoveSelected();
        var revision = Maps.State.Maps[Id("Tầng 1")].Revision;

        _actor = null;                                              // phiên hết hạn, huỷ đăng nhập
        Wait(page.SaveEditAsync());
        Assert.Same(editor, page.Editor);
        Assert.True(editor.IsDirty);
        Assert.Empty(editor.Items);
        Assert.Equal(revision, Maps.State.Maps[Id("Tầng 1")].Revision);

        _actor = User();                                            // lõi kiểm lại quyền
        Wait(page.SaveEditAsync());
        Assert.Same(editor, page.Editor);
        Assert.Contains(UiText.Get("MapIssue_PermissionDenied"), Assert.Single(_notes));
        Assert.NotEmpty(Maps.State.Maps[Id("Tầng 1")].Settings.Items);
    });

    [Fact]
    public void Changes_made_elsewhere_are_never_overwritten_silently() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        editor.SelectAll();
        editor.Nudge(new MapVec(0, 0.01));

        // Nơi khác đổi tên bản đồ trong lúc đang sửa
        var row = Maps.State.Maps[Id("Tầng 1")];
        Assert.True(Run(Maps.SaveAsync(row.Id, row.Revision, row.Settings with { Name = "Tầng 1 (mới)" }, MapImageChange.Keep, Editor, default)).Succeeded);
        page.Poll();
        Assert.Same(editor, page.Editor);                          // trạng thái sống / danh mục đổi không đè bản đang sửa
        Assert.True(editor.IsDirty);

        _answer = false;                                            // ở lại
        Wait(page.SaveEditAsync());
        Assert.Equal(UiText.Get("Map_SaveConflict"), Assert.Single(_questions));
        Assert.Same(editor, page.Editor);
        Assert.Equal("Tầng 1 (mới)", Maps.State.Maps[row.Id].Settings.Name);

        _answer = true;                                             // tải bản mới
        Wait(page.SaveEditAsync());
        Assert.Null(page.Editor);
        Assert.Equal(row.Settings.Items, Maps.State.Maps[row.Id].Settings.Items);   // thay đổi của mình không được ghi
    });

    [Fact]
    public void Changes_made_while_saving_stay_unsaved() => Sta.Run(() =>
    {
        var catalog = new MapPageTests.FakeMaps(Maps);
        using var page = new MapPage(Context(catalog), Ask) { Confirm = Answer, Notify = _notes.Add };
        page.Localize();
        page.OpenMap(Id("Tầng 1"));
        WaitImage(page);
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        var input = editor.Items.Keys.First(k => k.Kind == SceneItemKind.Input);
        editor.SelectOnly(input);
        editor.Nudge(new MapVec(0.01, 0));
        var sent = editor.Items[input].Position;

        catalog.SaveGate = new TaskCompletionSource();
        var saving = page.SaveEditAsync();
        Assert.False(page.CanSave);                                 // đang lưu: không bấm Lưu lần nữa
        editor.Nudge(new MapVec(0.01, 0));                          // sửa tiếp trong lúc đang lưu
        catalog.SaveGate.SetResult();
        Wait(saving);

        Assert.Same(editor, page.Editor);                          // còn thay đổi chưa lưu: ở lại
        Assert.True(editor.IsDirty);
        var stored = Maps.State.Maps[Id("Tầng 1")].Settings.Items.Single(i => MapSceneBuilder.ToKey(i.Object) == input).Position;
        Assert.Equal((sent.X, sent.Y), (stored.X, stored.Y));       // đã lưu đúng bản đã gửi
    });

    [Fact]
    public void Child_map_link_is_placed_on_the_parent_or_reported() => WithFloor(page =>
    {
        var parent = Id("Tổng thể");
        var child = Run(Maps.SaveAsync(null, 0, MapDraft.Create("Nhà xe", null, parent), MapImageChange.Keep, Editor, default)).Ids[0];
        page.Poll();

        Assert.True(Wait(page.PlaceLinkAsync(parent, child)));
        var link = Assert.Single(Maps.State.Maps[parent].Settings.Items, i => i.Object == MapObject.Map(child));
        Assert.True(link.Position.IsInside);
        Assert.Empty(_notes);

        // Huỷ đăng nhập: bản đồ con còn, báo rõ để đặt tay
        var second = Run(Maps.SaveAsync(null, 0, MapDraft.Create("Nhà kho phụ", null, parent), MapImageChange.Keep, Editor, default)).Ids[0];
        page.Poll();
        _actor = null;
        Assert.False(Wait(page.PlaceLinkAsync(parent, second)));
        Assert.Equal(UiText.Format("Map_LinkFailed", "Nhà kho phụ", "Tổng thể", UiText.Get("Map_LinkSignInCancelled")), Assert.Single(_notes));
        Assert.True(Maps.State.Maps.ContainsKey(second));

        // Bản đồ cha vừa bị sửa ở nơi khác (trang còn số phiên bản cũ): không ghi đè, báo
        _actor = Editor;
        var row = Maps.State.Maps[parent];
        Assert.True(Run(Maps.SaveAsync(parent, row.Revision, row.Settings with { Note = "sửa ở nơi khác" }, MapImageChange.Keep, Editor, default)).Succeeded);
        Assert.False(Wait(page.PlaceLinkAsync(parent, second)));
        Assert.Contains(UiText.Get("MapIssue_ModifiedElsewhere"), _notes[^1]);
        Assert.Equal("sửa ở nơi khác", Maps.State.Maps[parent].Settings.Note);
        Assert.DoesNotContain(Maps.State.Maps[parent].Settings.Items, i => i.Object == MapObject.Map(second));
    });

    [Fact]
    public void Add_child_dialog_offers_the_link_only_for_a_new_map_with_a_parent() => Sta.Run(() =>
    {
        var parent = Maps.State.Maps[Id("Toà A")];
        using var dialog = new MapEditDialog(null, MapDraft.Create(string.Empty, parent.Settings.SiteId, parent.Id), Maps.State, _demo.Services.Devices.GetSites(),
            (draft, image) => Maps.SaveAsync(null, 0, draft, image, Editor, default), _errors, offerLink: true);
        Assert.Equal(parent.Id, (dialog.ParentBox.SelectedItem as SitePicker.Item)?.Id);
        Assert.True(dialog.LinkBox.Checked && dialog.LinkBox.Enabled);
        dialog.ParentBox.SelectedIndex = 0;                         // bỏ cha: không có gì để đặt liên kết
        Assert.False(dialog.LinkBox.Enabled);
        SitePicker.Select(dialog.ParentBox, parent.Id);
        dialog.NameBox.Text = "Tầng 3";
        Wait(dialog.SaveAsync());
        Assert.True(dialog.PlaceLink);
        Assert.Equal(parent.Id, dialog.SavedParent);
        Assert.Equal(parent.Id, Maps.State.Maps[dialog.SavedId!.Value].Settings.ParentId);

        using var orphan = new MapEditDialog(null, MapDraft.Create(string.Empty), Maps.State, _demo.Services.Devices.GetSites(),
            (draft, image) => Maps.SaveAsync(null, 0, draft, image, Editor, default), _errors, offerLink: true);
        orphan.NameBox.Text = "Bản đồ gốc mới";
        Wait(orphan.SaveAsync());
        Assert.Equal(DialogResult.OK, orphan.DialogResult);
        Assert.False(orphan.PlaceLink);                             // không có cha: không có gì để đặt liên kết, dù ô vẫn tích

        using var edit = new MapEditDialog(parent, MapDraft.Create(string.Empty), Maps.State, [], (_, _) => null, _errors, offerLink: true);
        Assert.False(edit.PlaceLink);                               // sửa bản đồ có sẵn: không có ô này
    });

    [Fact]
    public void Tree_menu_asks_to_add_a_child_of_the_clicked_map() => Sta.Run(() =>
    {
        using var tree = new MapTreePanel();
        tree.Localize();
        var view = Maps.CreateStateView();
        tree.Fill(Maps.State, view.Tree, _demo.Services.Devices.GetSites(), view.Summary);
        var asked = new List<Guid>();
        tree.AddChildRequested += (_, id) => asked.Add(id);
        Assert.Equal(UiText.Get("Map_AddChild"), tree.AddChildItem.Text);
        tree.Select(Id("Toà A"));
        tree.AddChildItem.PerformClick();
        Assert.Equal([Id("Toà A")], asked);
    });

    [Fact]
    public void Leaving_with_unsaved_changes_asks_first() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        page.CancelEdit();                                          // chưa đổi gì: thoát luôn, không hỏi
        Assert.Null(page.Editor);
        Assert.Empty(_questions);

        Assert.True(page.EnterEdit());
        page.Editor!.SelectAll();
        page.Editor.RemoveSelected();
        _answer = false;
        page.CancelEdit();
        page.OpenMap(Id("Tổng thể"));
        Assert.Equal([UiText.Get("Map_DiscardConfirm"), UiText.Get("Map_DiscardConfirm")], _questions);
        Assert.NotNull(page.Editor);
        Assert.Equal(Id("Tầng 1"), page.CurrentMap);
        Assert.Equal(Id("Tầng 1"), page.TreePanel.SelectedMap);

        _answer = true;
        page.OpenMap(Id("Tổng thể"));
        Assert.Null(page.Editor);
        Assert.Equal(Id("Tổng thể"), page.CurrentMap);
        Assert.NotEmpty(Maps.State.Maps[Id("Tầng 1")].Settings.Items);   // không lưu gì
    });

    [Fact]
    public void Review_lists_deleted_objects_and_selects_them() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        var line = page.EditPanel.ReviewList.Items.OfType<MapReviewLine>().FirstOrDefault(l => l.Item is not null);
        Assert.NotNull(line);
        page.EditPanel.ReviewList.SelectedItem = line;
        Assert.Equal([line.Item!.Value], page.Editor!.Selection);
        Assert.Contains(page.Canvas.Scene.Items, i => i.State == SceneState.Deleted);   // khi sửa mục đã xoá hiện ra
    });

    [Fact]
    public void Camera_view_boxes_apply_to_selected_cameras_only() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        var panel = page.EditPanel;
        var camera = editor.Items.Keys.First(k => k.Kind == SceneItemKind.Camera);
        var input = editor.Items.Keys.First(k => k.Kind == SceneItemKind.Input);

        editor.SelectOnly(input);
        Assert.False(panel.ConeBox.Enabled);
        Assert.False(panel.DirectionBox.Enabled);

        editor.SelectOnly(camera);
        Assert.True(panel.ConeBox.Enabled);
        panel.ConeBox.Checked = false;
        Assert.Null(editor.Items[camera].Cone);
        Assert.False(panel.DirectionBox.Enabled);
        panel.ConeBox.Checked = true;
        Assert.Equal(new SceneCone(0, MapLimits.DefaultViewAngle), editor.Items[camera].Cone);
        Assert.True(panel.DirectionBox.Enabled && panel.ViewAngleBox.Enabled);
        panel.DirectionBox.Value = 135;
        panel.ViewAngleBox.Value = 90;
        Assert.Equal(new SceneCone(135, 90), editor.Items[camera].Cone);
        Assert.Contains(page.Canvas.Scene.Items, i => i.Key == camera && i.Cone == new SceneCone(135, 90));   // cảnh vẽ theo bản đang sửa

        // Chọn cả đầu vào: ô hướng áp cho camera, đầu vào không có nón
        editor.SelectMany([camera, input], add: false);
        panel.DirectionBox.Value = 10;
        Assert.Equal(10, editor.Items[camera].Cone!.Value.Direction);
        Assert.Null(editor.Items[input].Cone);
        Assert.True(page.CanSave);
    });

    [Fact]
    public void Fence_can_be_started_only_for_one_input() => WithFloor(page =>
    {
        Assert.True(page.EnterEdit());
        var editor = page.Editor!;
        editor.SelectAll();
        Assert.False(page.BeginFence());
        editor.SelectOnly(editor.Items.Keys.First(k => k.Kind == SceneItemKind.Camera));
        Assert.False(page.BeginFence());
        Assert.False(page.EditPanel.DrawFenceButton.Enabled);
        editor.SelectOnly(editor.Items.Keys.First(k => k.Kind == SceneItemKind.Input));
        Assert.True(page.EditPanel.DrawFenceButton.Enabled);
        editor.Nudge(new MapVec(0.01, 0));
        Assert.True(page.CanSave);
        Assert.True(page.BeginFence());
        Assert.True(editor.IsDrawingFence);
        Assert.False(page.CanSave);                                 // đang vẽ: chưa lưu được
        Assert.Equal(UiText.Get("Map_DrawingFence"), page.EditPanel.SelectionText);
    });

    [Fact]
    public void Unplaced_says_when_devices_are_not_read_yet() => Sta.Run(() =>
    {
        using var page = new MapPage(Context(new MapPageTests.FakeMaps(Maps) { DevicesLoaded = false }), Ask) { Confirm = Answer, Notify = _notes.Add };
        page.Localize();
        page.OpenMap(Id("Kho (chưa có ảnh)"));
        Assert.True(page.EnterEdit());
        Assert.Empty(page.EditPanel.Candidates);
        Assert.Equal(UiText.Get("Map_UnplacedNotLoaded"), page.EditPanel.UnplacedNote);
    });

    [Fact]
    public void Icon_library_adds_checked_pngs_and_deleting_resets_items_to_default() => Sta.Run(() =>
    {
        using var dialog = new MapIconLibraryDialog(
            () => Maps.State,
            (name, png) => Maps.AddIconAsync(name, png, Editor, default),
            id => Maps.DeleteIconAsync(id, Editor, default),
            _errors);
        Assert.False(Wait(dialog.AddAsync("hỏng", [1, 2, 3])));
        Assert.Contains(UiText.Get("MapIssue_IconImageInvalid"), dialog.ProblemText);
        Assert.False(Wait(dialog.AddAsync("to", Png(300, 300))));
        Assert.True(Wait(dialog.AddAsync("Cửa cuốn", Png(32, 32))));
        Assert.Equal(1, dialog.IconCount);
        var id = Assert.Single(Maps.State.Icons.Keys);

        // Dùng icon rồi xoá: mục về icon mặc định
        var row = Maps.State.Maps[Id("Tầng 1")];
        var items = row.Settings.Items.Select((i, n) => n == 0 ? i with { IconKey = MapIconKeys.CustomKey(id) } : i).ToList();
        Assert.True(Run(Maps.SaveAsync(row.Id, row.Revision, row.Settings with { Items = [.. items] }, MapImageChange.Keep, Editor, default)).Succeeded);
        dialog.Select(id);
        Assert.True(Wait(dialog.DeleteSelectedAsync(confirm: false)));
        Assert.Empty(Maps.State.Icons);
        Assert.DoesNotContain(Maps.State.Maps[row.Id].Settings.Items, i => i.IconKey == MapIconKeys.CustomKey(id));
    });

    // ───────────── Hỗ trợ

    private static AdminUser User(params string[] permissions) => new("kt", "Kỹ thuật")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, permissions)]),
    };

    private Guid Id(string name) => Maps.State.Maps.Values.Single(m => m.Settings.Name == name).Id;

    private AdminUser? Ask(UiOperation operation)
    {
        _asked.Add(operation);
        return _actor;
    }

    private bool Answer(string question)
    {
        _questions.Add(question);
        return _answer;
    }

    private PageContext Context(IMapCatalog? catalog = null)
    {
        var session = new AdminSession(new FakeAuthService(), _errors);
        return new PageContext(_demo.Services with { Errors = _errors, Maps = catalog ?? Maps }, session, new AdminGate(session), _ => { });
    }

    /// <summary>Trang mở sẵn "Tầng 1" đã giải mã ảnh nền.</summary>
    private void WithFloor(Action<MapPage> action) => Sta.Run(() =>
    {
        using var page = new MapPage(Context(), Ask) { Confirm = Answer, Notify = _notes.Add };
        page.Localize();
        page.OpenMap(Id("Tầng 1"));
        WaitImage(page);
        action(page);
    });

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
}
