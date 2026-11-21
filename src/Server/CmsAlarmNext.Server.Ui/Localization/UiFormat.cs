using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Định dạng số / thời gian / trạng thái theo ngôn ngữ giao diện hiện tại.</summary>
internal static class UiFormat
{
    public static string Duration(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
        {
            value = TimeSpan.Zero;
        }

        if (value.TotalDays >= 1)
        {
            return UiText.Format("Duration_Days", (int)value.TotalDays, value.Hours, value.Minutes);
        }

        if (value.TotalHours >= 1)
        {
            return UiText.Format("Duration_Hours", value.Hours, value.Minutes);
        }

        return UiText.Format("Duration_Minutes", value.Minutes);
    }

    public static string Percent(double value) => UiText.Format("Format_Percent", Math.Round(value));

    public static string Number(int value) => value.ToString("N0", UiText.Culture);

    public static string Bytes(long bytes)
    {
        const double gb = 1024d * 1024 * 1024;
        return UiText.Format("Format_Gigabytes", Math.Round(bytes / gb, 1));
    }

    public static string Health(HealthState state) => UiText.Get("Health_" + state);

    public static string Role(ServerRole role) => UiText.Get("Role_" + role);

    public static string RunMode(HostRunMode mode) => UiText.Get("RunMode_" + mode);

    public static string LogLevel(UiLogLevel level) => UiText.Get("LogLevel_" + level);

    public static string AuditSourceName(AuditSource source) => UiText.Get("AuditSource_" + source);

    public static string Time(DateTimeOffset value) => value.ToLocalTime().ToString("dd-MM-yyyy HH:mm:ss", UiText.Culture);
}
