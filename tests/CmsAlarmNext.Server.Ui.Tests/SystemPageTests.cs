using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Core.Settings.Ports;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Maps;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class SystemPageTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RecordingErrorReporter _errors = new();
    private readonly DemoEnvironment _demo;

    public SystemPageTests()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);
    }

    public void Dispose()
    {
        _demo.Dispose();
        _temp.Dispose();
        UiText.SetCulture(UiText.Vietnamese);
    }

    [Fact]
    public void Locked_and_denied_users_never_see_fields() => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using var page = CreatePage(out var session);
        Assert.True(page.IsLocked);
        Assert.Equal(OrganizationProfile.Empty, page.Organization.Draft);
        // Chưa đăng nhập: không có chữ / nút đăng nhập trong trang (đăng nhập ở thanh tiêu đề)
        Assert.Empty(page.LockedText);
        var actor = SignIn(session);
        page.Organization.Fill("Đơn vị bí mật", "Địa chỉ", "123", "a@b.c");
        Wait(page.Organization.SaveAsync());
        Assert.False(page.IsLocked);
        session.Logout(SignOutReason.Manual);
        Assert.True(page.IsLocked);
        Assert.Equal(OrganizationProfile.Empty, page.Organization.Draft);
        Assert.Empty(page.Organization.ProblemText);

        var users = _demo.Services.Users;
        Wait(users.RefreshAsync());
        var role = users.Directory.Roles.Single(r => r.Name == DemoIdentity.SampleRoleName);
        Assert.True(Wait(users.CreateUserAsync(new UserDraft("trucban", "Trực ban", [role.Id]), "Tam12345x", actor, default)).Succeeded);
        Assert.Equal(PasswordChangeOutcome.Succeeded,
            Wait(session.ChangePasswordAsync("trucban", "Tam12345x", "Moi98765x", default)).Outcome);
        Assert.Equal(AuthOutcome.Succeeded, Wait(session.LoginAsync("trucban", "Moi98765x", default)).Outcome);
        Assert.True(page.IsLocked);
        Assert.Equal(UiText.Format("System_Denied", "Trực ban"), page.LockedText);
        Assert.Equal(OrganizationProfile.Empty, page.Organization.Draft);
        Assert.False(page.Organization.SaveEnabled);
    });

    [Fact]
    public void Save_audit_validation_and_undo() => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using var page = CreatePage(out var session);
        SignIn(session);
        var panel = page.Organization;
        Assert.False(panel.SaveEnabled);
        panel.Fill(" Công ty Việt ", " Hà Nội ", " +84 (24) 123 ", " a@b.vn ");
        Assert.True(panel.SaveEnabled);
        Wait(panel.SaveAsync());
        var expected = new OrganizationProfile("Công ty Việt", "Hà Nội", "+84 (24) 123", "a@b.vn");
        Assert.Equal(expected, _demo.Services.Settings.State.Organization.Value);
        Assert.Equal(expected, panel.Draft);
        Assert.False(panel.SaveEnabled);
        Assert.StartsWith("Đã lưu lúc ", panel.ProblemText, StringComparison.Ordinal);
        Assert.Contains(_demo.Services.Audit.GetSince(0), e => e.Action == "Sửa thông tin đơn vị sử dụng" && e.Detail == expected.Name);

        panel.Fill("", "", "abc", "bad");
        Wait(panel.SaveAsync());
        Assert.Equal(string.Join(Environment.NewLine, new[] { "SystemProblem_OrganizationNameRequired",
            "SystemProblem_PhoneInvalid", "SystemProblem_EmailInvalid" }.Select(UiText.Get)), panel.ProblemText);
        Assert.Equal(expected, _demo.Services.Settings.State.Organization.Value);
        panel.Undo();
        Assert.Equal(expected, panel.Draft);
        Assert.Empty(panel.ProblemText);
        Assert.Empty(_errors.Reports);
    });

    [Fact]
    public void Poll_updates_clean_form_but_preserves_draft_revision_until_conflict() => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using var page = CreatePage(out var session);
        var actor = SignIn(session);
        var settings = _demo.Services.Settings;
        var first = new OrganizationProfile("Nơi khác", "", "", "");
        Assert.True(Wait(settings.SaveOrganizationAsync(0, first, actor, default)).Succeeded);
        page.Poll();
        Assert.Equal(first, page.Organization.Draft);
        page.Organization.Fill("Đang sửa", "", "", "");
        var latest = first with { Name = "Mới nhất" };
        Assert.True(Wait(settings.SaveOrganizationAsync(1, latest, actor, default)).Succeeded);
        page.Poll();
        Assert.Equal("Đang sửa", page.Organization.Draft.Name);
        Wait(page.Organization.SaveAsync());
        Assert.Equal(latest, page.Organization.Draft);
        Assert.Equal(UiText.Get("SystemProblem_Conflict"), page.Organization.ProblemText);
        Assert.Equal(2, settings.State.Organization.Revision);
    });

    [Fact]
    public void Planned_tabs_have_localized_text() => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using var page = CreatePage(out var session);
        SignIn(session);
        var keys = new[] { "System_SecurityPlanned", "System_DatabasePlanned", "System_CleanupPlanned" };
        for (var i = 0; i < keys.Length; i++)
        {
            page.ShowTab(i + 1);
            Assert.Equal(UiText.Get(keys[i]), page.PlannedText);
        }
    });

    [Fact]
    public void Write_error_is_reported_once_and_actual_saved_state_is_reloaded() => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var store = new DelayedStore { FailAfterSave = true };
        using var demo = DemoEnvironment.Create(preferencesPath: _temp.File("fault-prefs.json"),
            startBackgroundLog: false, settingsStore: store);
        Wait(demo.Services.Settings.RefreshAsync());
        using var page = CreatePage(out var session, demo.Services);
        SignIn(session);
        page.Organization.Fill("Đã ghi nhưng mất kết nối", "", "", "");
        Wait(page.Organization.SaveAsync());
        Assert.Single(_errors.Reports);
        Assert.Equal(store.State.Organization.Value, page.Organization.Draft);
        Assert.Equal(UiText.Get("System_WriteFailed"), page.Organization.ProblemText);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Logout_during_save_does_not_repopulate_controls(bool signInAgain) => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var store = new DelayedStore { Pause = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var demo = DemoEnvironment.Create(preferencesPath: _temp.File("delay-prefs.json"),
            startBackgroundLog: false, settingsStore: store);
        Wait(demo.Services.Settings.RefreshAsync());
        using var page = CreatePage(out var session, demo.Services);
        SignIn(session);
        page.Organization.Fill("Dữ liệu riêng", "", "", "");
        var save = page.Organization.SaveAsync();
        session.Logout(SignOutReason.Manual);
        if (signInAgain) SignIn(session);
        store.Pause.SetResult();
        Wait(save);
        Assert.Equal(!signInAgain, page.IsLocked);
        Assert.Equal(signInAgain ? store.State.Organization.Value : OrganizationProfile.Empty, page.Organization.Draft);
        Assert.Empty(page.Organization.ProblemText);
    });

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void System_page_renders_at_both_sizes(string language) => Sta.Run(() =>
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);

        // Harness trang Hệ thống không cần bản đồ mẫu; tránh dựng cây bản đồ ngoài phạm vi ảnh.
        var maps = new MemoryMapStore(MapCatalogState.Empty, []);
        using var preview = DemoEnvironment.Create(preferencesPath: _temp.File("preview-prefs.json"),
            startBackgroundLog: false, mapStores: new MapStores(maps, maps));
        using var form = new PreviewMainForm(preview.Services)
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000),
            ShowInTaskbar = false, ClientSize = new Size(1280, 800),
        };
        try
        {
            form.Show();
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            var tabs = (TabControl)All(form).Single(c => c.Name == "tabControl");
            tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.System];
            var page = Assert.Single(form.Pages.OfType<SystemPage>());
            Assert.True(page.IsLocked);
            Assert.Equal(OrganizationProfile.Empty, page.Organization.Draft);
            SignIn(form.Session);
            page.Organization.Fill("Công ty SilverSea", "Hà Nội, Việt Nam", "+84 (24) 1234 5678", "contact@example.vn");
            Wait(page.Organization.SaveAsync());
            foreach (var size in new[] { new Size(1024, 700), new Size(1280, 800) })
            {
                form.ClientSize = size;
                page.ShowTab(0);
                Application.DoEvents();
                Assert.All(All(page).Select(c => c.Text), text => Assert.DoesNotMatch("^(System|Org|SystemProblem)_", text));
                Save(form, $"ht01-system-{language}-{size.Width}");
                for (var tab = 1; tab <= 3; tab++)
                {
                    page.ShowTab(tab);
                    Application.DoEvents();
                    Assert.NotEmpty(page.PlannedText);
                    Save(form, $"ht01-system-{language}-{size.Width}-tab{tab}");
                }
            }

            form.Session.Logout(SignOutReason.Manual);
            page.ShowTab(0);
            Application.DoEvents();
            Save(form, $"ht01-system-{language}-locked");
        }
        finally { form.Close(); }
    });

    private SystemPage CreatePage(out AdminSession session, UiServices? services = null)
    {
        services = (services ?? _demo.Services) with { Errors = _errors };
        session = new AdminSession(services.Auth, _errors);
        var page = new SystemPage(new PageContext(services, session, new AdminGate(session), _ => { }));
        page.Localize();
        return page;
    }

    private static AdminUser SignIn(AdminSession session)
    {
        Assert.Equal(AuthOutcome.Succeeded, Wait(session.LoginAsync(DemoIdentity.DemoLogin, DemoIdentity.DemoPassword, default)).Outcome);
        return session.CurrentUser!;
    }

    private static void Wait(Task task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }

        Assert.True(task.IsCompleted, "Tác vụ chưa hoàn thành sau 20 giây");
        task.GetAwaiter().GetResult();
    }

    private static T Wait<T>(Task<T> task)
    {
        Wait((Task)task);
        return task.GetAwaiter().GetResult();
    }

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));

    private static void Save(Form form, string name)
    {
        var directory = Environment.GetEnvironmentVariable("CMS_UI_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }

    private sealed class DelayedStore : ISystemSettingsStore
    {
        public string Name => "Kho thử";
        public bool FailAfterSave { get; init; }
        public TaskCompletionSource? Pause { get; init; }
        public SystemSettingsState State { get; private set; } = SystemSettingsState.Empty;
        public Task<SystemSettingsState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(State);
        public async Task<SystemSettingsProblem?> SaveAsync(SystemSettingsChanges changes, string actorLogin,
            IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
        {
            if (Pause is not null) await Pause.Task;
            var change = changes.Organization!;
            State = new(new Versioned<OrganizationProfile>(change.Value, change.Revision));
            if (FailAfterSave) throw new IOException("Mất kết nối sau khi ghi");
            return null;
        }
    }
}
