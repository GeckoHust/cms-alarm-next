namespace CmsAlarmNext.Core.Media.Model;

/// <summary>
/// Loại camera — một danh sách cho ô "Loại camera" (chủ dự án chốt 2026-11-24: VMS Pro là một loại, cạnh các hãng). Lưu CSDL theo tên.
/// </summary>
public enum CameraType
{
    /// <summary>Một kênh trong danh sách camera của VMS Pro. Hình đi qua VMS Pro, không qua VMS Core của CMS.</summary>
    VmsPro,

    Hikvision,

    /// <summary>Dahua và KBVISION (cùng mẫu link, như VMS Pro).</summary>
    Dahua,

    /// <summary>Camera Uniview (link không theo kênh).</summary>
    Uniview,

    /// <summary>Đầu ghi Uniview (link theo kênh).</summary>
    UniviewNvr,

    /// <summary>Link RTSP người dùng tự nhập.</summary>
    CustomRtsp,
}

/// <summary>Cách tới camera, theo <see cref="CameraType"/>.</summary>
public abstract record CameraConnection
{
    private protected CameraConnection()
    {
    }
}

/// <summary>Kênh VMS Pro: máy chủ đã khai báo + id camera bên VMS (<c>Id</c> trong <c>get_camera_list</c>).</summary>
public sealed record VmsProConnection(Guid ServerId, Guid ChannelId) : CameraConnection;

/// <summary>Camera theo hãng: link RTSP suy ra từ mẫu của hãng (<see cref="RtspUrls.Streams"/>), không lưu link.</summary>
public sealed record VendorConnection(string Host, int RtspPort, int Channel) : CameraConnection;

/// <summary>Link RTSP tự nhập, <b>không</b> chứa tài khoản (tài khoản ở ô riêng).</summary>
public sealed record CustomRtspConnection(string MainUrl, string? SubUrl) : CameraConnection
{
    // Nháp chưa kiểm có thể còn user:pass trong link — không để ToString in ra
    public override string ToString() => $"{nameof(CustomRtspConnection)} {{ {RtspUrls.Mask(MainUrl)} | {RtspUrls.Mask(SubUrl)} }}";
}

/// <summary>
/// Phần người dùng nhập cho một camera (không có mật khẩu — xem <see cref="SecretChange"/>). <paramref name="Username"/> trống với camera VMS Pro
/// (dùng tài khoản của máy chủ VMS) và camera không cần đăng nhập. <paramref name="SiteId"/> null = chưa có site.
/// </summary>
public sealed record CameraDraft(
    string Name,
    CameraType Type,
    CameraConnection Connection,
    string Username,
    Guid? SiteId,
    bool Enabled,
    string Note)
{
    public const int MaxNameLength = 200;
    public const int MaxNoteLength = 1000;
    public const int MaxUsernameLength = 100;

    /// <summary>Giới hạn để bản mã (Base64) vừa cột <c>password_protected</c>.</summary>
    public const int MaxPasswordLength = 128;

    public const int MaxHostLength = 255;
    public const int MaxUrlLength = 500;
    public const int MaxChannel = 1024;
}

/// <summary>Camera cho giao diện: chỉ biết có mật khẩu hay không, không có bản mã. <paramref name="Deleted"/>: xoá mềm.</summary>
public sealed record Camera(Guid Id, long Revision, CameraDraft Settings, bool HasPassword, bool Deleted);

/// <summary>
/// Camera trong danh mục và nơi lưu. <paramref name="ProtectedPassword"/> là bản mã (<c>ENC1:…</c>), null = không có mật khẩu. Không đưa ra giao diện.
/// </summary>
public sealed record CameraRow(Guid Id, long Revision, CameraDraft Settings, string? ProtectedPassword, bool Deleted)
{
    public Camera ToCamera() => new(Id, Revision, Settings, ProtectedPassword is not null, Deleted);

    public override string ToString() => $"{nameof(CameraRow)} {{ {Id}, rev {Revision}, {Settings.Name}, {Settings.Type}, deleted {Deleted} }}";
}

/// <summary>Máy chủ VMS Pro khai báo một lần, nhiều camera dùng chung.</summary>
public sealed record VmsServerDraft(string Name, string Host, int ApiPort, string Username)
{
    /// <summary>Cổng API mặc định của VMS Pro.</summary>
    public const int DefaultApiPort = 10243;

    public const int MaxNameLength = 100;
}

/// <summary>Máy chủ VMS Pro cho giao diện (không có bản mã mật khẩu).</summary>
public sealed record VmsServer(Guid Id, long Revision, VmsServerDraft Settings, bool HasPassword, bool Deleted);

/// <summary>Máy chủ VMS Pro trong danh mục và nơi lưu.</summary>
public sealed record VmsServerRow(Guid Id, long Revision, VmsServerDraft Settings, string? ProtectedPassword, bool Deleted)
{
    public VmsServer ToServer() => new(Id, Revision, Settings, ProtectedPassword is not null, Deleted);

    public override string ToString() => $"{nameof(VmsServerRow)} {{ {Id}, rev {Revision}, {Settings.Name}, deleted {Deleted} }}";
}

/// <summary>Đổi mật khẩu khi lưu: giữ nguyên, đặt mới, xoá. <c>ToString</c> không in mật khẩu.</summary>
public abstract record SecretChange
{
    private protected SecretChange()
    {
    }

    public static SecretChange Keep { get; } = new KeepSecret();

    public static SecretChange Clear { get; } = new ClearSecret();

    /// <summary>Đặt mật khẩu mới; chuỗi rỗng = xoá mật khẩu.</summary>
    public static SecretChange Set(string password) => string.IsNullOrEmpty(password) ? Clear : new SetSecret(password);
}

public sealed record KeepSecret : SecretChange;

public sealed record ClearSecret : SecretChange;

public sealed record SetSecret(string Password) : SecretChange
{
    public override string ToString() => $"{nameof(SetSecret)} {{ *** }}";
}

/// <summary>Đổi site trong sửa hàng loạt: <paramref name="SiteId"/> null = bỏ site.</summary>
public sealed record CameraSiteChange(Guid? SiteId);

/// <summary>Đổi tài khoản nhiều camera trực tiếp một lần. <paramref name="Password"/> phải là đặt mới hoặc xoá.</summary>
public sealed record CameraAccountChange(string Username, SecretChange Password);

/// <summary>Sửa hàng loạt: trường null = giữ nguyên.</summary>
public sealed record CameraPatch(CameraSiteChange? Site = null, bool? Enabled = null, CameraAccountChange? Account = null);
