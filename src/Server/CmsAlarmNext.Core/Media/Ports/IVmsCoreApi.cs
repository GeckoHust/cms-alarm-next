using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Media.Ports;

/// <summary>API của VMS Core đang chạy trên máy này. Không ném lỗi mạng: kết quả "không rõ" là giá trị trả về.</summary>
public interface IVmsCoreApi
{
    Task<bool> PingAsync(CancellationToken cancellationToken);

    /// <summary>Đăng ký nguồn kéo. <paramref name="fullUrl"/> có tài khoản — không được ghi log.</summary>
    Task<AddProxyReply> AddProxyAsync(string stream, string fullUrl, CancellationToken cancellationToken);

    /// <summary>true = Core xác nhận không còn proxy này.</summary>
    Task<bool> RemoveProxyAsync(string stream, CancellationToken cancellationToken);

    /// <summary>Luồng đang có trên Core theo tên; null = không hỏi được (khác danh sách rỗng hợp lệ).</summary>
    Task<IReadOnlyDictionary<string, VmsCoreStream>?> GetStreamsAsync(CancellationToken cancellationToken);
}
