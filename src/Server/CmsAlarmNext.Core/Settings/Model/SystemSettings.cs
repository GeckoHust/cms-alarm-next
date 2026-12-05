namespace CmsAlarmNext.Core.Settings.Model;

public sealed record OrganizationProfile(string Name, string Address, string Phone, string Email)
{
    public static OrganizationProfile Empty { get; } = new("", "", "", "");
}

public sealed record Versioned<T>(T Value, long Revision);

public sealed record SystemSettingsState(Versioned<OrganizationProfile> Organization)
{
    public static SystemSettingsState Empty { get; } = new(new Versioned<OrganizationProfile>(OrganizationProfile.Empty, 0));
}

public sealed record SettingsChange<T>(T Value, long ExpectedRevision, long Revision);

public sealed record SystemSettingsChanges(SettingsChange<OrganizationProfile>? Organization);

public enum SystemSettingsIssue
{
    PermissionDenied, SourceUnavailable, Conflict, OrganizationNameRequired, OrganizationNameTooLong,
    AddressTooLong, PhoneTooLong, PhoneInvalid, EmailTooLong, EmailInvalid,
}

public sealed record SystemSettingsProblem(SystemSettingsIssue Issue);

public static class SettingsAuditActions
{
    public const string OrganizationUpdated = "settings_organization_updated";
}
