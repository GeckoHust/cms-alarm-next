using CmsAlarmNext.Infrastructure.Security;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>CAM-01: mã hoá mật khẩu camera như VMS Pro (<c>ENC1:</c>), giải mã lỗi không được thành mật khẩu trống.</summary>
public sealed class DevicePasswordCipherTests
{
    private readonly DevicePasswordCipher _cipher = new();

    [Theory]
    [InlineData("a!")]   // có ký tự ngoài bảng base64 ⇒ không thể tình cờ xuất hiện trong bản mã
    [InlineData("mật khẩu có dấu @:/#")]
    [InlineData("ENC1:không phải bản mã")]   // VMS Pro để nguyên chuỗi này (tưởng đã mã hoá) — ở đây vẫn mã hoá
    [InlineData("0123456789abcdef0123456789abcdef")]
    public void Password_round_trips_and_is_not_visible_in_the_stored_text(string password)
    {
        var stored = _cipher.Protect(password);

        Assert.StartsWith(DevicePasswordCipher.Prefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(password, stored[DevicePasswordCipher.Prefix.Length..], StringComparison.Ordinal);
        Assert.True(_cipher.TryUnprotect(stored, out var plain));
        Assert.Equal(password, plain);
    }

    [Fact]
    public void Same_password_gives_different_stored_text()
    {
        Assert.NotEqual(_cipher.Protect("mật khẩu"), _cipher.Protect("mật khẩu"));
    }

    [Fact]
    public void Stored_text_is_iv_plus_whole_aes_blocks()
    {
        var payload = Convert.FromBase64String(_cipher.Protect("mật khẩu")[DevicePasswordCipher.Prefix.Length..]);

        Assert.Equal(16 + 16, payload.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("mật khẩu để trần")]
    [InlineData("ENC1:")]
    [InlineData("ENC1:không phải base64!")]
    [InlineData("ENC1:AAAAAAAAAAAAAAAAAAAAAA==")]   // chỉ có IV
    [InlineData("ENC1:AAAAAAAAAAAAAAAAAAAAAAAAAAAA")]   // không tròn khối
    [InlineData("dpapi-machine:AAAA")]
    public void Anything_that_is_not_a_valid_cipher_text_is_an_error(string stored)
    {
        Assert.False(_cipher.TryUnprotect(stored, out var plain));
        Assert.Equal(string.Empty, plain);
    }

    [Fact]
    public void Corrupted_cipher_text_never_returns_the_original_password()
    {
        var payload = Convert.FromBase64String(_cipher.Protect("mật khẩu")[DevicePasswordCipher.Prefix.Length..]);
        for (var i = 16; i < payload.Length; i++)
        {
            var broken = (byte[])payload.Clone();
            broken[i] ^= 0x5A;

            if (_cipher.TryUnprotect(DevicePasswordCipher.Prefix + Convert.ToBase64String(broken), out var plain))
            {
                Assert.NotEqual("mật khẩu", plain);   // CBC không có chữ ký: có thể ra chuỗi khác, không bao giờ ra đúng mật khẩu
            }
        }
    }

    [Fact]
    public void Empty_password_is_not_encrypted()
    {
        Assert.Throws<ArgumentException>(() => _cipher.Protect(string.Empty));
    }
}
