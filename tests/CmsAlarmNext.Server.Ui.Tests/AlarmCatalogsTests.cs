using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Core.Notification.Ports;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>LCB-03: nối danh mục luật / danh bạ với thiết bị, camera — tra cứu, xoá kênh kéo theo luật, nhật ký, đọc lại, nạp ở nền (không cần PostgreSQL).</summary>
public sealed class AlarmCatalogsTests : IDisposable
{
    private static readonly AdminUser Admin = DeviceStoreCatalogTests.Manager;

    private static readonly CatalogActor Manager = new("admin", PermissionSet.FromRoles(
        [new RoleGrant("Kỹ thuật", false, [Permissions.RulesManage, Permissions.NotificationsManage])]));

    private readonly DemoAuditFeed _audit = new(TimeProvider.System);
    private readonly RecordingErrorReporter _errors = new();
    private readonly List<DemoDeviceCatalog> _devices = [];

    public void Dispose() => _devices.ForEach(d => d.Dispose());

    // ───────────── Tra cứu

    [Fact]
    public async Task Points_follow_the_device_catalog()
    {
        var devices = Sample();
        var points = new DevicePointDirectory(devices, () => true);
        var device = devices.GetDevices().First(d => !d.Deleted && d.Settings.SiteId is not null);
        var input = new InputRef(device.Id, 0);

        Assert.Equal(new PointInfo(device.Settings.Name, "Cửa chính", device.Settings.SiteId, true, false), points.FindInput(input).Value);
        Assert.Equal("Còi", points.FindOutput(new OutputRef(device.Id, 0)).Value?.ChannelName);      // DI0 và DO0 là hai kênh khác nhau
        Assert.Equal(LookupState.Missing, points.FindInput(new InputRef(device.Id, 6)).State);
        Assert.Equal(LookupState.Missing, points.FindInput(new InputRef(Guid.NewGuid(), 0)).State);

        await devices.UpdateChannelsAsync([new ChannelUpdate(device.Id, ChannelKind.DigitalInput, 0, "Cửa kho", null)], Admin, default);
        await devices.UpdateManyAsync([device.Id], new DevicePatch(new SiteChange(null), Enabled: false), Admin, default);
        Assert.Equal(new PointInfo(device.Settings.Name, "Cửa kho", null, false, false), points.FindInput(input).Value);

        await devices.DeleteAsync([device.Id], Admin, default);
        Assert.True(points.FindInput(input).Value!.DeviceDeleted);                                   // xoá mềm: còn, đánh dấu đã xoá
    }

    [Fact]
    public void Points_of_an_unloaded_catalog_are_unknown_not_missing()
    {
        var points = new DevicePointDirectory(Sample(), () => false);

        Assert.Equal(LookupState.Unknown, points.FindInput(new InputRef(Guid.NewGuid(), 0)).State);
        Assert.Equal(LookupState.Unknown, points.FindOutput(new OutputRef(Guid.NewGuid(), 0)).State);
    }

    [Fact]
    public void Index_is_rebuilt_only_when_the_version_changes()
    {
        var (version, builds) = (1L, 0);
        var index = new VersionedIndex<int, string>(() => version, () =>
        {
            builds++;
            return new Dictionary<int, string> { [1] = $"bản {version}" };
        });

        Assert.Equal(("bản 1", "bản 1", LookupState.Missing), (index.Find(1).Value, index.Find(1).Value, index.Find(2).State));
        Assert.Equal(1, builds);
        version = 2;
        Assert.Equal(("bản 2", 2), (index.Find(1).Value, builds));
    }

    [Fact]
    public void Index_labelled_before_reading_never_keeps_stale_data()
    {
        // Nguồn đổi đúng lúc đang dựng: nhãn là phiên bản cũ nên lần tra sau dựng lại
        var (version, value) = (1L, "cũ");
        var index = new VersionedIndex<int, string>(() => version, () =>
        {
            var built = new Dictionary<int, string> { [1] = value };
            (version, value) = (2, "mới");
            return built;
        });

        Assert.Equal("cũ", index.Find(1).Value);
        Assert.Equal("mới", index.Find(1).Value);
    }

