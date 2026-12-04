using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Directory.UseCases;

namespace CmsAlarmNext.Core.Tests;

public sealed class UserAdministrationTests
{
    private const string TempPassword = "Tam-thoi-2026";

    private readonly FakeUserAdminStore _store = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 2, 0, 0, TimeSpan.Zero));
    private readonly long _adminRole;
    private readonly long _managerRole;
    private readonly long _operatorRole;
    private readonly long _root;

    public UserAdministrationTests()
    {
        _adminRole = _store.AddRole("Quản trị", isSystem: true);
        _managerRole = _store.AddRole("Quản lý người dùng", permissions: [Permissions.UsersManage]);
        _operatorRole = _store.AddRole("Trực ban", permissions: [Permissions.ArmingControl]);
        _root = _store.AddUser("root", _adminRole);
    }

    private UserAdministrationService Service => new(_store, _hasher, _time);

    private static UserAdminActor As(string login) => new(login, AccessChannel.ServerConsole);

    private UserAdminActor Root => As("root");

    // ───────────────────────────── Quyền người thao tác

    [Fact]
    public async Task Actor_without_users_manage_is_denied_in_the_core_and_nothing_is_hashed_or_written()
    {
        var target = _store.AddUser("op1", _operatorRole);
        _store.AddUser("op2", _operatorRole);
        var actor = As("op2");

        var create = await Service.CreateUserAsync(actor, new UserDraft("new1", "", []), TempPassword, CancellationToken.None);
        var disable = await Service.SetUserDisabledAsync(actor, target, true, CancellationToken.None);
        var reset = await Service.ResetPasswordAsync(actor, target, TempPassword, CancellationToken.None);
        var role = await Service.SaveRoleAsync(actor, null, new RoleDraft("X", null, []), CancellationToken.None);

        Assert.All([create, disable, reset, role], r => Assert.Equal(UserAdminProblem.AccessDenied, r.Problem));
        Assert.Equal(0, _hasher.HashCalls);
        Assert.Empty(_store.Audits);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public async Task Disabled_or_unknown_actor_is_denied()
    {
        var manager = _store.AddUser("manager", _managerRole);
        _store.User(manager).IsDisabled = true;

        var disabled = await Service.UnlockUserAsync(As("manager"), _root, CancellationToken.None);
        var unknown = await Service.UnlockUserAsync(As("ghost"), _root, CancellationToken.None);

        Assert.Equal(UserAdminProblem.AccessDenied, disabled.Problem);
        Assert.Equal(UserAdminProblem.AccessDenied, unknown.Problem);
    }

    [Fact]
    public async Task Permission_is_read_again_from_the_store_not_from_the_session()
    {
        var manager = _store.AddUser("manager", _managerRole);
        _store.User(manager).RoleIds.Clear();   // nơi khác vừa bỏ vai trò — phiên giao diện của người này vẫn còn

        var result = await Service.CreateUserAsync(As("MANAGER"), new UserDraft("new1", "", []), TempPassword, CancellationToken.None);

        Assert.Equal(UserAdminProblem.AccessDenied, result.Problem);
    }

    // ───────────────────────────── Tạo người dùng

    [Fact]
    public async Task Created_user_must_change_password_and_audit_has_no_password()
    {
        var result = await Service.CreateUserAsync(Root, new UserDraft("  TrucBan1 ", "  Trực ban ca 1 ", [_operatorRole]), TempPassword,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        var user = Assert.Single(_store.Users, u => u.Login == "TrucBan1");
        Assert.Equal("Trực ban ca 1", user.DisplayName);
        Assert.True(user.MustChangePassword);
        Assert.Equal(_hasher.Hash(TempPassword), user.PasswordHash);
        Assert.Equal([_operatorRole], user.RoleIds);
        var audit = Assert.Single(_store.Audits);
        Assert.Same(audit, result.Audit);
        Assert.Equal(IdentityAuditActions.UserCreated, audit.Action);
        Assert.Equal("root", audit.ActorLogin);
        Assert.Equal("TrucBan1", audit.Target);
        Assert.Equal(_time.Now, audit.OccurredAt);
        Assert.Contains("Trực ban", audit.Detail, StringComparison.Ordinal);
        AssertNoPassword(TempPassword);
    }

    [Fact]
    public async Task Empty_display_name_falls_back_to_the_login()
    {
        await Service.CreateUserAsync(Root, new UserDraft("op9", "   ", []), TempPassword, CancellationToken.None);

        Assert.Equal("op9", Assert.Single(_store.Users, u => u.Login == "op9").DisplayName);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("có dấu")]
    [InlineData("a b c")]
    [InlineData("user#1")]
    [InlineData("")]
    public async Task Invalid_login_is_rejected(string login)
    {
        var result = await Service.CreateUserAsync(Root, new UserDraft(login, "", []), TempPassword, CancellationToken.None);

        Assert.Equal(UserAdminProblem.LoginInvalid, result.Problem);
    }

    [Fact]
    public async Task Login_that_differs_only_in_case_is_taken()
    {
        var result = await Service.CreateUserAsync(Root, new UserDraft("ROOT", "", []), TempPassword, CancellationToken.None);

        Assert.Equal(UserAdminProblem.LoginTaken, result.Problem);
        Assert.Single(_store.Users);
    }

    [Fact]
    public async Task Password_policy_is_checked_against_the_new_login()
    {
        var result = await Service.CreateUserAsync(Root, new UserDraft("abc12345", "", []), "abc12345", CancellationToken.None);

        Assert.Equal(UserAdminProblem.PasswordPolicy, result.Problem);
        Assert.Contains(PasswordRuleViolation.SameAsLogin, result.Violations);
        Assert.Equal(0, _hasher.HashCalls);
    }

    [Fact]
    public async Task Unknown_role_is_rejected()
    {
        var result = await Service.CreateUserAsync(Root, new UserDraft("op1", "", [999]), TempPassword, CancellationToken.None);

        Assert.Equal(UserAdminProblem.RoleNotFound, result.Problem);
    }

    // ───────────────────────────── Tài khoản Quản trị chỉ Quản trị thao tác

    [Fact]
    public async Task User_manager_who_is_not_administrator_cannot_touch_administrators()
    {
        _store.AddUser("manager", _managerRole);
        var manager = As("manager");

        var grant = await Service.CreateUserAsync(manager, new UserDraft("boss2", "", [_adminRole]), TempPassword, CancellationToken.None);
        var reset = await Service.ResetPasswordAsync(manager, _root, TempPassword, CancellationToken.None);
        var disable = await Service.SetUserDisabledAsync(manager, _root, true, CancellationToken.None);
        var delete = await Service.DeleteUserAsync(manager, _root, CancellationToken.None);
        var edit = await Service.UpdateUserAsync(manager, _root, new UserDraft("", "x", [_operatorRole]), CancellationToken.None);

        Assert.All([grant, reset, disable, delete, edit], r => Assert.Equal(UserAdminProblem.AdministratorOnly, r.Problem));
        Assert.Empty(_store.Audits);
    }

    [Fact]
    public async Task User_manager_can_manage_ordinary_users()
    {
        _store.AddUser("manager", _managerRole);
        var op = _store.AddUser("op1", _operatorRole);
        var manager = As("manager");

        var create = await Service.CreateUserAsync(manager, new UserDraft("op2", "", [_operatorRole]), TempPassword, CancellationToken.None);
        var disable = await Service.SetUserDisabledAsync(manager, op, true, CancellationToken.None);
        var reset = await Service.ResetPasswordAsync(manager, op, TempPassword, CancellationToken.None);

        Assert.All([create, disable, reset], r => Assert.True(r.Succeeded));
    }

    // ───────────────────────────── Luôn còn một quản trị hoạt động; không tự khoá mình

    [Fact]
    public async Task Cannot_disable_or_delete_yourself()
    {
        var disable = await Service.SetUserDisabledAsync(Root, _root, true, CancellationToken.None);
        var delete = await Service.DeleteUserAsync(Root, _root, CancellationToken.None);

        Assert.Equal(UserAdminProblem.CannotDisableSelf, disable.Problem);
        Assert.Equal(UserAdminProblem.CannotDeleteSelf, delete.Problem);
        Assert.False(_store.User(_root).IsDisabled);
    }

    [Fact]
    public async Task Last_active_administrator_cannot_drop_the_administrator_role()
    {
        // root còn quyền users.manage qua vai trò khác ⇒ không phải lỗi "tự khoá", mà là mất quản trị cuối
        _store.User(_root).RoleIds.Add(_managerRole);
        var boss = _store.AddUser("boss", _adminRole);
        Assert.True((await Service.SetUserDisabledAsync(Root, boss, true, CancellationToken.None)).Succeeded);

        var result = await Service.UpdateUserAsync(Root, _root, new UserDraft("", "root", [_managerRole]), CancellationToken.None);

        Assert.Equal(UserAdminProblem.LastAdministrator, result.Problem);
        Assert.Contains(_adminRole, _store.User(_root).RoleIds);
    }

    [Fact]
    public async Task Administrator_role_can_be_dropped_while_another_administrator_is_active()
    {
        _store.User(_root).RoleIds.Add(_managerRole);
        _store.AddUser("boss", _adminRole);

        var result = await Service.UpdateUserAsync(Root, _root, new UserDraft("", "root", [_managerRole]), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal([_managerRole], _store.User(_root).RoleIds);
    }

    [Fact]
    public async Task Locked_out_administrator_still_counts_as_active()
    {
        _store.User(_root).RoleIds.Add(_managerRole);
        var boss = _store.AddUser("boss", _adminRole);
        _store.User(boss).LockoutEnd = _time.Now.AddMinutes(10);

        var result = await Service.UpdateUserAsync(Root, _root, new UserDraft("", "root", [_managerRole]), CancellationToken.None);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Cannot_remove_your_own_users_manage_permission()
    {
        var manager = _store.AddUser("manager", _managerRole);

        var ownRoles = await Service.UpdateUserAsync(As("manager"), manager, new UserDraft("", "manager", [_operatorRole]), CancellationToken.None);
        var ownRole = await Service.SaveRoleAsync(As("manager"), _managerRole, new RoleDraft("Quản lý người dùng", null, [Permissions.ArmingControl]),
            CancellationToken.None);

        Assert.Equal(UserAdminProblem.CannotRemoveOwnAccess, ownRoles.Problem);
        Assert.Equal(UserAdminProblem.CannotRemoveOwnAccess, ownRole.Problem);
        Assert.Equal([Permissions.UsersManage], _store.Role(_managerRole).Permissions);
    }

    [Fact]
    public async Task Deleting_a_user_removes_it_and_keeps_the_login_in_the_audit()
    {
        var op = _store.AddUser("op1", _operatorRole);

        var result = await Service.DeleteUserAsync(Root, op, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.DoesNotContain(_store.Users, u => u.Id == op);
        var audit = Assert.Single(_store.Audits);
        Assert.Equal(IdentityAuditActions.UserDeleted, audit.Action);
        Assert.Equal("op1", audit.Target);
    }

    // ───────────────────────────── Sửa, vô hiệu, mật khẩu, mở khoá

    [Fact]
    public async Task Update_changes_display_name_and_roles_but_never_the_login()
    {
        var op = _store.AddUser("op1", _operatorRole);

        var result = await Service.UpdateUserAsync(Root, op, new UserDraft("hacked", "Ca đêm", [_operatorRole, _managerRole]), CancellationToken.None);

        Assert.True(result.Succeeded);
        var user = _store.User(op);
        Assert.Equal("op1", user.Login);
        Assert.Equal("Ca đêm", user.DisplayName);
        Assert.Equal([_operatorRole, _managerRole], user.RoleIds);
        Assert.Contains("Trực ban → Trực ban, Quản lý người dùng", Assert.Single(_store.Audits).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Same_values_write_nothing()
    {
        var op = _store.AddUser("op1", _operatorRole);

        var update = await Service.UpdateUserAsync(Root, op, new UserDraft("", "op1", [_operatorRole]), CancellationToken.None);
        var enable = await Service.SetUserDisabledAsync(Root, op, false, CancellationToken.None);
        var role = await Service.SaveRoleAsync(Root, _operatorRole, new RoleDraft("Trực ban", null, [Permissions.ArmingControl]), CancellationToken.None);

        Assert.All([update, enable, role], r => Assert.True(r.Succeeded));
        Assert.Equal(0, _store.Writes);
        Assert.Empty(_store.Audits);
    }

    [Fact]
    public async Task Disable_then_enable_is_audited()
    {
        var op = _store.AddUser("op1", _operatorRole);

        await Service.SetUserDisabledAsync(Root, op, true, CancellationToken.None);
        Assert.True(_store.User(op).IsDisabled);
        await Service.SetUserDisabledAsync(Root, op, false, CancellationToken.None);

        Assert.False(_store.User(op).IsDisabled);
        Assert.Equal([IdentityAuditActions.UserDisabled, IdentityAuditActions.UserEnabled], _store.Audits.Select(a => a.Action));
    }

    [Fact]
    public async Task Reset_password_forces_change_and_unlocks()
    {
        var op = _store.AddUser("op1", _operatorRole);
        var user = _store.User(op);
        (user.FailedLoginCount, user.LockoutEnd) = (3, _time.Now.AddMinutes(5));

        var result = await Service.ResetPasswordAsync(Root, op, TempPassword, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(_hasher.Hash(TempPassword), user.PasswordHash);
        Assert.True(user.MustChangePassword);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutEnd);
        Assert.Equal(IdentityAuditActions.UserPasswordReset, Assert.Single(_store.Audits).Action);
        AssertNoPassword(TempPassword);
    }

    [Fact]
    public async Task Reset_password_checks_the_policy_against_the_target_login()
    {
        var op = _store.AddUser("op12345a", _operatorRole);

        var result = await Service.ResetPasswordAsync(Root, op, "OP12345A", CancellationToken.None);

        Assert.Equal(UserAdminProblem.PasswordPolicy, result.Problem);
        Assert.Contains(PasswordRuleViolation.SameAsLogin, result.Violations);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public async Task Unlock_clears_the_lockout()
    {
        var op = _store.AddUser("op1", _operatorRole);
        var user = _store.User(op);
        (user.FailedLoginCount, user.LockoutEnd) = (0, _time.Now.AddMinutes(5));

        var result = await Service.UnlockUserAsync(Root, op, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Null(user.LockoutEnd);
        Assert.Equal(IdentityAuditActions.UserUnlocked, Assert.Single(_store.Audits).Action);
    }

    [Fact]
    public async Task Missing_user_is_reported()
    {
        var result = await Service.SetUserDisabledAsync(Root, 999, true, CancellationToken.None);

        Assert.Equal(UserAdminProblem.UserNotFound, result.Problem);
    }

    // ───────────────────────────── Vai trò

    [Fact]
    public async Task Role_is_created_with_permissions_in_catalog_order()
    {
        var result = await Service.SaveRoleAsync(Root, null,
            new RoleDraft(" Kỹ thuật ", "  Lắp đặt  ", [Permissions.CamerasManage, Permissions.DevicesManage, Permissions.DevicesManage]), CancellationToken.None);

        Assert.True(result.Succeeded);
        var role = Assert.Single(_store.Roles, r => r.Name == "Kỹ thuật");
        Assert.Equal("Lắp đặt", role.Description);
        Assert.Equal([Permissions.DevicesManage, Permissions.CamerasManage], role.Permissions);
        Assert.Equal(IdentityAuditActions.RoleCreated, Assert.Single(_store.Audits).Action);
    }

    [Theory]
    [InlineData("trực ban")]
    [InlineData("QUẢN TRỊ")]
    public async Task Role_name_must_be_unique_ignoring_case(string name)
    {
        var result = await Service.SaveRoleAsync(Root, null, new RoleDraft(name, null, []), CancellationToken.None);

        Assert.Equal(UserAdminProblem.RoleNameTaken, result.Problem);
    }

    [Fact]
    public async Task Role_with_unknown_permission_is_rejected()
    {
        var result = await Service.SaveRoleAsync(Root, null, new RoleDraft("X", null, ["everything"]), CancellationToken.None);

        Assert.Equal(UserAdminProblem.UnknownPermission, result.Problem);
    }

    [Fact]
    public async Task Role_name_is_required()
    {
        var result = await Service.SaveRoleAsync(Root, null, new RoleDraft("  ", null, []), CancellationToken.None);

        Assert.Equal(UserAdminProblem.RoleNameRequired, result.Problem);
    }

    [Fact]
    public async Task Administrator_role_is_read_only()
    {
        var edit = await Service.SaveRoleAsync(Root, _adminRole, new RoleDraft("Admin", null, []), CancellationToken.None);
        var delete = await Service.DeleteRoleAsync(Root, _adminRole, CancellationToken.None);

        Assert.Equal(UserAdminProblem.SystemRoleReadOnly, edit.Problem);
        Assert.Equal(UserAdminProblem.SystemRoleReadOnly, delete.Problem);
    }

    [Fact]
    public async Task Role_in_use_cannot_be_deleted_and_reports_the_user_count()
    {
        _store.AddUser("op1", _operatorRole);
        _store.AddUser("op2", _operatorRole);

        var result = await Service.DeleteRoleAsync(Root, _operatorRole, CancellationToken.None);

        Assert.Equal(UserAdminProblem.RoleInUse, result.Problem);
        Assert.Equal(2, result.UsersInRole);
        Assert.Contains(_store.Roles, r => r.Id == _operatorRole);
    }

    [Fact]
    public async Task Unused_role_is_deleted()
    {
        var result = await Service.DeleteRoleAsync(Root, _operatorRole, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.DoesNotContain(_store.Roles, r => r.Id == _operatorRole);
        Assert.Equal(IdentityAuditActions.RoleDeleted, Assert.Single(_store.Audits).Action);
    }

    [Fact]
    public async Task Role_update_is_audited_with_the_permission_change()
    {
        var result = await Service.SaveRoleAsync(Root, _operatorRole,
            new RoleDraft("Trực ban", "Ca ngày", [Permissions.ArmingControl, Permissions.MapEdit]), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal([Permissions.ArmingControl, Permissions.MapEdit], _store.Role(_operatorRole).Permissions);
        Assert.Equal("Ca ngày", _store.Role(_operatorRole).Description);
        Assert.Contains("arming.control → arming.control, map.edit", Assert.Single(_store.Audits).Detail, StringComparison.Ordinal);
    }

    // ───────────────────────────── Lỗi lưu trữ

    [Fact]
    public async Task Store_failure_is_thrown_not_reported_as_success()
    {
        var op = _store.AddUser("op1", _operatorRole);
        _store.ThrowOnExecute = new InvalidOperationException("mất kết nối");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service.SetUserDisabledAsync(Root, op, true, CancellationToken.None));
        Assert.False(_store.User(op).IsDisabled);
    }

    private void AssertNoPassword(string password) =>
        Assert.DoesNotContain(_store.Audits, a => (a.Detail ?? string.Empty).Contains(password, StringComparison.Ordinal)
            || (a.Target ?? string.Empty).Contains(password, StringComparison.Ordinal));
}

/// <summary>Kho trong bộ nhớ theo hợp đồng <see cref="IUserAdminStore"/>: một thao tác một lúc, áp đúng thay đổi đã quyết, ghi nhật ký cùng lúc.</summary>
internal sealed class FakeUserAdminStore : IUserAdminStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _nextUserId = 1;
    private long _nextRoleId = 1;

    public List<StoredUser> Users { get; } = [];

    public List<StoredRole> Roles { get; } = [];

    public List<AuditRecord> Audits { get; } = [];

    public int Writes { get; private set; }

    public Exception? ThrowOnExecute { get; set; }

    public sealed class StoredUser
    {
        public long Id { get; init; }

        public required string Login { get; init; }

        public required string DisplayName { get; set; }

        public string PasswordHash { get; set; } = "fake$2$old";

        public bool IsDisabled { get; set; }

        public bool MustChangePassword { get; set; }

        public int FailedLoginCount { get; set; }

        public DateTimeOffset? LockoutEnd { get; set; }

        public List<long> RoleIds { get; } = [];
    }

    public sealed class StoredRole
    {
        public long Id { get; init; }

        public required string Name { get; set; }

        public string? Description { get; set; }

        public bool IsSystem { get; init; }

        public List<string> Permissions { get; } = [];
    }

    public long AddRole(string name, bool isSystem = false, string[]? permissions = null)
    {
        var role = new StoredRole { Id = _nextRoleId++, Name = name, IsSystem = isSystem };
        role.Permissions.AddRange(permissions ?? []);
        Roles.Add(role);
        return role.Id;
    }

    public long AddUser(string login, params long[] roleIds)
    {
        var user = new StoredUser { Id = _nextUserId++, Login = login, DisplayName = login };
        user.RoleIds.AddRange(roleIds);
        Users.Add(user);
        return user.Id;
    }

    public StoredUser User(long id) => Users.Single(u => u.Id == id);

    public StoredRole Role(long id) => Roles.Single(r => r.Id == id);

    public Task<UserDirectory> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Snapshot());

    public async Task<UserAdminDecision> ExecuteAsync(Func<UserDirectory, UserAdminDecision> decide, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (ThrowOnExecute is not null)
            {
                throw ThrowOnExecute;
            }

            var decision = decide(Snapshot());
            if (decision.Problem is not null || decision.Change is null)
            {
                return decision;
            }

            Apply(decision.Change);
            Writes++;
            if (decision.Audit is { } audit)
            {
                Audits.Add(audit);
            }

            return decision;
        }
        finally
        {
            _gate.Release();
        }
    }

    private UserDirectory Snapshot() => new(
        [.. Users.Select(u => new UserSummary(u.Id, u.Login, u.DisplayName, u.IsDisabled, u.MustChangePassword, u.LockoutEnd, null, [.. u.RoleIds]))],
        [.. Roles.Select(r => new RoleSummary(r.Id, r.Name, r.Description, r.IsSystem, [.. r.Permissions]))]);

    private void Apply(UserAdminChange change)
    {
        switch (change)
        {
            case CreateUserChange c:
                var created = new StoredUser
                {
                    Id = _nextUserId++, Login = c.Login, DisplayName = c.DisplayName, PasswordHash = c.PasswordHash, MustChangePassword = true,
                };
                created.RoleIds.AddRange(c.RoleIds);
                Users.Add(created);
                break;
            case UpdateUserChange c:
                var updated = User(c.UserId);
                updated.DisplayName = c.DisplayName;
                updated.RoleIds.Clear();
                updated.RoleIds.AddRange(c.RoleIds);
                break;
            case SetUserDisabledChange c:
                User(c.UserId).IsDisabled = c.IsDisabled;
                break;
            case ResetPasswordChange c:
                var reset = User(c.UserId);
                (reset.PasswordHash, reset.MustChangePassword, reset.FailedLoginCount, reset.LockoutEnd) = (c.PasswordHash, true, 0, null);
                break;
            case UnlockUserChange c:
                (User(c.UserId).FailedLoginCount, User(c.UserId).LockoutEnd) = (0, null);
                break;
            case DeleteUserChange c:
                Users.RemoveAll(u => u.Id == c.UserId);
                break;
            case CreateRoleChange c:
                var role = new StoredRole { Id = _nextRoleId++, Name = c.Name, Description = c.Description };
                role.Permissions.AddRange(c.Permissions);
                Roles.Add(role);
                break;
            case UpdateRoleChange c:
                var edited = Role(c.RoleId);
                (edited.Name, edited.Description) = (c.Name, c.Description);
                edited.Permissions.Clear();
                edited.Permissions.AddRange(c.Permissions);
                break;
            case DeleteRoleChange c:
                Roles.RemoveAll(r => r.Id == c.RoleId);
                break;
            default:
                throw new InvalidOperationException($"Thay đổi chưa hỗ trợ: {change.GetType().Name}");
        }
    }
}
