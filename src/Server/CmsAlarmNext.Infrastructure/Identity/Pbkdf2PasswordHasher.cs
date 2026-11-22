using System.Globalization;
using System.Security.Cryptography;
using CmsAlarmNext.Core.Directory.Ports;

namespace CmsAlarmNext.Infrastructure.Identity;

/// <summary>
/// Băm mật khẩu PBKDF2-HMAC-SHA256 (có sẵn trong .NET, không thêm gói). Định dạng lưu:
/// <c>pbkdf2-sha256$&lt;số vòng&gt;$&lt;salt base64&gt;$&lt;băm base64&gt;</c> — đổi số vòng về sau được: chuỗi cũ vẫn kiểm được và báo cần băm lại.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    public const int DefaultIterations = 600_000;
    private const string Prefix = "pbkdf2-sha256";
    private const int SaltSize = 16;
    private const int HashSize = 32;

    // Chặn chuỗi băm bị sửa trong CSDL với số vòng cực lớn (treo CPU khi đăng nhập)
    private const int MaxIterations = 10_000_000;

    private readonly int _iterations;

    /// <param name="iterations">Mặc định 600 000 (kế hoạch mục 3.3). Test dùng số nhỏ cho nhanh.</param>
    public Pbkdf2PasswordHasher(int iterations = DefaultIterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaxIterations);
        _iterations = iterations;
    }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, _iterations, HashAlgorithmName.SHA256, HashSize);
        return string.Join('$', Prefix, _iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public PasswordVerification Verify(string passwordHash, string password)
    {
        if (string.IsNullOrEmpty(passwordHash) || password is null)
        {
            return PasswordVerification.Failed;
        }

        var parts = passwordHash.Split('$');
        if (parts.Length != 4
            || !string.Equals(parts[0], Prefix, StringComparison.Ordinal)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || iterations is < 1 or > MaxIterations
            || !TryDecode(parts[2], out var salt) || salt.Length == 0
            || !TryDecode(parts[3], out var expected) || expected.Length is 0 or > 64)
        {
            return PasswordVerification.Failed;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        if (!CryptographicOperations.FixedTimeEquals(actual, expected))
        {
            return PasswordVerification.Failed;
        }

        return iterations < _iterations || expected.Length != HashSize || salt.Length != SaltSize
            ? PasswordVerification.SuccessRehashNeeded
            : PasswordVerification.Success;
    }

    private static bool TryDecode(string value, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }
}
