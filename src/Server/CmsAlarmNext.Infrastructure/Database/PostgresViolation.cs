using Npgsql;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>Vi phạm ràng buộc của PostgreSQL mà nơi lưu đổi sang lỗi nghiệp vụ.</summary>
/// <param name="IsForeignKey">true = khoá ngoại (kể cả RESTRICT); false = trùng (unique / khoá chính).</param>
/// <param name="Constraint">Tên ràng buộc bị vi phạm.</param>
public sealed record PostgresViolation(bool IsForeignKey, string? Constraint)
{
    /// <summary>
    /// Tìm vi phạm unique / khoá ngoại trong chuỗi ngoại lệ; null = lỗi khác (hạ tầng). PostgreSQL 18 báo xoá dòng đang được tham chiếu qua khoá ngoại
    /// <c>ON DELETE RESTRICT</c> bằng mã riêng 23001 (<c>restrict_violation</c>), bản trước 18 báo 23503 — coi như nhau.
    /// </summary>
    public static PostgresViolation? Find(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException pg)
            {
                switch (pg.SqlState)
                {
                    case PostgresErrorCodes.UniqueViolation:
                        return new PostgresViolation(false, pg.ConstraintName);
                    case PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation:
                        return new PostgresViolation(true, pg.ConstraintName);
                }
            }
        }

        return null;
    }
}
