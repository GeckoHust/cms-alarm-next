using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// DN-02: trang Người dùng trên bản mẫu (lõi thật, kho trong bộ nhớ — không CSDL, không thiết bị). Người tạo ra đăng nhập được, quyền theo vai trò.
/// Ảnh harness: đặt <c>CMS_UI_PREVIEW_DIR</c> để lưu ảnh trang và hộp thoại.
/// </summary>
public sealed class UsersPageTests : IDisposable
{
    private const string TempPassword = "Tam12345x";
    private readonly RecordingErrorReporter _errors = new();
    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;

    public UsersPageTests()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);
    }

    private IUserCatalog Catalog => _demo.Services.Users;

    public void Dispose()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo.Dispose();
        _temp.Dispose();
        Assert.Empty(_errors.Reports);
    }

    [Fact]
    public void List_stays_empty_until_signed_in_with_users_manage() => Sta.Run(() =>
    {
        var (page, session) = CreatePage();
        Assert.True(page.IsLocked);
        // Chưa đăng nhập: không có chữ / nút đăng nhập trong trang (đăng nhập ở thanh tiêu đề)
        Assert.Empty(page.LockedText);
        Assert.Empty(page.Users.VisibleUsers);
        Assert.Equal(0, page.Users.Grid.RowCount);
        Assert.Empty(page.Roles.VisibleRoles);

        // Đăng nhập được nhưng không có users.manage (vai trò mẫu "Trực ban"): vẫn khoá, không nạp danh sách
        var admin = SignIn(session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);
        var operatorRole = RoleId(DemoIdentity.SampleRoleName);
        CreateUser(admin, "tb1", "Trực ban 1", operatorRole);
        session.Logout(SignOutReason.Manual);
        SignInFirstTime(session, "tb1");
        page.Poll();
        Assert.True(page.IsLocked);
        Assert.Equal(UiText.Format("Users_Denied", "Trực ban 1"), page.LockedText);
        Assert.Empty(page.Users.VisibleUsers);
        Assert.Empty(page.Roles.VisibleRoles);
        page.Close();
    });

    [Fact]
    public void Administrator_sees_users_and_roles() => Sta.Run(() =>
    {
        var (page, session) = CreatePage();
        SignIn(session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);
        Wait(page.RefreshAsync());

        Assert.False(page.IsLocked);
        var admin = Assert.Single(page.Users.VisibleUsers);
        Assert.Equal(DemoIdentity.DemoLogin, admin.Login);
        Assert.Equal(1, page.Users.Grid.RowCount);
        Assert.Equal(new[] { DefaultAdministrator.SystemRoleName, DemoIdentity.SampleRoleName }, page.Roles.VisibleRoles.Select(r => r.Name));
        Assert.Equal(UiText.Get("Roles_All"), UserFormat.PermissionCount(page.Roles.VisibleRoles[0]));
        Assert.Equal($"2 / {Permissions.All.Count}", UserFormat.PermissionCount(page.Roles.VisibleRoles[1]));
        Assert.StartsWith(UiText.Format("Users_Status", 1, 1, 1), page.Users.StatusText, StringComparison.Ordinal);

        // Đăng xuất: danh sách rời khỏi control ngay
        session.Logout(SignOutReason.Manual);
        Assert.True(page.IsLocked);
        Assert.Empty(page.Users.VisibleUsers);
        Assert.Equal(0, page.Users.Grid.RowCount);
        page.Close();
    });

    [Fact]
    public void New_user_must_change_password_then_gets_only_the_role_permissions() => Sta.Run(() =>
    {
        var (_, session) = CreatePage();
        var admin = SignIn(session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);

        using (var roleDialog = new RoleEditorDialog(null, draft => Catalog.SaveRoleAsync(null, draft, admin, CancellationToken.None), _errors))
        {
            roleDialog.Fill("Kỹ thuật", "Chỉ quản lý thiết bị", [Permissions.DevicesManage]);
            Wait(roleDialog.SaveAsync());
            Assert.Equal(string.Empty, roleDialog.ProblemText);
            Assert.Equal(DialogResult.OK, roleDialog.DialogResult);
        }

        var role = Catalog.Directory.Roles.Single(r => r.Name == "Kỹ thuật");
        Assert.Equal(new[] { Permissions.DevicesManage }, role.Permissions);

        using (var userDialog = new UserEditorDialog(null, Catalog.Directory,
            (draft, password) => Catalog.CreateUserAsync(draft, password!, admin, CancellationToken.None), _errors))
        {
            userDialog.Fill("kythuat", "Kỹ thuật viên", TempPassword, TempPassword, [role.Id]);
            Wait(userDialog.SaveAsync());
            Assert.Equal(string.Empty, userDialog.ProblemText);
            Assert.Equal(DialogResult.OK, userDialog.DialogResult);
            Assert.Equal(string.Empty, userDialog.PasswordText);
        }

        var created = Catalog.Directory.Users.Single(u => u.Login == "kythuat");
        Assert.True(created.MustChangePassword);
        Assert.Equal(new[] { role.Id }, created.RoleIds);

        var auth = _demo.Services.Auth;
        Assert.Equal(AuthOutcome.PasswordChangeRequired, Wait(auth.AuthenticateAsync("kythuat", TempPassword, CancellationToken.None)).Outcome);
        Assert.Equal(PasswordChangeOutcome.Succeeded, Wait(auth.ChangePasswordAsync("kythuat", TempPassword, "Moi98765x", CancellationToken.None)).Outcome);
        var signedIn = Wait(auth.AuthenticateAsync("kythuat", "Moi98765x", CancellationToken.None));
        Assert.Equal(AuthOutcome.Succeeded, signedIn.Outcome);
        Assert.True(UiOperation.DeviceEdit.IsAllowedFor(signedIn.User));
        Assert.False(UiOperation.RuleEdit.IsAllowedFor(signedIn.User));
        Assert.False(UiOperation.UserEdit.IsAllowedFor(signedIn.User));
        Assert.False(UiOperation.Exit.IsAllowedFor(signedIn.User));
    });

    [Fact]
    public void Password_mismatch_and_policy_are_shown_and_the_boxes_cleared() => Sta.Run(() =>
    {
        var (_, session) = CreatePage();
        var admin = SignIn(session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);
        Wait(Catalog.RefreshAsync());
        var calls = 0;
        using var dialog = new UserEditorDialog(null, Catalog.Directory, (draft, password) =>
        {
            calls++;
            return Catalog.CreateUserAsync(draft, password!, admin, CancellationToken.None);
        }, _errors);

        dialog.Fill("nv1", string.Empty, TempPassword, TempPassword + "x", []);
        Wait(dialog.SaveAsync());
        Assert.Equal(0, calls);
        Assert.Equal(UiText.Get("Pwd_Mismatch"), dialog.ProblemText);
        Assert.Equal(string.Empty, dialog.PasswordText);

        dialog.Fill("nv1", string.Empty, "ngan1", "ngan1", []);
        Wait(dialog.SaveAsync());
        Assert.Equal(1, calls);
        Assert.Contains(UiText.Format("Pwd_Rule_TooShort", PasswordPolicy.MinLength), dialog.ProblemText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, dialog.PasswordText);
        Assert.NotEqual(DialogResult.OK, dialog.DialogResult);
        Assert.DoesNotContain(Catalog.Directory.Users, u => u.Login == "nv1");

        // Tên đăng nhập sai luật: lý do có giới hạn độ dài
        dialog.Fill("a b", string.Empty, TempPassword, TempPassword, []);
        Wait(dialog.SaveAsync());
        Assert.Equal(UiText.Format("UserProblem_LoginInvalid", UserAdminRules.LoginMinLength, UserAdminRules.LoginMaxLength), dialog.ProblemText);
    });

    [Fact]
    public void Disable_enable_unlock_and_delete_from_the_list() => Sta.Run(() =>
    {
        var (page, session) = CreatePage();
        var admin = SignIn(session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);
        CreateUser(admin, "tb1", "Trực ban 1", RoleId(DemoIdentity.SampleRoleName));
        Wait(page.RefreshAsync());
        var questions = new List<string>();
        var answer = false;
        page.Users.Confirm = (_, text) =>
        {
            questions.Add(text);
            return answer;
        };

        // Không tự vô hiệu / xoá mình: dòng trạng thái báo, không hỏi
        page.Users.SelectLogin(DemoIdentity.DemoLogin);
        Wait(page.Users.DeleteSelectedAsync());
        Assert.Empty(questions);
        Assert.Contains(UiText.Get("UserProblem_CannotDeleteSelf"), page.Users.StatusText, StringComparison.Ordinal);
        answer = true;
        Wait(page.Users.SetDisabledAsync(true));
        Assert.Contains(UiText.Get("UserProblem_CannotDisableSelf"), page.Users.StatusText, StringComparison.Ordinal);
        Assert.False(User(DemoIdentity.DemoLogin).IsDisabled);

        // Vô hiệu hoá có hỏi; trả lời "không" ⇒ không đổi
        page.Users.SelectLogin("tb1");
        answer = false;
        questions.Clear();
        Wait(page.Users.SetDisabledAsync(true));
        Assert.Equal(new[] { UiText.Format("Users_DisableConfirm", "tb1") }, questions);
        Assert.False(User("tb1").IsDisabled);
        answer = true;
        Wait(page.Users.SetDisabledAsync(true));
        Assert.True(User("tb1").IsDisabled);
        Assert.True(page.Users.VisibleUsers.Single(u => u.Login == "tb1").IsDisabled);
        Assert.Equal(UiText.Get("UserState_Disabled"), UserFormat.State(page.Users.VisibleUsers.Single(u => u.Login == "tb1"), DateTimeOffset.UtcNow));
        var disabledLogin = Wait(_demo.Services.Auth.AuthenticateAsync("tb1", TempPassword, CancellationToken.None)).Outcome;
        Assert.NotEqual(AuthOutcome.Succeeded, disabledLogin);
        Assert.NotEqual(AuthOutcome.PasswordChangeRequired, disabledLogin);
        Wait(page.Users.SetDisabledAsync(false));
        Assert.False(User("tb1").IsDisabled);

        // Sai mật khẩu nhiều lần ⇒ tạm khoá ⇒ mở khoá từ trang
        for (var i = 0; i < 20 && User("tb1").LockoutEnd is null; i++)
        {
            Wait(_demo.Services.Auth.AuthenticateAsync("tb1", "sai-mat-khau", CancellationToken.None));
            Wait(Catalog.RefreshAsync());
        }

        page.Poll();
        var locked = page.Users.VisibleUsers.Single(u => u.Login == "tb1");
        Assert.True(UserFormat.IsLocked(locked, DateTimeOffset.UtcNow));
        Assert.StartsWith(UiText.Format("UserState_Locked", string.Empty), UserFormat.State(locked, DateTimeOffset.UtcNow), StringComparison.Ordinal);
        Wait(page.Users.UnlockAsync());
        Assert.Null(User("tb1").LockoutEnd);

        // Xoá hẳn (có hỏi)
        questions.Clear();
        Wait(page.Users.DeleteSelectedAsync());
        Assert.Equal(new[] { UiText.Format("Users_DeleteConfirm", "tb1") }, questions);
        Assert.DoesNotContain(Catalog.Directory.Users, u => u.Login == "tb1");
        Assert.DoesNotContain(page.Users.VisibleUsers, u => u.Login == "tb1");
        page.Close();
    });

    [Fact]
    public void Roles_in_use_or_system_are_not_deleted() => Sta.Run(() =>
    {
        var (page, session) = CreatePage();
        var admin = SignIn(session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);
        var operatorRole = RoleId(DemoIdentity.SampleRoleName);
        CreateUser(admin, "tb1", "Trực ban 1", operatorRole);
        Wait(Catalog.SaveRoleAsync(null, new RoleDraft("Tạm", null, [Permissions.MapEdit]), admin, CancellationToken.None));
        Wait(page.RefreshAsync());
        var asked = 0;
        page.Roles.Confirm = (_, _) =>
        {
            asked++;
            return true;
        };

        page.Roles.SelectRole(RoleId(DefaultAdministrator.SystemRoleName));
        Wait(page.Roles.DeleteSelectedAsync());
        Assert.Contains(UiText.Get("UserProblem_SystemRoleReadOnly"), page.Roles.StatusText, StringComparison.Ordinal);

        page.Roles.SelectRole(operatorRole);
        Wait(page.Roles.DeleteSelectedAsync());
        Assert.Contains(UiText.Format("UserProblem_RoleInUse", 1), page.Roles.StatusText, StringComparison.Ordinal);
        Assert.Equal(0, asked);
        Assert.NotNull(Catalog.Directory.FindRole(operatorRole));

        var unused = RoleId("Tạm");
        page.Roles.SelectRole(unused);
        Wait(page.Roles.DeleteSelectedAsync());
        Assert.Equal(1, asked);
        Assert.Null(Catalog.Directory.FindRole(unused));
        Assert.DoesNotContain(page.Roles.VisibleRoles, r => r.Id == unused);
        page.Close();
    });

    [Fact]
    public void Permission_groups_cover_every_permission_once_with_text()
    {
        var grouped = UserFormat.PermissionGroups.SelectMany(g => g.Permissions).ToList();
        Assert.Equal(grouped.Count, grouped.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(Permissions.All.Order(StringComparer.Ordinal), grouped.Order(StringComparer.Ordinal));

        var keys = UiText.AllKeys();
        var expected = Permissions.All.Select(UserFormat.PermissionKey)
            .Concat(UserFormat.PermissionGroups.Select(g => g.GroupKey))
            .Concat(Enum.GetNames<UserAdminProblem>().Select(n => "UserProblem_" + n));
        Assert.All(expected, k => Assert.Contains(k, keys));

        Sta.Run(() =>
        {
            using var dialog = new RoleEditorDialog(null, _ => null, _errors);
            Assert.Equal(Permissions.All.Order(StringComparer.Ordinal), dialog.OfferedPermissions.Order(StringComparer.Ordinal));
        });
    }

    [Theory]
    [InlineData("vi")]
    [InlineData("en")]
    public void Users_page_and_dialogs_render(string language) => Sta.Run(() =>
    {
        using var form = new PreviewMainForm(_demo.Services)
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, ClientSize = new Size(1280, 800),
        };
        try
        {
            form.Show();
            UiText.SetCulture(UiText.FromLanguageCode(language));
            form.Localize();
            var tabs = (TabControl)All(form).Single(c => c.Name == "tabControl");
            tabs.SelectedTab = tabs.TabPages["tab_" + PageCatalog.Users];
            var page = Assert.Single(form.Pages.OfType<UsersPage>());
            Assert.True(page.IsLocked);
            Save(form, $"dn02-users-locked-{language}");

            var admin = SignIn(form.Session, DemoIdentity.DemoLogin, DemoIdentity.DemoPassword);
            var operatorRole = RoleId(DemoIdentity.SampleRoleName);
            CreateUser(admin, "tb1", "Trực ban ca 1", operatorRole);
            CreateUser(admin, "tb2", "Trực ban ca 2", operatorRole);
            Wait(Catalog.SetDisabledAsync(User("tb2").Id, true, admin, CancellationToken.None));
            CreateUser(admin, "kythuat", "Kỹ thuật", null);
            Wait(page.RefreshAsync());
            Assert.False(page.IsLocked);
            Assert.Equal(4, page.Users.VisibleUsers.Count);
            foreach (var size in new[] { new Size(1024, 700), new Size(1280, 800) })
            {
                form.ClientSize = size;
                page.ShowTab(0);
                Application.DoEvents();
                AssertNoKeys(page);
                Save(form, $"dn02-users-{language}-{size.Width}");
                page.ShowTab(1);
                Application.DoEvents();
                Save(form, $"dn02-roles-{language}-{size.Width}");
            }

            ShowDialog(new UserEditorDialog(null, Catalog.Directory, (_, _) => null, _errors), $"dn02-dlg-user-add-{language}");
            ShowDialog(new UserEditorDialog(User("tb1"), Catalog.Directory, (_, _) => null, _errors), $"dn02-dlg-user-edit-{language}");
            ShowDialog(new ResetPasswordDialog("tb1", _ => null, _errors), $"dn02-dlg-reset-{language}");
            ShowDialog(new RoleEditorDialog(Catalog.Directory.FindRole(operatorRole), _ => null, _errors), $"dn02-dlg-role-{language}");
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    // ───────────────────────────── Hỗ trợ

    private (UsersPage Page, AdminSession Session) CreatePage()
    {
        var session = new AdminSession(_demo.Services.Auth, _errors);
        var page = new UsersPage(new PageContext(_demo.Services, session, new AdminGate(session), _ => { }));
        page.Localize();
        return (page, session);
    }

    private static AdminUser SignIn(AdminSession session, string login, string password)
    {
        var result = Wait(session.LoginAsync(login, password, CancellationToken.None));
        Assert.Equal(AuthOutcome.Succeeded, result.Outcome);
        return session.CurrentUser!;
    }

    /// <summary>Người dùng mới (mật khẩu tạm): đổi mật khẩu rồi đăng nhập.</summary>
    private AdminUser SignInFirstTime(AdminSession session, string login)
    {
        Assert.Equal(AuthOutcome.PasswordChangeRequired, Wait(session.LoginAsync(login, TempPassword, CancellationToken.None)).Outcome);
        Assert.Equal(PasswordChangeOutcome.Succeeded, Wait(session.ChangePasswordAsync(login, TempPassword, "Moi98765x", CancellationToken.None)).Outcome);
        return SignIn(session, login, "Moi98765x");
    }

    private void CreateUser(AdminUser actor, string login, string displayName, long? roleId)
    {
        var result = Wait(Catalog.CreateUserAsync(new UserDraft(login, displayName, roleId is { } id ? [id] : []), TempPassword, actor, CancellationToken.None));
        Assert.True(result.Succeeded, result.Problem?.ToString());
    }

    private long RoleId(string name)
    {
        if (!Catalog.IsLoaded)
        {
            Wait(Catalog.RefreshAsync());
        }

        return Catalog.Directory.Roles.Single(r => r.Name == name).Id;
    }

    private UserSummary User(string login) => Catalog.Directory.Users.Single(u => u.Login == login);

    private static void AssertNoKeys(UsersPage page)
    {
        foreach (var text in All(page).Select(c => c.Text).Append(page.Users.StatusText).Append(page.Roles.StatusText))
        {
            Assert.DoesNotContain("Users_", text, StringComparison.Ordinal);
            Assert.DoesNotContain("UserCol_", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Roles_", text, StringComparison.Ordinal);
        }

        foreach (DataGridViewColumn column in page.Users.Grid.Columns)
        {
            Assert.DoesNotContain("_", column.HeaderText, StringComparison.Ordinal);
        }
    }

    private static void ShowDialog(Form dialog, string name)
    {
        using (dialog)
        {
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-20000, -20000);
            dialog.Show();
            Application.DoEvents();
            Assert.All(All(dialog).Select(c => c.Text), t => Assert.DoesNotMatch("^(User|Role|Perm|Reset)[A-Za-z]*_", t));
            Save(dialog, name);
            dialog.Close();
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
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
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

    private sealed class PreviewMainForm(UiServices services) : MainForm(services)
    {
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            e.Cancel = false;
        }
    }
}
