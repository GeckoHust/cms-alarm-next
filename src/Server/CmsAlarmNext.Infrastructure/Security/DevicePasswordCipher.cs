using System.Security.Cryptography;
using System.Text;
using CmsAlarmNext.Core.Media.Ports;

namespace CmsAlarmNext.Infrastructure.Security;

/// <summary>
/// Mã hoá mật khẩu camera / máy chủ VMS lưu trong CSDL — cách làm của VMS Pro (<c>SecurityHelper.EncryptPassword</c>, chủ dự án chốt 2026-11-24):
/// <c>ENC1:</c> + Base64(IV 16 byte ngẫu nhiên + AES-256-CBC), khoá cố định trong chương trình. Khôi phục CSDL sang máy khác không phải nhập lại mật khẩu;
/// đổi lại ai có chương trình và CSDL thì giải mã được (repo private, bản phát hành qua obfuscation).
/// Khác VMS Pro: khoá riêng của CMS Next; giải mã lỗi / thiếu tiền tố ⇒ báo lỗi (không trả chuỗi rỗng, không coi là mật khẩu chưa mã hoá);
/// mật khẩu tự bắt đầu bằng <c>ENC1:</c> vẫn được mã hoá.
/// </summary>
public sealed class DevicePasswordCipher : ISecretProtector
{
    /// <summary>Tiền tố định dạng — đổi cách mã hoá về sau thì thêm tiền tố mới, vẫn đọc được tiền tố cũ.</summary>
    public const string Prefix = "ENC1:";

    private const int IvLength = 16;

    private static readonly byte[] Key = Convert.FromBase64String("qlF+0xaUU0w2AVKoozlvBO0aF9/9+7WUfuukxZmRJLk=");

    // Giải mã ra chuỗi byte không phải UTF-8 (sai khoá mà phần đệm tình cờ đúng) phải là lỗi, không phải mật khẩu rác
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public string Protect(string plainText)
    {
        ArgumentException.ThrowIfNullOrEmpty(plainText);
        using var aes = Aes.Create();
        aes.Key = Key;
        aes.GenerateIV();
        var plain = StrictUtf8.GetBytes(plainText);
        try
        {
            var cipher = aes.EncryptCbc(plain, aes.IV);
            return Prefix + Convert.ToBase64String([.. aes.IV, .. cipher]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public bool TryUnprotect(string protectedText, out string plainText)
    {
        plainText = string.Empty;
        if (protectedText is null || !protectedText.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            var payload = Convert.FromBase64String(protectedText[Prefix.Length..]);
            if (payload.Length <= IvLength)
            {
                return false;
            }

            using var aes = Aes.Create();
            aes.Key = Key;
            var plain = aes.DecryptCbc(payload.AsSpan(IvLength), payload.AsSpan(0, IvLength));
            try
            {
                plainText = StrictUtf8.GetString(plain);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }

            return plainText.Length > 0;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
