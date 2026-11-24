namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Mã lỗi kiểm tra camera / máy chủ VMS — giao diện đổi sang chữ "CamIssue_&lt;mã&gt;".</summary>
public enum CameraIssue
{
    NameRequired,
    TextTooLong,

    /// <summary>Kết nối không khớp loại camera.</summary>
    TypeMismatch,

    HostInvalid,

    /// <summary>Máy chủ VMS ghi localhost / 127.0.0.1 — máy trạm khác không dùng được.</summary>
    HostLoopback,

    PortInvalid,
    ChannelInvalid,
    UrlInvalid,

    /// <summary>Link còn tài khoản (<c>user:pass@</c>) — tài khoản phải ở ô riêng.</summary>
    UrlHasCredentials,

    /// <summary>Link có mật khẩu trong đường dẫn / query (vd mẫu XMeye) — không nhận vì sẽ lộ ở danh sách, nhật ký.</summary>
    UrlHasPassword,

    UsernameRequired,
    PasswordRequired,

    /// <summary>Đổi máy chủ, cổng hoặc tài khoản ⇒ mật khẩu đã lưu không được dùng cho nơi mới, phải nhập lại.</summary>
    PasswordReenterRequired,

    /// <summary>Đổi tài khoản hàng loạt không áp dụng cho camera VMS Pro.</summary>
    AccountNotApplicable,

    /// <summary>Đã có camera cùng luồng.</summary>
    DuplicateStream,

    DuplicateInBatch,
    VmsServerRequired,
    VmsChannelRequired,
    VmsServerNotFound,

    /// <summary>Đã có máy chủ VMS cùng địa chỉ và cổng.</summary>
    VmsServerDuplicate,

    /// <summary>Máy chủ VMS còn camera — không xoá được.</summary>
    VmsServerNotEmpty,

    SiteNotFound,

    /// <summary>Giá trị trong tệp nhập không đọc được (không phải số, loại lạ…).</summary>
    ValueInvalid,
    NotFound,
    ModifiedElsewhere,
    PermissionDenied,

    /// <summary>Chưa đọc được danh mục từ CSDL — chưa cho ghi.</summary>
    SourceUnavailable,
}

/// <summary>Trường để báo lỗi đúng ô (chữ "CamField_&lt;tên&gt;").</summary>
public enum CameraField
{
    Name,
    Type,
    VmsServer,
    VmsChannel,
    Host,
    Port,
    Channel,
    MainUrl,
    SubUrl,
    Username,
    Password,
    Site,
    Enabled,
    Note,
}

public sealed record CameraProblem(CameraIssue Issue, CameraField? Field = null);

/// <summary>Kết quả ghi: thành công hoặc lỗi theo vị trí trong danh sách gửi lên. Lỗi ⇒ không lưu gì (nguyên khối).</summary>
public sealed record CameraWriteResult(bool Succeeded, IReadOnlyList<Guid> Ids, IReadOnlyList<(int Position, CameraProblem Problem)> Problems)
{
    public static CameraWriteResult Success(IReadOnlyList<Guid> ids) => new(true, ids, []);

    public static CameraWriteResult Failure(IReadOnlyList<(int Position, CameraProblem Problem)> problems) => new(false, [], problems);

    public static CameraWriteResult Failure(CameraIssue issue, CameraField? field = null) => Failure([(0, new CameraProblem(issue, field))]);
}
