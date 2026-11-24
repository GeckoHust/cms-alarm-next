using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.Notification;

namespace CmsAlarmNext.Server.Demo;

/// <summary>Người nhận mẫu cho <c>--no-db</c> (LCB-04). Số, email, Zalo ID là giả (số 0900 000 …, miền example.com). Luật vẫn là luật thật của lõi.</summary>
internal static class DemoContacts
{
    public static MemoryContactStore CreateStore() => new(ContactCatalogState.Create(
    [
        Row("Trực ban ca ngày", "0900000001", "truc.ngay@example.com", "900000000001", "Ca 06:00 – 18:00"),
        Row("Trực ban ca đêm", "0900000002", "truc.dem@example.com", string.Empty, "Ca 18:00 – 06:00"),
        Row("Trưởng kho", "+84900000003", string.Empty, "900000000003", string.Empty),
        Row("Kỹ thuật", string.Empty, "ky.thuat@example.com", string.Empty, string.Empty),
        Row("Nhân viên nghỉ phép", "0900000005", string.Empty, string.Empty, string.Empty, enabled: false),
        Row("Nhân viên đã nghỉ", "0900000006", string.Empty, string.Empty, string.Empty, deleted: true),
    ]));

    private static ContactRow Row(string name, string phone, string email, string zaloId, string note, bool enabled = true, bool deleted = false) =>
        new(Guid.NewGuid(), 1, new ContactDraft(name, phone, email, zaloId, enabled, note), deleted);
}
