using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Camera trực tiếp mà người xem RTSP đang hỏi.</summary>
public sealed record HookCamera(bool Enabled, string Username, SecretValue Password);

/// <summary>
/// Luật trả lời hook của VMS Core về người xem RTSP (như CMS cũ, chặt hơn): người xem dùng tài khoản của chính camera; trả HA1 thay mật khẩu rõ.
/// Không biết camera / camera tắt / không giải mã được mật khẩu ⇒ bắt xác thực rồi từ chối.
/// </summary>
public static class CoreHookRules
{
    public const string Realm = "cms";

    /// <summary>Không bắt xác thực (<c>realm</c> rỗng) chỉ khi: người xem ở chính máy này, hoặc camera của mình vốn không có tài khoản.</summary>
    public static string RealmFor(string? app, string? stream, string? ip, Func<Guid, HookCamera?> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        if (IsLoopback(ip))
        {
            return string.Empty;
        }

        return Find(app, stream, find) is { Username.Length: 0, Password.State: SecretState.None } ? string.Empty : Realm;
    }

    /// <summary>HA1 = MD5(tài khoản:realm:mật khẩu) để Core so Digest; null = từ chối.</summary>
    public static string? Ha1For(string? app, string? stream, string? userName, string? realm, Func<Guid, HookCamera?> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        if (realm != Realm || Find(app, stream, find) is not { Username.Length: > 0 } camera
            || camera.Password.State == SecretState.Undecryptable || !string.Equals(camera.Username, userName, StringComparison.Ordinal))
        {
            return null;
        }

        return Ha1(camera.Username, camera.Password.Value);
    }

    /// <summary>RTSP Digest (RFC 2069 / 2617) quy định MD5 — không phải lựa chọn băm mật khẩu của CMS.</summary>
    public static string Ha1(string username, string password) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes($"{username}:{Realm}:{password}")));

    public static bool IsLoopback(string? ip) =>
        IPAddress.TryParse(ip, out var address) && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static HookCamera? Find(string? app, string? stream, Func<Guid, HookCamera?> find) =>
        app == CoreStreamName.App && CoreStreamName.TryParse(stream, out var id) && find(id) is { Enabled: true } camera ? camera : null;
}
