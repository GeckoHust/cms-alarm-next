using System.Text.Json;

namespace CmsAlarmNext.Core.Media.Model;

/// <summary>Kết quả một lệnh <c>addStreamProxy</c>.</summary>
public enum AddProxyOutcome
{
    /// <summary>Core đã kéo được luồng; từ đây Core tự kéo lại mãi khi camera mất mạng.</summary>
    Ok,

    /// <summary>Core đã có proxy cùng tên — Core <b>không</b> xét nguồn có đúng không.</summary>
    AlreadyExists,

    /// <summary>Core trả lời là không kéo được (và đã xoá proxy).</summary>
    Failed,

    /// <summary>Không có câu trả lời hợp lệ (hết giờ, mất kết nối) — Core có thể đang kéo.</summary>
    Unknown,
}

/// <summary>Vì sao không kéo được luồng, theo thông báo của Core.</summary>
public enum StreamFailure
{
    /// <summary>Camera từ chối tài khoản / mật khẩu.</summary>
    Unauthorized,

    /// <summary>Camera không có luồng này (sai kênh, sai link).</summary>
    NotFound,

    /// <summary>Không có dịch vụ RTSP ở địa chỉ / cổng đó.</summary>
    Refused,
    Timeout,
    Other,
}

public sealed record AddProxyReply(AddProxyOutcome Outcome, StreamFailure? Failure = null);

/// <summary>Một mục sổ proxy: link đầy đủ (kể cả tài khoản) đã gửi cho Core ở phiên nào. Chỉ trong bộ nhớ, không ghi log.</summary>
public sealed record ProxyRecord(long Session, string FullUrl, bool Confirmed)
{
    public override string ToString() => $"{nameof(ProxyRecord)} {{ phiên {Session}, {RtspUrls.Mask(FullUrl)}, xác nhận {Confirmed} }}";
}

public enum AlreadyExistsDecision
{
    /// <summary>Proxy đúng cấu hình và đã lên ⇒ coi là thành công.</summary>
    Accept,

    /// <summary>Đúng cấu hình nhưng có thể còn ở lần kéo đầu (hỏng thì Core xoá) ⇒ thử lại sau, không gỡ.</summary>
    RetryLater,

    /// <summary>Không khớp cấu hình (link / mật khẩu cũ) ⇒ gỡ rồi thêm lại.</summary>
    Replace,
}

/// <summary>
/// Luật đăng ký luồng với VMS Core (chuyển từ <c>CoreRestartRules</c> của VMSPro; hành vi Core theo số đo G0 14/11/2026):
/// <list type="bullet">
/// <item>Thêm trùng tên luôn trả "already exists", bất kể link ⇒ chỉ tin sổ proxy phía mình.</item>
/// <item>Lần kéo đầu hỏng ⇒ Core xoá proxy, mình phải thử lại. Đã lên rồi mới mất ⇒ Core tự kéo lại, <b>không</b> thêm lại khi thấy vắng.</item>
/// <item>Gọi hết giờ ⇒ Core vẫn giữ proxy tới khoảng 30 s ⇒ "chưa rõ", không phải hỏng.</item>
/// </list>
/// </summary>
public static class ProxyRules
{
    /// <summary>Số lệnh thêm cùng lúc khi dựng lại sau khi Core khởi động lại.</summary>
    public const int RebuildConcurrency = 8;

    /// <summary>Trần riêng cho thử lại: camera mất mạng giữ suất tới 10 s, không được chặn camera khoẻ.</summary>
    public const int RetryConcurrency = 4;

    public static readonly TimeSpan RebuildPacing = TimeSpan.FromMilliseconds(50);
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(60);

    /// <summary>Sai tài khoản: giãn thử lại — nhiều hãng khoá tài khoản / IP sau vài lần đăng nhập sai.</summary>
    public static readonly TimeSpan UnauthorizedRetryInterval = TimeSpan.FromMinutes(10);

    public static AddProxyReply Classify(bool httpOk, string? content)
    {
        if (!httpOk || string.IsNullOrWhiteSpace(content))
        {
            return new AddProxyReply(AddProxyOutcome.Unknown);
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("code", out var code)
                || code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out var value))
            {
                return new AddProxyReply(AddProxyOutcome.Unknown);
            }

            if (value == 0)
            {
                return new AddProxyReply(AddProxyOutcome.Ok);
            }

            var message = root.TryGetProperty("msg", out var msg) && msg.ValueKind == JsonValueKind.String ? msg.GetString()! : string.Empty;
            return message.Contains("already exist", StringComparison.OrdinalIgnoreCase)
                ? new AddProxyReply(AddProxyOutcome.AlreadyExists)
                : new AddProxyReply(AddProxyOutcome.Failed, ClassifyFailure(message));
        }
        catch (JsonException)
        {
            return new AddProxyReply(AddProxyOutcome.Unknown);
        }
    }

    /// <summary>Thông báo của Core, vd "OPTIONS:401 Unauthorized", "connection refused", "play rtsp timeout".</summary>
    public static StreamFailure ClassifyFailure(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        bool Has(string text) => message.Contains(text, StringComparison.OrdinalIgnoreCase);
        if (Has("401") || Has("unauthorized") || Has("403") || Has("forbidden"))
        {
            return StreamFailure.Unauthorized;
        }

        if (Has("404") || Has("not found"))
        {
            return StreamFailure.NotFound;
        }

        if (Has("refused"))
        {
            return StreamFailure.Refused;
        }

        return Has("timeout") || Has("timed out") ? StreamFailure.Timeout : StreamFailure.Other;
    }

    /// <summary>Sổ ghi đúng proxy này: cùng phiên Core và link trùng hệt (kể cả tài khoản).</summary>
    public static bool Matches(ProxyRecord? record, long session, string fullUrl) =>
        record is not null && record.Session == session && string.Equals(record.FullUrl, fullUrl, StringComparison.Ordinal);

    public static AlreadyExistsDecision DecideAlreadyExists(ProxyRecord? record, long session, string fullUrl, bool? online)
    {
        if (!Matches(record, session, fullUrl))
        {
            return AlreadyExistsDecision.Replace;
        }

        return record!.Confirmed || online == true ? AlreadyExistsDecision.Accept : AlreadyExistsDecision.RetryLater;
    }

    /// <summary>
    /// Ghi sổ khi kết quả chưa rõ: mục cùng phiên có link khác là bằng chứng Core còn proxy cũ ⇒ giữ nguyên (lần sau sẽ gỡ), không ghi đè.
    /// </summary>
    public static ProxyRecord MergeUnknownAdd(ProxyRecord? existing, long session, string fullUrl) =>
        existing is not null && existing.Session == session ? existing : new ProxyRecord(session, fullUrl, false);

    /// <summary>
    /// Cần gửi lệnh thêm luồng lúc này? Đã nhận (sổ khớp và đã xác nhận) thì không — kể cả khi luồng đang vắng: Core tự kéo lại.
    /// </summary>
    public static bool ShouldAdd(ProxyRecord? record, long session, string fullUrl, DateTimeOffset? nextAttempt, DateTimeOffset now) =>
        !(Matches(record, session, fullUrl) && record!.Confirmed) && (nextAttempt is not { } due || now >= due);

    /// <param name="jitter">0…1 — tránh hàng loạt camera thử lại cùng lúc.</param>
    public static TimeSpan RetryDelay(StreamFailure? failure, double jitter) =>
        (failure == StreamFailure.Unauthorized ? UnauthorizedRetryInterval : RetryInterval) + TimeSpan.FromSeconds(15 * Math.Clamp(jitter, 0, 1));
}
