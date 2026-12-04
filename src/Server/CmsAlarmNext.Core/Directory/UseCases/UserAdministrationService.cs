using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;

namespace CmsAlarmNext.Core.Directory.UseCases;

/// <summary>Người thao tác trên trang Người dùng: chỉ tên đăng nhập — quyền đọc lại từ lưu trữ trong giao dịch, không tin quyền giao diện đang giữ.</summary>
public sealed record UserAdminActor(string Login, AccessChannel Channel);

/// <summary>Kết quả một thao tác quản trị người dùng. <see cref="Audit"/>: dòng nhật ký đã ghi cùng giao dịch (để hiện lên trang Nhật ký thao tác).</summary>
public sealed record UserAdminResult(
    UserAdminProblem? Problem,
    IReadOnlyList<PasswordRuleViolation> Violations,
    int UsersInRole = 0,
    AuditRecord? Audit = null)
{
    public bool Succeeded => Problem is null;

    public static UserAdminResult Rejected(UserAdminProblem problem) => new(problem, []);
}

/// <summary>
/// UseCase trang Người dùng (DN-02): thêm / sửa / vô hiệu / kích hoạt / đặt lại mật khẩu / mở khoá / xoá người dùng; thêm / sửa / xoá vai trò tuỳ chỉnh.
/// Mọi luật xét trên trạng thái mới nhất <b>trong giao dịch có khoá</b> của <see cref="IUserAdminStore.ExecuteAsync"/>: hai thao tác đồng thời không cùng bỏ được
/// hai quản trị cuối. Quyền <c>users.manage</c> của người thao tác đọc lại từ lưu trữ mỗi lần (giao diện chỉ là lớp ngoài).
/// Băm mật khẩu tốn CPU — nơi gọi từ luồng giao diện phải chuyển sang thread pool. Nhật ký không bao giờ chứa mật khẩu.
/// Lỗi lưu trữ ném ra: không biết đã lưu hay chưa — nơi gọi đọc lại danh sách.
/// </summary>
public sealed class UserAdministrationService
{
    private readonly IUserAdminStore _store;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _time;

