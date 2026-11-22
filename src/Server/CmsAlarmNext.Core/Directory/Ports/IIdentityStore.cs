using CmsAlarmNext.Core.Directory.Model;

namespace CmsAlarmNext.Core.Directory.Ports;

/// <summary>Dữ liệu tạo tài khoản quản trị mặc định (mật khẩu đã băm).</summary>
public sealed record DefaultAdministratorSeed(string Login, string DisplayName, string PasswordHash, string SystemRoleName);

/// <summary>
/// Lưu trữ người dùng / vai trò của Directory. Lỗi lưu trữ ném ngoại lệ — nơi gọi coi là "không xác thực được" (fail-closed).
/// Thời gian truyền vào là UTC.
/// </summary>
public interface IIdentityStore
{
    /// <param name="normalizedLogin">Tên đã chuẩn hoá bằng <see cref="LoginName.Normalize"/>.</param>
    Task<UserAccount?> FindByLoginAsync(string normalizedLogin, CancellationToken cancellationToken);

    /// <summary>
    /// Tăng bộ đếm sai một cách nguyên tử; đủ <see cref="LockoutPolicy.MaxFailedAttempts"/> thì khoá đến <c>now + LockoutDuration</c>
    /// và đặt bộ đếm về 0. Trả trạng thái sau khi ghi.
    /// </summary>
    Task<FailedLoginState> RegisterFailedLoginAsync(long userId, LockoutPolicy policy, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Đăng nhập đúng: đặt lại bộ đếm sai / khoá, ghi thời điểm; <paramref name="rehashedPassword"/> khác null → thay chuỗi băm.</summary>
    Task RecordSuccessfulLoginAsync(long userId, DateTimeOffset now, string? rehashedPassword, CancellationToken cancellationToken);

    /// <summary>Đổi mật khẩu: lưu chuỗi băm mới, bỏ cờ buộc đổi, đặt lại bộ đếm sai / khoá.</summary>
    Task UpdatePasswordAsync(long userId, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Kiểm nhanh (không khoá): bảng người dùng trống và chưa từng tạo quản trị mặc định.</summary>
    Task<bool> IsDefaultAdministratorNeededAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Trong một giao dịch, loại trừ tiến trình khác: kiểm lại điều kiện, tạo vai trò hệ thống nếu chưa có, tạo tài khoản, gán vai trò,
    /// ghi dấu đã tạo. Trả true nếu vừa tạo; false nếu điều kiện không còn đúng.
    /// </summary>
    Task<bool> TryCreateDefaultAdministratorAsync(DefaultAdministratorSeed seed, DateTimeOffset now, CancellationToken cancellationToken);
}
