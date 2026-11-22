using CmsAlarmNext.Core.Directory.Model;

namespace CmsAlarmNext.Core.Tests;

public sealed class PermissionSetTests
{
    [Fact]
    public void System_role_grants_every_permission_in_the_catalog()
    {
        var set = PermissionSet.FromRoles([new RoleGrant("Quản trị", true, [])]);

        Assert.True(set.IsAdministrator);
        Assert.All(Permissions.All, p => Assert.True(set.Has(p)));
        Assert.Equal(Permissions.All, set.Granted);
    }

    [Fact]
    public void System_role_wins_even_when_listed_after_custom_roles()
    {
        var set = PermissionSet.FromRoles([new RoleGrant("Trực ban", false, [Permissions.ArmingControl]), new RoleGrant("Quản trị", true, [])]);

        Assert.True(set.IsAdministrator);
    }

    [Fact]
    public void Custom_roles_are_unioned()
    {
        var set = PermissionSet.FromRoles(
        [
            new RoleGrant("Trực ban", false, [Permissions.ArmingControl]),
            new RoleGrant("Kỹ thuật", false, [Permissions.DevicesManage, Permissions.ArmingControl]),
        ]);

        Assert.False(set.IsAdministrator);
        Assert.True(set.Has(Permissions.ArmingControl));
        Assert.True(set.Has(Permissions.DevicesManage));
        Assert.False(set.Has(Permissions.UsersManage));
        Assert.Equal(2, set.Granted.Count);
    }

    [Fact]
    public void No_roles_means_no_permissions()
    {
        var set = PermissionSet.FromRoles([]);

        Assert.Same(PermissionSet.None, set);
        Assert.All(Permissions.All, p => Assert.False(set.Has(p)));
    }

    [Fact]
    public void Unknown_permission_keys_are_skipped_and_reported()
    {
        var reported = new List<(string Role, string Permission)>();

        var set = PermissionSet.FromRoles([new RoleGrant("Cũ", false, ["devices.legacy_tool", Permissions.DevicesExport])],
            (role, permission) => reported.Add((role, permission)));

        Assert.False(set.Has("devices.legacy_tool"));
        Assert.True(set.Has(Permissions.DevicesExport));
        Assert.Equal([("Cũ", "devices.legacy_tool")], reported);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("DEVICES.MANAGE")]
    [InlineData("not.a.permission")]
    public void Unknown_or_empty_permission_is_denied_even_for_administrator(string? permission)
    {
        Assert.False(PermissionSet.Administrator.Has(permission));
    }

    [Fact]
    public void Catalog_keys_are_unique()
    {
        Assert.Equal(Permissions.All.Count, Permissions.All.Distinct(StringComparer.Ordinal).Count());
    }
}

public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData("Abcdef12")]
    [InlineData("mật khẩu 2026")]
    [InlineData("12345678a")]
    public void Valid_passwords_pass(string password)
    {
        Assert.Empty(PasswordPolicy.Validate(password, "admin", "Old-pass-1"));
    }

    [Theory]
    [InlineData("Ab1", PasswordRuleViolation.TooShort)]
    [InlineData("abcdefgh", PasswordRuleViolation.MissingDigit)]
    [InlineData("12345678", PasswordRuleViolation.MissingLetter)]
    [InlineData("Admin@12345", PasswordRuleViolation.DefaultPassword)]
    public void Each_rule_is_reported(string password, PasswordRuleViolation expected)
    {
        Assert.Contains(expected, PasswordPolicy.Validate(password, "operator", null));
    }

    [Fact]
    public void Too_long_password_is_rejected()
    {
        Assert.Contains(PasswordRuleViolation.TooLong, PasswordPolicy.Validate(new string('a', 128) + "1", "admin", null));
        Assert.DoesNotContain(PasswordRuleViolation.TooLong, PasswordPolicy.Validate(new string('a', 127) + "1", "admin", null));
    }

    [Fact]
    public void Password_equal_to_login_ignoring_case_is_rejected()
    {
        Assert.Contains(PasswordRuleViolation.SameAsLogin, PasswordPolicy.Validate("Operator01", "operator01", null));
    }

    [Fact]
    public void New_password_must_differ_from_current()
    {
        Assert.Contains(PasswordRuleViolation.SameAsCurrent, PasswordPolicy.Validate("Abcdef12", "admin", "Abcdef12"));
        Assert.DoesNotContain(PasswordRuleViolation.SameAsCurrent, PasswordPolicy.Validate("Abcdef12", "admin", "abcdef12"));
    }

    [Fact]
    public void Null_password_reports_short_and_missing_characters()
    {
        var violations = PasswordPolicy.Validate(null, "admin", null);

        Assert.Contains(PasswordRuleViolation.TooShort, violations);
        Assert.Contains(PasswordRuleViolation.MissingLetter, violations);
        Assert.Contains(PasswordRuleViolation.MissingDigit, violations);
    }
}

public sealed class LoginNameAndRulesTests
{
    [Theory]
    [InlineData(" Admin ", "admin")]
    [InlineData("TRUCBAN1", "trucban1")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Normalize(string? input, string? expected)
    {
        Assert.Equal(expected, LoginName.Normalize(input));
    }

    [Fact]
    public void Login_longer_than_limit_cannot_match_any_account()
    {
        Assert.Null(LoginName.Normalize(new string('a', LoginName.MaxLength + 1)));
        Assert.NotNull(LoginName.Normalize(new string('a', LoginName.MaxLength)));
    }

    [Fact]
    public void Lockout_is_active_only_before_its_end()
    {
        var now = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

        Assert.True(LockoutPolicy.Default.IsLockedOut(now.AddSeconds(1), now));
        Assert.False(LockoutPolicy.Default.IsLockedOut(now, now));
        Assert.False(LockoutPolicy.Default.IsLockedOut(null, now));
    }

    [Fact]
    public void At_least_one_active_administrator_must_remain()
    {
        Assert.True(AdministratorRules.HasActiveAdministrator([new(1, false, true), new(2, true, true)]));
        Assert.False(AdministratorRules.HasActiveAdministrator([new(1, true, true), new(2, false, false)]));
        Assert.False(AdministratorRules.HasActiveAdministrator([]));
    }
}