    public UserAdministrationService(IUserAdminStore store, IPasswordHasher hasher, TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _hasher = hasher ?? throw new ArgumentNullException(nameof(hasher));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public Task<UserDirectory> LoadAsync(CancellationToken cancellationToken) => _store.LoadAsync(cancellationToken);

    /// <summary>Tạo người dùng với mật khẩu tạm do quản trị gõ; người dùng phải đổi ở lần đăng nhập đầu.</summary>
    public async Task<UserAdminResult> CreateUserAsync(UserAdminActor actor, UserDraft draft, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(draft);
        var login = draft.Login?.Trim() ?? string.Empty;
        if (!UserAdminRules.IsValidLogin(login))
        {
            return UserAdminResult.Rejected(UserAdminProblem.LoginInvalid);
        }

        var displayName = UserAdminRules.DisplayNameOrLogin(draft.DisplayName, login);
        if (displayName.Length > UserAdminRules.DisplayNameMaxLength)
        {
            return UserAdminResult.Rejected(UserAdminProblem.DisplayNameTooLong);
        }

        var violations = PasswordPolicy.Validate(password, login, null);
        if (violations.Count > 0)
        {
            return new UserAdminResult(UserAdminProblem.PasswordPolicy, violations);
        }

        if (await PrecheckAsync(actor, cancellationToken).ConfigureAwait(false) is { } denied)
        {
            return denied;
        }

        var hash = _hasher.Hash(password!);
        var normalized = LoginName.Normalize(login)!;
        var roleIds = Distinct(draft.RoleIds);
        return await ExecuteAsync(actor, scope =>
        {
            var directory = scope.Directory;
            if (directory.FindByLogin(normalized) is not null)
            {
                return UserAdminDecision.Reject(UserAdminProblem.LoginTaken);
            }

            if (roleIds.Any(id => directory.FindRole(id) is null))
            {
                return UserAdminDecision.Reject(UserAdminProblem.RoleNotFound);
            }

            if (!scope.ActorIsAdministrator && roleIds.Any(id => directory.FindRole(id)!.IsSystem))
            {
                return UserAdminDecision.Reject(UserAdminProblem.AdministratorOnly);
            }

            return UserAdminDecision.Apply(new CreateUserChange(login, normalized, displayName, hash, roleIds),
                scope.Audit(IdentityAuditActions.UserCreated, login,
                    $"Tên hiển thị: {displayName}; vai trò: {RoleNames(directory, roleIds)} — phải đổi mật khẩu ở lần đăng nhập đầu"));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Đổi tên hiển thị và vai trò (<see cref="UserDraft.Login"/> bị bỏ qua — tên đăng nhập không đổi).</summary>
    public Task<UserAdminResult> UpdateUserAsync(UserAdminActor actor, long userId, UserDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(draft);
        var roleIds = Distinct(draft.RoleIds);
        return ExecuteAsync(actor, scope =>
        {
            var directory = scope.Directory;
            if (directory.FindUser(userId) is not { } target)
            {
                return UserAdminDecision.Reject(UserAdminProblem.UserNotFound);
            }

            var displayName = UserAdminRules.DisplayNameOrLogin(draft.DisplayName, target.Login);
            if (displayName.Length > UserAdminRules.DisplayNameMaxLength)
            {
                return UserAdminDecision.Reject(UserAdminProblem.DisplayNameTooLong);
            }

            if (roleIds.Any(id => directory.FindRole(id) is null))
            {
                return UserAdminDecision.Reject(UserAdminProblem.RoleNotFound);
            }

            var grantsAdministrator = roleIds.Any(id => directory.FindRole(id)!.IsSystem);
            if (!scope.ActorIsAdministrator && (directory.IsAdministrator(target) || grantsAdministrator))
            {
                return UserAdminDecision.Reject(UserAdminProblem.AdministratorOnly);
            }

            var sameRoles = target.RoleIds.Order().SequenceEqual(roleIds.Order());
            if (sameRoles && string.Equals(displayName, target.DisplayName, StringComparison.Ordinal))
            {
                return UserAdminDecision.NoChange;
            }

            var updated = target with { DisplayName = displayName, RoleIds = roleIds };
            var after = Replace(directory, updated);
            if (target.Id == scope.Actor.Id && !after.PermissionsOf(updated).Has(Permissions.UsersManage))
            {
                return UserAdminDecision.Reject(UserAdminProblem.CannotRemoveOwnAccess);
            }

            if (LosesLastAdministrator(directory, after))
            {
                return UserAdminDecision.Reject(UserAdminProblem.LastAdministrator);
            }

            var changes = new List<string>();
            if (!string.Equals(displayName, target.DisplayName, StringComparison.Ordinal))
            {
                changes.Add($"Tên hiển thị: {target.DisplayName} → {displayName}");
            }

            if (!sameRoles)
            {
                changes.Add($"Vai trò: {RoleNames(directory, target.RoleIds)} → {RoleNames(directory, roleIds)}");
            }

            return UserAdminDecision.Apply(new UpdateUserChange(target.Id, displayName, roleIds),
                scope.Audit(IdentityAuditActions.UserUpdated, target.Login, string.Join("; ", changes)));
        }, cancellationToken);
    }

    /// <summary>Vô hiệu hoá / kích hoạt lại. Phiên đang mở của người đó giữ tới khi đăng xuất (kế hoạch đăng nhập mục 8).</summary>
    public Task<UserAdminResult> SetUserDisabledAsync(UserAdminActor actor, long userId, bool disabled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return ExecuteAsync(actor, scope =>
        {
            var directory = scope.Directory;
            if (directory.FindUser(userId) is not { } target)
            {
                return UserAdminDecision.Reject(UserAdminProblem.UserNotFound);
            }

            if (target.IsDisabled == disabled)
            {
                return UserAdminDecision.NoChange;
            }

            if (disabled && target.Id == scope.Actor.Id)
            {
                return UserAdminDecision.Reject(UserAdminProblem.CannotDisableSelf);
            }

            if (!scope.ActorIsAdministrator && directory.IsAdministrator(target))
            {
                return UserAdminDecision.Reject(UserAdminProblem.AdministratorOnly);
            }

            if (disabled && LosesLastAdministrator(directory, Replace(directory, target with { IsDisabled = true })))
            {
                return UserAdminDecision.Reject(UserAdminProblem.LastAdministrator);
            }

            return UserAdminDecision.Apply(new SetUserDisabledChange(target.Id, disabled), disabled
                ? scope.Audit(IdentityAuditActions.UserDisabled, target.Login, "Vô hiệu hoá tài khoản — phiên đang mở (nếu có) giữ tới khi đăng xuất")
                : scope.Audit(IdentityAuditActions.UserEnabled, target.Login, "Kích hoạt lại tài khoản"));
        }, cancellationToken);
    }

    /// <summary>Đặt mật khẩu tạm do quản trị gõ: người dùng phải đổi ở lần đăng nhập sau; đồng thời mở khoá tạm.</summary>
    public async Task<UserAdminResult> ResetPasswordAsync(UserAdminActor actor, long userId, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        // Chính sách mật khẩu cần tên đăng nhập của người được đặt — đọc trước (không khoá; tên đăng nhập không đổi sau khi tạo)
        var current = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (Deny(current, actor) is { } denied)
        {
            return denied;
        }

        if (current.FindUser(userId) is not { } user)
        {
            return UserAdminResult.Rejected(UserAdminProblem.UserNotFound);
        }

        var violations = PasswordPolicy.Validate(password, user.Login, null);
        if (violations.Count > 0)
        {
            return new UserAdminResult(UserAdminProblem.PasswordPolicy, violations);
        }

        var hash = _hasher.Hash(password!);
        return await ExecuteAsync(actor, scope =>
        {
            if (scope.Directory.FindUser(userId) is not { } target)
            {
                return UserAdminDecision.Reject(UserAdminProblem.UserNotFound);
            }

            if (!scope.ActorIsAdministrator && scope.Directory.IsAdministrator(target))
            {
                return UserAdminDecision.Reject(UserAdminProblem.AdministratorOnly);
            }

            return UserAdminDecision.Apply(new ResetPasswordChange(target.Id, hash),
                scope.Audit(IdentityAuditActions.UserPasswordReset, target.Login, "Đặt mật khẩu tạm — phải đổi ở lần đăng nhập sau; mở khoá tạm"));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Mở khoá tạm (sai mật khẩu nhiều lần) trước khi hết giờ.</summary>
    public Task<UserAdminResult> UnlockUserAsync(UserAdminActor actor, long userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return ExecuteAsync(actor, scope =>
        {
            if (scope.Directory.FindUser(userId) is not { } target)
            {
                return UserAdminDecision.Reject(UserAdminProblem.UserNotFound);
            }

            if (!scope.ActorIsAdministrator && scope.Directory.IsAdministrator(target))
            {
                return UserAdminDecision.Reject(UserAdminProblem.AdministratorOnly);
            }

            return UserAdminDecision.Apply(new UnlockUserChange(target.Id),
                scope.Audit(IdentityAuditActions.UserUnlocked, target.Login, "Mở khoá tạm, đặt lại bộ đếm sai mật khẩu"));
        }, cancellationToken);
    }

    /// <summary>Xoá hẳn người dùng (chủ dự án chốt Q2). Nhật ký cũ vẫn giữ tên đăng nhập.</summary>
    public Task<UserAdminResult> DeleteUserAsync(UserAdminActor actor, long userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return ExecuteAsync(actor, scope =>
        {
            var directory = scope.Directory;
            if (directory.FindUser(userId) is not { } target)
            {
                return UserAdminDecision.Reject(UserAdminProblem.UserNotFound);
            }

            if (target.Id == scope.Actor.Id)
            {
                return UserAdminDecision.Reject(UserAdminProblem.CannotDeleteSelf);
            }

            if (!scope.ActorIsAdministrator && directory.IsAdministrator(target))
            {
                return UserAdminDecision.Reject(UserAdminProblem.AdministratorOnly);
            }

            var after = directory with { Users = [.. directory.Users.Where(u => u.Id != target.Id)] };
            if (LosesLastAdministrator(directory, after))
            {
                return UserAdminDecision.Reject(UserAdminProblem.LastAdministrator);
            }

            return UserAdminDecision.Apply(new DeleteUserChange(target.Id),
                scope.Audit(IdentityAuditActions.UserDeleted, target.Login,
                    $"Xoá tài khoản (tên hiển thị: {target.DisplayName}; vai trò: {RoleNames(directory, target.RoleIds)})"));
        }, cancellationToken);
    }

    /// <summary>Thêm (<paramref name="roleId"/> null) hoặc sửa vai trò tuỳ chỉnh. Vai trò Quản trị không sửa được.</summary>
    public Task<UserAdminResult> SaveRoleAsync(UserAdminActor actor, long? roleId, RoleDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(draft);
        var name = draft.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return Task.FromResult(UserAdminResult.Rejected(UserAdminProblem.RoleNameRequired));
        }

        if (name.Length > UserAdminRules.RoleNameMaxLength)
        {
            return Task.FromResult(UserAdminResult.Rejected(UserAdminProblem.RoleNameTooLong));
        }

        var description = string.IsNullOrWhiteSpace(draft.Description) ? null : draft.Description.Trim();
        if (description?.Length > UserAdminRules.DescriptionMaxLength)
        {
            return Task.FromResult(UserAdminResult.Rejected(UserAdminProblem.DescriptionTooLong));
        }

        var requested = draft.Permissions ?? [];
        if (requested.Any(p => !Permissions.IsKnown(p)))
        {
            return Task.FromResult(UserAdminResult.Rejected(UserAdminProblem.UnknownPermission));
        }

        // Thứ tự theo danh mục: so sánh / nhật ký ổn định
        IReadOnlyList<string> permissions = [.. Permissions.All.Where(p => requested.Contains(p, StringComparer.Ordinal))];
        var normalized = UserAdminRules.NormalizeRoleName(name);
        return ExecuteAsync(actor, scope =>
        {
            var directory = scope.Directory;
            if (roleId is null)
            {
                if (directory.Roles.Any(r => UserAdminRules.NormalizeRoleName(r.Name) == normalized))
                {
                    return UserAdminDecision.Reject(UserAdminProblem.RoleNameTaken);
                }

                return UserAdminDecision.Apply(new CreateRoleChange(name, normalized, description, permissions),
                    scope.Audit(IdentityAuditActions.RoleCreated, name, $"Quyền: {PermissionList(permissions)}"));
            }

            if (directory.FindRole(roleId.Value) is not { } role)
            {
                return UserAdminDecision.Reject(UserAdminProblem.RoleNotFound);
            }

            if (role.IsSystem)
            {
                return UserAdminDecision.Reject(UserAdminProblem.SystemRoleReadOnly);
            }

            if (directory.Roles.Any(r => r.Id != role.Id && UserAdminRules.NormalizeRoleName(r.Name) == normalized))
            {
                return UserAdminDecision.Reject(UserAdminProblem.RoleNameTaken);
            }

            var samePermissions = role.Permissions.Order(StringComparer.Ordinal).SequenceEqual(permissions.Order(StringComparer.Ordinal));
            var sameName = string.Equals(role.Name, name, StringComparison.Ordinal);
            var sameDescription = string.Equals(role.Description, description, StringComparison.Ordinal);
            if (samePermissions && sameName && sameDescription)
            {
                return UserAdminDecision.NoChange;
            }

            var after = directory with { Roles = [.. directory.Roles.Select(r => r.Id == role.Id ? r with { Permissions = permissions } : r)] };
            if (!after.PermissionsOf(scope.Actor).Has(Permissions.UsersManage))
            {
                return UserAdminDecision.Reject(UserAdminProblem.CannotRemoveOwnAccess);
            }

            var changes = new List<string>();
            if (!sameName)
            {
                changes.Add($"Tên: {role.Name} → {name}");
            }

            if (!sameDescription)
            {
                changes.Add("Đổi mô tả");
            }

            if (!samePermissions)
            {
                changes.Add($"Quyền: {PermissionList(role.Permissions)} → {PermissionList(permissions)}");
            }

            return UserAdminDecision.Apply(new UpdateRoleChange(role.Id, name, normalized, description, permissions),
                scope.Audit(IdentityAuditActions.RoleUpdated, role.Name, string.Join("; ", changes)));
        }, cancellationToken);
    }

    /// <summary>Xoá vai trò tuỳ chỉnh. Còn người dùng mang vai trò ⇒ từ chối, báo số người (<see cref="UserAdminResult.UsersInRole"/>).</summary>
    public Task<UserAdminResult> DeleteRoleAsync(UserAdminActor actor, long roleId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return ExecuteAsync(actor, scope =>
        {
            var directory = scope.Directory;
            if (directory.FindRole(roleId) is not { } role)
            {
                return UserAdminDecision.Reject(UserAdminProblem.RoleNotFound);
            }

            if (role.IsSystem)
            {
                return UserAdminDecision.Reject(UserAdminProblem.SystemRoleReadOnly);
            }

            var users = directory.CountUsers(role.Id);
            if (users > 0)
            {
                return UserAdminDecision.Reject(UserAdminProblem.RoleInUse, users);
            }

            return UserAdminDecision.Apply(new DeleteRoleChange(role.Id),
                scope.Audit(IdentityAuditActions.RoleDeleted, role.Name, $"Xoá vai trò (quyền: {PermissionList(role.Permissions)})"));
        }, cancellationToken);
    }

    private async Task<UserAdminResult?> PrecheckAsync(UserAdminActor actor, CancellationToken cancellationToken) =>
        Deny(await _store.LoadAsync(cancellationToken).ConfigureAwait(false), actor);

    /// <summary>Kiểm sớm (không khoá) để không băm mật khẩu cho người không có quyền; trong giao dịch vẫn kiểm lại.</summary>
    private static UserAdminResult? Deny(UserDirectory directory, UserAdminActor actor) =>
        FindActor(directory, actor) is null ? UserAdminResult.Rejected(UserAdminProblem.AccessDenied) : null;

    /// <summary>Tài khoản người thao tác nếu còn hoạt động và có quyền <c>users.manage</c>; ngược lại null (fail-closed).</summary>
    private static UserSummary? FindActor(UserDirectory directory, UserAdminActor actor) =>
        directory.FindByLogin(LoginName.Normalize(actor.Login)) is { IsDisabled: false } me && directory.PermissionsOf(me).Has(Permissions.UsersManage)
            ? me
            : null;

    private async Task<UserAdminResult> ExecuteAsync(UserAdminActor actor, Func<Scope, UserAdminDecision> decide, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var decision = await _store.ExecuteAsync(directory => FindActor(directory, actor) is { } me
                ? decide(new Scope(directory, me, actor.Channel, now))
                : UserAdminDecision.Reject(UserAdminProblem.AccessDenied),
            now, cancellationToken).ConfigureAwait(false);
        return new UserAdminResult(decision.Problem, [], decision.UsersInRole, decision.Problem is null ? decision.Audit : null);
    }

    private static bool LosesLastAdministrator(UserDirectory before, UserDirectory after) =>
        AdministratorRules.HasActiveAdministrator(before.AdminStates()) && !AdministratorRules.HasActiveAdministrator(after.AdminStates());

    private static UserDirectory Replace(UserDirectory directory, UserSummary user) =>
        directory with { Users = [.. directory.Users.Select(u => u.Id == user.Id ? user : u)] };

    private static long[] Distinct(IReadOnlyList<long>? ids) => ids is null ? [] : [.. ids.Distinct()];

    private static string RoleNames(UserDirectory directory, IEnumerable<long> roleIds)
    {
        var names = roleIds.Select(directory.FindRole).OfType<RoleSummary>().Select(r => r.Name).ToList();
        return names.Count == 0 ? "không có" : string.Join(", ", names);
    }

    private static string PermissionList(IReadOnlyCollection<string> permissions) =>
        permissions.Count == 0 ? "không có" : string.Join(", ", permissions);

    /// <summary>Trạng thái mới nhất + người thao tác (đã kiểm quyền) trong giao dịch.</summary>
    private sealed class Scope(UserDirectory directory, UserSummary actor, AccessChannel channel, DateTimeOffset now)
    {
        public UserDirectory Directory => directory;

        public UserSummary Actor => actor;

        public bool ActorIsAdministrator => directory.IsAdministrator(actor);

        public AuditRecord Audit(string action, string target, string detail) => new(now, actor.Login, channel, action, target, detail);
    }
}
