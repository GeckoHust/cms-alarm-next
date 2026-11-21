using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>Nhật ký thao tác mẫu. Bản thật: lõi ghi nhật ký trong UseCase; giao diện chỉ đọc.</summary>
internal sealed class DemoAuditFeed : IAuditFeed
{
    private readonly SequencedBuffer<AuditEntry> _buffer = new(2000);
    private readonly TimeProvider _time;

    public DemoAuditFeed(TimeProvider time)
    {
        _time = time;
        var start = time.GetUtcNow();
        Seed(start.AddHours(-26), "operator01", AuditSource.Workstation, "DISARM", "Kho Hà Nội — toàn bộ");
        Seed(start.AddHours(-20), "Lịch", AuditSource.Schedule, "ARM toàn phần", "Kho Hà Nội — lịch 22:00");
        Seed(start.AddHours(-3), "admin", AuditSource.ServerConsole, "Bỏ qua vùng", "KHO1-02/DI5 Cửa kho phụ — tới 18:00, lý do: sửa cảm biến");
        Seed(start.AddHours(-2), "operator02", AuditSource.Workstation, "ARM cưỡng bức", "CN Đà Nẵng — bỏ qua 1 vùng đang mở");
        Seed(start.AddMinutes(-30), "Hệ thống", AuditSource.System, "Chưa ARM đúng giờ", "Chi nhánh 2 — quá giờ đóng 21:30");
    }

    public IReadOnlyList<AuditEntry> GetSince(long afterSequence) => _buffer.GetSince(afterSequence);

    public void Record(string user, AuditSource source, string action, string detail) =>
        Seed(_time.GetUtcNow(), user, source, action, detail);

    private void Seed(DateTimeOffset at, string user, AuditSource source, string action, string detail) =>
        _buffer.Append(seq => new AuditEntry(seq, at, user, source, action, detail));
}
