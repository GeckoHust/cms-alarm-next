using System.Globalization;
using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Một đầu vào (kênh DI): thiết bị + số kênh đếm từ 0.</summary>
public readonly record struct InputRef(Guid DeviceId, int Index);

/// <summary>Một đầu ra (kênh DO): thiết bị + số kênh đếm từ 0.</summary>
public readonly record struct OutputRef(Guid DeviceId, int Index);

/// <summary>Luật xét trạng thái ARM của Site thế nào (kế hoạch luật cảnh báo mục 1 #3).</summary>
public enum ArmCondition
{
    WhenArmed,

    /// <summary>Luôn báo (24 giờ): nút khẩn cấp, chống phá…</summary>
    Always,
}

/// <summary>
/// Thời gian có hiệu lực trong ngày, theo giờ máy Server. Cả hai null = cả ngày. <see cref="From"/> sau <see cref="To"/> = qua nửa đêm. Bằng nhau hoặc thiếu một đầu
/// là không hợp lệ — CMS cũ hiểu "bắt đầu = kết thúc" là không bao giờ báo (L-06).
/// </summary>
public readonly record struct ActiveTime(TimeOnly? From, TimeOnly? To)
{
    public static ActiveTime AllDay => default;

    public bool IsAllDay => From is null && To is null;

    public bool IsValid => IsAllDay || (From is not null && To is not null && From != To);

    /// <summary>Bỏ phần lẻ dưới giây (giao diện và CSDL chỉ có tới giây).</summary>
    public ActiveTime ToSeconds() => new(ToSeconds(From), ToSeconds(To));

    /// <summary>
    /// Giờ địa phương có trong khung không: so tới giây, gồm cả hai đầu (cả giây <see cref="To"/>). Khung không hợp lệ (không lưu được, chỉ lọt từ ngoài) coi như cả ngày:
    /// thà báo thừa còn hơn luật im lặng vĩnh viễn (L-06).
    /// </summary>
    public bool Contains(TimeOnly localTime)
    {
        if (From is not { } from || To is not { } to)
        {
            return true;
        }

        var second = ToSecond(localTime);
        return from < to ? from <= second && second <= to : from <= second || second <= to;
    }

    public override string ToString() => IsAllDay ? "cả ngày" : string.Create(CultureInfo.InvariantCulture, $"{From:HH\\:mm\\:ss} – {To:HH\\:mm\\:ss}");

    private static TimeOnly? ToSeconds(TimeOnly? time) => time is { } t ? ToSecond(t) : null;

    private static TimeOnly ToSecond(TimeOnly time) => new(time.Hour, time.Minute, time.Second);
}

/// <summary>Người nhận của luật và các kênh gửi (Danh bạ giữ số / email / Zalo ID).</summary>
public sealed record RuleRecipient(Guid ContactId, bool Email, bool Sms, bool Zalo)
{
    public bool HasChannel => Email || Sms || Zalo;

    public override string ToString() => $"{ContactId:N} {(Email ? "E" : "-")}{(Sms ? "S" : "-")}{(Zalo ? "Z" : "-")}";
}

/// <summary>
/// Hành động của luật (theo form CMS cũ). <paramref name="FlashMap"/>: nhấp nháy và nhảy tới bản đồ. <paramref name="Cameras"/>: hiện hình, chụp ảnh, ghi clip.
/// <paramref name="Preset"/> / <paramref name="Tour"/> null = không gọi. <paramref name="OutputMinSeconds"/> và <paramref name="KeepOutputUntilNormal"/> áp cho mọi output của luật.
/// </summary>
public sealed record RuleActions(
    bool FlashMap,
    bool PlaySound,
    ValueList<Guid> Cameras,
    int? Preset,
    int? Tour,
    ValueList<OutputRef> Outputs,
    int OutputMinSeconds,
    bool KeepOutputUntilNormal,
    ValueList<RuleRecipient> Recipients)
{
    public const int DefaultOutputMinSeconds = 60;

    public static RuleActions None { get; } = new(false, false, [], null, null, [], DefaultOutputMinSeconds, false, []);
}

/// <summary>Luật cảnh báo — phần người dùng nhập. Mỗi luật đúng <b>một</b> đầu vào; một đầu vào có thể có nhiều luật (như CMS cũ, KB-27).</summary>
public sealed record AlarmRuleDraft(
    string Name,
    InputRef Input,
    int Priority,
    bool Enabled,
    ArmCondition Condition,
    int RearmSeconds,
    ActiveTime Active,
    RuleActions Actions,
    string Note)
{
    public const int MaxNameLength = 200;
    public const int MaxNoteLength = 1000;

    /// <summary>0 thấp nhất … 4 cao nhất (như CMS cũ).</summary>
    public const int MaxPriority = 4;

    public const int MinRearmSeconds = 1;
    public const int MaxRearmSeconds = 100;
    public const int DefaultRearmSeconds = 5;
    public const int MaxCameras = 4;
    public const int MaxPreset = 20;
    public const int MaxTour = 8;
    public const int MinOutputSeconds = 30;
    public const int MaxOutputSeconds = 86_400;
}

/// <summary>Luật trong danh mục và nơi lưu. Xoá luật là xoá hẳn (như CMS cũ).</summary>
public sealed record AlarmRuleRow(Guid Id, long Revision, AlarmRuleDraft Settings);

/// <summary>Sửa hàng loạt: trường null = giữ nguyên. Người nhận: bỏ trước, thêm sau.</summary>
public sealed record AlarmRulePatch(
    bool? Enabled = null,
    int? Priority = null,
    ArmCondition? Condition = null,
    int? RearmSeconds = null,
    ActiveTime? Active = null,
    ValueList<Guid>? RemoveRecipients = null,
    ValueList<RuleRecipient>? AddRecipients = null);
