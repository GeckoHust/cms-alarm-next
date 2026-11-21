namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>Mục có số thứ tự tăng dần — giao diện chỉ hỏi "các mục sau số N" (không nhận sự kiện từ luồng nền).</summary>
public interface ISequenced
{
    long Sequence { get; }
}

public enum UiLogLevel
{
    Trace,
    Debug,
    Information,
    Warning,
    Error,
    Critical,
}

public sealed record LogEntry(long Sequence, DateTimeOffset Timestamp, UiLogLevel Level, string Category, string Message) : ISequenced;

/// <summary>Log chương trình gần nhất (tab Nhật ký). Gọi được từ luồng giao diện, phải trả ngay.</summary>
public interface ILogFeed
{
    IReadOnlyList<LogEntry> GetSince(long afterSequence);

    /// <summary>Thư mục tệp log; null = chưa có (bản mẫu).</summary>
    string? LogDirectory { get; }
}

/// <summary>Nguồn thao tác: giao diện Server, máy trạm, lịch, SMS, API (kế hoạch mục 6.7).</summary>
public enum AuditSource
{
    ServerConsole,
    Workstation,
    Schedule,
    Sms,
    Api,
    System,
}

public sealed record AuditEntry(long Sequence, DateTimeOffset Timestamp, string User, AuditSource Source, string Action, string Detail) : ISequenced;

/// <summary>Nhật ký thao tác (ai đổi gì, lúc nào). Ghi nhật ký là việc của lõi (UseCase), giao diện chỉ đọc.</summary>
public interface IAuditFeed
{
    IReadOnlyList<AuditEntry> GetSince(long afterSequence);
}

/// <summary>Báo lỗi không chặn của giao diện (lưu sở thích lỗi…) — nơi cài đặt ghi log.</summary>
public interface IUiErrorReporter
{
    void Report(string context, Exception exception);
}
