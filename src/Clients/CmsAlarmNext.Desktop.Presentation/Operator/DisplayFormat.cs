using System.Globalization;
using System.Text;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Desktop.Presentation.Operator;

/// <summary>
/// Định dạng chữ hiển thị dùng chung cho màn trực ban. Thời gian định dạng sẵn ở ViewModel (binding WPF định dạng theo
/// <c>FrameworkElement.Language</c>, không theo ngôn ngữ đang chọn). Giờ hiển thị theo giờ máy trạm.
/// </summary>
public static class DisplayFormat
{
    public static string Time(DateTimeOffset value) =>
        value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public static string DateTime(DateTimeOffset value, ILocalizer localizer) =>
        value.ToLocalTime().ToString(
            localizer.Language == Languages.English ? "yyyy-MM-dd HH:mm:ss" : "dd/MM/yyyy HH:mm:ss",
            CultureInfo.InvariantCulture);

    public static string Format(ILocalizer localizer, string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, localizer[key], args);

    public static string Arm(ArmState state, ILocalizer localizer) => localizer[state switch
    {
        ArmState.Armed => "Arm_Armed",
        ArmState.Disarmed => "Arm_Disarmed",
        _ => "Arm_Unknown",
    }];

    public static string Link(LinkHealth link, ILocalizer localizer) => localizer[link switch
    {
        LinkHealth.Online => "Link_Online",
        LinkHealth.Degraded => "Link_Degraded",
        LinkHealth.Offline => "Link_Offline",
        _ => "Link_Unknown",
    }];

    /// <summary>Tên sự kiện theo mã; mã chưa có bản dịch thì hiện chính mã (không giấu sự kiện lạ).</summary>
    public static string Event(string code, ILocalizer localizer)
    {
        var key = "Event_" + code;
        var text = localizer[key];
        return text == key ? code : text;
    }
}

/// <summary>Tìm kiếm tiếng Việt không phân biệt dấu / hoa thường: "cau giay" khớp "Cầu Giấy".</summary>
public static class TextSearch
{
    /// <summary>Bỏ dấu, đ → d, chữ thường.</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            // "đ" là chữ riêng, không tách thành d + dấu khi chuẩn hoá.
            builder.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    /// <summary>Mọi từ trong câu tìm phải có trong <paramref name="foldedTarget"/> (đã <see cref="Fold"/>). Câu tìm rỗng = khớp.</summary>
    public static bool Matches(string foldedTarget, string? query)
    {
        var terms = Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return terms.All(term => foldedTarget.Contains(term, StringComparison.Ordinal));
    }
}
