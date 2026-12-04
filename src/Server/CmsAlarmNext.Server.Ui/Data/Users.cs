using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Directory.UseCases;

namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// Người dùng và vai trò (DN-02). Đọc trả ngay từ bộ nhớ (nạp ở nền khi trang gọi <see cref="RefreshAsync"/>); ghi qua lõi — lõi đọc lại quyền
/// <c>users.manage</c> của người thao tác và mọi luật trong giao dịch có khoá. Giao diện chỉ hiện danh sách cho người đã đăng nhập có quyền đó.
/// Ghi ném ngoại lệ = lỗi hạ tầng, <b>không biết</b> đã lưu hay chưa: danh sách tự đọc lại trước khi trả về.
/// </summary>
public interface IUserCatalog
{
    /// <summary>Đã đọc được danh sách ít nhất một lần.</summary>
    bool IsLoaded { get; }

    /// <summary>Tăng mỗi lần <see cref="Directory"/> hoặc <see cref="LoadError"/> đổi.</summary>
    long Version { get; }

    /// <summary>Lý do lần đọc gần nhất không được (null = đọc tốt). Đọc lỗi thì giữ danh sách cũ.</summary>
    string? LoadError { get; }

    UserDirectory Directory { get; }

    /// <summary>Đọc lại ở nền; xong khi một lần đọc bắt đầu SAU lời gọi đã xong. Không ném lỗi (lỗi vào <see cref="LoadError"/>).</summary>
    Task RefreshAsync();

    /// <summary>Mật khẩu tạm do quản trị gõ — người dùng phải đổi ở lần đăng nhập đầu. Không lưu, không ghi log mật khẩu.</summary>
    Task<UserAdminResult> CreateUserAsync(UserDraft draft, string password, AdminUser actor, CancellationToken cancellationToken);

    Task<UserAdminResult> UpdateUserAsync(long userId, UserDraft draft, AdminUser actor, CancellationToken cancellationToken);

    Task<UserAdminResult> SetDisabledAsync(long userId, bool disabled, AdminUser actor, CancellationToken cancellationToken);

    Task<UserAdminResult> ResetPasswordAsync(long userId, string password, AdminUser actor, CancellationToken cancellationToken);

    Task<UserAdminResult> UnlockAsync(long userId, AdminUser actor, CancellationToken cancellationToken);

    Task<UserAdminResult> DeleteUserAsync(long userId, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Thêm (<paramref name="roleId"/> null) hoặc sửa vai trò tuỳ chỉnh.</summary>
    Task<UserAdminResult> SaveRoleAsync(long? roleId, RoleDraft draft, AdminUser actor, CancellationToken cancellationToken);

    Task<UserAdminResult> DeleteRoleAsync(long roleId, AdminUser actor, CancellationToken cancellationToken);
}
