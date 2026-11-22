namespace CmsAlarmNext.Core.Directory.Ports;

public enum PasswordVerification
{
    Failed,
    Success,

    /// <summary>Đúng mật khẩu nhưng chuỗi băm dùng tham số cũ → nên băm lại và lưu.</summary>
    SuccessRehashNeeded,
}

/// <summary>Băm mật khẩu. Tốn CPU có chủ đích (~0,2–0,5 s) — không gọi trên luồng giao diện.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>Chuỗi băm hỏng / không nhận dạng được → <see cref="PasswordVerification.Failed"/>, không ném lỗi.</summary>
    PasswordVerification Verify(string passwordHash, string password);
}
