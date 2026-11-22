using System.Collections.Frozen;

namespace CmsAlarmNext.Core.Directory.Model;

/// <summary>Một vai trò gán cho người dùng, như đọc từ CSDL (tập quyền chưa lọc).</summary>
public sealed record RoleGrant(string Name, bool IsSystem, IReadOnlyCollection<string> Permissions);

/// <summary>
/// Quyền thực tế của một người dùng. Fail-closed: chỉ khoá có trong <see cref="Permissions"/> mới được cấp; không vai trò → không quyền.
/// Vai trò hệ thống (Quản trị) có mọi quyền trong danh mục, kể cả quyền thêm ở bản sau.
/// </summary>
public sealed class PermissionSet
{
    private readonly FrozenSet<string> _granted;

    private PermissionSet(bool isAdministrator, FrozenSet<string> granted)
    {
        IsAdministrator = isAdministrator;
        _granted = granted;
    }

    public static PermissionSet None { get; } = new(false, FrozenSet<string>.Empty);

    public static PermissionSet Administrator { get; } = new(true, FrozenSet<string>.Empty);

    public bool IsAdministrator { get; }

    /// <summary>Các quyền được cấp (quản trị: toàn bộ danh mục).</summary>
    public IReadOnlyCollection<string> Granted => IsAdministrator ? Permissions.All : _granted;

    public bool Has(string? permission) =>
        Permissions.IsKnown(permission) && (IsAdministrator || _granted.Contains(permission!));

    /// <summary>
    /// Hợp quyền của các vai trò. Khoá quyền không có trong danh mục (vd quyền đã bỏ ở bản mới) bị bỏ qua và báo qua
    /// <paramref name="unknownPermission"/> (tên vai trò, khoá quyền).
    /// </summary>
    public static PermissionSet FromRoles(IEnumerable<RoleGrant> roles, Action<string, string>? unknownPermission = null)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var granted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            if (role.IsSystem)
            {
                return Administrator;
            }

            foreach (var permission in role.Permissions)
            {
                if (Permissions.IsKnown(permission))
                {
                    granted.Add(permission);
                }
                else
                {
                    unknownPermission?.Invoke(role.Name, permission);
                }
            }
        }

        return granted.Count == 0 ? None : new PermissionSet(false, granted.ToFrozenSet(StringComparer.Ordinal));
    }
}
