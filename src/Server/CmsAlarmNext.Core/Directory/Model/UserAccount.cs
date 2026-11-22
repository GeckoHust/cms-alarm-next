namespace CmsAlarmNext.Core.Directory.Model;

/// <summary>Tài khoản người dùng như đọc từ CSDL, kèm các vai trò được gán. Thời gian UTC.</summary>
public sealed record UserAccount(
    long Id,
    string Login,
    string DisplayName,
    string PasswordHash,
    bool IsDisabled,
    bool MustChangePassword,
    int FailedLoginCount,
    DateTimeOffset? LockoutEnd,
    IReadOnlyList<RoleGrant> Roles);

/// <summary>Tên đăng nhập: không phân biệt hoa / thường (kế hoạch Q-DN4) — so khớp theo dạng chuẩn hoá.</summary>
public static class LoginName
{
    public const int MaxLength = 100;

    /// <summary>Bỏ khoảng trắng hai đầu, chữ thường (invariant). Trống hoặc dài quá giới hạn → null (không thể là tài khoản nào).</summary>
    public static string? Normalize(string? login)
    {
        var trimmed = login?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxLength)
        {
            return null;
        }

        return trimmed.ToLowerInvariant();
    }
}

/// <summary>Khoá tạm khi sai mật khẩu nhiều lần liên tiếp (kế hoạch Q-DN3: 5 lần → 15 phút, áp cả quản trị).</summary>
public sealed record LockoutPolicy(int MaxFailedAttempts, TimeSpan LockoutDuration)
{
    public static LockoutPolicy Default { get; } = new(5, TimeSpan.FromMinutes(15));

    public bool IsLockedOut(DateTimeOffset? lockoutEnd, DateTimeOffset now) => lockoutEnd is { } end && end > now;
}

/// <summary>Kết quả sau khi ghi một lần sai mật khẩu (đọc lại nguyên tử từ CSDL).</summary>
public sealed record FailedLoginState(int FailedLoginCount, DateTimeOffset? LockoutEnd);

/// <summary>Tài khoản quản trị tạo sẵn khi CSDL chưa có người dùng (kế hoạch mục 3.5). Mật khẩu phải đổi ở lần đăng nhập đầu.</summary>
public static class DefaultAdministrator
{
    public const string Login = "admin";
    public const string Password = "Admin@12345";
    public const string DisplayName = "admin";
    public const string SystemRoleName = "Quản trị";
}
