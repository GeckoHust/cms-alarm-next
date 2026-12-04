using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Sites;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Đọc số liệu site từ các danh mục trong bộ nhớ cho Tổng quan, Bảng điều khiển site, trang Site (GD-05c / GD-05d). Danh mục chưa nạp ⇒ null (chưa rõ),
/// không bao giờ là danh sách rỗng.
/// </summary>
internal static class SiteData
{
    /// <summary>Số phiên bản các danh mục số liệu site dựa vào; khác nhau = tính lại.</summary>
    internal sealed record Versions(
        long Devices, long DeviceLive, bool CamerasLoaded, long Cameras, long CameraLive, MapVersions Maps, long Rules, bool RulesLoaded, long Alarms,
        bool ArmsLoaded, long Arms);

    public static Versions ReadVersions(UiServices services)
    {
        long devices, live;
        try
        {
            devices = services.Devices.ConfigurationVersion;
            live = services.Devices.LiveVersion;
        }
        catch (InvalidOperationException)
        {
            devices = live = -1;
        }

        return new Versions(
            devices, live, services.Cameras.IsLoaded, services.Cameras.ConfigurationVersion, services.Cameras.LiveVersion,
            services.Maps.Versions, services.Rules.Versions.Rules, services.Rules.Versions.RulesLoaded, services.Maps.Alarms.Version,
            services.Arms.IsLoaded, services.Arms.Version);
    }

    /// <summary>Thẻ Local + thẻ từng site. Local: tên đã đặt (GD-05g); chưa có mô tả ⇒ "Máy chủ này".</summary>
    public static SystemOverview Read(UiServices services)
    {
        var input = new SiteOverviewInput(
            TryRead(services.Devices.GetSites),
            TryRead(services.Devices.GetDevices),
            services.Cameras.IsLoaded ? services.Cameras.GetCameras() : null,
            services.Cameras.IsLoaded ? services.Cameras.GetStatuses() : null,
            services.Maps.Versions.MapsLoaded ? [.. services.Maps.State.Maps.Values] : null,
            services.Rules.Versions.RulesLoaded ? [.. services.Rules.State.Rules.Values] : null,
            services.Maps.Alarms.GetActive(),
            services.Arms.IsLoaded ? services.Arms.States : null);
        var localText = SitePicker.LocalTextOf(services.Devices);
        var local = SitePicker.Local;
        return SiteOverviewBuilder.Build(input, localText, local.Description.Length > 0 ? local.Description : UiText.Get("Site_LocalDescription"));
    }

    /// <summary>Danh mục thiết bị chưa nạp ném <see cref="InvalidOperationException"/> ⇒ null (chưa rõ), không phải danh sách rỗng.</summary>
    public static IReadOnlyList<T>? TryRead<T>(Func<IReadOnlyList<T>> read)
    {
        try
        {
            return read();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
