using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.Ports;

namespace CmsAlarmNext.Core.Tests;

/// <summary>Đồng hồ chỉnh tay (không thêm gói Microsoft.Extensions.TimeProvider.Testing).</summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; private set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;

    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>Băm giả, đọc được: "fake$&lt;phiên bản&gt;$&lt;mật khẩu&gt;". Phiên bản thấp hơn hiện tại → cần băm lại.</summary>
internal sealed class FakePasswordHasher : IPasswordHasher
{
    public int Version { get; set; } = 2;

    public int HashCalls { get; private set; }

    public int VerifyCalls { get; private set; }

    public string Hash(string password)
    {
        HashCalls++;
        return $"fake${Version}${password}";
    }

    public PasswordVerification Verify(string passwordHash, string password)
    {
        VerifyCalls++;
        var parts = passwordHash.Split('$', 3);
        if (parts.Length != 3 || parts[0] != "fake" || !int.TryParse(parts[1], out var version) || parts[2] != password)
        {
            return PasswordVerification.Failed;
        }

        return version < Version ? PasswordVerification.SuccessRehashNeeded : PasswordVerification.Success;
    }
}

internal sealed class RecordingAuditLog : IAuditLog
{
    public List<AuditRecord> Records { get; } = [];

    public Exception? ThrowOnWrite { get; set; }

    public Task WriteAsync(AuditRecord record, CancellationToken cancellationToken)
    {
        if (ThrowOnWrite is not null)
        {
            return Task.FromException(ThrowOnWrite);
        }

        Records.Add(record);
        return Task.CompletedTask;
    }

    public IEnumerable<string> Actions => Records.Select(r => r.Action);
}

/// <summary>Lưu trữ trong bộ nhớ, làm theo hợp đồng <see cref="IIdentityStore"/> (bộ đếm sai, khoá, tạo quản trị mặc định).</summary>
internal sealed class InMemoryIdentityStore : IIdentityStore
{
    private readonly Lock _lock = new();
    private long _nextId = 1;

    public List<StoredUser> Users { get; } = [];

    public bool DefaultAdministratorMarked { get; set; }

    public Exception? ThrowOnFind { get; set; }

    public sealed class StoredUser
    {
        public long Id { get; init; }

        public required string Login { get; set; }

        public string DisplayName { get; set; } = "";

        public required string PasswordHash { get; set; }

        public bool IsDisabled { get; set; }

        public bool MustChangePassword { get; set; }

        public int FailedLoginCount { get; set; }

        public DateTimeOffset? LockoutEnd { get; set; }

        public DateTimeOffset? LastLoginAt { get; set; }

        public List<RoleGrant> Roles { get; } = [];
    }

    public StoredUser Add(string login, string passwordHash, params RoleGrant[] roles)
    {
        lock (_lock)
        {
            var user = new StoredUser { Id = _nextId++, Login = login, DisplayName = login, PasswordHash = passwordHash };
            user.Roles.AddRange(roles);
            Users.Add(user);
            return user;
        }
    }

    public Task<UserAccount?> FindByLoginAsync(string normalizedLogin, CancellationToken cancellationToken)
    {
        if (ThrowOnFind is not null)
        {
            return Task.FromException<UserAccount?>(ThrowOnFind);
        }

        lock (_lock)
        {
            var user = Users.SingleOrDefault(u => u.Login.Trim().ToLowerInvariant() == normalizedLogin);
            return Task.FromResult(user is null
                ? null
                : new UserAccount(user.Id, user.Login, user.DisplayName, user.PasswordHash, user.IsDisabled, user.MustChangePassword,
                    user.FailedLoginCount, user.LockoutEnd, user.Roles.ToArray()));
        }
    }

    public Task<FailedLoginState> RegisterFailedLoginAsync(long userId, LockoutPolicy policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var user = Users.Single(u => u.Id == userId);
            if (user.FailedLoginCount + 1 >= policy.MaxFailedAttempts)
            {
                user.FailedLoginCount = 0;
                user.LockoutEnd = now + policy.LockoutDuration;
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
            var user = Users.Single(u => u.Id == userId);
            user.FailedLoginCount = 0;
            user.LockoutEnd = null;
            user.LastLoginAt = now;
            if (rehashedPassword is not null)
            {
                user.PasswordHash = rehashedPassword;
            }
        }

        return Task.CompletedTask;
    }

    public Task UpdatePasswordAsync(long userId, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var user = Users.Single(u => u.Id == userId);
            user.PasswordHash = passwordHash;
            user.MustChangePassword = false;
            user.FailedLoginCount = 0;
            user.LockoutEnd = null;
        }

        return Task.CompletedTask;
    }

    public Task<bool> IsDefaultAdministratorNeededAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(Users.Count == 0 && !DefaultAdministratorMarked);
        }
    }

    public Task<bool> TryCreateDefaultAdministratorAsync(DefaultAdministratorSeed seed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (Users.Count > 0 || DefaultAdministratorMarked)
            {
                return Task.FromResult(false);
            }

            var user = Add(seed.Login, seed.PasswordHash, new RoleGrant(seed.SystemRoleName, true, []));
            user.DisplayName = seed.DisplayName;
            user.MustChangePassword = true;
            DefaultAdministratorMarked = true;
            return Task.FromResult(true);
        }
    }
}
