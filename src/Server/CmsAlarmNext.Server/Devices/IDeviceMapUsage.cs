using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Devices;

/// <summary>
/// Bản đồ nhìn từ danh mục thiết bị (MAP-06): số mục bản đồ ở hộp xoá, đọc lại bản đồ sau khi xoá kênh. Hai hàm đếm được gọi <b>trong khoá</b> của danh mục thiết bị: trả ngay
/// từ ảnh chụp, không lấy khoá, không gọi ngược lại danh mục thiết bị.
/// </summary>
internal interface IDeviceMapUsage
{
    /// <summary>Số mục bản đồ của mọi kênh thuộc các thiết bị này; null = chưa biết (danh mục bản đồ chưa nạp) — không được coi là 0.</summary>
    int? CountItemsOfDevices(IReadOnlyCollection<Guid> deviceIds);

    /// <summary>Số mục bản đồ của các kênh này; null = chưa biết.</summary>
    int? CountItems(IReadOnlyCollection<ChannelKey> channels);

    /// <summary>
    /// Các kênh đã bị xoá hẳn (nơi lưu đã commit): mục bản đồ của chúng mất theo (CSDL: khoá ngoại CASCADE). Gọi ngoài mọi khoá. Không ném lỗi — kênh đã xoá rồi, lỗi đọc lại chỉ báo
    /// và thử lại ở nền.
    /// </summary>
    Task OnChannelsDeletedAsync(IReadOnlyCollection<ChannelKey> channels);
}
