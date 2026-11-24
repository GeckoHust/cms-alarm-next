using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Media.Ports;

public enum VmsProError
{
    /// <summary>Không kết nối được (máy tắt, sai địa chỉ / cổng, mất mạng).</summary>
    Unreachable,
    Timeout,

    /// <summary>VMS từ chối đăng nhập (403): sai tài khoản / mật khẩu, hoặc IP máy này bị chặn.</summary>
    LoginRefused,

    /// <summary>VMS bận, đang khởi động lại hoặc hết phiên đăng nhập (503).</summary>
    Busy,

    /// <summary>VMS không nhận phiên vừa đăng nhập lại (401 hai lần).</summary>
    SessionRejected,

    /// <summary>VMS trả lời từ chối thao tác (thiếu quyền, không được vào site…).</summary>
    Rejected,

    /// <summary>Bản VMS Pro chưa có lệnh này (404).</summary>
    NotSupported,

    /// <summary>Trả lời không đúng dạng (không phải VMS Pro, proxy chen giữa, quá lớn…).</summary>
    InvalidResponse,
}

/// <summary>Đổi lỗi VMS Pro sang lý do hiện trên giao diện.</summary>
public static class VmsProErrors
{
    public static CameraStatusReason ToReason(VmsProError error) => error switch
    {
        VmsProError.Unreachable => CameraStatusReason.VmsUnreachable,
        VmsProError.Timeout => CameraStatusReason.VmsTimeout,
        VmsProError.LoginRefused => CameraStatusReason.VmsLoginRefused,
        VmsProError.Busy => CameraStatusReason.VmsBusy,
        VmsProError.SessionRejected => CameraStatusReason.VmsSessionRejected,
        VmsProError.Rejected => CameraStatusReason.VmsRejected,
        VmsProError.NotSupported => CameraStatusReason.VmsNotSupported,
        _ => CameraStatusReason.VmsInvalidResponse,
    };
}

/// <summary>Lỗi gọi VMS Pro. Thông báo chỉ để ghi log (không có mật khẩu / token); giao diện hiện theo <see cref="Error"/>.</summary>
public sealed class VmsProException : Exception
{
    public VmsProException(VmsProError error, string message, Exception? innerException = null)
        : base(message, innerException) => Error = error;

    public VmsProError Error { get; }
}

/// <summary>
/// API VMS Pro. Mỗi thông tin đăng nhập dùng một phiên chung cho mọi lệnh. Lỗi ném <see cref="VmsProException"/> — lỗi không bao giờ trả về danh sách rỗng.
/// <c>userInitiated</c>: người dùng bấm (kiểm tra, lấy danh sách) ⇒ luôn thử đăng nhập; false (hỏi định kỳ) ⇒ sau khi bị từ chối đăng nhập thì ngừng thử một thời
/// gian, tránh khoá tài khoản VMS.
/// </summary>
public interface IVmsProApi
{
    /// <summary>Camera tài khoản này được xem trên máy chủ VMS.</summary>
    Task<IReadOnlyList<VmsProChannel>> GetChannelsAsync(VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken);

    /// <summary>Trạng thái các camera VMS đang chạy và tài khoản được xem (nhẹ hơn danh sách). Camera vắng mặt = VMS không cho biết.</summary>
    Task<IReadOnlyDictionary<Guid, VmsChannelState>> GetStatesAsync(
        VmsProCredential credential, bool userInitiated, CancellationToken cancellationToken);
}
