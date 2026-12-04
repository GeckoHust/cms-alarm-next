using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;

namespace CmsAlarmNext.Server.Identity;

/// <summary>
/// Người dùng / vai trò trong bộ nhớ cho bản mẫu (chạy không <c>--db</c>, DN-02): đăng nhập và trang Người dùng dùng chung, theo đúng hợp đồng
/// <see cref="IIdentityStore"/> và <see cref="IUserAdminStore"/> (một thao tác quản trị một lúc, áp đúng thay đổi đã quyết). Mất khi thoát.
/// </summary>
internal sealed class MemoryIdentityStore : IIdentityStore, IUserAdminStore
{
    private readonly Lock _lock = new();
    private readonly List<StoredUser> _users = [];
    private readonly List<StoredRole> _roles = [];
    private readonly List<AuditRecord> _audits = [];
    private long _nextUserId = 1;
    private long _nextRoleId = 1;
    private bool _defaultAdministratorCreated;

    /// <summary>Nhật ký các thao tác quản trị người dùng đã áp (bản mẫu: giữ trong bộ nhớ).</summary>
    public IReadOnlyList<AuditRecord> Audits
    {
        get
        {
            lock (_lock)
            {
                return [.. _audits];
            }
        }
    }

    /// <summary>Dữ liệu mẫu ban đầu (không qua luật).</summary>
    public long AddRole(string name, bool isSystem, IReadOnlyList<string> permissions, string? description = null)
    {
        lock (_lock)
        {
            var role = new StoredRole { Id = _nextRoleId++, Name = name, Description = description, IsSystem = isSystem };
            role.Permissions.AddRange(permissions);
            _roles.Add(role);
            return role.Id;
        }
    }

    /// <summary>Dữ liệu mẫu ban đầu (không qua luật, không kiểm chính sách mật khẩu).</summary>
    public long AddUser(string login, string displayName, string passwordHash, bool mustChangePassword, params long[] roleIds)
    {
        lock (_lock)
        {
            var user = new StoredUser
            {
                Id = _nextUserId++,
                Login = login,
                DisplayName = displayName,
                PasswordHash = passwordHash,
                MustChangePassword = mustChangePassword,
            };
            user.RoleIds.AddRange(roleIds);
            _users.Add(user);
            return user.Id;
        }
    }

    // ───────────────────────────── IIdentityStore (đăng nhập)

