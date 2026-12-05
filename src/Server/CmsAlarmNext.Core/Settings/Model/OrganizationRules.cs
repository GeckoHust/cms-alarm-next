namespace CmsAlarmNext.Core.Settings.Model;

public static class OrganizationRules
{
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 300;
    public const int PhoneMaxLength = 30;
    public const int EmailMaxLength = 100;

    public static OrganizationProfile Normalize(OrganizationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new(profile.Name.Trim(), profile.Address.Trim(), profile.Phone.Trim(), profile.Email.Trim());
    }

    public static IReadOnlyList<SystemSettingsProblem> Validate(OrganizationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var problems = new List<SystemSettingsProblem>();
        if (profile.Name.Length == 0) problems.Add(new(SystemSettingsIssue.OrganizationNameRequired));
        if (profile.Name.Length > NameMaxLength) problems.Add(new(SystemSettingsIssue.OrganizationNameTooLong));
        if (profile.Address.Length > AddressMaxLength) problems.Add(new(SystemSettingsIssue.AddressTooLong));
        if (profile.Phone.Length > PhoneMaxLength) problems.Add(new(SystemSettingsIssue.PhoneTooLong));
        if (profile.Phone.Any(c => !char.IsDigit(c) && !" +-.()".Contains(c))) problems.Add(new(SystemSettingsIssue.PhoneInvalid));
        if (profile.Email.Length > EmailMaxLength) problems.Add(new(SystemSettingsIssue.EmailTooLong));
        if (profile.Email.Length > 0 && !ValidEmail(profile.Email)) problems.Add(new(SystemSettingsIssue.EmailInvalid));
        return problems;
    }

    private static bool ValidEmail(string email)
    {
        var at = email.IndexOf('@');
        var dot = email.LastIndexOf('.');
        return at > 0 && at == email.LastIndexOf('@') && dot > at + 1 && dot < email.Length - 1 && !email.Any(char.IsWhiteSpace);
    }
}
