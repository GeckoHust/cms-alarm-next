using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Devices;

/// <summary>
/// Luật cảnh báo nhìn từ danh mục thiết bị (vai trò Directory không đọc bảng luật — LCB-03). Hai hàm hỏi được gọi <b>trong khoá</b> của danh mục thiết bị: phải trả ngay từ ảnh
/// chụp, không lấy khoá, không gọi ngược lại danh mục thiết bị.
/// </summary>
internal interface IDeviceRuleUsage
{
    /// <summary>Số luật có đầu vào hoặc output thuộc các thiết bị này; null = chưa biết (danh mục luật chưa nạp) — không được coi là 0.</summary>
    int? CountRules(IReadOnlyCollection<Guid> deviceIds);

    /// <summary>Luật dùng các kênh này; null = chưa biết.</summary>
    IReadOnlyList<ChannelRuleUsage>? FindRules(IReadOnlyCollection<ChannelKey> channels);

    /// <summary>
    /// Các kênh đã bị xoá hẳn (nơi lưu đã commit): luật của kênh vào mất theo, output mất khỏi luật. Gọi ngoài mọi khoá. Không ném lỗi — kênh đã xoá rồi, lỗi đọc lại chỉ báo và
    /// thử lại ở nền.
    /// </summary>
    Task OnChannelsDeletedAsync(IReadOnlyCollection<ChannelKey> channels);
}

/// <summary>Một luật bị ảnh hưởng khi xoá kênh.</summary>
/// <param name="Input">Đầu vào của luật nằm trong các kênh bị xoá ⇒ luật mất theo; null = luật còn.</param>
/// <param name="Outputs">Output của luật nằm trong các kênh bị xoá.</param>
internal sealed record ChannelRuleUsage(string RuleName, ChannelKey? Input, IReadOnlyList<ChannelKey> Outputs);
