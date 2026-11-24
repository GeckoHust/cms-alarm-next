using System.Collections.Immutable;

namespace CmsAlarmNext.Core.Notification.Model;

/// <summary>
/// Người nhận trong Danh bạ — phần người dùng nhập. Mỗi người tối đa một số điện thoại, một email, một Zalo ID; cần ít nhất một. <paramref name="Enabled"/> false = tạm ngừng
/// nhận. Dữ liệu cá nhân: <c>ToString</c> chỉ in tên.
/// </summary>
public sealed record ContactDraft(string Name, string Phone, string Email, string ZaloId, bool Enabled, string Note)
{
    public const int MaxNameLength = 100;
    public const int MaxPhoneLength = 16;
    public const int MaxEmailLength = 254;
    public const int MaxZaloIdLength = 50;
    public const int MaxNoteLength = 1000;

    public override string ToString() => $"{nameof(ContactDraft)} {{ {Name}, enabled {Enabled} }}";
}

/// <summary>Người nhận trong danh mục và nơi lưu. <paramref name="Deleted"/>: xoá mềm (ẩn, khôi phục được).</summary>
public sealed record ContactRow(Guid Id, long Revision, ContactDraft Settings, bool Deleted);

/// <summary>Toàn bộ Danh bạ (kể cả đã xoá mềm). Bất biến: mọi thay đổi tạo trạng thái mới.</summary>
public sealed record ContactCatalogState(ImmutableDictionary<Guid, ContactRow> Contacts)
{
    public static ContactCatalogState Empty { get; } = new(ImmutableDictionary<Guid, ContactRow>.Empty);

    public static ContactCatalogState Create(IEnumerable<ContactRow> contacts) => new(contacts.ToImmutableDictionary(c => c.Id));
}

/// <summary>Thay đổi cần lưu. <c>Old</c> mang số phiên bản lúc đọc — nơi lưu chỉ cập nhật khi bản ghi còn đúng phiên bản đó. Chỉ xoá mềm nên không có "bị bỏ".</summary>
public sealed record ContactChangeSet(IReadOnlyList<ContactRow> Added, IReadOnlyList<(ContactRow Old, ContactRow New)> Changed)
{
    public bool IsEmpty => Added.Count + Changed.Count == 0;

    public static ContactChangeSet Diff(ContactCatalogState before, ContactCatalogState after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (before.Contacts.Keys.Any(id => !after.Contacts.ContainsKey(id)))
        {
            throw new InvalidOperationException("Danh bạ chỉ xoá mềm — không được bỏ hẳn bản ghi");
        }

        return new ContactChangeSet(
            [.. after.Contacts.Values.Where(c => !before.Contacts.ContainsKey(c.Id))],
            [.. after.Contacts.Values.Where(c => before.Contacts.TryGetValue(c.Id, out var old) && old != c).Select(c => (before.Contacts[c.Id], c))]);
    }
}
