namespace CMSAlarmNext.Client.Presentation.Models;

public enum NotificationGroup { Alarm, System }
public enum NotificationKind { Alarm, Fault, StationOffline, StationOnline, ArmChangedByOther, ArmUnknown }
public enum NotificationFilter { All, Alarm, System }
// Một tab của drawer thông báo (Tất cả / Báo động / Hệ thống) kèm số tin chưa đọc.
public record NotificationTab(NotificationFilter Key, string Label, int Unread, bool Selected);
