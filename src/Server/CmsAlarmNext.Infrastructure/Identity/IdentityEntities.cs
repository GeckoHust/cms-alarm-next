using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.Identity;

/// <summary>Bảng <c>users</c> (kế hoạch đăng nhập mục 3.6). Thời gian UTC (<c>timestamptz</c>).</summary>
public sealed class UserEntity
{
    public long Id { get; set; }

    public required string Login { get; set; }

    /// <summary>Tên chuẩn hoá (chữ thường) — chỉ mục duy nhất: không có hai tài khoản chỉ khác hoa / thường.</summary>
    public required string LoginNormalized { get; set; }

    public required string DisplayName { get; set; }

    public required string PasswordHash { get; set; }

    public bool IsDisabled { get; set; }

    public bool MustChangePassword { get; set; }

    public int FailedLoginCount { get; set; }

    public DateTimeOffset? LockoutEnd { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public DateTimeOffset PasswordChangedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<UserRoleEntity> Roles { get; } = [];
}

/// <summary>Bảng <c>roles</c>. Vai trò hệ thống (Quản trị): <see cref="IsSystem"/> = true, chỉ một (chỉ mục duy nhất có điều kiện).</summary>
public sealed class RoleEntity
{
    public long Id { get; set; }

    public required string Name { get; set; }

    public required string NameNormalized { get; set; }

    public string? Description { get; set; }

    public bool IsSystem { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<RolePermissionEntity> Permissions { get; } = [];
}

/// <summary>Bảng <c>role_permissions</c>: khoá quyền theo danh mục <c>Core.Directory.Model.Permissions</c>.</summary>
public sealed class RolePermissionEntity
{
    public long RoleId { get; set; }

    public required string Permission { get; set; }
}

/// <summary>Bảng <c>user_roles</c>.</summary>
public sealed class UserRoleEntity
{
    public long UserId { get; set; }

    public long RoleId { get; set; }

    public RoleEntity? Role { get; set; }
}

internal sealed class UserEntityConfiguration : IEntityTypeConfiguration<UserEntity>
{
    public void Configure(EntityTypeBuilder<UserEntity> entity)
    {
        entity.ToTable("users");
        entity.HasKey(e => e.Id).HasName("pk_users");
        entity.Property(e => e.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        entity.Property(e => e.Login).HasColumnName("login").HasMaxLength(100);
        entity.Property(e => e.LoginNormalized).HasColumnName("login_normalized").HasMaxLength(100);
        entity.HasIndex(e => e.LoginNormalized).IsUnique().HasDatabaseName("ux_users_login_normalized");
        entity.Property(e => e.DisplayName).HasColumnName("display_name").HasMaxLength(200);
        entity.Property(e => e.PasswordHash).HasColumnName("password_hash").HasMaxLength(500);
        entity.Property(e => e.IsDisabled).HasColumnName("is_disabled");
        entity.Property(e => e.MustChangePassword).HasColumnName("must_change_password");
        entity.Property(e => e.FailedLoginCount).HasColumnName("failed_login_count");
        entity.Property(e => e.LockoutEnd).HasColumnName("lockout_end").HasColumnType("timestamptz");
        entity.Property(e => e.LastLoginAt).HasColumnName("last_login_at").HasColumnType("timestamptz");
        entity.Property(e => e.PasswordChangedAt).HasColumnName("password_changed_at").HasColumnType("timestamptz");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
        entity.HasMany(e => e.Roles).WithOne().HasForeignKey(r => r.UserId).HasConstraintName("fk_user_roles_users").OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RoleEntityConfiguration : IEntityTypeConfiguration<RoleEntity>
{
    public void Configure(EntityTypeBuilder<RoleEntity> entity)
    {
        entity.ToTable("roles");
        entity.HasKey(e => e.Id).HasName("pk_roles");
        entity.Property(e => e.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(100);
        entity.Property(e => e.NameNormalized).HasColumnName("name_normalized").HasMaxLength(100);
        entity.HasIndex(e => e.NameNormalized).IsUnique().HasDatabaseName("ux_roles_name_normalized");
        entity.Property(e => e.Description).HasColumnName("description").HasMaxLength(500);
        entity.Property(e => e.IsSystem).HasColumnName("is_system");
        // Chỉ một vai trò hệ thống
        entity.HasIndex(e => e.IsSystem).IsUnique().HasFilter("is_system").HasDatabaseName("ux_roles_single_system");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
        entity.HasMany(e => e.Permissions).WithOne().HasForeignKey(p => p.RoleId).HasConstraintName("fk_role_permissions_roles")
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RolePermissionEntityConfiguration : IEntityTypeConfiguration<RolePermissionEntity>
{
    public void Configure(EntityTypeBuilder<RolePermissionEntity> entity)
    {
        entity.ToTable("role_permissions");
        entity.HasKey(e => new { e.RoleId, e.Permission }).HasName("pk_role_permissions");
        entity.Property(e => e.RoleId).HasColumnName("role_id");
        entity.Property(e => e.Permission).HasColumnName("permission").HasMaxLength(100);
    }
}

internal sealed class UserRoleEntityConfiguration : IEntityTypeConfiguration<UserRoleEntity>
{
    public void Configure(EntityTypeBuilder<UserRoleEntity> entity)
    {
        entity.ToTable("user_roles");
        entity.HasKey(e => new { e.UserId, e.RoleId }).HasName("pk_user_roles");
        entity.Property(e => e.UserId).HasColumnName("user_id");
        entity.Property(e => e.RoleId).HasColumnName("role_id");
        entity.HasIndex(e => e.RoleId).HasDatabaseName("ix_user_roles_role_id");
        entity.HasOne(e => e.Role).WithMany().HasForeignKey(e => e.RoleId).HasConstraintName("fk_user_roles_roles").OnDelete(DeleteBehavior.Cascade);
    }
}
