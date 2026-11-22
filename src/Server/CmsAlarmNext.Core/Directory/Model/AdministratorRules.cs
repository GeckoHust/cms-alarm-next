namespace CmsAlarmNext.Core.Directory.Model;

/// <summary>Trạng thái một tài khoản xét theo quyền quản trị (sau khi áp thay đổi định làm).</summary>
public sealed record AccountAdminState(long UserId, bool IsDisabled, bool HasSystemRole);

/// <summary>
/// Luật "luôn còn ít nhất một quản trị đang hoạt động" (kế hoạch mục 3.2 luật 6). Khoá tạm do sai mật khẩu vẫn tính là hoạt động.
/// Dùng khi vô hiệu hoá / xoá người dùng hoặc bỏ vai trò Quản trị (DN-02): truyền trạng thái mọi tài khoản SAU thay đổi.
/// </summary>
public static class AdministratorRules
{
    public static bool HasActiveAdministrator(IEnumerable<AccountAdminState> accountsAfterChange)
    {
        ArgumentNullException.ThrowIfNull(accountsAfterChange);
        return accountsAfterChange.Any(a => a.HasSystemRole && !a.IsDisabled);
    }
}
