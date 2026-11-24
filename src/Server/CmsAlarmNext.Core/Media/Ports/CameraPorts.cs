using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Media.Ports;

/// <summary>Một dòng nhật ký thao tác: mã ổn định lưu CSDL, chữ hiện trên trang Nhật ký thao tác, chi tiết. Không bao giờ chứa mật khẩu / link có tài khoản.</summary>
public sealed record CameraAuditEntry(string Code, string Text, string Detail);

/// <summary>Nơi lưu danh mục camera (PostgreSQL, hoặc bộ nhớ ở chế độ mẫu). Ghi nguyên khối: mọi thay đổi + nhật ký trong một giao dịch.</summary>
public interface ICameraStore
{
    /// <summary>Tên hiện trên giao diện (tên CSDL).</summary>
    string Name { get; }

    Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Trả null = đã lưu; trả lỗi nghiệp vụ = không lưu gì (bản ghi đã đổi ở nơi khác, trùng luồng, site không còn…). Lỗi hạ tầng ném ngoại lệ — khi đó
    /// <b>không biết</b> đã lưu hay chưa (mất kết nối lúc commit), nơi gọi phải đọc lại trước lần ghi sau.
    /// </summary>
    Task<CameraProblem?> SaveAsync(
        CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken);
}

/// <summary>Mã hoá mật khẩu camera / máy chủ VMS để lưu.</summary>
public interface ISecretProtector
{
    string Protect(string plainText);

    /// <summary>false = không giải mã được (dữ liệu hỏng, sai khoá) — không được coi là mật khẩu trống.</summary>
    bool TryUnprotect(string protectedText, out string plainText);
}

/// <summary>Danh mục site của Directory (vai trò Media không đọc bảng của Directory).</summary>
public interface ISiteDirectory
{
    /// <summary>true / false = có / không; null = chưa biết (danh mục chưa nạp) ⇒ để khoá ngoại ở CSDL quyết định.</summary>
    bool? Exists(Guid siteId);
}
