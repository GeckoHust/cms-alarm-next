using System.Net;

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Luật kiểm camera / máy chủ VMS Pro (thuần, không đọc nơi lưu). Kiểm sau khi <c>Normalize</c>.</summary>
public static class CameraRules
{
    /// <summary>Cắt khoảng trắng, chuẩn hoá link; camera VMS Pro không mang tài khoản riêng.</summary>
    public static CameraDraft Normalize(CameraDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft with
        {
            Name = draft.Name.Trim(),
            Note = draft.Note.Trim(),
            Username = draft.Type == CameraType.VmsPro ? string.Empty : draft.Username.Trim(),
            Connection = draft.Connection switch
            {
                VendorConnection vendor => vendor with { Host = vendor.Host.Trim().ToLowerInvariant() },
                CustomRtspConnection custom => new CustomRtspConnection(NormalizeUrl(custom.MainUrl), NormalizeOptionalUrl(custom.SubUrl)),
                _ => draft.Connection,
            },
        };
    }

    public static VmsServerDraft Normalize(VmsServerDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft with { Name = draft.Name.Trim(), Host = draft.Host.Trim().ToLowerInvariant(), Username = draft.Username.Trim() };
    }

    public static IReadOnlyList<CameraProblem> Validate(CameraDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var problems = new List<CameraProblem>();
        Text(problems, draft.Name, CameraDraft.MaxNameLength, CameraField.Name, required: true);
        Text(problems, draft.Note, CameraDraft.MaxNoteLength, CameraField.Note);
        Text(problems, draft.Username, CameraDraft.MaxUsernameLength, CameraField.Username);
        switch (draft.Connection)
        {
            case VmsProConnection vms when draft.Type == CameraType.VmsPro:
                if (vms.ServerId == Guid.Empty)
                {
                    problems.Add(new CameraProblem(CameraIssue.VmsServerRequired, CameraField.VmsServer));
                }

                if (vms.ChannelId == Guid.Empty)
                {
                    problems.Add(new CameraProblem(CameraIssue.VmsChannelRequired, CameraField.VmsChannel));
                }

                break;
            case VendorConnection vendor when IsVendor(draft.Type):
                if (!RtspUrls.IsValidHost(vendor.Host))
                {
                    problems.Add(new CameraProblem(CameraIssue.HostInvalid, CameraField.Host));
                }

                Port(problems, vendor.RtspPort);
                if (vendor.Channel is < 1 or > CameraDraft.MaxChannel)
                {
                    problems.Add(new CameraProblem(CameraIssue.ChannelInvalid, CameraField.Channel));
                }

                break;
            case CustomRtspConnection custom when draft.Type == CameraType.CustomRtsp:
                Url(problems, custom.MainUrl, CameraField.MainUrl);
                if (custom.SubUrl is not null)
                {
                    Url(problems, custom.SubUrl, CameraField.SubUrl);
                }

                break;
            default:
                problems.Add(new CameraProblem(CameraIssue.TypeMismatch, CameraField.Type));
                break;
        }

        return problems;
    }

    public static IReadOnlyList<CameraProblem> Validate(VmsServerDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var problems = new List<CameraProblem>();
        Text(problems, draft.Name, VmsServerDraft.MaxNameLength, CameraField.Name, required: true);
        if (!RtspUrls.IsValidHost(draft.Host))
        {
            problems.Add(new CameraProblem(CameraIssue.HostInvalid, CameraField.Host));
        }
        else if (IsLoopback(draft.Host))
        {
            // VMS dựng link RTSP theo địa chỉ được gọi: 127.0.0.1 thì máy trạm khác không xem được (bài học CMS cũ)
            problems.Add(new CameraProblem(CameraIssue.HostLoopback, CameraField.Host));
        }

        Port(problems, draft.ApiPort);
        if (draft.Username.Length == 0)
        {
            problems.Add(new CameraProblem(CameraIssue.UsernameRequired, CameraField.Username));
        }

        Text(problems, draft.Username, CameraDraft.MaxUsernameLength, CameraField.Username);
        return problems;
    }

    /// <summary>
    /// Mật khẩu đã lưu còn dùng được cho cấu hình mới? Chỉ khi mọi máy:cổng của link mới đã có trong link cũ và tài khoản không đổi — nếu không, sửa địa chỉ
    /// rồi bấm kiểm tra / lưu sẽ gửi mật khẩu cũ tới nơi khác (cùng luật hộp Cấu hình CSDL).
    /// </summary>
    public static bool CanKeepPassword(CameraDraft before, CameraDraft after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var known = RtspUrls.Endpoints(before);
        var wanted = RtspUrls.Endpoints(after);
        return wanted.Count > 0 && wanted.IsSubsetOf(known) && string.Equals(before.Username, after.Username, StringComparison.Ordinal);
    }

    /// <inheritdoc cref="CanKeepPassword(CameraDraft, CameraDraft)"/>
    public static bool CanKeepPassword(VmsServerDraft before, VmsServerDraft after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return SameEndpoint(before, after) && string.Equals(before.Username, after.Username, StringComparison.Ordinal);
    }

    public static bool SameEndpoint(VmsServerDraft a, VmsServerDraft b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.ApiPort == b.ApiPort && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsLoopback(string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var name = host.Trim().Trim('[', ']');
        return name.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(name, out var address)
                && (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)));
    }

    /// <summary>Loại camera theo hãng (link suy ra từ địa chỉ + kênh).</summary>
    public static bool IsVendor(CameraType type) =>
        type is CameraType.Hikvision or CameraType.Dahua or CameraType.Uniview or CameraType.UniviewNvr;

    /// <summary>Camera trực tiếp: đi qua VMS Core của CMS (mọi loại trừ VMS Pro).</summary>
    public static bool IsDirect(CameraType type) => type != CameraType.VmsPro;

    private static void Text(List<CameraProblem> problems, string value, int max, CameraField field, bool required = false)
    {
        if (required && value.Length == 0)
        {
            problems.Add(new CameraProblem(CameraIssue.NameRequired, field));
        }
        else if (value.Length > max)
        {
            problems.Add(new CameraProblem(CameraIssue.TextTooLong, field));
        }
    }

    private static void Port(List<CameraProblem> problems, int port)
    {
        if (port is < 1 or > 65_535)
        {
            problems.Add(new CameraProblem(CameraIssue.PortInvalid, CameraField.Port));
        }
    }

    private static void Url(List<CameraProblem> problems, string url, CameraField field)
    {
        if (!RtspUrls.TryParse(url, out var parsed, out var issue))
        {
            problems.Add(new CameraProblem(issue, field));
        }
        else if (parsed!.Username is not null)
        {
            problems.Add(new CameraProblem(CameraIssue.UrlHasCredentials, field));
        }
    }

    // Link còn tài khoản thì giữ nguyên để Validate báo lỗi (không tự bỏ tài khoản — người dùng sẽ tưởng đã lưu)
    private static string NormalizeUrl(string url) =>
        RtspUrls.TryParse(url, out var parsed, out _) && parsed!.Username is null ? parsed.Url : url.Trim();

    private static string? NormalizeOptionalUrl(string? url) => string.IsNullOrWhiteSpace(url) ? null : NormalizeUrl(url);
}
