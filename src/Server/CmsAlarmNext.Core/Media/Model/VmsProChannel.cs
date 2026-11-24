namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Trạng thái kênh theo VMS Pro (<c>CurrentState</c>, kiểm trên mã VMSPro 2026-11-24).</summary>
public enum VmsChannelState
{
    /// <summary>Giá trị lạ hoặc không có — không suy đoán.</summary>
    Unknown,

    /// <summary>0: VMS chưa quan sát được (đang khởi động). Không phải "mất kết nối".</summary>
    Starting,

    /// <summary>-1: mất kết nối, tắt trên VMS, hoặc vượt license — xem <see cref="VmsProChannel"/> để phân biệt.</summary>
    Offline,

    /// <summary>1: có kết nối.</summary>
    Connected,

    /// <summary>2: có kết nối và đang ghi hình.</summary>
    Recording,
}

/// <summary>Một camera trong danh sách VMS Pro (<c>get_camera_list</c>) — chỉ phần CMS cần, không có link nguồn và mật khẩu.</summary>
/// <param name="EnabledOnVms">false = bị tắt bên VMS.</param>
/// <param name="LicenseLimited">VMS đang tạm dừng camera do vượt license.</param>
public sealed record VmsProChannel(
    Guid Id,
    string Name,
    string IpAddress,
    string Codec,
    string SubCodec,
    bool EnabledOnVms,
    bool LicenseLimited,
    bool CanPtz,
    VmsChannelState State);

/// <summary>Thông tin đăng nhập một máy chủ VMS Pro. <c>ToString</c> không in mật khẩu.</summary>
public sealed record VmsProCredential(string Host, int ApiPort, string Username, string Password)
{
    public override string ToString() => $"{nameof(VmsProCredential)} {{ {Username}@{Host}:{ApiPort} }}";
}
