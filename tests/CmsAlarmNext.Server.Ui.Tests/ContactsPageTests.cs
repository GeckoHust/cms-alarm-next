using System.Reflection;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Notification;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>LCB-04: trang Thông báo — tab Danh bạ, che dữ liệu cá nhân, thao tác, hộp thoại (dữ liệu mẫu, không gửi gì).</summary>
public sealed class ContactsPageTests : IDisposable
{
    private static readonly AdminUser Manager = User(Permissions.NotificationsManage);

    private readonly RecordingErrorReporter _errors = new();
    private readonly FakeAuthService _auth = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;

    public ContactsPageTests()
    {
        UiText.SetCulture(UiText.Vietnamese);
        // Không có luật mẫu: số luật của từng người do test tự thêm
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false, ruleStore: new MemoryRuleStore(RuleCatalogState.Empty));
    }

    public void Dispose()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo.Dispose();
        _temp.Dispose();
        Assert.Empty(_errors.Reports);
    }

    [Fact]
    public void Every_contact_code_has_text_in_both_languages()
    {
        var keys = UiText.AllKeys();
        var expected = Enum.GetNames<ContactIssue>().Select(n => "ContactIssue_" + n)
            .Concat(Enum.GetNames<ContactField>().Select(n => "ContactField_" + n))
            .Concat(["ContactState_On", "ContactState_Off", "ContactState_Deleted"]);

        Assert.All(expected, k => Assert.Contains(k, keys));
    }

    [Theory]
    [InlineData("0901234567", "09•••••567")]
    [InlineData("+84901234567", "+8•••••567")]
    [InlineData("12345678", "12•••••678")]
    [InlineData("1234567", "•••••")]           // không còn đủ chữ để che
    [InlineData("", "")]
    public void Phone_mask(string phone, string expected) => Assert.Equal(expected, ContactFormat.MaskPhone(phone));

    [Theory]
    [InlineData("truc.ban@kho.vn", "t•••••@kho.vn")]
    [InlineData("a@b.vn", "a•••••@b.vn")]       // số dấu che cố định: không lộ độ dài
    [InlineData("không-có-a-còng", "•••••")]
    [InlineData("@b.vn", "•••••")]
    [InlineData("", "")]
    public void Email_mask(string email, string expected) => Assert.Equal(expected, ContactFormat.MaskEmail(email));

    [Theory]
    [InlineData("900000000001", "90•••••01")]
    [InlineData("abc123", "•••••")]
    [InlineData("", "")]
    public void Zalo_mask(string zaloId, string expected) => Assert.Equal(expected, ContactFormat.MaskZaloId(zaloId));

    [Fact]
    public void Page_lists_filters_sorts_and_searches_sample_contacts() => WithPanel(Manager, (panel, _) =>
    {
        Assert.Equal((5, 4, 1), panel.ChipCounts);
        Assert.Equal(["Kỹ thuật", "Nhân viên nghỉ phép", "Trực ban ca đêm", "Trực ban ca ngày", "Trưởng kho"], Names(panel));

        panel.SelectState(ContactsPanel.StateFilter.Off);
        Assert.Equal(["Nhân viên nghỉ phép"], Names(panel));
        panel.SelectState(ContactsPanel.StateFilter.All);
        Assert.Contains("Đang hiện 5 / 5", panel.StatusText, StringComparison.Ordinal);
        panel.ShowDeleted(true);
        Assert.Contains("Nhân viên đã nghỉ", Names(panel));
        Assert.Contains("Đang hiện 6 / 6", panel.StatusText, StringComparison.Ordinal);
        panel.SelectState(ContactsPanel.StateFilter.Off);
        Assert.Equal(["Nhân viên nghỉ phép"], Names(panel));   // đã xoá không phải "đã tắt"…
        panel.SelectState(ContactsPanel.StateFilter.On);
        Assert.DoesNotContain("Nhân viên đã nghỉ", Names(panel));   // …cũng không phải "đang bật"
        panel.SelectState(ContactsPanel.StateFilter.All);

        panel.SortBy("state", true);
        Assert.Equal(["Nhân viên nghỉ phép", "Nhân viên đã nghỉ"], Names(panel).TakeLast(2));
        panel.SortBy("name", false);
        Assert.Equal("Trưởng kho", Names(panel)[0]);

        foreach (var (text, name) in new[] { ("ca đêm", "Trực ban ca đêm"), ("0900000001", "Trực ban ca ngày"), ("KY.THUAT@", "Kỹ thuật"), ("900000000003", "Trưởng kho"), ("18:00 – 06:00", "Trực ban ca đêm") })
        {
            panel.Search(text);
            Assert.Equal([name], Names(panel));
        }
    });

    [Fact]
    public void Personal_data_is_masked_and_not_searchable_without_permission() => Sta.Run(() =>
    {
        foreach (var user in new[] { null, User(Permissions.RulesManage), User() })
        {
            using var page = NewPage(user, out _);
            var panel = page.Contacts;

            var row = Row(panel, "Trực ban ca ngày");
            Assert.Equal(("09•••••001", "t•••••@example.com", "90•••••01"), Personal(panel, row));
            Assert.Contains("đang che", panel.StatusText, StringComparison.Ordinal);
            Assert.Equal("Tìm tên, ghi chú…", panel.SearchPlaceholder);

            // Ô tìm không dò được phần bị che, kể cả từng phần
            foreach (var text in new[] { "0900000001", "0001", "truc.ngay", "900000000001", "example.com" })
            {
                panel.Search(text);
                Assert.Empty(panel.VisibleContacts);
            }

            panel.Search("ca ngày");
            Assert.Equal(["Trực ban ca ngày"], Names(panel));
            foreach (var name in new[] { "phone", "email", "zalo" })
            {
                Assert.Equal(DataGridViewColumnSortMode.NotSortable, panel.Grid.Columns[name]!.SortMode);
            }
        }
    });

    [Fact]
    public void Signing_in_and_out_switches_the_masking_at_once() => Sta.Run(() =>
    {
        using var page = NewPage(null, out var session);
        var panel = page.Contacts;
        var row = Row(panel, "Trực ban ca ngày");
        panel.Search("0900000001");
        Assert.Empty(panel.VisibleContacts);

        SignIn(session, Manager);
        Assert.Equal(["Trực ban ca ngày"], Names(panel));     // ô tìm áp lại trên phần đã mở
        Assert.Equal(("0900000001", "truc.ngay@example.com", "900000000001"), Personal(panel, 0));
        Assert.DoesNotContain("đang che", panel.StatusText, StringComparison.Ordinal);

        session.Logout(SignOutReason.Manual);
        Assert.Empty(panel.VisibleContacts);
        panel.Search(string.Empty);
        Assert.Equal("09•••••001", Personal(panel, row).Phone);

        // Trang đã huỷ: đổi phiên không gọi vào nữa
        var rebuilds = panel.RebuildCount;
        page.Dispose();
        SignIn(session, Manager);
        Assert.Equal(rebuilds, panel.RebuildCount);
        Assert.Null(typeof(AdminSession).GetField(nameof(AdminSession.Changed), BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session));   // phiên sống lâu hơn trang: không giữ trang
    });

    [Fact]
    public void All_rows_have_the_same_height_after_fitting() => WithPanel(Manager, (panel, _) =>
    {
        panel.FitRows();
        panel.ShowDeleted(true);

        Assert.Single(panel.Grid.Rows.Cast<DataGridViewRow>().Select(r => r.Height).Distinct());
        Assert.Equal(panel.Grid.RowTemplate.Height, panel.Grid.Rows[0].Height);
    });

    [Fact]
    public void Unchanged_catalog_is_not_rebuilt_and_the_selection_survives_changes() => WithPanel(Manager, (panel, _) =>
    {
        var target = panel.VisibleContacts.Single(c => c.Settings.Name == "Trưởng kho");
        panel.SelectContacts([target.Id]);
        var rebuilds = panel.RebuildCount;
        for (var i = 0; i < 5; i++)
        {
            panel.Poll();
        }

        Assert.Equal(rebuilds, panel.RebuildCount);
        Wait(_demo.Services.Contacts.SaveAsync(null, 0, new ContactDraft("An", "0911111111", "", "", true, ""), Manager, default));
        panel.Poll();

        Assert.Equal("An", Names(panel)[0]);
        Assert.Equal(target.Id, panel.VisibleContacts[Assert.Single(panel.Grid.SelectedRows.Cast<DataGridViewRow>()).Index].Id);
    });

    [Fact]
    public void Enabling_disabling_deleting_and_restoring() => WithPanel(Manager, (panel, _) =>
    {
        var ids = panel.VisibleContacts.Where(c => c.Settings.Name.StartsWith("Trực ban", StringComparison.Ordinal)).Select(c => c.Id).ToList();
        panel.SelectContacts(ids);
        Wait(panel.SetEnabledAsync(false));
        Assert.Equal((5, 2, 3), panel.ChipCounts);
        Wait(panel.SetEnabledAsync(true));
        Assert.Equal((5, 4, 1), panel.ChipCounts);

        var contacts = panel.VisibleContacts.Where(c => ids.Contains(c.Id)).ToList();
        Assert.True(panel.CanAskToDelete(contacts));
        Wait(panel.DeleteAsync(contacts, disableInstead: true, Manager));
        Assert.Equal((5, 2, 3), panel.ChipCounts);
        Wait(panel.DeleteAsync(contacts, disableInstead: false, Manager));
        Assert.Equal((3, 2, 1), panel.ChipCounts);

        // Chọn lẫn người đã xoá và chưa xoá: mỗi lệnh chỉ áp cho đúng loại, không bị cả lô từ chối
        panel.ShowDeleted(true);
        var active = panel.VisibleContacts.Single(c => c.Settings.Name == "Trưởng kho").Id;
        panel.SelectContacts([.. ids, active]);
        Wait(panel.SetEnabledAsync(false));
        Assert.Equal((3, 1, 2), panel.ChipCounts);
        panel.SelectContacts([.. ids, active]);
        Wait(panel.RestoreSelectedAsync());
        Assert.Equal((5, 1, 4), panel.ChipCounts);   // khôi phục giữ trạng thái đã tắt
        Assert.All(Descendants(panel).OfType<Button>(), b => Assert.True(b.Enabled));
    });

    [Fact]
    public void Contacts_used_by_rules_show_the_count_and_cannot_be_deleted() => WithPanel(Manager, (panel, _) =>
    {
        var used = panel.VisibleContacts.Single(c => c.Settings.Name == "Trưởng kho");
        var free = panel.VisibleContacts.Single(c => c.Settings.Name == "Kỹ thuật");
        AddRule("A", used.Id);
        AddRule("B", used.Id);
        panel.Poll();

        Assert.Equal("2", panel.Grid.Rows[Row(panel, "Trưởng kho")].Cells["rules"].Value);
        Assert.Equal("0", panel.Grid.Rows[Row(panel, "Kỹ thuật")].Cells["rules"].Value);
        AddRule("C", panel.VisibleContacts.Single(c => c.Settings.Name == "Trực ban ca đêm").Id);
        panel.Poll();
        panel.SortBy("rules", true);
        Assert.Equal(["Trực ban ca đêm", "Trưởng kho"], Names(panel).TakeLast(2));
        panel.SortBy("rules", false);
        Assert.Equal(["Trưởng kho", "Trực ban ca đêm"], Names(panel).Take(2));
        Assert.False(panel.CanAskToDelete([free, used]));
        Assert.Contains("Trưởng kho (2)", panel.StatusText, StringComparison.Ordinal);
        Assert.DoesNotContain("Kỹ thuật (", panel.StatusText, StringComparison.Ordinal);
        Assert.True(panel.CanAskToDelete([free]));

        // Lõi cũng từ chối, lỗi hiện kèm tên ở dòng trạng thái
        Wait(panel.DeleteAsync([free, used], disableInstead: false, Manager));
        Assert.Contains("Trưởng kho: đang dùng trong luật", panel.StatusText, StringComparison.Ordinal);
        Assert.Equal((5, 4, 1), panel.ChipCounts);
    });

    [Fact]
    public void Unknown_rule_usage_is_a_question_mark_and_blocks_deleting() => Sta.Run(() =>
    {
        var catalog = new FakeCatalog { Contacts = [Contact("A")] };
        using var page = NewPage(Manager, out _, catalog);
        var panel = page.Contacts;
        Assert.Equal("?", panel.Grid.Rows[0].Cells["rules"].Value);
        Assert.False(panel.CanAskToDelete(panel.VisibleContacts));
        Assert.Contains("Chưa biết có luật nào đang dùng", panel.StatusText, StringComparison.Ordinal);

        (catalog.RuleCounts, catalog.UsageVersion) = (new Dictionary<Guid, int>(), 5);   // danh mục luật nạp xong
        panel.Poll();
        Assert.Equal("0", panel.Grid.Rows[0].Cells["rules"].Value);
        Assert.True(panel.CanAskToDelete(panel.VisibleContacts));
    });

    [Fact]
    public void Unloaded_catalog_is_reported_until_it_loads() => Sta.Run(() =>
    {
        var catalog = new FakeCatalog { IsLoaded = false };
        using var page = NewPage(Manager, out _, catalog);
        Assert.Contains("Chưa đọc được danh bạ", page.Contacts.StatusText, StringComparison.Ordinal);

        catalog.IsLoaded = true;   // cùng số phiên bản: cờ đã nạp cũng phải làm trang đọc lại
        page.Contacts.Poll();
        Assert.Contains("Đang hiện 0 / 0", page.Contacts.StatusText, StringComparison.Ordinal);
    });

    [Fact]
    public void Failed_write_is_reported_without_personal_data() => Sta.Run(() =>
    {
        var catalog = new FakeCatalog { Contacts = [Contact("A")], Failure = new TimeoutException("CSDL không trả lời") };
        var errors = new RecordingErrorReporter();
        using var page = NewPage(Manager, out _, catalog, errors);
        page.Contacts.SelectContacts([catalog.Contacts[0].Id]);

        Wait(page.Contacts.SetEnabledAsync(false));

        Assert.Contains("CSDL không trả lời", page.Contacts.StatusText, StringComparison.Ordinal);
        Assert.Equal("Ghi danh bạ", Assert.Single(errors.Reports).Context);
        Assert.All(Descendants(page).OfType<Button>(), b => Assert.True(b.Enabled));   // lỗi xong vẫn thao tác tiếp được
        Assert.DoesNotContain("0901234567", errors.Reports[0].Context + errors.Reports[0].Exception, StringComparison.Ordinal);
    });

    [Fact]
    public void Nothing_selected_is_explained_in_the_status_line() => WithPanel(Manager, (panel, _) =>
    {
        panel.Grid.ClearSelection();
        Wait(panel.SetEnabledAsync(false));
        Assert.Contains("Chọn ít nhất một người", panel.StatusText, StringComparison.Ordinal);
        Assert.False(panel.CanAskToDelete([]));
        Assert.True(panel.HandleKey(Keys.F2));
        Assert.Contains("Chọn đúng một người", panel.StatusText, StringComparison.Ordinal);
        Assert.False(panel.HandleKey(Keys.F5));
    });

    [Fact]
    public void Dialog_saves_reports_problems_and_remembers_the_saved_contact() => Sta.Run(() =>
    {
        var catalog = _demo.Services.Contacts;
        using (var dialog = new ContactDialog(null, d => catalog.SaveAsync(null, 0, d, Manager, default), _errors))
        {
            dialog.Fill(new ContactDraft(" ", "", "a@", "", true, ""));
            Wait(dialog.SaveAsync());
            Assert.Null(dialog.SavedId);
            Assert.Contains("Tên: chưa nhập", dialog.ProblemText, StringComparison.Ordinal);
            Assert.Contains("Email: không hợp lệ", dialog.ProblemText, StringComparison.Ordinal);

            dialog.Fill(new ContactDraft("Mới", "090 123-45.67", "", "", false, "ghi chú"));
            Wait(dialog.SaveAsync());
            Assert.Equal(new ContactDraft("Mới", "0901234567", "", "", false, "ghi chú"), catalog.GetContacts().Single(c => c.Id == dialog.SavedId).Settings);
        }

        var row = catalog.GetContacts().Single(c => c.Settings.Name == "Trưởng kho");
        using (var dialog = new ContactDialog(row, d => catalog.SaveAsync(row.Id, 99, d, Manager, default), _errors))
        {
            Wait(dialog.SaveAsync());
            Assert.Contains("vừa được sửa ở nơi khác", dialog.ProblemText, StringComparison.Ordinal);
        }

        using (var dialog = new ContactDialog(row, _ => null, _errors))   // huỷ đăng nhập: hộp vẫn mở, không lưu
        {
            Wait(dialog.SaveAsync());
            Assert.Equal((string.Empty, (Guid?)null, DialogResult.None), (dialog.ProblemText, dialog.SavedId, dialog.DialogResult));
        }
    });

    [Fact]
    public void Writes_are_checked_again_in_the_core() => Sta.Run(() =>
    {
        var catalog = _demo.Services.Contacts;
        var id = catalog.GetContacts()[0].Id;
        var viewer = User(Permissions.RulesManage);
        foreach (var write in new Func<Task<CatalogWriteResult<ContactProblem>>>[]
        {
            () => catalog.SaveAsync(null, 0, new ContactDraft("X", "0901234567", "", "", true, ""), viewer, default), () => catalog.SetEnabledAsync([id], false, viewer, default),
            () => catalog.DeleteAsync([id], viewer, default), () => catalog.RestoreAsync([id], viewer, default),
        })
        {
            Assert.Equal(ContactIssue.PermissionDenied, Assert.Single(Wait(write()).Problems).Problem.Issue);
        }
    });

    [Fact]
    public async Task Rule_counts_are_unknown_until_the_rules_are_loaded()
    {
        var rules = new EmptyRules();
        await using var alarms = new AlarmCatalogs(rules, DemoContacts.CreateStore(), new DevicePointDirectory(_demo.DeviceCatalog, () => true), new RuleCameraDirectory(_demo.CameraCatalog),
            (_, _) => { }, _errors, TimeProvider.System);
        var catalog = new ContactCatalog(alarms);
        var before = catalog.UsageVersion;
        Assert.Null(catalog.GetRuleCounts());

        await alarms.Rules.ReloadAsync(default);

        Assert.Empty(catalog.GetRuleCounts()!);
        Assert.NotEqual(before, catalog.UsageVersion);   // số phiên bản đổi nên trang đọc lại, không kẹt ở "?"
    }

    [Fact]
    public void Operations_need_the_notification_permission()
    {
        foreach (var operation in new[] { UiOperation.ContactAdd, UiOperation.ContactEdit, UiOperation.ContactDelete, UiOperation.ContactRestore })
        {
            Assert.Equal(Permissions.NotificationsManage, operation.Permission);
            Assert.Contains(operation, UiOperation.All);
        }
    }

    [Fact]
    public void Other_tabs_say_they_are_not_done_yet_in_both_languages() => Sta.Run(() =>
    {
        using var page = NewPage(Manager, out _);
        foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
        {
            UiText.SetCulture(culture);
            for (var tab = 1; tab <= 3; tab++)
            {
                page.ShowTab(tab);
                Assert.Contains(culture == UiText.Vietnamese ? "sẽ làm ở đợt sau" : "will be added later", page.PlannedText, StringComparison.Ordinal);
            }

            page.ShowTab(0);
            Assert.Equal(string.Empty, page.PlannedText);
        }
    });

    [Fact]
    public void Dialogs_and_panel_have_icons_and_translated_text_in_both_languages() => Sta.Run(() =>
    {
        UiText.ResetMissingKeys();
        foreach (var culture in new[] { UiText.English, UiText.Vietnamese })
        {
            UiText.SetCulture(culture);
            using var page = NewPage(Manager, out _);
            using var dialog = new ContactDialog(_demo.Services.Contacts.GetContacts()[0], _ => null, _errors);
            using var delete = new DeleteContactsDialog(["A", "B", "C", "D", "E", "F"], _errors);
            var keys = UiText.AllKeys();
            foreach (var root in new Control[] { page, dialog, delete })
            {
                Assert.All(Descendants(root).Where(c => c.Text.Length > 0), c => Assert.DoesNotContain(c.Text, keys));
                Assert.All(Descendants(root).OfType<Button>(), b => Assert.True(UiIcons.IconOf(b) is not null, b.Text));
            }

            Assert.Contains(culture == UiText.Vietnamese ? "và 1 người khác" : "and 1 more", string.Join('\n', Descendants(delete).Select(c => c.Text)), StringComparison.Ordinal);
        }

        Assert.Empty(UiText.MissingKeys);
    });

    [Fact]
    public void Legacy_mode_has_no_sample_contacts()
    {
        using var demo = DemoEnvironment.Create(preferencesPath: _temp.File("legacy.json"), startBackgroundLog: false,
            legacyDevices: new Legacy.LegacyDeviceCatalog("cmsalarm_next", [], [], []));

        Assert.True(demo.Services.Contacts.IsLoaded);
        Assert.Empty(demo.Services.Contacts.GetContacts());
    }

    // ───────────── Trợ giúp

    private static AdminUser User(params string[] permissions) => new("kt", "Kỹ thuật")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Vai trò", false, permissions)]),
    };

    private static ContactRow Contact(string name) => new(Guid.NewGuid(), 1, new ContactDraft(name, "0901234567", "", "", true, ""), false);

    private static List<string> Names(ContactsPanel panel) => [.. panel.VisibleContacts.Select(c => c.Settings.Name)];

    private static int Row(ContactsPanel panel, string name) => panel.VisibleContacts.ToList().FindIndex(c => c.Settings.Name == name);

    private static (string Phone, string Email, string Zalo) Personal(ContactsPanel panel, int row) =>
        ((string)panel.Grid.Rows[row].Cells["phone"].Value!, (string)panel.Grid.Rows[row].Cells["email"].Value!, (string)panel.Grid.Rows[row].Cells["zalo"].Value!);

    private static IEnumerable<Control> Descendants(Control control) => control.Controls.Cast<Control>().SelectMany(c => Descendants(c).Prepend(c));

    private void AddRule(string name, Guid contact)
    {
        var device = _demo.DeviceCatalog.GetDevices().First(d => !d.Deleted).Id;
        var actor = new CatalogActor("admin", PermissionSet.FromRoles([new RoleGrant("Kỹ thuật", false, [Permissions.RulesManage])]));
        var draft = new AlarmRuleDraft(name, new InputRef(device, 0), 2, true, ArmCondition.WhenArmed, 5, ActiveTime.AllDay,
            RuleActions.None with { Recipients = [new RuleRecipient(contact, false, true, false)] }, string.Empty);
        Assert.True(Wait(_demo.AlarmCatalogs.Rules.SaveAsync(null, 0, draft, actor, default)).Succeeded);
    }

    private NotificationsPage NewPage(AdminUser? user, out AdminSession session, IContactCatalog? catalog = null, IUiErrorReporter? errors = null)
    {
        session = new AdminSession(_auth, errors ?? _errors);
        if (user is not null)
        {
            SignIn(session, user);
        }

        var services = _demo.Services with { Errors = errors ?? _errors, Contacts = catalog ?? _demo.Services.Contacts };
        var page = new NotificationsPage(new PageContext(services, session, new AdminGate(session), _ => { }));
        page.Localize();
        return page;
    }

    private void WithPanel(AdminUser user, Action<ContactsPanel, AdminSession> action) => Sta.Run(() =>
    {
        using var page = NewPage(user, out var session);
        action(page.Contacts, session);
    });

    /// <summary>Đăng nhập thẳng, không qua hộp đăng nhập.</summary>
    private void SignIn(AdminSession session, AdminUser user)
    {
        _auth.Authenticate = (_, _) => AuthResult.Success(user);
        Wait(session.LoginAsync(user.Login, "x", CancellationToken.None));
        Assert.True(session.IsLoggedIn);
    }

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

    private sealed class EmptyRules : IRuleStore
    {
        public string Name => "giả";

        public Task<RuleCatalogState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(RuleCatalogState.Empty);

        public Task<RuleProblem?> SaveAsync(RuleChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCatalog : IContactCatalog
    {
        public bool IsLoaded { get; set; } = true;

        public long ConfigurationVersion => 1;

        public long UsageVersion { get; set; }

        public IReadOnlyList<ContactRow> Contacts { get; init; } = [];

        public IReadOnlyDictionary<Guid, int>? RuleCounts { get; set; }

        public Exception? Failure { get; init; }

        public IReadOnlyList<ContactRow> GetContacts() => Contacts;

        public IReadOnlyDictionary<Guid, int>? GetRuleCounts() => RuleCounts;

        public Task<CatalogWriteResult<ContactProblem>> SaveAsync(Guid? id, long expectedRevision, ContactDraft draft, AdminUser actor, CancellationToken cancellationToken) => Result();

        public Task<CatalogWriteResult<ContactProblem>> SetEnabledAsync(IReadOnlyList<Guid> ids, bool enabled, AdminUser actor, CancellationToken cancellationToken) => Result();

        public Task<CatalogWriteResult<ContactProblem>> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) => Result();

        public Task<CatalogWriteResult<ContactProblem>> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) => Result();

        private Task<CatalogWriteResult<ContactProblem>> Result() => Failure is null
            ? Task.FromResult(new CatalogWriteResult<ContactProblem>(true, [], []))
            : Task.FromException<CatalogWriteResult<ContactProblem>>(Failure);
    }
}
