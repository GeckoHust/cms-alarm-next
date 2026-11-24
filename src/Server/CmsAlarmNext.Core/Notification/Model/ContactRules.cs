using System.Net.Mail;

namespace CmsAlarmNext.Core.Notification.Model;

/// <summary>Mã lỗi danh bạ — giao diện đổi sang chữ "ContactIssue_&lt;mã&gt;".</summary>
public enum ContactIssue
{
    NameRequired,
    TextTooLong,
    PhoneInvalid,
    EmailInvalid,
    ZaloIdInvalid,

    /// <summary>Không có số điện thoại, email lẫn Zalo ID — không gửi được gì.</summary>
    AddressRequired,

    /// <summary>Đang dùng trong luật cảnh báo — không xoá được, muốn ngừng thì tắt.</summary>
    InUse,

    /// <summary>Không biết có đang dùng trong luật hay không (danh mục luật chưa nạp) — không cho xoá.</summary>
    UsageUnknown,

    NotFound,
    ModifiedElsewhere,
    PermissionDenied,

    /// <summary>Chưa đọc được danh mục từ CSDL — chưa cho ghi.</summary>
    SourceUnavailable,
}

/// <summary>Trường để báo lỗi đúng ô (chữ "ContactField_&lt;tên&gt;").</summary>
public enum ContactField
{
    Name,
    Phone,
    Email,
    ZaloId,
    Enabled,
    Note,
}

public sealed record ContactProblem(ContactIssue Issue, ContactField? Field = null);

/// <summary>Luật kiểm người nhận (thuần). Kiểm sau khi <see cref="Normalize"/>.</summary>
public static class ContactRules
{
    private const int MinPhoneDigits = 8;

    /// <summary>Cắt khoảng trắng; số điện thoại bỏ khoảng trắng và dấu phân cách ("090 123-45.67" ⇒ "0901234567").</summary>
    public static ContactDraft Normalize(ContactDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft with
        {
            Name = draft.Name.Trim(),
            Phone = string.Concat(draft.Phone.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '(' or ')'))),
            Email = draft.Email.Trim(),
            ZaloId = draft.ZaloId.Trim(),
            Note = draft.Note.Trim(),
        };
    }

    public static IReadOnlyList<ContactProblem> Validate(ContactDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var problems = new List<ContactProblem>();
        if (draft.Name.Length == 0)
        {
            problems.Add(new ContactProblem(ContactIssue.NameRequired, ContactField.Name));
        }

        Length(problems, draft.Name, ContactDraft.MaxNameLength, ContactField.Name);
        Length(problems, draft.Note, ContactDraft.MaxNoteLength, ContactField.Note);
        if (draft.Phone.Length > 0 && !IsPhone(draft.Phone))
        {
            problems.Add(new ContactProblem(ContactIssue.PhoneInvalid, ContactField.Phone));
        }

        if (draft.Email.Length > 0 && !IsEmail(draft.Email))
        {
            problems.Add(new ContactProblem(ContactIssue.EmailInvalid, ContactField.Email));
        }

        if (draft.ZaloId.Length > 0 && !IsZaloId(draft.ZaloId))
        {
            problems.Add(new ContactProblem(ContactIssue.ZaloIdInvalid, ContactField.ZaloId));
        }

        if (draft.Phone.Length + draft.Email.Length + draft.ZaloId.Length == 0)
        {
            problems.Add(new ContactProblem(ContactIssue.AddressRequired, ContactField.Phone));
        }

        return problems;
    }

    // Chữ số ASCII (char.IsDigit nhận cả chữ số hệ khác), một dấu + ở đầu
    private static bool IsPhone(string value)
    {
        var digits = value.StartsWith('+') ? value.AsSpan(1) : value;
        return value.Length <= ContactDraft.MaxPhoneLength && digits.Length >= MinPhoneDigits && !digits.ContainsAnyExceptInRange('0', '9');
    }

    // Một địa chỉ trần: không tên hiển thị ("A <a@b>"), không danh sách, không khoảng trắng / xuống dòng (chèn tiêu đề thư)
    private static bool IsEmail(string value) =>
        value.Length <= ContactDraft.MaxEmailLength
        && !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
        && MailAddress.TryCreate(value, out var address)
        && string.Equals(address.Address, value, StringComparison.Ordinal);

    private static bool IsZaloId(string value) =>
        value.Length <= ContactDraft.MaxZaloIdLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static void Length(List<ContactProblem> problems, string value, int max, ContactField field)
    {
        if (value.Length > max)
        {
            problems.Add(new ContactProblem(ContactIssue.TextTooLong, field));
        }
    }
}
