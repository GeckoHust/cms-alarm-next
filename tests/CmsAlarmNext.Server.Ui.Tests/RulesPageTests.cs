using System.Reflection;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using static CmsAlarmNext.Server.Ui.Pages.RulesPanel;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>LCB-05: trang Luật cảnh báo — danh sách, đầu vào chưa có luật, hộp luật, sao chép, sửa hàng loạt, xoá (dữ liệu mẫu, không gửi và không điều khiển gì).</summary>
public sealed class RulesPageTests : IDisposable
{
    private static readonly AdminUser Manager = User(Permissions.RulesManage);
    private static readonly AdminUser Everything = User(Permissions.RulesManage, Permissions.CamerasManage, Permissions.DevicesManage, Permissions.NotificationsManage);

    private readonly RecordingErrorReporter _errors = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;
    private readonly List<UiOperation> _asked = [];
    private readonly List<string> _questions = [];
    private AdminUser? _actor = Manager;
    private bool _answer;

    public RulesPageTests()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false, ruleStore: new MemoryRuleStore(RuleCatalogState.Empty));
    }

    public void Dispose()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo.Dispose();
        _temp.Dispose();
        Assert.Empty(_errors.Reports);
    }

    // ───────────── Chữ, quyền, dữ liệu mẫu

    [Fact]
    public void Every_rule_code_has_text()
    {
        var keys = UiText.AllKeys();
        var expected = Enum.GetNames<RuleIssue>().Select(n => "RuleIssue_" + n)
            .Concat(Enum.GetNames<RuleField>().Select(n => "RuleField_" + n))
            .Concat(Enum.GetNames<RuleWarningKind>().Select(n => "RuleWarning_" + n))
            .Concat(Enum.GetNames<ArmCondition>().Select(n => "RuleCondition_" + n));

        Assert.All(expected, k => Assert.Contains(k, keys));
    }

    [Fact]
    public void Operations_need_the_rule_permission()
    {
        foreach (var operation in new[] { UiOperation.RuleAdd, UiOperation.RuleEdit, UiOperation.RuleDelete })
        {
            Assert.Equal(Permissions.RulesManage, operation.Permission);
            Assert.Contains(operation, UiOperation.All);
            Assert.NotEqual(operation.DisplayText, UiText.AllKeys().FirstOrDefault(k => k == operation.DisplayText));
        }
    }

    [Fact]
    public void Writes_are_checked_again_in_the_core() => Sta.Run(() =>
    {
        var catalog = _demo.Services.Rules;
        var id = Add("AL", In(0, 0));
        var draft = catalog.State.Rules[id].Settings;
        var viewer = User(Permissions.NotificationsManage);
        foreach (var write in new Func<Task<CatalogWriteResult<RuleProblem>>>[]
        {
            () => catalog.SaveAsync(null, 0, draft, viewer, default), () => catalog.CreateForInputsAsync(draft, [In(0, 1)], viewer, default),
            () => catalog.CopyAsync(id, [In(0, 1)], viewer, default), () => catalog.UpdateManyAsync([id], new AlarmRulePatch(Enabled: false), viewer, default),
            () => catalog.DeleteAsync([id], viewer, default),
        })
        {
            Assert.Equal(RuleIssue.PermissionDenied, Assert.Single(Wait(write()).Problems).Problem.Issue);
        }

        Assert.Single(catalog.State.Rules);
    });

    [Fact]
    public void Versions_follow_all_four_catalogs_and_contacts_carry_no_addresses()
    {
        var catalog = _demo.Services.Rules;
        var seen = new HashSet<RuleVersions> { catalog.Versions };
        Add("AL", In(0, 0));
        Assert.True(seen.Add(catalog.Versions));
        Assert.True(Run(_demo.Services.Devices.CreateSiteAsync("Kho mới", "", Everything, default)).Succeeded);
        Assert.True(seen.Add(catalog.Versions));
        Assert.True(Run(_demo.Services.Cameras.DeleteCamerasAsync([CameraId("Bãi xe")], Everything, default)).Succeeded);
        Assert.True(seen.Add(catalog.Versions));
        Assert.True(Run(_demo.Services.Contacts.SetEnabledAsync([ContactId("Kỹ thuật")], false, Everything, default)).Succeeded);
        Assert.True(seen.Add(catalog.Versions));
        var versions = catalog.Versions;
        Assert.True(versions is { RulesLoaded: true, DevicesLoaded: true, CamerasLoaded: true, ContactsLoaded: true });

        var contacts = catalog.GetContacts();
        Assert.Equal(["Kỹ thuật", "Nhân viên nghỉ phép", "Trực ban ca đêm", "Trực ban ca ngày", "Trưởng kho"], contacts.Select(c => c.Info.Name));   // không có người đã xoá
        Assert.Equal(new ContactInfo("Trưởng kho", true, false, HasPhone: true, HasEmail: false, HasZalo: true), contacts[^1].Info);
    }

    [Fact]
    public void Sample_rules_exist_only_with_sample_devices()
    {
        using var sample = DemoEnvironment.Create(preferencesPath: _temp.File("sample.json"), startBackgroundLog: false);
        using var legacy = DemoEnvironment.Create(preferencesPath: _temp.File("legacy.json"), startBackgroundLog: false,
            legacyDevices: new Legacy.LegacyDeviceCatalog("cmsalarm_next", [], [], []));
        var rules = sample.Services.Rules;
        var warnings = rules.State.Rules.Values.SelectMany(r => rules.Review(r.Settings).Warnings).Select(w => w.Kind).ToHashSet();

        Assert.True(rules.State.Rules.Count >= 20);
        Assert.Equal(
            [RuleWarningKind.InputDeviceDisabled, RuleWarningKind.CameraDeleted, RuleWarningKind.ContactDeleted, RuleWarningKind.ContactNoPhone], warnings.Order());
        Assert.All(rules.State.Rules.Values, r => Assert.True(RuleRules.Validate(r.Settings).Count == 0, r.Settings.Name));
        Assert.Equal(rules.State.Rules.Count, rules.State.Rules.Values.Select(r => RuleRules.NameKey(r.Settings.Name)).Distinct().Count());
        Assert.Contains(rules.State.Rules.Values.GroupBy(r => r.Settings.Input), g => g.Count() == 2);
        Assert.True(legacy.Services.Rules.Versions.RulesLoaded);
        Assert.Empty(legacy.Services.Rules.State.Rules);
        Assert.Empty(_demo.Services.Rules.State.Rules);   // nơi lưu đã cho thì không trộn luật mẫu
    }

    // ───────────── Danh sách

    [Fact]
    public void Rules_are_listed_by_input_then_run_order() => WithPanel(panel =>
    {
        Add("B", In(0, 1), priority: 1);
        Add("a", In(0, 1), priority: 1);
        Add("C", In(0, 1), priority: 4);
        Add("D", In(0, 0));
        Add("E", In(1, 0), priority: 2);
        panel.Poll();

        Assert.Equal(["E", "D", "C", "a", "B"], Names(panel));   // DN… trước HN…; cùng DI: ưu tiên lớn trước, rồi tên
        Assert.Equal("DN văn phòng 01 / DI0 · Cửa chính", Cell(panel, 0, "input"));
        Assert.Equal(("1", "E", "2", "Khi ARM", "Cả ngày", "Chỉ ghi báo động"),
            (Cell(panel, 0, "index"), Cell(panel, 0, "name"), Cell(panel, 0, "priority"), Cell(panel, 0, "condition"), Cell(panel, 0, "active"), Cell(panel, 0, "actions")));
        panel.SortBy("priority", false);
        Assert.Equal(["C", "E", "a", "B", "D"], Names(panel));
        panel.SortBy("priority", true);
        Assert.Equal(["D", "a", "B", "E", "C"], Names(panel));   // cùng ưu tiên vẫn theo tên, không đảo
        panel.SortBy("name", false);
        Assert.Equal(["E", "D", "C", "B", "a"], Names(panel));
    });

    [Fact]
    public void Cells_describe_time_actions_site_and_interval() => WithPanel(panel =>
    {
        var contact = ContactId("Trưởng kho");
        Add("AL", In(0, 0), active: new ActiveTime(new TimeOnly(22, 0), new TimeOnly(6, 0, 15)), condition: ArmCondition.Always, rearm: 30, note: "ghi chú",
            actions: RuleActions.None with
            {
                FlashMap = true, PlaySound = true, Cameras = [CameraId("Cổng chính"), CameraId("Sân sau")], Preset = 3, Tour = 2,
                Outputs = [new OutputRef(Device(0), 0)], Recipients = [new RuleRecipient(contact, false, true, true)],
            });
        Add("Không site", In(28, 0));
        panel.Poll();
        panel.SortBy("name", true);

        Assert.Equal(("Luôn báo", "22:00 – 06:00:15"), (Cell(panel, 0, "condition"), Cell(panel, 0, "active")));
        Assert.Equal("Bản đồ, Âm thanh, 2 camera, Preset 3, Tour 2, 1 output, 1 người", Cell(panel, 0, "actions"));
        Assert.Equal(("Kho Hà Nội", "30 giây", "ghi chú", "Đang bật"), (Cell(panel, 0, "site"), Cell(panel, 0, "rearm"), Cell(panel, 0, "note"), Cell(panel, 0, "state")));
        Assert.Equal("Local ★", Cell(panel, 1, "site"));   // GD-05f: không gắn site = site Local
        Assert.Equal([false, false, false, true, true], new[] { "site", "rearm", "note", "input", "state" }.Select(panel.IsColumnVisible));
    });

    [Fact]
    public void Filters_and_search() => WithPanel(panel =>
    {
        var contact = ContactId("Trực ban ca ngày");
        Add("Một", In(0, 0), priority: 1, note: "cạnh kho lạnh");
        Add("Hai", In(0, 1), actions: RuleActions.None with { Cameras = [CameraId("Sân sau")] });
        Add("Ba", In(1, 2), priority: 4, actions: RuleActions.None with { Recipients = [new RuleRecipient(contact, true, true, true)] });
        Add("Bốn", In(28, 3));
        panel.Poll();
        panel.SortBy("name", true);

        Assert.Equal(["Mọi thiết bị", "DN văn phòng 01", "HN kho chính 08", "HN văn phòng 01"], panel.DeviceFilterItems);
        panel.FilterDevice("HN văn phòng 01");
        Assert.Equal(["Hai", "Một"], Names(panel));
        Assert.Contains("Đang hiện 2 / 4", panel.StatusText, StringComparison.Ordinal);
        panel.FilterDevice("Mọi thiết bị");
        panel.FilterSite("CN Đà Nẵng");
        Assert.Equal(["Ba"], Names(panel));
        panel.FilterSite("Local ★");
        Assert.Equal(["Bốn"], Names(panel));
        panel.FilterSite("Mọi site");
        panel.FilterPriority(4);
        Assert.Equal(["Ba"], Names(panel));
        panel.FilterPriority(0);
        Assert.Equal(["Bốn", "Hai"], Names(panel));
        panel.FilterPriority(null);

        foreach (var (text, name) in new[] { ("MỘT", "Một"), ("kho lạnh", "Một"), ("sân sau", "Hai"), ("ca ngày", "Ba"), ("DN văn", "Ba"), ("hồng ngoại 2", "Bốn"), ("DI3", "Bốn") })
        {
            panel.Search(text);
            Assert.Equal([name], Names(panel));
        }

        panel.Search("0900000001");   // số điện thoại của người nhận không tìm được ở đây
        Assert.Empty(panel.VisibleRules);
        panel.Search(" ");
        Assert.Equal(4, panel.VisibleRules.Count);
    });

    [Fact]
    public void Review_is_separate_from_on_and_off() => WithPanel(panel =>
    {
        Add("Tốt", In(0, 0));
        Add("Tắt", In(0, 1), enabled: false);
        Add("Hỏng", In(0, 2), actions: RuleActions.None with { Cameras = [CameraId("Bãi xe"), CameraId("Cổng chính")] });
        Add("Tắt và hỏng", In(0, 3), enabled: false, actions: RuleActions.None with { Cameras = [CameraId("Bãi xe")] });
        panel.Poll();
        Assert.Equal((4, 2, 2, 0, 0), panel.ChipCounts);

        Assert.True(Run(_demo.Services.Cameras.DeleteCamerasAsync([CameraId("Bãi xe"), CameraId("Cổng chính")], Everything, default)).Succeeded);
        panel.Poll();
        Assert.Equal((4, 2, 2, 2, 0), panel.ChipCounts);
        panel.SelectState(StateFilter.Review);
        panel.SortBy("name", true);
        Assert.Equal(["Hỏng", "Tắt và hỏng"], Names(panel));
        Assert.Equal("Đang bật  ▲ Camera đã xoá (+1)", Cell(panel, 0, "state"));
        Assert.Equal("Đã tắt  ▲ Camera đã xoá", Cell(panel, 1, "state"));
        panel.SelectState(StateFilter.Off);
        Assert.Equal(["Tắt", "Tắt và hỏng"], Names(panel));
        panel.SelectState(StateFilter.On);
        Assert.Equal(["Hỏng", "Tốt"], Names(panel));
        panel.SelectState(StateFilter.All);
        panel.SortBy("state", true);
        Assert.Equal(["Hỏng", "Tắt và hỏng"], Names(panel).Take(2).Order(StringComparer.CurrentCulture));
        Assert.Equal(["Tốt", "Tắt"], Names(panel).TakeLast(2));
    });

    [Fact]
    public void Unknown_references_are_not_warnings() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0), actions: RuleActions.None with { Cameras = [CameraId("Sân sau")], Recipients = [new RuleRecipient(ContactId("Trưởng kho"), false, true, false)] });
        var fake = new FakeRules(_demo.Services.Rules) { References = Unknown };
        fake.Versions = fake.Versions with { DevicesLoaded = false };
        using var panel = NewPanel(fake);

        Assert.Equal((1, 1, 0, 0, 1), panel.ChipCounts);
        Assert.Equal(("DI0 (chưa đọc được thiết bị)", "Đang bật  ? Chưa kiểm hết"), (Cell(panel, 0, "input"), Cell(panel, 0, "state")));
        Assert.Equal("chưa đọc được", Cell(panel, 0, "site"));
        Assert.Contains("Chưa đọc được danh mục thiết bị", panel.StatusText, StringComparison.Ordinal);
        panel.FilterSite("CN Đà Nẵng");   // chưa biết site thì không loại luật
        Assert.Single(panel.VisibleRules);
        panel.SelectRules([id]);
        panel.ShowDetails(true);
        Assert.Contains("chưa đọc được", panel.DetailsText, StringComparison.Ordinal);
        Assert.DoesNotContain("không còn", panel.DetailsText, StringComparison.Ordinal);

        // Nạp xong: bộ lọc "chưa kiểm hết" tự bỏ, không kẹt ở danh sách trống
        panel.FilterSite("Mọi site");
        panel.SelectState(StateFilter.NotFullyChecked);
        Assert.Single(panel.VisibleRules);
        fake.References = _demo.Services.Rules.References;
        fake.Versions = _demo.Services.Rules.Versions;
        panel.Poll();
        Assert.Equal((1, 1, 0, 0, 0), panel.ChipCounts);
        Assert.Single(panel.VisibleRules);
    });

    [Fact]
    public void Missing_input_is_said_to_be_gone() => Sta.Run(() =>
    {
        Add("AL", In(0, 0));
        var fake = new FakeRules(_demo.Services.Rules);
        fake.References = fake.References with { Input = _ => Lookup<PointInfo>.Missing };
        using var panel = NewPanel(fake);

        Assert.Equal(("DI0 (không còn)", "Đang bật  ▲ Không còn đầu vào"), (Cell(panel, 0, "input"), Cell(panel, 0, "state")));
        Assert.Equal((1, 1, 0, 1, 0), panel.ChipCounts);
        Assert.Equal(string.Empty, Cell(panel, 0, "site"));
        Assert.Equal(["Mọi thiết bị"], panel.DeviceFilterItems);
    });

    [Fact]
    public void Panel_rebuilds_only_when_a_catalog_changes_and_keeps_the_selection() => WithPanel(panel =>
    {
        var a = Add("A", In(0, 0));
        var b = Add("B", In(0, 1));
        panel.Poll();
        panel.SelectRules([b]);
        var count = panel.RebuildCount;
        panel.Poll();
        Assert.Equal(count, panel.RebuildCount);

        Add("0", In(0, 0), priority: 4);
        panel.Poll();
        Assert.True(panel.RebuildCount > count);
        Assert.Equal([b], panel.SelectedRules().Select(r => r.Id));
        Assert.True(Run(_demo.Services.Rules.DeleteAsync([b], Manager, default)).Succeeded);
        panel.Poll();
        Assert.DoesNotContain(b, panel.SelectedRules().Select(r => r.Id));
        Assert.Equal(["0", "A"], Names(panel));
        Assert.Contains(a, panel.VisibleRules.Select(r => r.Id));
    });

    [Fact]
    public void Columns_and_sorting_are_remembered_without_touching_other_pages() => Sta.Run(() =>
    {
        var store = _demo.Services.Preferences;
        store.Save(new UiPreferences("vi", Devices: new DevicesPagePreferences(SortColumn: "name")));
        using (var panel = NewPanel())
        {
            panel.SortBy("priority", false);
            panel.SetColumnVisible("site", true);
            panel.SetColumnVisible("actions", false);
        }

        using var again = NewPanel();
        Assert.Equal((true, false, true), (again.IsColumnVisible("site"), again.IsColumnVisible("actions"), again.IsColumnVisible("input")));
        Assert.Equal(("priority", false), again.Sort);
        Assert.Equal("name", store.Load().Devices!.SortColumn);
        store.Save(new UiPreferences("en"));   // trang khác ghi không kèm phần của trang Luật
        Assert.Equal("priority", store.Load().Rules!.SortColumn);
        store.Save(new UiPreferences("vi", new DevicesPagePreferences(), new CamerasPagePreferences()));   // trang khác ghi đủ phần của nó
        Assert.Equal("priority", store.Load().Rules!.SortColumn);

        // Tệp làm ẩn hết cột / cột không có: bỏ qua, không để lưới trống
        store.Save(store.Load() with { Rules = new RulesPagePreferences(again.Grid.Columns.Cast<DataGridViewColumn>().ToDictionary(c => c.Name, _ => false), "không có") });
        using var safe = NewPanel();
        Assert.True(safe.IsColumnVisible("input"));
        Assert.Equal(("input", true), safe.Sort);
    });

    [Fact]
    public void Details_are_closed_first_and_show_run_order_and_channels_without_addresses() => WithPanel(panel =>
    {
        var id = Add("Sau", In(0, 0), priority: 1, note: "ghi chú",
            actions: RuleActions.None with { Outputs = [new OutputRef(Device(1), 2)], Recipients = [new RuleRecipient(ContactId("Trực ban ca ngày"), true, false, true)] });
        Add("Trước", In(0, 0), priority: 4);
        panel.Poll();
        Assert.False(panel.DetailsShown);
        panel.ShowDetails(true);
        Assert.Contains("Chọn đúng một luật", panel.DetailsText, StringComparison.Ordinal);

        panel.SelectRules([id]);
        Assert.Contains("Trước → Sau", panel.DetailsText, StringComparison.Ordinal);
        Assert.Contains("DN văn phòng 01 / DO2 · Khoá cửa", panel.DetailsText, StringComparison.Ordinal);
        Assert.Contains("Trực ban ca ngày (Email, Zalo)", panel.DetailsText, StringComparison.Ordinal);
        Assert.Contains("ghi chú", panel.DetailsText, StringComparison.Ordinal);
        Assert.DoesNotContain("0900000001", panel.DetailsText, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", panel.DetailsText, StringComparison.Ordinal);
    });

    // ───────────── Thao tác trên danh sách

    [Fact]
    public void Enabling_disabling_and_deleting_many_rules() => WithPanel(panel =>
    {
        var ids = new[] { Add("A", In(0, 0)), Add("B", In(0, 1)), Add("C", In(0, 2)) };
        panel.Poll();
        panel.SelectRules(ids[..2]);
        Wait(panel.SetEnabledAsync(false));
        Assert.Equal((3, 1, 2, 0, 0), panel.ChipCounts);
        Assert.Equal(2, panel.SelectedRules().Count);
        Wait(panel.SetEnabledAsync(true));
        Assert.Equal((3, 3, 0, 0, 0), panel.ChipCounts);
        Assert.Equal([UiOperation.RuleEdit, UiOperation.RuleEdit], _asked);

        var chosen = panel.VisibleRules.Where(r => ids[..2].Contains(r.Id)).ToList();
        Wait(panel.DeleteAsync(chosen, disableInstead: true, Manager));
        Assert.Equal((3, 1, 2, 0, 0), panel.ChipCounts);
        Wait(panel.DeleteAsync(chosen, disableInstead: false, Manager));
        Assert.Equal(["C"], Names(panel));
        Assert.Equal(ids[2], Assert.Single(_demo.Services.Rules.State.Rules).Key);
    });

    [Fact]
    public void Deleting_says_how_many_inputs_are_left_without_rules() => WithPanel(panel =>
    {
        Add("A1", In(0, 0));
        Add("A2", In(0, 0));
        Add("B", In(0, 1));
        panel.Poll();
        int Left(params string[] names) => panel.InputsLeftWithoutRules([.. panel.VisibleRules.Where(r => names.Contains(r.Settings.Name))]);

        Assert.Equal([0, 1, 1, 2], new[] { Left("A1"), Left("A1", "A2"), Left("A1", "B"), Left("A1", "A2", "B") });
        using var dialog = new DeleteRulesDialog(["A", "B", "C", "D", "E", "F"], 2, _errors);
        Assert.Contains("2 đầu vào sẽ không còn luật nào", dialog.ImpactText, StringComparison.Ordinal);
        Assert.Contains("và 1 luật khác", Texts(dialog), StringComparison.Ordinal);
        Assert.Null(dialog.AcceptButton);   // Enter không được xoá
        using var none = new DeleteRulesDialog(["A"], 0, _errors);
        Assert.DoesNotContain("đầu vào", none.ImpactText, StringComparison.Ordinal);
    });

    [Fact]
    public void Nothing_selected_is_explained_and_nobody_is_asked_to_sign_in() => WithPanel(panel =>
    {
        Add("A", In(0, 0));
        Add("B", In(0, 1));
        panel.Poll();
        panel.Grid.ClearSelection();
        Wait(panel.SetEnabledAsync(false));
        Assert.Contains("Chọn ít nhất một luật", panel.StatusText, StringComparison.Ordinal);
        Assert.True(panel.HandleKey(Keys.F2));
        Assert.Contains("Chọn đúng một luật", panel.StatusText, StringComparison.Ordinal);
        Assert.True(panel.HandleKey(Keys.Control | Keys.Shift | Keys.C));
        Assert.True(panel.HandleKey(Keys.Control | Keys.F));
        Assert.False(panel.HandleKey(Keys.F5));
        Assert.False(panel.HandleKey(Keys.Delete));   // không ở lưới: Delete là của ô đang nhập
        Assert.False(panel.HandleKey(Keys.Enter));
        Assert.Empty(_asked);
    });

    [Fact]
    public void Every_write_asks_for_its_own_operation_first() => WithPanel(panel =>
    {
        var id = Add("A", In(0, 0));
        panel.Poll();
        panel.SelectRules([id]);
        _actor = null;   // huỷ đăng nhập: không mở hộp nào, không ghi gì

        Assert.True(panel.HandleKey(Keys.Control | Keys.N));
        Assert.True(panel.HandleKey(Keys.F2));
        Assert.True(panel.HandleKey(Keys.Control | Keys.Shift | Keys.C));
        Wait(panel.SetEnabledAsync(false));

        Assert.Equal([UiOperation.RuleAdd, UiOperation.RuleEdit, UiOperation.RuleAdd, UiOperation.RuleEdit], _asked);
        Assert.Equal(1L, _demo.Services.Rules.State.Rules[id].Revision);
    });

    [Fact]
    public void Failed_write_is_unknown_not_failed() => Sta.Run(() =>
    {
        var id = Add("A", In(0, 0));
        var errors = new RecordingErrorReporter();
        using var panel = NewPanel(new FakeRules(_demo.Services.Rules) { Failure = new TimeoutException("CSDL không trả lời") }, errors);
        panel.SelectRules([id]);

        Wait(panel.SetEnabledAsync(false));

        Assert.Contains("chưa xác định đã lưu hay chưa", panel.StatusText, StringComparison.Ordinal);
        Assert.Contains("CSDL không trả lời", panel.StatusText, StringComparison.Ordinal);
        Assert.Equal("Ghi danh mục luật cảnh báo", Assert.Single(errors.Reports).Context);
        Assert.All(Descendants(panel).OfType<Button>(), b => Assert.True(b.Enabled));
    });

    [Fact]
    public void Rejected_write_names_the_rule() => Sta.Run(() =>
    {
        var ids = new[] { Add("A", In(0, 0)), Add("B", In(0, 1)) };
        var fake = new FakeRules(_demo.Services.Rules) { Result = new(false, [], [(1, new RuleProblem(RuleIssue.NotFound))]) };
        using var panel = NewPanel(fake);
        panel.SelectRules(ids);

        Wait(panel.SetEnabledAsync(false));

        Assert.Contains("B: luật không còn", panel.StatusText, StringComparison.Ordinal);
    });

    [Fact]
    public void Nothing_is_written_until_the_rules_are_loaded() => Sta.Run(() =>
    {
        var fake = new FakeRules(_demo.Services.Rules);
        fake.Versions = fake.Versions with { RulesLoaded = false };
        using var panel = NewPanel(fake);

        Assert.Contains("Chưa đọc được danh mục luật", panel.StatusText, StringComparison.Ordinal);
        panel.HandleKey(Keys.Control | Keys.N);
        Wait(panel.SetEnabledAsync(false));
        Assert.Empty(_asked);
        Assert.Equal(0, fake.Writes);

        fake.Versions = _demo.Services.Rules.Versions;
        panel.Poll();
        Assert.Contains("Đang hiện 0 / 0", panel.StatusText, StringComparison.Ordinal);
    });

    // ───────────── Đầu vào chưa có luật

    [Fact]
    public void Inputs_without_rules_count_disabled_devices_but_not_deleted_ones() => Sta.Run(() =>
    {
        using var page = NewPage();
        var devices = _demo.Services.Devices.GetDevices();
        var all = devices.Count(d => !d.Deleted) * 6;
        Assert.Equal(all, page.Inputs.Count);
        Assert.Equal($"Đầu vào chưa có luật ({all})", page.InputsTabText);
        var off = devices.First(d => !d.Deleted && !d.Settings.Enabled);
        Assert.Equal("Đã tắt", InputCell(page, page.Inputs.VisibleInputs.ToList().FindIndex(i => i.DeviceId == off.Id), "state"));
        Assert.DoesNotContain(page.Inputs.VisibleInputs, i => i.DeviceId == devices.First(d => d.Deleted).Id);

        Add("Luật tắt cũng là có luật", In(0, 0), enabled: false);
        page.Poll();
        Assert.Equal(all - 1, page.Inputs.Count);
        Assert.DoesNotContain(page.Inputs.VisibleInputs, i => i.Input == In(0, 0));
        Assert.Contains($"({all - 1})", page.InputsTabText, StringComparison.Ordinal);

        page.Inputs.Search("HN văn phòng 01");
        Assert.Equal(["DI1", "DI2", "DI3", "DI4", "DI5"], page.Inputs.VisibleInputs.Select(i => i.Channel));
        Assert.Equal(("HN văn phòng 01", "Cửa phụ", "Kho Hà Nội", "NC", "Đang bật"),
            (InputCell(page, 0, "device"), InputCell(page, 0, "name"), InputCell(page, 0, "site"), InputCell(page, 0, "contact"), InputCell(page, 0, "state")));
        page.Inputs.Search("nút khẩn");
        Assert.All(page.Inputs.VisibleInputs, i => Assert.Equal(4, i.Index));
        Assert.Equal(all - 1, page.Inputs.Count);   // số trên tab không theo bộ lọc

        Assert.True(Run(_demo.Services.Devices.DeleteAsync([Device(0)], Everything, default)).Succeeded);
        page.Poll();
        Assert.Equal(all - 6, page.Inputs.Count);
    });

    [Fact]
    public void Inputs_without_rules_are_unknown_until_both_catalogs_are_loaded() => Sta.Run(() =>
    {
        var loaded = _demo.Services.Rules.Versions;
        foreach (var (versions, text) in new[]
        {
            (loaded with { DevicesLoaded = false }, "Chưa đọc được danh mục thiết bị"), (loaded with { RulesLoaded = false }, "Chưa đọc được danh mục luật"),
        })
        {
            var fake = new FakeRules(_demo.Services.Rules) { Versions = versions };
            using var page = NewPage(fake);
            Assert.Null(page.Inputs.Count);
            Assert.Equal("Đầu vào chưa có luật (?)", page.InputsTabText);
            Assert.Contains(text, page.Inputs.StatusText, StringComparison.Ordinal);
            Assert.Empty(page.Inputs.VisibleInputs);

            fake.Versions = loaded;
            page.Poll();
            Assert.DoesNotContain("?", page.InputsTabText, StringComparison.Ordinal);
            Assert.NotEmpty(page.Inputs.VisibleInputs);
        }
    });

    [Fact]
    public void Creating_needs_a_selection_and_then_permission() => Sta.Run(() =>
    {
        using var page = NewPage();
        page.ShowInputs(true);
        page.Inputs.Grid.ClearSelection();
        Assert.True(page.Inputs.HandleKey(Keys.Control | Keys.N));
        Assert.Contains("Chọn ít nhất một đầu vào", page.Inputs.StatusText, StringComparison.Ordinal);
        Assert.True(page.Inputs.HandleKey(Keys.Control | Keys.F));
        Assert.False(page.Inputs.HandleKey(Keys.Delete));

        var commands = new RuleCommands(Context(), Ask);
        _actor = null;
        Assert.Empty(commands.OpenCreateForInputs(null, [In(0, 0)]));
        Assert.Empty(commands.OpenCreateForInputs(null, []));
        Assert.Null(commands.OpenEditor(null, null));
        Assert.Equal([UiOperation.RuleAdd, UiOperation.RuleAdd], _asked);
    });

    [Fact]
    public void Page_shows_one_tab_at_a_time_and_says_rules_are_not_live() => Sta.Run(() =>
    {
        using var page = NewPage();
        Assert.Contains("chỉ lưu cấu hình", page.NoticeText, StringComparison.Ordinal);
        page.ShowInputs(true);
        Assert.Equal("Đầu vào chưa có luật", Assert.Single(Descendants(page).OfType<TabHeader>(), t => t.Selected).Text.Split(" (")[0]);
        page.ShowInputs(false);
        Assert.Equal("Luật", Assert.Single(Descendants(page).OfType<TabHeader>(), t => t.Selected).Text);
        UiText.SetCulture(UiText.English);
        Assert.Contains("only stores rules", page.NoticeText, StringComparison.Ordinal);
        Assert.StartsWith("Inputs without rules (", page.InputsTabText, StringComparison.Ordinal);
    });

    // ───────────── Hộp luật: mặc định, đầu vào

    [Fact]
    public void New_rule_has_the_old_defaults_and_no_action_ticked() => Sta.Run(() =>
    {
        using var dialog = Editor();

        Assert.Equal(
            new AlarmRuleDraft(string.Empty, default, 0, true, ArmCondition.WhenArmed, 5, ActiveTime.AllDay, RuleActions.None, string.Empty), dialog.Read());
        Assert.Equal((false, false, 60, false), (RuleActions.None.FlashMap, RuleActions.None.PlaySound, RuleActions.None.OutputMinSeconds, RuleActions.None.KeepOutputUntilNormal));
        Assert.False(dialog.IsDirty);
        Assert.Equal(["Chung", "Hành động (0)", "Người nhận (0)"], dialog.TabTexts);
        Assert.Equal(0, dialog.SelectedTab);
        Assert.Contains("Chọn thiết bị", dialog.InputHint, StringComparison.Ordinal);
    });

    [Fact]
    public void Input_is_chosen_in_two_steps_and_names_the_rule() => Sta.Run(() =>
    {
        using var dialog = Editor();
        dialog.Picker.SelectDevice(Device(0));
        Assert.Null(dialog.Picker.Selected);   // không tự chọn kênh đầu
        Assert.Equal(["DI0 · Cửa chính (NC)", "DI1 · Cửa phụ (NC)", "DI2 · Hồng ngoại 1 (NO)"], dialog.Picker.ChannelBox.Items.Cast<object>().Take(3).Select(i => i.ToString()));
        Assert.Equal(6, dialog.Picker.ChannelBox.Items.Count);   // chỉ DI của thiết bị này

        dialog.Picker.ChannelBox.SelectedIndex = 0;
        Assert.Equal((In(0, 0), "AL_Cửa chính"), (dialog.Picker.Selected!.Value, dialog.NameBox.Text));
        Assert.Equal("ARM theo Site “Kho Hà Nội”", dialog.InputHint);
        dialog.Picker.ChannelBox.SelectedIndex = 1;
        Assert.Equal("AL_Cửa phụ", dialog.NameBox.Text);   // tên tự đặt thì đổi theo
        dialog.NameBox.Text = "Tên của tôi";
        dialog.Picker.Select(In(1, 2));
        Assert.Equal((In(1, 2), "Tên của tôi"), (dialog.Picker.Selected!.Value, dialog.NameBox.Text));
        dialog.Picker.SelectDevice(Device(28));
        Assert.Null(dialog.Picker.Selected);   // đổi thiết bị thì bỏ kênh cũ
        dialog.Picker.ChannelBox.SelectedIndex = 0;
        Assert.Equal("ARM theo site Local", dialog.InputHint);
        Assert.DoesNotContain(dialog.Picker.DeviceBox.Items.Cast<object>(), i => i.ToString()!.Contains(_demo.Services.Devices.GetDevices().First(d => d.Deleted).Settings.Name, StringComparison.Ordinal));
    });

    [Fact]
    public void Input_hint_warns_about_other_rules_and_disabled_devices() => Sta.Run(() =>
    {
        var id = Add("AL_Ban ngày", In(0, 0));
        Add("AL_Ban đêm", In(0, 0));
        using (var dialog = Editor())
        {
            dialog.Picker.Select(In(0, 0));
            Assert.Contains("2 luật khác: AL_Ban đêm, AL_Ban ngày", dialog.InputHint, StringComparison.Ordinal);
            Assert.Equal("AL_Cửa chính", dialog.NameBox.Text);
        }

        using (var dialog = Editor(_demo.Services.Rules.State.Rules[id]))
        {
            Assert.Contains("1 luật khác: AL_Ban đêm", dialog.InputHint, StringComparison.Ordinal);   // không tính chính nó
            dialog.Picker.Select(new InputRef(_demo.Services.Devices.GetDevices().First(d => !d.Deleted && !d.Settings.Enabled).Id, 0));
            Assert.Contains("▲ Thiết bị đầu vào đã tắt", dialog.InputHint, StringComparison.Ordinal);
            Assert.Equal("AL_Ban ngày", dialog.NameBox.Text);   // đang sửa thì không tự đổi tên
        }
    });

    [Fact]
    public void Duplicate_device_names_are_told_apart_by_address() => Sta.Run(() =>
    {
        var name = _demo.Services.Devices.GetDevices()[0].Settings.Name;
        Assert.True(Run(_demo.Services.Devices.SaveAsync(null, 0, _demo.Services.Devices.GetDevices()[0].Settings with { Host = "10.77.0.1" }, Everything, default)).Succeeded);
        using var dialog = Editor();

        var items = dialog.Picker.DeviceBox.Items.Cast<object>().Select(i => i.ToString()!).ToList();
        Assert.Equal(2, items.Count(i => i.StartsWith(name + " — ", StringComparison.Ordinal)));
        Assert.Contains(items, i => i.Contains("10.77.0.1", StringComparison.Ordinal));
        Assert.Contains("DN văn phòng 01", items);
    });

    [Fact]
    public void Deleted_device_or_missing_channel_stays_selected() => Sta.Run(() =>
    {
        var deleted = Add("Thiết bị đã xoá", In(0, 0));
        Assert.True(Run(_demo.Services.Devices.DeleteAsync([Device(0)], Everything, default)).Succeeded);
        using (var dialog = Editor(_demo.Services.Rules.State.Rules[deleted]))
        {
            Assert.Equal(In(0, 0), dialog.Picker.Selected);
            Assert.Equal("HN văn phòng 01 (đã xoá)", dialog.Picker.DeviceBox.SelectedItem!.ToString());
            Assert.Contains("▲ Thiết bị đầu vào đã xoá", dialog.InputHint, StringComparison.Ordinal);
            Assert.False(dialog.IsDirty);
            Wait(dialog.SaveAsync());   // tham chiếu cũ giữ được
            Assert.Equal([deleted], dialog.SavedIds);
        }

        var row = new AlarmRuleRow(Guid.NewGuid(), 1, _demo.Services.Rules.State.Rules[deleted].Settings with { Input = new InputRef(Device(1), 77) });
        using (var dialog = Editor(row))
        {
            Assert.Equal(new InputRef(Device(1), 77), dialog.Picker.Selected);
            Assert.Equal("DI77 (không còn)", dialog.Picker.ChannelBox.SelectedItem!.ToString());
            Assert.Contains("▲ Không còn đầu vào", dialog.InputHint, StringComparison.Ordinal);
        }
    });

    [Fact]
    public void Unread_devices_keep_the_input_and_block_new_rules() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 3));
        var fake = new FakeRules(_demo.Services.Rules) { References = Unknown };
        fake.Versions = fake.Versions with { DevicesLoaded = false };
        using (var dialog = Editor(_demo.Services.Rules.State.Rules[id], catalog: fake))
        {
            Assert.Equal(In(0, 3), dialog.Picker.Selected);
            Assert.False(dialog.Picker.DeviceBox.Enabled || dialog.Picker.ChannelBox.Enabled);
            Assert.Contains("Chưa rõ Site", dialog.InputHint, StringComparison.Ordinal);
            Assert.DoesNotContain("site Local", dialog.InputHint, StringComparison.Ordinal);
            Assert.Equal(_demo.Services.Rules.State.Rules[id].Settings, dialog.Read());
        }

        using (var dialog = Editor(catalog: fake))
        {
            Assert.Null(dialog.Picker.Selected);
            Assert.Contains("Chưa đọc được danh mục thiết bị", dialog.InputHint, StringComparison.Ordinal);
        }
    });

    // ───────────── Hộp luật: giờ, số, hành động, người nhận

    [Fact]
    public void Saved_rule_is_read_back_unchanged() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0), priority: 4, enabled: false, condition: ArmCondition.Always, rearm: 100, active: new ActiveTime(new TimeOnly(22, 0, 1), new TimeOnly(5, 59, 59)),
            note: "dòng 1\r\ndòng 2", actions: new RuleActions(true, true, [CameraId("Sân sau")], 20, 8, [new OutputRef(Device(1), 5)], 86_400, true,
                [new RuleRecipient(ContactId("Kỹ thuật"), true, false, true)]));
        var row = _demo.Services.Rules.State.Rules[id];
        using var dialog = Editor(row);

        Assert.Equal(row.Settings, dialog.Read());
        Assert.False(dialog.IsDirty);
        Assert.Equal(["Chung", "Hành động (6)", "Người nhận (1)"], dialog.TabTexts);
        Assert.Contains("qua nửa đêm, tới hết 05:59:59", dialog.Active.HintText, StringComparison.Ordinal);
        foreach (var culture in new[] { UiText.English, UiText.Vietnamese })   // đổi ngôn ngữ không làm mất phần đang nhập
        {
            UiText.SetCulture(culture);
            dialog.Localize();
            Assert.Equal(row.Settings, dialog.Read());
        }
    });

    [Theory]
    [InlineData("", "")]
    [InlineData("22:00", "")]
    [InlineData("22:00", "22:00:00")]
    [InlineData("25:00", "06:00")]
    [InlineData("abc", "06:00")]
    public void Bad_time_window_is_refused_and_never_becomes_all_day(string from, string to) => Sta.Run(() =>
    {
        using var dialog = Editor();
        dialog.Picker.Select(In(0, 0));
        dialog.Active.Type(from, to);

        Assert.False(dialog.Active.Value.IsAllDay);
        Assert.False(dialog.Active.Value.IsValid);
        Assert.Contains("hai giờ phải khác nhau", dialog.Active.HintText, StringComparison.Ordinal);
        Wait(dialog.SaveAsync());
        Assert.Contains("Có hiệu lực: nhập đủ Từ và Đến", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Empty(_demo.Services.Rules.State.Rules);
    });

    [Fact]
    public void Time_window_is_prefilled_once_and_kept_when_switching() => Sta.Run(() =>
    {
        using var dialog = Editor();
        dialog.Active.SelectRange();
        Assert.Equal(("22:00:00", "06:00:00"), dialog.Active.Texts);
        dialog.Active.Type("8:05", "17:30");
        Assert.Equal(new ActiveTime(new TimeOnly(8, 5), new TimeOnly(17, 30)), dialog.Active.Value);
        Assert.Equal(string.Empty, dialog.Active.HintText);
        dialog.Active.Set(ActiveTime.AllDay);
        Assert.True(dialog.Active.Value.IsAllDay);
        dialog.Active.SelectRange();
        Assert.Equal(("8:05", "17:30"), dialog.Active.Texts);
    });

    [Fact]
    public void Number_typed_outside_the_range_is_refused_not_replaced_by_the_old_value() => Sta.Run(() =>
    {
        using var dialog = Editor();
        dialog.Picker.Select(In(0, 0));
        dialog.RearmBox.Text = "500";   // Enter ngay trong ô: chưa rời ô nên chưa bị kẹp
        dialog.OutputTimeBox.Text = string.Empty;
        dialog.PresetCheck.Checked = true;
        Wait(dialog.SaveAsync());

        Assert.Contains("Nghỉ tối thiểu: phải từ 1 đến 100 giây", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Contains("Thời gian tác động output: phải từ 30 đến 86400 giây", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Contains("Camera: chọn camera để gọi preset hoặc tour", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Equal(["Chung  !", "Hành động (1)  !", "Người nhận (0)"], dialog.TabTexts);
        Assert.Empty(_demo.Services.Rules.State.Rules);

        dialog.RearmBox.Text = "007";
        dialog.OutputTimeBox.Text = "90";
        dialog.PresetCheck.Checked = false;
        Wait(dialog.SaveAsync());
        var saved = _demo.Services.Rules.State.Rules[Assert.Single(dialog.SavedIds)].Settings;
        Assert.Equal((7, 90), (saved.RearmSeconds, saved.Actions.OutputMinSeconds));
    });

    [Fact]
    public void Number_box_reports_when_it_changes_what_was_typed() => Sta.Run(() =>
    {
        using var box = UiGrid.Number(1, 100);
        var adjusted = 0;
        box.Adjusted += (_, _) => adjusted++;
        foreach (var (typed, accepted, value) in new[] { ("42", true, 42), ("500", false, 100), ("", false, 100), ("007", true, 7), ("0", false, 1) })
        {
            box.Text = typed;
            Assert.Equal(accepted, box.IsTextAccepted);
            var before = adjusted;
            typeof(Control).GetMethod("OnLeave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(box, [EventArgs.Empty]);
            Assert.Equal((accepted ? 0 : 1, value), (adjusted - before, (int)box.Value));
            Assert.True(box.IsTextAccepted);
        }
    });

    [Fact]
    public void Preset_and_tour_need_a_camera_and_say_so() => Sta.Run(() =>
    {
        using var dialog = Editor();
        Assert.DoesNotContain("chọn camera", dialog.PtzHint, StringComparison.OrdinalIgnoreCase);
        dialog.TourCheck.Checked = true;
        Assert.Contains("chọn camera", dialog.PtzHint, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Hành động (1)", dialog.TabTexts[1]);
        dialog.Cameras.Add([CameraId("Sân sau")]);
        Assert.Contains("áp cho mọi camera", dialog.PtzHint, StringComparison.Ordinal);
        Assert.Equal("Hành động (2)", dialog.TabTexts[1]);
        Assert.Equal(1, dialog.Read().Actions.Tour);
        dialog.TourCheck.Checked = false;
        Assert.Null(dialog.Read().Actions.Tour);
    });

    [Fact]
    public void Cameras_and_outputs_show_why_they_need_review_and_can_be_removed() => Sta.Run(() =>
    {
        var off = _demo.Services.Devices.GetDevices().First(d => !d.Deleted && !d.Settings.Enabled).Id;
        using var dialog = Editor();
        dialog.Cameras.Set([CameraId("Camera đã tháo"), CameraId("Đầu ghi kho — kênh 4"), CameraId("Sân sau"), Guid.NewGuid()]);
        dialog.Outputs.Set([new OutputRef(Device(0), 0), new OutputRef(off, 1), new OutputRef(Device(0), 9)]);

        Assert.Equal(["▲ Camera đã xoá", "▲ Camera đã tắt", "", "▲ Không còn camera"], Enumerable.Range(0, 4).Select(dialog.Cameras.ReviewAt));
        Assert.Equal("không còn", dialog.Cameras.NameAt(3));
        Assert.Equal(["", "▲ Thiết bị output đã tắt", "▲ Không còn output"], Enumerable.Range(0, 3).Select(dialog.Outputs.ReviewAt));
        Assert.Equal("HN văn phòng 01 / DO0 · Còi", dialog.Outputs.NameAt(0));
        dialog.Cameras.Add([CameraId("Sân sau")]);
        Assert.Equal(4, dialog.Cameras.Items.Count);   // không thêm hai lần
        dialog.Outputs.Add([new OutputRef(Device(1), 1), new OutputRef(Device(1), 1)]);
        Assert.Equal(4, dialog.Outputs.Items.Count);

        dialog.Cameras.Grid.ClearSelection();
        dialog.Cameras.RemoveSelected();
        Assert.Equal(4, dialog.Cameras.Items.Count);
        dialog.Cameras.Grid.Rows[0].Selected = true;
        dialog.Cameras.Grid.Rows[3].Selected = true;
        dialog.Cameras.RemoveSelected();
        Assert.Equal([CameraId("Đầu ghi kho — kênh 4"), CameraId("Sân sau")], dialog.Cameras.Items);
    });

    [Fact]
    public void Unread_catalogs_are_not_reported_as_missing_in_the_lists() => Sta.Run(() =>
    {
        var fake = new FakeRules(_demo.Services.Rules) { References = Unknown };
        fake.Versions = fake.Versions with { CamerasLoaded = false, ContactsLoaded = false };
        using var dialog = Editor(catalog: fake);
        dialog.Cameras.Set([Guid.NewGuid()]);
        dialog.Outputs.Set([new OutputRef(Device(0), 0)]);
        dialog.Recipients.Set([new RuleRecipient(Guid.NewGuid(), true, false, false)]);

        Assert.Equal(("chưa đọc được", "? Chưa kiểm hết"), (dialog.Cameras.NameAt(0), dialog.Cameras.ReviewAt(0)));
        Assert.Equal(("DO0 (chưa đọc được thiết bị)", "? Chưa kiểm hết"), (dialog.Outputs.NameAt(0), dialog.Outputs.ReviewAt(0)));
        var recipient = dialog.Recipients.Items[0];
        Assert.Equal(("chưa đọc được", "?", ""), (dialog.Recipients.CellText(recipient, "name"), dialog.Recipients.CellText(recipient, "sms"), dialog.Recipients.CellText(recipient, "review")));
        Assert.Contains("Chưa đọc được danh bạ", dialog.Recipients.StatusText, StringComparison.Ordinal);
        dialog.Recipients.Add([Guid.NewGuid()]);   // chưa biết có địa chỉ hay không: không tích sẵn gì
        Assert.False(dialog.Recipients.Items[1].HasChannel);
    });

    [Fact]
    public void Recipients_are_ticked_by_the_addresses_they_have_and_show_no_addresses() => Sta.Run(() =>
    {
        var (chief, technician, off) = (ContactId("Trưởng kho"), ContactId("Kỹ thuật"), ContactId("Nhân viên nghỉ phép"));
        using var dialog = Editor();
        dialog.Recipients.Add([chief, technician, off, chief]);
        Assert.Equal(
            [new RuleRecipient(chief, false, true, true), new RuleRecipient(technician, true, false, false), new RuleRecipient(off, false, true, false)], dialog.Recipients.Items);
        Assert.Equal("Người nhận (3)", dialog.TabTexts[2]);
        Assert.Equal(("Trưởng kho", "Chưa có", "Có", "Có", ""), Row(dialog, 0));
        Assert.Equal("▲ Người nhận đã tắt", Row(dialog, 2).Review);

        dialog.Recipients.Toggle(1, "sms");   // thiếu số vẫn tích được, luật sẽ "Cần xem lại"
        dialog.Recipients.Toggle(1, "zalo");
        dialog.Recipients.Toggle(0, "zalo");
        dialog.Recipients.Toggle(0, "email");
        dialog.Recipients.Toggle(0, "name");
        Assert.Equal([new RuleRecipient(chief, true, true, false), new RuleRecipient(technician, true, true, true)], dialog.Recipients.Items.Take(2));
        Assert.Equal("Chưa có", Row(dialog, 1).Sms);
        Assert.DoesNotContain("0900", string.Concat(Enumerable.Range(0, 3).Select(i => Row(dialog, i).ToString())), StringComparison.Ordinal);

        dialog.Recipients.Grid.ClearSelection();
        dialog.Recipients.RemoveSelected();
        Assert.Contains("Chọn dòng cần bỏ", dialog.Recipients.StatusText, StringComparison.Ordinal);
        dialog.Recipients.Grid.Rows[2].Selected = true;
        dialog.Recipients.RemoveSelected();
        Assert.Equal([chief, technician], dialog.Recipients.Items.Select(r => r.ContactId));

        static (string Name, string Email, string Sms, string Zalo, string Review) Row(RuleEditorDialog dialog, int row)
        {
            string Text(string column) => dialog.Recipients.CellText(dialog.Recipients.Items[row], column);
            return (Text("name"), Text("email"), Text("sms"), Text("zalo"), Text("review"));
        }
    });

    [Fact]
    public void Recipient_without_channel_is_refused_on_its_tab() => Sta.Run(() =>
    {
        using var dialog = Editor();
        dialog.Picker.Select(In(0, 0));
        dialog.Recipients.Add([ContactId("Kỹ thuật")]);
        dialog.Recipients.Toggle(0, "email");
        Wait(dialog.SaveAsync());

        Assert.Contains("Người nhận: có người chưa tích", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Equal((2, "Người nhận (1)  !", "Chung"), (dialog.SelectedTab, dialog.TabTexts[2], dialog.TabTexts[0]));   // tự sang tab có lỗi
        dialog.Recipients.Toggle(0, "email");
        Wait(dialog.SaveAsync());
        Assert.Single(dialog.SavedIds);
    });

    // ───────────── Hộp luật: lưu, xung đột, đóng

    [Fact]
    public void Saving_reports_problems_by_field_and_keeps_what_was_entered() => Sta.Run(() =>
    {
        Add("AL_Cũ", In(0, 0));
        using var dialog = Editor();
        Wait(dialog.SaveAsync());
        Assert.Contains("Tên luật: chưa nhập tên luật", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Contains("Đầu vào: chưa chọn đầu vào", dialog.ProblemText, StringComparison.Ordinal);

        dialog.Picker.Select(In(0, 1));
        dialog.NameBox.Text = "al_cũ";
        Wait(dialog.SaveAsync());
        Assert.Equal("Tên luật: đã có luật cùng tên", dialog.ProblemText);
        Assert.Equal("al_cũ", dialog.NameBox.Text);
        _actor = null;   // huỷ đăng nhập: hộp vẫn mở, không lưu
        dialog.NameBox.Text = "AL_Mới";
        Wait(dialog.SaveAsync());
        Assert.Equal((string.Empty, DialogResult.None), (dialog.ProblemText, dialog.DialogResult));
        _actor = Manager;
        Wait(dialog.SaveAsync());
        Assert.Equal("AL_Mới", _demo.Services.Rules.State.Rules[Assert.Single(dialog.SavedIds)].Settings.Name);
    });

    [Fact]
    public void Rule_changed_elsewhere_can_be_reloaded_after_a_question() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0), priority: 1);
        using var dialog = Editor(_demo.Services.Rules.State.Rules[id]);
        dialog.NameBox.Text = "Đang nhập";
        Assert.True(Run(_demo.Services.Rules.UpdateManyAsync([id], new AlarmRulePatch(Priority: 3), Manager, default)).Succeeded);
        Wait(dialog.SaveAsync());
        Assert.Contains("vừa được sửa ở nơi khác", dialog.ProblemText, StringComparison.Ordinal);
        Assert.True(dialog.ReloadOffered);
        Assert.Empty(_questions);

        dialog.Reload();   // trả lời Không: giữ phần đang nhập
        Assert.Equal(("Đang nhập", 1), (dialog.Read().Name, dialog.Read().Priority));
        _answer = true;
        dialog.Reload();
        Assert.Equal(("AL", 3), (dialog.Read().Name, dialog.Read().Priority));
        Assert.Equal((false, false, string.Empty), (dialog.ReloadOffered, dialog.IsDirty, dialog.ProblemText));
        dialog.NameBox.Text = "Sau khi tải";
        Wait(dialog.SaveAsync());
        Assert.Equal(("Sau khi tải", 3), (_demo.Services.Rules.State.Rules[id].Settings.Name, _demo.Services.Rules.State.Rules[id].Settings.Priority));
    });

    [Fact]
    public void Rule_deleted_elsewhere_can_only_be_closed() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0));
        using var dialog = Editor(_demo.Services.Rules.State.Rules[id]);
        dialog.NameBox.Text = "Đang nhập";
        Assert.True(Run(_demo.Services.Rules.DeleteAsync([id], Manager, default)).Succeeded);
        Wait(dialog.SaveAsync());

        Assert.Contains("luật không còn", dialog.ProblemText, StringComparison.Ordinal);
        Assert.False(dialog.CanSave || dialog.ReloadOffered);
        dialog.Localize();
        Assert.Contains(Descendants(dialog).OfType<Button>(), b => b.Text == "Đóng");
        Assert.True(TryClose(dialog));
        Assert.Empty(_questions);
        Wait(dialog.SaveAsync());
        Assert.Empty(_demo.Services.Rules.State.Rules);
    });

    [Fact]
    public void Closing_asks_only_when_something_changed() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0));
        using var dialog = Editor(_demo.Services.Rules.State.Rules[id]);
        Assert.True(TryClose(dialog));
        Assert.Empty(_questions);

        dialog.Recipients.Add([ContactId("Kỹ thuật")]);
        Assert.False(TryClose(dialog));   // trả lời Không: hộp vẫn mở
        _answer = true;
        Assert.True(TryClose(dialog));
        Assert.Equal(2, _questions.Count);
        Assert.Contains("Bỏ các thay đổi", _questions[0], StringComparison.Ordinal);
    });

    [Fact]
    public void Failed_save_is_unknown_and_the_dialog_cannot_close_while_saving() => Sta.Run(() =>
    {
        var errors = new RecordingErrorReporter();
        var pending = new TaskCompletionSource<CatalogWriteResult<RuleProblem>>();
        using var dialog = new RuleEditorDialog(Services(null, errors), null, [], (_, _, _) => pending.Task, _ => null) { Confirm = _ => true };
        var save = dialog.SaveAsync();
        Assert.False(dialog.CanSave);
        Assert.False(TryClose(dialog));   // đang ghi: đóng lúc này thì không biết kết quả

        pending.SetException(new TimeoutException("CSDL không trả lời"));
        Wait(save);
        Assert.Contains("chưa xác định đã lưu hay chưa", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Contains("CSDL không trả lời", dialog.ProblemText, StringComparison.Ordinal);
        Assert.True(dialog.CanSave);
        Assert.True(TryClose(dialog));
        Assert.Single(errors.Reports);
    });

    // ───────────── Tạo cho nhiều đầu vào, sao chép

    [Fact]
    public void Creating_for_many_inputs_previews_names_and_reports_by_row() => Sta.Run(() =>
    {
        InputRef[] inputs = [In(0, 0), In(1, 0), In(2, 0)];
        using var dialog = Editor(inputs: inputs);
        Assert.Equal(
            ["HN văn phòng 01 / DI0 · Cửa chính   →   AL_Cửa chính", "DN văn phòng 01 / DI0 · Cửa chính   →   AL_DN văn phòng 01_Cửa chính",
                "HCM văn phòng 01 / DI0 · Cửa chính   →   AL_HCM văn phòng 01_Cửa chính"],
            dialog.InputListText.Split(Environment.NewLine));
        Assert.False(dialog.IsDirty);

        dialog.RearmBox.Text = "500";   // lỗi của mẫu nêu một lần, không lặp theo từng đầu vào
        Wait(dialog.SaveAsync());
        Assert.Equal("Nghỉ tối thiểu: phải từ 1 đến 100 giây", dialog.ProblemText);
        dialog.RearmBox.Text = "9";
        Add("Vừa có luật", In(1, 0));
        Wait(dialog.SaveAsync());
        Assert.Equal("DN văn phòng 01 / DI0 · Cửa chính: Đầu vào: đầu vào đã có luật, hoặc được chọn hai lần", dialog.ProblemText);
        Assert.Single(_demo.Services.Rules.State.Rules);   // một dòng lỗi ⇒ không tạo gì

        Assert.True(Run(_demo.Services.Rules.DeleteAsync([.. _demo.Services.Rules.State.Rules.Keys], Manager, default)).Succeeded);
        Wait(dialog.SaveAsync());
        Assert.Equal(3, dialog.SavedIds.Count);
        Assert.All(_demo.Services.Rules.State.Rules.Values, r => Assert.Equal(9, r.Settings.RearmSeconds));
        Assert.Equal(inputs.Order(Comparer<InputRef>.Create((a, b) => a.DeviceId.CompareTo(b.DeviceId))),
            _demo.Services.Rules.State.Rules.Values.Select(r => r.Settings.Input).Order(Comparer<InputRef>.Create((a, b) => a.DeviceId.CompareTo(b.DeviceId))));
    });

    [Fact]
    public void Copying_starts_at_the_source_device_and_offers_only_free_inputs() => Sta.Run(() =>
    {
        var id = Add("AL_Gốc", In(0, 0), enabled: false, priority: 3);
        Add("AL_Khác", In(0, 1));
        using var dialog = Copy(id);
        Assert.Contains("AL_Gốc", dialog.HeaderText, StringComparison.Ordinal);
        Assert.Contains("luật mới cũng tắt", dialog.HeaderText, StringComparison.Ordinal);
        Assert.Equal([In(0, 2), In(0, 3), In(0, 4), In(0, 5)], dialog.List.VisibleRows.Select(r => r.Key));
        Assert.Equal("Sao chép", dialog.ConfirmText);

        Wait(dialog.CopyAsync());
        Assert.Contains("Tích ít nhất một dòng", dialog.List.StatusText, StringComparison.Ordinal);
        dialog.List.Toggle(0);
        dialog.List.SelectGroup(Device(1));
        dialog.List.Search("hồng ngoại 1");
        dialog.List.CheckAllVisible();
        Assert.Equal(("Sao chép 2 luật", "AL_HN văn phòng 01_Hồng ngoại 1", "AL_Hồng ngoại 1"), (dialog.ConfirmText, dialog.NameOf(In(0, 2)), dialog.NameOf(In(1, 2))));   // theo thứ tự danh sách
        Assert.Contains("Đã chọn 2 (1 ngoài bộ lọc)", dialog.List.StatusText, StringComparison.Ordinal);
        Assert.Equal("AL_Hồng ngoại 1", dialog.List.CellText(dialog.List.VisibleRows[0], 3));

        Add("Vừa có luật", In(1, 2));
        Wait(dialog.CopyAsync());
        Assert.Equal((string.Empty, "Đầu vào: đầu vào đã có luật, hoặc được chọn hai lần"), (dialog.ProblemOf(In(0, 2)), dialog.ProblemOf(In(1, 2))));
        Assert.Equal("Đầu vào: đầu vào đã có luật, hoặc được chọn hai lần", dialog.List.CellText(dialog.List.VisibleRows[0], 4));   // lỗi hiện ngay ở dòng
        Assert.Contains("Chưa tạo luật nào", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Contains("DN văn phòng 01 / DI2", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Equal(3, _demo.Services.Rules.State.Rules.Count);

        dialog.List.CheckAllVisible();   // đã tích sẵn: giữ nguyên
        dialog.List.Toggle(0);
        Assert.Equal(string.Empty, dialog.ProblemOf(In(1, 2)));
        Wait(dialog.CopyAsync());
        var copied = _demo.Services.Rules.State.Rules[Assert.Single(dialog.SavedIds)].Settings;
        Assert.Equal((In(0, 2), "AL_Hồng ngoại 1", 3, false), (copied.Input, copied.Name, copied.Priority, copied.Enabled));
    });

    [Fact]
    public void Copying_explains_empty_lists() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0));
        var fake = new FakeRules(_demo.Services.Rules);
        fake.Versions = fake.Versions with { DevicesLoaded = false };
        using var unread = Copy(id, fake);
        Assert.Contains("Chưa đọc được danh mục thiết bị", unread.List.StatusText, StringComparison.Ordinal);
        Assert.Equal(0, unread.List.VisibleCount);
        using var dialog = Copy(id);
        dialog.List.Search("không có gì như vậy");
        Assert.Contains("Không có mục nào khớp", dialog.List.StatusText, StringComparison.Ordinal);
    });

    [Fact]
    public void Check_list_refuses_more_than_the_maximum_instead_of_choosing_for_the_user() => Sta.Run(() =>
    {
        var rows = RulePicks.Cameras(_demo.Services, [CameraId("Sân sau")]);
        Assert.DoesNotContain(rows, r => r.Cells[0] is "Sân sau" or "Camera đã tháo");   // đã có trong luật / đã xoá
        Assert.Contains(rows, r => r is { Dimmed: true } && r.Cells[0] == "Đầu ghi kho — kênh 4");
        using var two = new PickDialog<Guid>("Rule_PickCameras", RulePicks.CameraColumns, rows, RulePicks.SiteGroups(_demo.Services.Devices), _errors, max: 2);
        two.List.CheckAllVisible();
        Assert.Empty(two.Selected);
        Assert.Contains("tối đa 2", two.List.StatusText, StringComparison.Ordinal);
        two.Accept();
        Assert.Contains("Tích ít nhất một dòng", two.List.StatusText, StringComparison.Ordinal);
        Assert.Equal(DialogResult.None, two.DialogResult);
        two.List.Toggle(2);
        two.List.Toggle(0);
        two.List.Toggle(1);
        Assert.Contains("tối đa 2", two.List.StatusText, StringComparison.Ordinal);
        Assert.Equal([rows[0].Key, rows[2].Key], two.Selected);   // theo thứ tự danh sách
        two.List.Toggle(0);
        Assert.Equal([rows[2].Key], two.Selected);
        two.Accept();
        Assert.Equal(DialogResult.OK, two.DialogResult);

        using var one = new PickDialog<Guid>("Rule_PickInput", RulePicks.CameraColumns, rows, null, _errors, max: 1);
        one.List.Toggle(0);
        one.List.Toggle(3);
        Assert.Equal([rows[3].Key], one.Selected);   // chọn một: mục mới thay mục cũ
        one.List.Search(rows[1].Cells[0]);
        Assert.Contains("(1 ngoài bộ lọc)", one.List.StatusText, StringComparison.Ordinal);
    });

    [Fact]
    public void Pick_rows_have_no_addresses_and_filter_by_group()
    {
        var contacts = RulePicks.Contacts(_demo.Services.Rules, [ContactId("Kỹ thuật")]);
        Assert.Equal(["Nhân viên nghỉ phép", "Trực ban ca đêm", "Trực ban ca ngày", "Trưởng kho"], contacts.Select(r => r.Cells[0]));
        Assert.Equal(["Trưởng kho", "Chưa có", "Có", "Có", "Đang bật"], contacts[^1].Cells);
        Assert.All(contacts.SelectMany(r => r.Cells), c => Assert.DoesNotContain("0900", c, StringComparison.Ordinal));

        Sta.Run(() =>
        {
            var points = PointChoice.Load(_demo.Services.Devices, ChannelKind.DigitalOutput);
            using var dialog = new PickDialog<PointChoice>("Rule_PickOutputs", RulePicks.PointColumns, RulePicks.Points(points), RulePicks.DeviceGroups(points, Device(0)), _errors);
            Assert.Equal(["DO0 · Còi", "DO1 · Đèn chớp", "DO2 · Khoá cửa", "DO3", "DO4", "DO5"], dialog.List.VisibleRows.Select(r => r.Cells[1]));
            dialog.List.SelectGroup(null);
            Assert.Equal(points.Count, dialog.List.VisibleCount);
            dialog.List.Search("192.168.10.11:");
            Assert.All(dialog.List.VisibleRows, r => Assert.Equal(Device(1), r.Key.DeviceId));
            UiText.SetCulture(UiText.English);
            dialog.List.SelectGroup(Device(1));
            dialog.Localize();
            Assert.Equal(6, dialog.List.VisibleCount);   // đổi ngôn ngữ giữ bộ lọc
        });
    }

    // ───────────── Sửa hàng loạt

    [Fact]
    public void Bulk_edit_changes_only_ticked_fields() => Sta.Run(() =>
    {
        var (chief, technician) = (ContactId("Trưởng kho"), ContactId("Kỹ thuật"));
        var ids = new[]
        {
            Add("A", In(0, 0), priority: 1, rearm: 10, actions: RuleActions.None with { Recipients = [new RuleRecipient(chief, false, true, false)] }),
            Add("B", In(0, 1), priority: 2, rearm: 20),
        };
        using (var dialog = Bulk(ids))
        {
            Assert.Equal([chief], dialog.UsedContacts);
            Wait(dialog.ApplyAsync());
            Assert.Contains("Chưa chọn trường nào", dialog.ProblemText, StringComparison.Ordinal);
            dialog.PriorityBox.SelectedIndex = 4;   // chưa tích thì không đổi
            dialog.EnabledCheck.Checked = true;
            dialog.EnabledBox.SelectedIndex = 1;
            dialog.Removed.Add([chief]);
            dialog.Added.Add([technician]);
            Assert.True(dialog.RemoveCheck.Checked && dialog.AddCheck.Checked);   // chọn người thì tự tích
            Wait(dialog.ApplyAsync());
        }

        var rules = ids.Select(i => _demo.Services.Rules.State.Rules[i].Settings).ToList();
        Assert.Equal([(1, 10, false), (2, 20, false)], rules.Select(r => (r.Priority, r.RearmSeconds, r.Enabled)));
        Assert.All(rules, r => Assert.Equal([new RuleRecipient(technician, true, false, false)], r.Actions.Recipients));
        using (var dialog = Bulk(ids))
        {
            dialog.PriorityCheck.Checked = dialog.ConditionCheck.Checked = dialog.RearmCheck.Checked = dialog.ActiveCheck.Checked = true;
            dialog.PriorityBox.SelectedIndex = 4;
            dialog.ConditionBox.SelectedIndex = 1;
            dialog.RearmBox.Text = "33";
            dialog.Active.SelectRange();
            Wait(dialog.ApplyAsync());
        }

        Assert.All(ids.Select(i => _demo.Services.Rules.State.Rules[i].Settings), r => Assert.Equal(
            (4, ArmCondition.Always, 33, new ActiveTime(new TimeOnly(22, 0), new TimeOnly(6, 0)), false), (r.Priority, r.Condition, r.RearmSeconds, r.Active, r.Enabled)));
    });

    [Fact]
    public void Bulk_edit_refuses_bad_values_and_empty_recipient_lists() => Sta.Run(() =>
    {
        var id = Add("A", In(0, 0));
        using var dialog = Bulk([id]);
        dialog.AddCheck.Checked = true;
        Wait(dialog.ApplyAsync());
        Assert.Contains("chưa chọn ai", dialog.ProblemText, StringComparison.Ordinal);
        dialog.AddCheck.Checked = false;
        dialog.RemoveCheck.Checked = true;
        Wait(dialog.ApplyAsync());
        Assert.Contains("chưa chọn ai", dialog.ProblemText, StringComparison.Ordinal);
        dialog.RemoveCheck.Checked = false;

        dialog.RearmCheck.Checked = dialog.ActiveCheck.Checked = true;
        dialog.RearmBox.Text = "500";
        dialog.Active.Type("22:00", "");
        Wait(dialog.ApplyAsync());
        Assert.Contains("A: Nghỉ tối thiểu: phải từ 1 đến 100 giây", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Contains("Có hiệu lực: nhập đủ", dialog.ProblemText, StringComparison.Ordinal);
        Assert.Equal(1L, _demo.Services.Rules.State.Rules[id].Revision);
    });

    [Fact]
    public void Deleting_cameras_counts_the_rules_using_them() => Sta.Run(() =>
    {
        Add("A", In(0, 0), actions: RuleActions.None with { Cameras = [CameraId("Sân sau"), CameraId("Bãi xe")] });
        Add("B", In(0, 1), actions: RuleActions.None with { Cameras = [CameraId("Sân sau")] });
        Add("C", In(0, 2));
        var cameras = _demo.Services.Cameras.GetCameras();
        int? Count(CamerasPage page, params string[] names) => page.CountRulesUsing([.. cameras.Where(c => names.Contains(c.Settings.Name))]);
        using (var page = new CamerasPage(Context()))
        {
            Assert.Equal([2, 1, 2, 0], new[] { Count(page, "Sân sau"), Count(page, "Bãi xe"), Count(page, "Sân sau", "Bãi xe"), Count(page, "Cổng chính") });
        }

        var fake = new FakeRules(_demo.Services.Rules);
        fake.Versions = fake.Versions with { RulesLoaded = false };
        using var unread = new CamerasPage(Context(fake));
        Assert.Null(Count(unread, "Sân sau"));   // chưa đọc được luật: chưa biết, không phải 0
    });

    [Fact]
    public void Deleting_channels_names_the_rules_that_go_with_them() => Sta.Run(() =>
    {
        Add("B", In(0, 0), actions: RuleActions.None with { Outputs = [new OutputRef(Device(0), 1)] });
        Add("a", In(0, 0));
        Add("Khác", In(0, 1), actions: RuleActions.None with { Outputs = [new OutputRef(Device(0), 0)] });
        using var page = new DevicesPage(Context());

        Assert.Equal(["a", "B"], page.RulesDeletedWith([new ChannelKey(Device(0), ChannelKind.DigitalInput, 0), new ChannelKey(Device(0), ChannelKind.DigitalOutput, 1)]));
        Assert.Empty(page.RulesDeletedWith([new ChannelKey(Device(0), ChannelKind.DigitalOutput, 0), new ChannelKey(Device(1), ChannelKind.DigitalInput, 0)]));
    });

    // ───────────── Chữ hai ngôn ngữ, icon

    [Fact]
    public void Page_and_dialogs_are_translated_and_have_icons() => Sta.Run(() =>
    {
        var id = Add("AL", In(0, 0), actions: RuleActions.None with { Cameras = [CameraId("Sân sau")] });
        UiText.ResetMissingKeys();
        foreach (var culture in new[] { UiText.English, UiText.Vietnamese })
        {
            UiText.SetCulture(culture);
            using var page = NewPage();
            using var add = Editor();
            using var edit = Editor(_demo.Services.Rules.State.Rules[id]);
            using var many = Editor(inputs: [In(0, 1), In(0, 2)]);
            using var copy = Copy(id);
            using var bulk = Bulk([id]);
            using var delete = new DeleteRulesDialog(["A", "B", "C", "D", "E", "F"], 1, _errors);
            using var pick = new PickDialog<Guid>("Rule_PickContacts", RulePicks.ContactColumns, RulePicks.Contacts(_demo.Services.Rules, []), null, _errors);
            var keys = UiText.AllKeys();
            foreach (var root in new Control[] { page, add, edit, many, copy, bulk, delete, pick })
            {
                Assert.All(Descendants(root).Prepend(root).Where(c => c.Text.Length > 0), c => Assert.DoesNotContain(c.Text, keys));
                foreach (var grid in Descendants(root).OfType<DataGridView>())
                {
                    Assert.All(grid.Columns.Cast<DataGridViewColumn>(), c => Assert.DoesNotContain(c.HeaderText, keys));
                }
            }

            foreach (var root in new Control[] { page, add, bulk, delete })
            {
                Assert.All(Descendants(root).OfType<Button>(), b => Assert.True(UiIcons.IconOf(b) is not null, b.Text));
            }
        }

        Assert.Empty(UiText.MissingKeys);
    });

    // ───────────── Trợ giúp

    private static AdminUser User(params string[] permissions) => new("kt", "Kỹ thuật")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, permissions)]),
    };

    private static RuleReferences Unknown { get; } = new(
        _ => Lookup<PointInfo>.Unknown, _ => Lookup<PointInfo>.Unknown, _ => Lookup<CameraInfo>.Unknown, _ => Lookup<ContactInfo>.Unknown);

    private static List<string> Names(RulesPanel panel) => [.. panel.VisibleRules.Select(r => r.Settings.Name)];

    private static string Cell(RulesPanel panel, int row, string column) => (string)panel.Grid.Rows[row].Cells[column].Value!;

    private static string InputCell(RulesPage page, int row, string column) => (string)page.Inputs.Grid.Rows[row].Cells[column].Value!;

    private static string Texts(Control control) => string.Join('\n', Descendants(control).Select(c => c.Text));

    private static IEnumerable<Control> Descendants(Control control) => control.Controls.Cast<Control>().SelectMany(c => Descendants(c).Prepend(c));

    private static bool TryClose(Form form)
    {
        var args = new FormClosingEventArgs(CloseReason.UserClosing, false);
        typeof(Form).GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [args]);
        return !args.Cancel;
    }

    private Guid Device(int index) => _demo.Services.Devices.GetDevices()[index].Id;

    private InputRef In(int device, int index) => new(Device(device), index);

    private Guid CameraId(string name) => _demo.Services.Cameras.GetCameras().Single(c => c.Settings.Name == name).Id;

    private Guid ContactId(string name) => _demo.Services.Contacts.GetContacts().Single(c => c.Settings.Name == name).Id;

    private Guid Add(
        string name, InputRef input, int priority = 0, bool enabled = true, ArmCondition condition = ArmCondition.WhenArmed, int rearm = 5, ActiveTime active = default,
        RuleActions? actions = null, string note = "")
    {
        var result = Run(_demo.Services.Rules.SaveAsync(
            null, 0, new AlarmRuleDraft(name, input, priority, enabled, condition, rearm, active, actions ?? RuleActions.None, note), Manager, default));
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private AdminUser? Ask(UiOperation operation)
    {
        _asked.Add(operation);
        return _actor;
    }

    private UiServices Services(IRuleCatalog? catalog = null, IUiErrorReporter? errors = null) =>
        _demo.Services with { Errors = errors ?? _errors, Rules = catalog ?? _demo.Services.Rules };

    private PageContext Context(IRuleCatalog? catalog = null, IUiErrorReporter? errors = null)
    {
        var session = new AdminSession(new FakeAuthService(), errors ?? _errors);
        return new PageContext(Services(catalog, errors), session, new AdminGate(session), _ => { });
    }

    private RulesPage NewPage(IRuleCatalog? catalog = null)
    {
        var page = new RulesPage(Context(catalog));
        page.Localize();
        return page;
    }

    private RulesPanel NewPanel(IRuleCatalog? catalog = null, IUiErrorReporter? errors = null)
    {
        var context = Context(catalog, errors);
        var panel = new RulesPanel(context, new RuleCommands(context, Ask));
        panel.Localize();
        panel.Poll();
        return panel;
    }

    private void WithPanel(Action<RulesPanel> action) => Sta.Run(() =>
    {
        using var panel = NewPanel();
        action(panel);
    });

    private RuleEditorDialog Editor(AlarmRuleRow? rule = null, IReadOnlyList<InputRef>? inputs = null, IRuleCatalog? catalog = null)
    {
        var services = Services(catalog);
        return new RuleEditorDialog(services, rule, inputs ?? [], (id, revision, draft) =>
            _actor is null ? null
            : inputs is null ? services.Rules.SaveAsync(id, revision, draft, _actor, default)
            : services.Rules.CreateForInputsAsync(draft, inputs, _actor, default), _ => null)
        {
            Confirm = question =>
            {
                _questions.Add(question);
                return _answer;
            },
        };
    }

    private CopyRuleDialog Copy(Guid id, IRuleCatalog? catalog = null)
    {
        var services = Services(catalog);
        return new CopyRuleDialog(services.Rules.State.Rules[id], services, inputs => services.Rules.CopyAsync(id, inputs, Manager, default));
    }

    private RuleBulkEditDialog Bulk(IReadOnlyList<Guid> ids) => new(
        [.. ids.Select(i => _demo.Services.Rules.State.Rules[i])], Services(), patch => _demo.Services.Rules.UpdateManyAsync(ids, patch, Manager, default));

    /// <summary>Danh mục mẫu trả ngay nên chờ thẳng được (ngoài luồng STA).</summary>
    private static T Run<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private static void Wait(Task task)
    {
        while (!task.IsCompleted)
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

    /// <summary>Bọc danh mục mẫu, thay phần cần thử: chưa nạp, tham chiếu chưa rõ, lỗi ghi.</summary>
    private sealed class FakeRules(IRuleCatalog inner) : IRuleCatalog
    {
        public RuleVersions Versions { get; set; } = inner.Versions;

        public RuleReferences References { get; set; } = inner.References;

        public Exception? Failure { get; init; }

        public CatalogWriteResult<RuleProblem> Result { get; init; } = new(true, [], []);

        public int Writes { get; private set; }

        public RuleCatalogState State => inner.State;

        public RuleReview Review(AlarmRuleDraft rule) => RuleWarnings.Review(rule, References);

        public string? SuggestName(InputRef input) => inner.SuggestName(input);

        public IReadOnlyList<string?> PreviewNames(IReadOnlyList<InputRef> inputs) => inner.PreviewNames(inputs);

        public IReadOnlyList<ContactChoice> GetContacts() => inner.GetContacts();

        public Task<CatalogWriteResult<RuleProblem>> SaveAsync(Guid? id, long expectedRevision, AlarmRuleDraft draft, AdminUser actor, CancellationToken cancellationToken) => Write();

        public Task<CatalogWriteResult<RuleProblem>> CreateForInputsAsync(
            AlarmRuleDraft template, IReadOnlyList<InputRef> inputs, AdminUser actor, CancellationToken cancellationToken) => Write();

        public Task<CatalogWriteResult<RuleProblem>> CopyAsync(Guid sourceId, IReadOnlyList<InputRef> inputs, AdminUser actor, CancellationToken cancellationToken) => Write();

        public Task<CatalogWriteResult<RuleProblem>> UpdateManyAsync(IReadOnlyList<Guid> ids, AlarmRulePatch patch, AdminUser actor, CancellationToken cancellationToken) => Write();

        public Task<CatalogWriteResult<RuleProblem>> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) => Write();

        private Task<CatalogWriteResult<RuleProblem>> Write()
        {
            Writes++;
            return Failure is null ? Task.FromResult(Result) : Task.FromException<CatalogWriteResult<RuleProblem>>(Failure);
        }
    }
}
