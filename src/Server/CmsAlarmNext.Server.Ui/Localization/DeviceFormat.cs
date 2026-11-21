using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Chữ và màu hiển thị cho trang Thiết bị (trạng thái, lỗi kiểm tra, trường).</summary>
internal static class DeviceFormat
{
    public static string State(DeviceRecord device) =>
        device.Deleted ? UiText.Get("DevState_Deleted") : UiText.Get("DevState_" + device.State);

    public static Color StateColor(DeviceRecord device) => device.Deleted ? UiTheme.StatusOff : device.State switch
    {
        DeviceConnectionState.Connected => UiTheme.StatusOk,
        DeviceConnectionState.Disconnected => UiTheme.StatusAlarm,
        DeviceConnectionState.Disabled => UiTheme.StatusOff,
        _ => UiTheme.StatusTrouble,
    };

    public static string Field(DeviceField field) => UiText.Get("Field_" + field);

    public static string Problem(DeviceProblem problem)
    {
        var text = UiText.Get("DevIssue_" + problem.Issue);
        return problem.Field is { } field ? $"{Field(field)}: {text}" : text;
    }

    public static string Problems(IEnumerable<DeviceProblem> problems) => string.Join("; ", problems.Select(Problem));

    public static string Address(DeviceDraft d) => $"{d.Host}:{d.Port} / {d.UnitId}";

    public static string Channel(ChannelRecord c) => $"{(c.Kind == ChannelKind.DigitalInput ? "DI" : "DO")}{c.Index}";

    public static string Contact(ContactType contact) => contact == ContactType.NormallyClosed ? "NC" : "NO";

    public static string Value(bool? value) => value switch
    {
        true => "1",
        false => "0",
        null => UiText.Get("DevState_Unknown"),
    };

    /// <summary>Mức tín hiệu thô của kênh ("Mức 1" / "Mức 0" / "Chưa rõ") — không suy ra đóng / mở hay báo động.</summary>
    public static string Level(bool? value) => value switch
    {
        true => UiText.Get("Dev_Level1"),
        false => UiText.Get("Dev_Level0"),
        null => UiText.Get("DevState_Unknown"),
    };

    public static string Action(ImportAction action) => UiText.Get("Import_" + action);

    public static string LastRead(DateTimeOffset? at) => at is null ? string.Empty : UiFormat.Time(at.Value);
}
