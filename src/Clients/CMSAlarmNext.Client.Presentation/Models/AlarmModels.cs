namespace CMSAlarmNext.Client.Presentation.Models;

// Mã kết quả đóng vụ (V2-02 Q2) — danh sách cố định; Other bắt buộc ghi chú.
public enum CloseCode { RealAlarm, FalseDevice, FalseUser, Test, CustomerContacted, Other }
// Kết quả lệnh tới Server / Mock. Unknown: không biết lệnh đã áp dụng hay chưa ⇒ phải đọc lại, không coi là thất bại.
public enum CommandOutcome { Succeeded, Rejected, Unknown }
public enum TimelineKind { Raised, Acknowledged, Note, Closed }
public record TimelineEntry(DateTimeOffset At, TimelineKind Kind, string Actor, string Text);
// Một vụ báo động / sự cố. Version tăng sau mỗi thay đổi — lệnh gửi kèm version đã thấy để phát hiện xung đột.
public record AlarmRecord(Guid Id, Guid SiteId, string SiteName, int Priority, IncidentKind Kind, IncidentState State, DateTimeOffset RaisedAt,
    string Source, string? AlarmType, long Version, string? AcknowledgedBy, CloseCode? CloseCode, IReadOnlyList<TimelineEntry> Timeline)
{
    public Incident ToIncident() => new(Id, SiteId, Priority, Kind, State, RaisedAt, Source, AlarmType);
}
// SiteIds rỗng ⇒ không trả vụ nào (fail-closed). Since chỉ áp cho vụ đã đóng; vụ còn mở luôn được trả.
public record AlarmQuery(IReadOnlySet<Guid> SiteIds, DateTimeOffset Since, DemoScenario Scenario);
public record AlarmPage(long Revision, DateTimeOffset UpdatedAt, IReadOnlyList<AlarmRecord> Items);
// ReasonKey: khoá resx giải thích lý do từ chối; Current: trạng thái mới nhất (khi biết) để người trực đối soát.
public record CommandResult(CommandOutcome Outcome, string CorrelationId, string? ReasonKey = null, AlarmRecord? Current = null);
public sealed class AlarmChangedEventArgs(AlarmRecord record, bool isNew) : EventArgs
{
    public AlarmRecord Record { get; } = record;
    public bool IsNew { get; } = isNew;
}
