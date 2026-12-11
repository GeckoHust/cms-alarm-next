using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Contracts;

// Vòng đời vụ báo động (UI-07 / UI-08). Hiện chỉ có Mock; Server thật nối ở P5.
public interface IAlarmService
{
    Task<AlarmPage> QueryAlarmsAsync(AlarmQuery query, CancellationToken cancellationToken);
    // Đọc lại một vụ (đối soát sau kết quả Unknown); null khi không thấy hoặc ngoài quyền.
    Task<AlarmRecord?> GetAlarmAsync(Guid id, IReadOnlySet<Guid> siteIds, CancellationToken cancellationToken);
    Task<CommandResult> AcknowledgeAsync(Guid id, long version, string actor, string correlationId, CancellationToken cancellationToken);
    Task<CommandResult> AddNoteAsync(Guid id, long version, string actor, string note, string correlationId, CancellationToken cancellationToken);
    Task<CommandResult> CloseAsync(Guid id, long version, string actor, CloseCode code, string? note, string correlationId, CancellationToken cancellationToken);
    // Vụ mới hoặc vụ đổi trạng thái. Có thể phát trên luồng bất kỳ — bên nhận tự chuyển về luồng giao diện.
    event EventHandler<AlarmChangedEventArgs>? Changed;
}

// Chỉ có ở chế độ Mock: tạo tình huống thử (vụ mới, dồn dập, người khác nhận, lệnh kế tiếp trả Unknown).
public interface IAlarmSimulator
{
    void RaiseDemo(int count);
    // Người trực khác nhận vụ (tăng version) — để thử xung đột.
    bool TakeByOther(Guid id);
    // Lệnh kế tiếp được áp dụng nhưng trả Unknown — để thử đối soát.
    void FailNextWithUnknown();
}
