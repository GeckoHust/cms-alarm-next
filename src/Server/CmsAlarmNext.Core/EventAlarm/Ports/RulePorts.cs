using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;

namespace CmsAlarmNext.Core.EventAlarm.Ports;

/// <summary>Nơi lưu luật cảnh báo (PostgreSQL, hoặc bộ nhớ ở chế độ mẫu).</summary>
public interface IRuleStore : ICatalogStore<RuleCatalogState, RuleChangeSet, RuleProblem>;

/// <summary>Kênh vào / ra của Directory (vai trò Event &amp; Alarm không đọc bảng thiết bị). Trả ngay từ bộ nhớ; chưa nạp ⇒ <see cref="LookupState.Unknown"/>.</summary>
public interface IPointDirectory
{
    Lookup<PointInfo> FindInput(InputRef input);

    Lookup<PointInfo> FindOutput(OutputRef output);
}

/// <summary>Camera của vai trò Media.</summary>
public interface ICameraDirectory
{
    Lookup<CameraInfo> FindCamera(Guid cameraId);
}

/// <summary>Danh bạ của vai trò Notification.</summary>
public interface IContactDirectory
{
    Lookup<ContactInfo> FindContact(Guid contactId);
}
