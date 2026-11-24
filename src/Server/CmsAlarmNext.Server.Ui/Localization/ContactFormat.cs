using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Chữ, màu và phần che dữ liệu cá nhân của danh bạ.</summary>
internal static class ContactFormat
{
    // Số dấu che cố định: không lộ độ dài
    private const string Hidden = "•••••";

    public static string Problem(ContactProblem problem) =>
        problem.Field is { } field ? $"{UiText.Get("ContactField_" + field)}: {UiText.Get("ContactIssue_" + problem.Issue)}" : UiText.Get("ContactIssue_" + problem.Issue);

    /// <summary>Lỗi ghi theo người: "tên: lỗi; lỗi".</summary>
    public static IEnumerable<string> ProblemLines(CatalogWriteResult<ContactProblem> result, Func<int, string> describePosition) =>
        result.Problems.GroupBy(p => p.Position).Select(g =>
        {
            var position = describePosition(g.Key);
            var text = string.Join("; ", g.Select(p => Problem(p.Problem)));
            return position.Length == 0 ? text : $"{position}: {text}";
        });

    public static string State(ContactRow contact) =>
        UiText.Get(contact.Deleted ? "ContactState_Deleted" : contact.Settings.Enabled ? "ContactState_On" : "ContactState_Off");

    public static Color StateColor(ContactRow contact) => !contact.Deleted && contact.Settings.Enabled ? UiTheme.StatusOk : UiTheme.StatusOff;

    /// <summary>Số luật đang dùng; chưa biết ⇒ "?".</summary>
    public static string RuleCount(IReadOnlyDictionary<Guid, int>? counts, Guid contactId) =>
        counts is null ? "?" : UiFormat.Number(counts.GetValueOrDefault(contactId));

    public static string MaskPhone(string phone) => Mask(phone, 2, 3);

    public static string MaskZaloId(string zaloId) => Mask(zaloId, 2, 2);

    /// <summary>Giữ chữ đầu và tên miền: "a•••••@b.vn".</summary>
    public static string MaskEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var at = email.LastIndexOf('@');
        return at <= 0 ? Mask(email, 0, 0) : email[..1] + Hidden + email[at..];
    }

    /// <summary>Chuỗi ngắn (không còn đủ chữ để che) ⇒ che hết.</summary>
    private static string Mask(string value, int head, int tail)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length == 0 ? string.Empty
            : value.Length < head + tail + 3 ? Hidden
            : value[..head] + Hidden + value[^tail..];
    }
}
