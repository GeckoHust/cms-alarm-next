namespace CmsAlarmNext.Core.Directory.Model;

public enum PasswordRuleViolation
{
    TooShort,
    TooLong,
    MissingLetter,
    MissingDigit,
    SameAsLogin,
    SameAsCurrent,
    DefaultPassword,
}

/// <summary>Chính sách mật khẩu mới (kế hoạch Q-DN2). Mật khẩu phân biệt hoa / thường, không cắt khoảng trắng.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    /// <returns>Danh sách vi phạm; rỗng = hợp lệ.</returns>
    public static IReadOnlyList<PasswordRuleViolation> Validate(string? newPassword, string login, string? currentPassword)
    {
        var password = newPassword ?? string.Empty;
        var violations = new List<PasswordRuleViolation>();
        if (password.Length < MinLength)
        {
            violations.Add(PasswordRuleViolation.TooShort);
        }

        if (password.Length > MaxLength)
        {
            violations.Add(PasswordRuleViolation.TooLong);
        }

        if (!password.Any(char.IsLetter))
        {
            violations.Add(PasswordRuleViolation.MissingLetter);
        }

        if (!password.Any(char.IsDigit))
        {
            violations.Add(PasswordRuleViolation.MissingDigit);
        }

        if (password.Length > 0 && string.Equals(password.Trim(), login?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            violations.Add(PasswordRuleViolation.SameAsLogin);
        }

        if (currentPassword is not null && string.Equals(password, currentPassword, StringComparison.Ordinal))
        {
            violations.Add(PasswordRuleViolation.SameAsCurrent);
        }

        if (string.Equals(password, DefaultAdministrator.Password, StringComparison.Ordinal))
        {
            violations.Add(PasswordRuleViolation.DefaultPassword);
        }

        return violations;
    }
}