    public Task<UserAccount?> FindByLoginAsync(string normalizedLogin, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var user = _users.FirstOrDefault(u => LoginName.Normalize(u.Login) == normalizedLogin);
            return Task.FromResult(user is null
                ? null
                : new UserAccount(user.Id, user.Login, user.DisplayName, user.PasswordHash, user.IsDisabled, user.MustChangePassword,
                    user.FailedLoginCount, user.LockoutEnd,
                    [.. user.RoleIds.Select(FindRole).OfType<StoredRole>().Select(r => new RoleGrant(r.Name, r.IsSystem, [.. r.Permissions]))]));
        }
    }

    public Task<FailedLoginState> RegisterFailedLoginAsync(long userId, LockoutPolicy policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        lock (_lock)
        {
            if (_users.FirstOrDefault(u => u.Id == userId) is not { } user)
            {
                return Task.FromResult(new FailedLoginState(0, null));
            }

            if (user.FailedLoginCount + 1 >= policy.MaxFailedAttempts)
            {
                (user.FailedLoginCount, user.LockoutEnd) = (0, now + policy.LockoutDuration);
            }
            else
            {
                user.FailedLoginCount++;
            }

            return Task.FromResult(new FailedLoginState(user.FailedLoginCount, user.LockoutEnd));
        }
    }

    public Task RecordSuccessfulLoginAsync(long userId, DateTimeOffset now, string? rehashedPassword, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_users.FirstOrDefault(u => u.Id == userId) is { } user)
            {
                (user.FailedLoginCount, user.LockoutEnd, user.LastLoginAt) = (0, null, now);
                user.PasswordHash = rehashedPassword ?? user.PasswordHash;
            }
        }

        return Task.CompletedTask;
    }

    public Task UpdatePasswordAsync(long userId, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);
        lock (_lock)
        {
            var user = _users.FirstOrDefault(u => u.Id == userId)
                ?? throw new InvalidOperationException($"Không đổi được mật khẩu: không tìm thấy người dùng id={userId}");
            (user.PasswordHash, user.MustChangePassword, user.FailedLoginCount, user.LockoutEnd) = (passwordHash, false, 0, null);
        }

        return Task.CompletedTask;
    }

    public Task<bool> IsDefaultAdministratorNeededAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(_users.Count == 0 && !_defaultAdministratorCreated);
        }
    }

    public Task<bool> TryCreateDefaultAdministratorAsync(DefaultAdministratorSeed seed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(seed);
        lock (_lock)
        {
            if (_users.Count > 0 || _defaultAdministratorCreated)
            {
                return Task.FromResult(false);
            }

            var role = _roles.FirstOrDefault(r => r.IsSystem);
            if (role is null)
            {
                role = new StoredRole { Id = _nextRoleId++, Name = seed.SystemRoleName, IsSystem = true };
                _roles.Add(role);
            }

            var user = new StoredUser
            {
                Id = _nextUserId++, Login = seed.Login, DisplayName = seed.DisplayName, PasswordHash = seed.PasswordHash, MustChangePassword = true,
            };
            user.RoleIds.Add(role.Id);
            _users.Add(user);
            _defaultAdministratorCreated = true;
            return Task.FromResult(true);
        }
    }

    // ───────────────────────────── IUserAdminStore (trang Người dùng)

    public Task<UserDirectory> LoadAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Snapshot());
        }
    }

    public Task<UserAdminDecision> ExecuteAsync(Func<UserDirectory, UserAdminDecision> decide, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decide);
        lock (_lock)
        {
            var decision = decide(Snapshot());
            if (decision.Problem is null && decision.Change is { } change)
            {
                Apply(change);
                if (decision.Audit is { } audit)
                {
                    _audits.Add(audit);
                }
            }

            return Task.FromResult(decision);
        }
    }

    private UserDirectory Snapshot() => new(
        [.. _users.Select(u => new UserSummary(u.Id, u.Login, u.DisplayName, u.IsDisabled, u.MustChangePassword, u.LockoutEnd, u.LastLoginAt,
            [.. u.RoleIds.Order()]))],
        [.. _roles.Select(r => new RoleSummary(r.Id, r.Name, r.Description, r.IsSystem, [.. r.Permissions]))]);

    private StoredRole? FindRole(long id) => _roles.FirstOrDefault(r => r.Id == id);

    private StoredUser User(long id) =>
        _users.FirstOrDefault(u => u.Id == id) ?? throw new InvalidOperationException($"Không tìm thấy người dùng id={id}");

    private StoredRole CustomRole(long id) =>
        _roles.FirstOrDefault(r => r.Id == id && !r.IsSystem) ?? throw new InvalidOperationException($"Không tìm thấy vai trò tuỳ chỉnh id={id}");

    /// <summary>Bản mẫu không lưu thời điểm tạo / sửa.</summary>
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
                _users.Add(created);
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
                var unlocked = User(c.UserId);
                (unlocked.FailedLoginCount, unlocked.LockoutEnd) = (0, null);
                break;
            case DeleteUserChange c:
                _users.Remove(User(c.UserId));
                break;
            case CreateRoleChange c:
                var role = new StoredRole { Id = _nextRoleId++, Name = c.Name, Description = c.Description };
                role.Permissions.AddRange(c.Permissions);
                _roles.Add(role);
                break;
            case UpdateRoleChange c:
                var edited = CustomRole(c.RoleId);
                (edited.Name, edited.Description) = (c.Name, c.Description);
                edited.Permissions.Clear();
                edited.Permissions.AddRange(c.Permissions);
                break;
            case DeleteRoleChange c:
                _roles.Remove(CustomRole(c.RoleId));
                foreach (var user in _users)
                {
                    user.RoleIds.Remove(c.RoleId);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change), change.GetType().Name, "Thay đổi người dùng / vai trò chưa hỗ trợ");
        }
    }

    private sealed class StoredUser
    {
        public long Id { get; init; }

        public required string Login { get; init; }

        public required string DisplayName { get; set; }

        public required string PasswordHash { get; set; }

        public bool IsDisabled { get; set; }

        public bool MustChangePassword { get; set; }

        public int FailedLoginCount { get; set; }

        public DateTimeOffset? LockoutEnd { get; set; }

        public DateTimeOffset? LastLoginAt { get; set; }

        public List<long> RoleIds { get; } = [];
    }

    private sealed class StoredRole
    {
        public long Id { get; init; }

        public required string Name { get; set; }

        public string? Description { get; set; }

        public bool IsSystem { get; init; }

        public List<string> Permissions { get; } = [];
    }
}