    [Fact]
    public void Cameras_come_from_the_camera_catalog()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var cameras = new RuleCameraDirectory(demo.CameraCatalog);
        var all = demo.CameraCatalog.GetCameras();

        Assert.All(all, c => Assert.Equal(new CameraInfo(c.Settings.Name, c.Settings.Enabled, c.Deleted), cameras.FindCamera(c.Id).Value));
        Assert.Contains(all, c => c.Deleted);
        Assert.Contains(all, c => !c.Settings.Enabled);
        Assert.Equal(LookupState.Missing, cameras.FindCamera(Guid.NewGuid()).State);
    }

    [Fact]
    public async Task Contacts_are_looked_up_without_their_addresses_and_usage_is_unknown_until_rules_are_loaded()
    {
        var devices = Sample();
        var rules = new FakeRules();
        await using var alarms = Create(devices, rules);
        var contact = (await alarms.Contacts.SaveAsync(null, 0, new ContactDraft("A", "0901234567", "", "z1", true, ""), Manager, default)).Ids[0];
        var directory = new RuleContactDirectory(alarms.Contacts);

        Assert.Equal(new ContactInfo("A", true, false, true, false, true), directory.FindContact(contact).Value);
        Assert.Equal(LookupState.Missing, directory.FindContact(Guid.NewGuid()).State);
        Assert.Equal(ContactIssue.UsageUnknown, Issue(await alarms.Contacts.DeleteAsync([contact], Manager, default)));

        rules.State = RuleCatalogState.Create([Row("AL", FirstInput(devices), recipients: [contact])]);
        await alarms.Rules.ReloadAsync(default);
        Assert.Equal(ContactIssue.InUse, Issue(await alarms.Contacts.DeleteAsync([contact], Manager, default)));
        rules.State = RuleCatalogState.Empty;
        await alarms.Rules.ReloadAsync(default);
        Assert.True((await alarms.Contacts.DeleteAsync([contact], Manager, default)).Succeeded);
        Assert.True(directory.FindContact(contact).Value!.Deleted);
    }

    // ───────────── Xoá kênh — chế độ mẫu

    [Fact]
    public async Task Deleting_channels_deletes_their_rules_and_removes_their_outputs()
    {
        var devices = Sample();
        await using var alarms = Create(devices);
        var device = devices.GetDevices().First(d => !d.Deleted).Id;
        var lost = await AddRuleAsync(alarms, "AL_Cửa", new InputRef(device, 0), outputs: [new OutputRef(device, 0)]);
        var edited = await AddRuleAsync(alarms, "AL_Còi", new InputRef(device, 1), outputs: [new OutputRef(device, 0), new OutputRef(device, 1)]);
        var kept = await AddRuleAsync(alarms, "AL_Khác", new InputRef(device, 2), outputs: [new OutputRef(device, 1)]);
        ChannelKey[] keys = [Di(device, 0), Do(device, 0), Di(device, 5)];

        Assert.Equal(new ChannelDeleteImpact(3, 1, 1, null), devices.PreviewDeleteChannels(keys));   // luật mất theo kênh không tính lại ở "mất output"; không có bản đồ ⇒ chưa rõ
        Assert.Equal(3, devices.PreviewDelete([device]).Rules);
        var mark = LastAudit();
        Assert.True((await devices.DeleteChannelsAsync(keys, Admin, default)).Succeeded);

        Assert.Equal(new[] { edited, kept }.Order(), alarms.Rules.State.Rules.Keys.Order());
        Assert.Equal(([new OutputRef(device, 1)], 1L), (alarms.Rules.State.Rules[edited].Settings.Actions.Outputs, alarms.Rules.State.Rules[edited].Revision));
        Assert.DoesNotContain(lost, alarms.Rules.State.Rules.Keys);
        var name = devices.GetDevices().First(d => d.Id == device).Settings;
        var channel = $"{name.Name} ({DeviceAddress.Of(name)})";
        Assert.Equal(
            [("Xoá kênh", $"{channel}/DI0, {channel}/DO0, {channel}/DI5"), ("Gỡ output khỏi luật", $"AL_Còi: {channel}/DO0"), ("Xoá luật theo kênh", $"AL_Cửa ({channel}/DI0)")],
            AuditSince(mark));
        Assert.Empty(_errors.Reports);
    }

    [Fact]
    public async Task Device_impact_counts_each_rule_once_by_input_or_output()
    {
        var devices = Sample();
        await using var alarms = Create(devices);
        var ids = devices.GetDevices().Where(d => !d.Deleted).Take(3).Select(d => d.Id).ToList();
        await AddRuleAsync(alarms, "Vào 0, ra 1", new InputRef(ids[0], 0), outputs: [new OutputRef(ids[1], 0), new OutputRef(ids[1], 1)]);
        await AddRuleAsync(alarms, "Vào 0", new InputRef(ids[0], 1));

        Assert.Equal([2, 1, 0, 2], new[] { [ids[0]], [ids[1]], [ids[2]], ids }.Select(x => devices.PreviewDelete(x).Rules ?? -1));
    }

    [Fact]
    public async Task Rule_just_lost_with_its_channel_cannot_be_saved_back()
    {
        var devices = Sample();
        var input = FirstInput(devices);
        var store = new MemoryRuleStore(RuleCatalogState.Empty);
        var row = Row("AL", input);
        Assert.Null(await store.SaveAsync(RuleChangeSet.Diff(RuleCatalogState.Empty, RuleCatalogState.Create([row])), "admin", [], default));
        store.RemoveChannels(new HashSet<InputRef> { input }, new HashSet<OutputRef>());

        var edit = new RuleChangeSet([], [(row, row with { Revision = 2 })], []);
        var delete = new RuleChangeSet([], [], [row]);

        Assert.Equal(RuleIssue.ModifiedElsewhere, (await store.SaveAsync(edit, "admin", [], default))!.Issue);
        Assert.Equal(RuleIssue.ModifiedElsewhere, (await store.SaveAsync(delete, "admin", [], default))!.Issue);
        Assert.Empty((await store.LoadAsync(default)).Rules);
    }

    [Fact]
    public async Task Other_device_writes_leave_rules_alone()
    {
        var devices = Sample();
        await using var alarms = Create(devices);
        var device = devices.GetDevices().First(d => !d.Deleted).Id;
        await AddRuleAsync(alarms, "AL", new InputRef(device, 0));
        var version = alarms.Rules.Version;

        Assert.True((await devices.DeleteAsync([device], Admin, default)).Succeeded);       // xoá mềm: luật giữ nguyên
        Assert.True((await devices.RestoreAsync([device], Admin, default)).Succeeded);
        Assert.True((await devices.CreateSiteAsync("Kho mới", "", Admin, default)).Succeeded);
        Assert.False((await devices.DeleteChannelsAsync([Di(device, 0), Di(device, 9)], Admin, default)).Succeeded);   // một kênh sai ⇒ không xoá gì

        Assert.Equal(version, alarms.Rules.Version);
        Assert.Single(alarms.Rules.State.Rules);
        Assert.Equal((new ChannelDeleteImpact(1, 0, 0, null), 0), (devices.PreviewDeleteChannels([Di(device, 1)]), devices.PreviewDelete([]).Rules));
    }

    // ───────────── Xoá kênh — chế độ CSDL (nơi lưu giả)

    [Fact]
    public async Task Unknown_rules_block_deleting_channels_but_not_soft_deleting_devices()
    {
        var (devices, store, device) = await DatabaseAsync();
        await using var alarms = Create(devices, new FakeRules());   // chưa nạp

        Assert.Equal(new ChannelDeleteImpact(1, null, null, null), devices.PreviewDeleteChannels([Di(device, 0)]));
        Assert.Null(devices.PreviewDelete([device]).Rules);
        var saves = store.Saved.Count;
        Assert.Equal(DeviceIssue.RulesUnavailable, Assert.Single((await devices.DeleteChannelsAsync([Di(device, 0)], Admin, default)).Problems).Problem.Issue);
        Assert.Equal(saves, store.Saved.Count);
        Assert.Equal(2, devices.GetChannels().Count);

        Assert.True((await devices.UpdateChannelsAsync([new ChannelUpdate(device, ChannelKind.DigitalInput, 0, "X", null)], Admin, default)).Succeeded);
        Assert.True((await devices.DeleteAsync([device], Admin, default)).Succeeded);
    }

    [Fact]
    public async Task Unknown_rules_also_block_a_profile_change_that_drops_channels()
    {
        var old = new DeviceRecord(Guid.NewGuid(), 1, DeviceStoreCatalogTests.Draft("10.8.0.1", null) with { ProfileId = "Hồ sơ cũ" }, false, DeviceConnectionState.Unknown, null);
        ChannelRecord[] channels = [.. new[] { 0, 9 }.Select(i => new ChannelRecord(old.Id, ChannelKind.DigitalInput, i, "Cửa", ContactType.NormallyOpen, null, null))];
        var store = new FakeDevices { State = new DeviceCatalogState([], [old], channels) };
        var devices = new DemoDeviceCatalog(TimeProvider.System, _audit, store, _errors);
        _devices.Add(devices);
        await devices.ReloadAsync(default);
        await using var alarms = Create(devices, new FakeRules());   // chưa nạp
        var draft = old.Settings with { ProfileId = "ADAM-6060" };   // dải 0–5: mất DI9

        Assert.Equal(DeviceIssue.RulesUnavailable, Assert.Single((await devices.SaveAsync(old.Id, 1, draft, Admin, default)).Problems).Problem.Issue);
        Assert.Equal((0, 2), (store.Saved.Count, devices.GetChannels().Count));

        await alarms.Rules.ReloadAsync(default);
        Assert.True((await devices.SaveAsync(old.Id, 1, draft, Admin, default)).Succeeded);
        Assert.Equal(0, Assert.Single(devices.GetChannels()).Index);
    }

    [Fact]
    public async Task Lost_rules_are_audited_in_the_same_save_and_the_rule_catalog_is_reloaded()
    {
        var (devices, store, device) = await DatabaseAsync();
        var rules = new FakeRules { State = RuleCatalogState.Create([Row("AL_Cửa", new InputRef(device, 0)), Row("AL_Còi", new InputRef(Guid.NewGuid(), 0), [new OutputRef(device, 0)])]) };
        await using var alarms = Create(devices, rules);
        await alarms.Rules.ReloadAsync(default);
        var loads = rules.Loads;
        rules.State = RuleCatalogState.Empty;   // CSDL: mất theo khoá ngoại

        Assert.True((await devices.DeleteChannelsAsync([Di(device, 0), Do(device, 0)], Admin, default)).Succeeded);

        var (changes, audit) = store.Saved[^1];
        Assert.Equal(2, changes.ChannelsRemoved.Count);
        Assert.Equal(["channels_deleted", "rule_output_removed", "rule_deleted_with_channel"], audit.Select(a => a.Code));
        Assert.Equal((loads + 1, 0), (rules.Loads, alarms.Rules.State.Rules.Count));
    }

    [Fact]
    public async Task Many_long_rule_names_are_all_kept_in_the_audit_log()
    {
        // Nhật ký cắt ở 1000 ký tự: gom vào một dòng thì mất tên luật
        var (devices, store, device) = await DatabaseAsync();
        var rules = new FakeRules
        {
            State = RuleCatalogState.Create(Enumerable.Range(0, 20).Select(i => Row(new string('x', 190) + i.ToString("00", null), new InputRef(device, 0)))),
        };
        await using var alarms = Create(devices, rules);
        await alarms.Rules.ReloadAsync(default);

        Assert.True((await devices.DeleteChannelsAsync([Di(device, 0)], Admin, default)).Succeeded);

        var details = store.Saved[^1].Audit.Where(a => a.Code == "rule_deleted_with_channel").Select(a => a.Detail).ToList();
        Assert.Equal(20, details.Count);
        Assert.All(details, d => Assert.True(d.Length <= 1000));
    }

    [Fact]
    public async Task Channels_that_were_not_deleted_do_not_touch_the_rules()
    {
        var (devices, store, device) = await DatabaseAsync();
        var rules = new FakeRules { State = RuleCatalogState.Create([Row("AL", new InputRef(device, 0))]) };
        await using var alarms = Create(devices, rules);
        await alarms.Rules.ReloadAsync(default);
        var loads = rules.Loads;
        var mark = LastAudit();

        store.Problem = new DeviceProblem(DeviceIssue.ChannelNotFound);
        Assert.False((await devices.DeleteChannelsAsync([Di(device, 0)], Admin, default)).Succeeded);
        store.Problem = null;
        store.Failure = new TimeoutException("CSDL không trả lời");
        await Assert.ThrowsAsync<TimeoutException>(() => devices.DeleteChannelsAsync([Di(device, 0)], Admin, default));

        Assert.Equal(loads, rules.Loads);
        Assert.Empty(AuditSince(mark));
    }

    [Fact]
    public async Task Failed_reload_after_deleting_channels_is_reported_and_retried_without_failing_the_deletion()
    {
        var (devices, _, device) = await DatabaseAsync();
        var rules = new FakeRules { State = RuleCatalogState.Create([Row("AL", new InputRef(device, 0))]) };
        await using var alarms = Create(devices, rules, new ImmediateClock());
        await alarms.Rules.ReloadAsync(default);
        rules.State = RuleCatalogState.Empty;
        rules.FailLoads = 2;

        Assert.True((await devices.DeleteChannelsAsync([Di(device, 0)], Admin, default)).Succeeded);

        Assert.Equal("Đọc lại danh mục luật sau khi xoá kênh", _errors.Reports[0].Context);
        await WaitAsync(() => alarms.Rules.State.Rules.IsEmpty);
        Assert.Single(devices.GetChannels());
    }

    // ───────────── Nạp ở nền, nối vào môi trường

    [Fact]
    public async Task Loading_retries_until_it_works_and_reports_the_same_error_once()
    {
        var rules = new FakeRules { FailLoads = 3 };
        await using var alarms = Create(Sample(), rules, new ImmediateClock(), new FakeContacts());
        Assert.False(alarms.Rules.IsLoaded || alarms.Contacts.IsLoaded);   // CSDL: chỉ nạp khi Start

        alarms.Start();
        alarms.Start();   // đang nạp dở: không mở vòng thứ hai
        await WaitAsync(() => alarms.Rules.IsLoaded && alarms.Contacts.IsLoaded);

        Assert.Equal(4, rules.Loads);
        Assert.Equal(["Đọc danh mục luật cảnh báo từ giả (sẽ thử lại)"], _errors.Reports.Select(r => r.Context));
    }

    [Fact]
    public async Task Stopping_ends_the_retry_loop_and_nothing_starts_afterwards()
    {
        var rules = new FakeRules { FailLoads = int.MaxValue };
        var alarms = Create(Sample(), rules);
        alarms.Start();
        await WaitAsync(() => rules.Loads == 1);

        await alarms.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));   // đang chờ 5 giây để thử lại
        alarms.Start();
        await Task.Delay(50);

        Assert.Equal(1, rules.Loads);
    }

    [Fact]
    public async Task Sample_environment_is_loaded_and_wired_to_the_device_catalog()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false, ruleStore: new MemoryRuleStore(RuleCatalogState.Empty));
        var device = demo.DeviceCatalog.GetDevices().First(d => !d.Deleted).Id;
        Assert.True(demo.AlarmCatalogs.Rules.IsLoaded && demo.AlarmCatalogs.Contacts.IsLoaded);
        Assert.Empty(demo.AlarmCatalogs.Rules.State.Rules);

        var camera = demo.CameraCatalog.GetCameras().First(c => !c.Deleted).Id;
        Assert.True((await demo.AlarmCatalogs.Rules.SaveAsync(null, 0,
            Row("AL", new InputRef(device, 0), [new OutputRef(device, 0)], cameras: [camera]).Settings, Manager, default)).Succeeded);
        Assert.Equal(RuleIssue.CameraNotFound, Issue(await demo.AlarmCatalogs.Rules.SaveAsync(null, 0,
            Row("AL2", new InputRef(device, 0), cameras: [Guid.NewGuid()]).Settings, Manager, default)));
        Assert.Contains(demo.Services.Audit.GetSince(0), a => a.Action == "Thêm luật");
        Assert.Equal(new ChannelDeleteImpact(1, 1, 0, demo.Services.Maps.CountItems([MapObject.Input(device, 0)])), demo.DeviceCatalog.PreviewDeleteChannels([Di(device, 0)]));
        Assert.True((await demo.DeviceCatalog.DeleteChannelsAsync([Di(device, 0)], Admin, default)).Succeeded);
        Assert.Empty(demo.AlarmCatalogs.Rules.State.Rules);
    }

    [Fact]
    public async Task Legacy_devices_are_the_points_of_the_rules()
    {
        using var temp = new TempDirectory();
        var device = new DeviceRecord(Guid.NewGuid(), 1, DeviceStoreCatalogTests.Draft("10.9.0.1", null), false, DeviceConnectionState.Unknown, null);
        var legacy = new LegacyDeviceCatalog("cmsalarm_next", [device],
            [new ChannelRecord(device.Id, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyOpen, null, null)], []);
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false, legacyDevices: legacy);

        Assert.Equal("AL_Cửa", demo.AlarmCatalogs.Rules.SuggestName(new InputRef(device.Id, 0)));
        Assert.True((await demo.AlarmCatalogs.Rules.SaveAsync(null, 0, Row("AL", new InputRef(device.Id, 0)).Settings, Manager, default)).Succeeded);
        Assert.Empty(demo.AlarmCatalogs.Contacts.State.Contacts);
    }

    [Fact]
    public void Delete_dialogs_show_the_number_of_rules_and_block_or_ask_when_unknown()
    {
        Sta.Run(() =>
        {
            UiText.SetCulture(UiText.Vietnamese);
            using var known = new DeleteChannelsDialog(new ChannelDeleteImpact(2, 6, 1, 5), ["A"], ["L1", "L2", "L3", "L4", "L5", "L6"], _errors);
            using var unknown = new DeleteChannelsDialog(new ChannelDeleteImpact(2, null, null, null), ["A"], [], _errors);
            using var half = new DeleteChannelsDialog(new ChannelDeleteImpact(2, 0, null, 0), ["A"], [], _errors);
            using var devices = new DeleteDevicesDialog(new DeleteImpact(1, null, 4), ["A"], _errors);
            using var unknownMap = new DeleteDevicesDialog(new DeleteImpact(1, 0, null), ["A"], _errors);
            using var mapOnly = new DeleteChannelsDialog(new ChannelDeleteImpact(1, 0, 0, null), ["A"], [], _errors);

            Assert.Contains("6 luật cảnh báo của các kênh này bị xoá hẳn: L1, L2, L3, L4, L5 và 1 luật khác", known.ImpactText, StringComparison.Ordinal);
            Assert.Contains("1 luật cảnh báo khác mất output", known.ImpactText, StringComparison.Ordinal);
            Assert.True(known.CanDelete);
            foreach (var dialog in new[] { unknown, half })   // chưa biết luật nào mất theo: nói rõ và không cho xoá
            {
                Assert.Contains("Chưa đọc được danh mục luật", dialog.ImpactText, StringComparison.Ordinal);
                Assert.False(dialog.CanDelete);
                dialog.Localize();
                Assert.False(dialog.CanDelete);
            }

            Assert.Contains("? luật", Texts(devices), StringComparison.Ordinal);
            Assert.Contains("4 biểu tượng", Texts(devices), StringComparison.Ordinal);

            // Số mục bản đồ (MAP-06): chưa nạp ⇒ "?", không chặn xoá
            Assert.Contains("5 mục trên bản đồ bị gỡ theo", known.ImpactText, StringComparison.Ordinal);
            Assert.Contains("? mục trên bản đồ", unknown.ImpactText, StringComparison.Ordinal);
            Assert.Contains("? biểu tượng", Texts(unknownMap), StringComparison.Ordinal);
            Assert.Contains("? mục trên bản đồ", mapOnly.ImpactText, StringComparison.Ordinal);
            Assert.True(mapOnly.CanDelete);

            // Xoá camera là xoá mềm, luật giữ nguyên: nêu số luật cần xem lại, không chặn
            using var cameras = new DeleteCamerasDialog(["A"], 2, 3, _errors);
            using var unused = new DeleteCamerasDialog(["A"], 0, 0, _errors);
            using var unknownCameras = new DeleteCamerasDialog(["A"], null, null, _errors);
            Assert.Contains("2 luật cảnh báo đang dùng sẽ cần xem lại", cameras.NoteText, StringComparison.Ordinal);
            Assert.Contains("3 biểu tượng trên bản đồ sẽ cần xem lại", cameras.NoteText, StringComparison.Ordinal);
            Assert.DoesNotContain("luật", unused.NoteText, StringComparison.Ordinal);
            Assert.DoesNotContain("bản đồ", unused.NoteText, StringComparison.Ordinal);
            Assert.Contains("? luật", unknownCameras.NoteText, StringComparison.Ordinal);
            Assert.Contains("? biểu tượng trên bản đồ", unknownCameras.NoteText, StringComparison.Ordinal);
        });

        static string Texts(Control control) =>
            string.Join('\n', control.Controls.Cast<Control>().Select(Texts).Prepend(control.Text));
    }

    // ───────────── Trợ giúp

    private DemoDeviceCatalog Sample()
    {
        var devices = new DemoDeviceCatalog(TimeProvider.System, _audit, deviceCount: 10, simulate: false);
        _devices.Add(devices);
        return devices;
    }

    /// <summary>Danh mục thiết bị chế độ CSDL với nơi lưu giả: một thiết bị có DI0 và DO0.</summary>
    private async Task<(DemoDeviceCatalog Devices, FakeDevices Store, Guid Device)> DatabaseAsync()
    {
        var device = new DeviceRecord(Guid.NewGuid(), 1, DeviceStoreCatalogTests.Draft("10.8.0.1", null), false, DeviceConnectionState.Unknown, null);
        var store = new FakeDevices
        {
            State = new DeviceCatalogState([], [device],
            [
                new ChannelRecord(device.Id, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyOpen, null, null),
                new ChannelRecord(device.Id, ChannelKind.DigitalOutput, 0, "Còi", ContactType.NormallyOpen, null, null),
            ]),
        };
        var devices = new DemoDeviceCatalog(TimeProvider.System, _audit, store, _errors);
        _devices.Add(devices);
        await devices.ReloadAsync(default);
        return (devices, store, device.Id);
    }

    /// <summary>Nối như <see cref="DemoEnvironment"/>; <paramref name="rules"/> null = bộ nhớ.</summary>
    private AlarmCatalogs Create(DemoDeviceCatalog devices, IRuleStore? rules = null, TimeProvider? time = null, IContactStore? contacts = null)
    {
        var alarms = new AlarmCatalogs(rules, contacts, new DevicePointDirectory(devices, () => devices.IsLoaded), new UnknownCameras(),
            (login, entry) => _audit.Record(login, AuditSource.ServerConsole, entry.Text, entry.Detail), _errors, time ?? TimeProvider.System);
        devices.RuleUsage = alarms;
        return alarms;
    }

    private static async Task<Guid> AddRuleAsync(AlarmCatalogs alarms, string name, InputRef input, OutputRef[]? outputs = null)
    {
        var result = await alarms.Rules.SaveAsync(null, 0, Row(name, input, outputs).Settings, Manager, default);
        Assert.True(result.Succeeded, string.Join(", ", result.Problems));
        return result.Ids[0];
    }

    private static AlarmRuleRow Row(string name, InputRef input, OutputRef[]? outputs = null, Guid[]? cameras = null, Guid[]? recipients = null) =>
        new(Guid.NewGuid(), 1, new AlarmRuleDraft(name, input, 2, true, ArmCondition.WhenArmed, AlarmRuleDraft.DefaultRearmSeconds, ActiveTime.AllDay, RuleActions.None with
        {
            Outputs = [.. outputs ?? []],
            Cameras = [.. cameras ?? []],
            Recipients = [.. (recipients ?? []).Select(r => new RuleRecipient(r, false, true, false))],
        }, string.Empty));

    private static InputRef FirstInput(DemoDeviceCatalog devices) => new(devices.GetDevices().First(d => !d.Deleted).Id, 0);

    private static ChannelKey Di(Guid device, int index) => new(device, ChannelKind.DigitalInput, index);

    private static ChannelKey Do(Guid device, int index) => new(device, ChannelKind.DigitalOutput, index);

    private static TIssue Issue<TProblem, TIssue>(CatalogWriteResult<TProblem> result, Func<TProblem, TIssue> issue)
        where TProblem : class
    {
        Assert.False(result.Succeeded);
        return issue(Assert.Single(result.Problems).Problem);
    }

    private static RuleIssue Issue(CatalogWriteResult<RuleProblem> result) => Issue(result, p => p.Issue);

    private static ContactIssue Issue(CatalogWriteResult<ContactProblem> result) => Issue(result, p => p.Issue);

    private long LastAudit() => _audit.GetSince(0) is { Count: > 0 } all ? all[^1].Sequence : 0;

    private List<(string Action, string Detail)> AuditSince(long sequence) => [.. _audit.GetSince(sequence).Select(a => (a.Action, a.Detail))];

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class FakeRules : IRuleStore
    {
        private int _loads;

        public string Name => "giả";

        public RuleCatalogState State { get; set; } = RuleCatalogState.Empty;

        /// <summary>Số lần đọc kế tiếp bị lỗi.</summary>
        public int FailLoads { get; set; }

        public int Loads => Volatile.Read(ref _loads);

        public Task<RuleCatalogState> LoadAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _loads);
            if (FailLoads > 0)
            {
                FailLoads--;
                return Task.FromException<RuleCatalogState>(new TimeoutException("CSDL không trả lời"));
            }

            return Task.FromResult(State);
        }

        public Task<RuleProblem?> SaveAsync(RuleChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeContacts : IContactStore
    {
        public string Name => "giả";

        public Task<ContactCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(ContactCatalogState.Empty);

        public Task<ContactProblem?> SaveAsync(
            ContactChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeDevices : IDeviceStore
    {
        public string Name => "giả";

        public required DeviceCatalogState State { get; init; }

        public DeviceProblem? Problem { get; set; }

        public Exception? Failure { get; set; }

        public List<(DeviceChangeSet Changes, IReadOnlyList<DeviceAuditEntry> Audit)> Saved { get; } = [];

        public Task<DeviceCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(State);

        public Task<DeviceProblem?> SaveAsync(DeviceChangeSet changes, string actorLogin, IReadOnlyList<DeviceAuditEntry> audit, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                return Task.FromException<DeviceProblem?>(Failure);
            }

            if (Problem is null)
            {
                Saved.Add((changes, audit));
            }

            return Task.FromResult(Problem);
        }
    }

    private sealed class UnknownCameras : ICameraDirectory
    {
        public Lookup<CameraInfo> FindCamera(Guid cameraId) => Lookup<CameraInfo>.Unknown;
    }

    /// <summary>Mọi lần chờ xong ngay.</summary>
    private sealed class ImmediateClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
