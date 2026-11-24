using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Một thay đổi của đầu vào, đã quy đổi theo NO / NC. Đổi NO / NC trong cấu hình không phải là thay đổi đầu vào.</summary>
/// <param name="IsBaseline">Lần đọc nền (ADR 0007): chỉ ghi nhận trạng thái thật, không phải chuyển trạng thái. Kết nối lại sau lỗi mạng không phải lần đọc nền.</param>
/// <param name="At">Thời điểm Server thấy thay đổi.</param>
public sealed record InputSignal(InputRef Input, bool Abnormal, bool IsBaseline, DateTimeOffset At);

/// <param name="Arm">ARM của nhóm chứa đầu vào (<see cref="ArmStates"/>).</param>
/// <param name="Bypassed">Đầu vào đang bị bỏ qua ("Tạm dừng báo động" ở CMS cũ).</param>
/// <param name="Zone">Múi giờ máy Server, để xét khung giờ.</param>
/// <param name="LastRuns">Lần <b>chạy</b> gần nhất của từng luật; không có = chưa chạy lần nào từ khi Server khởi động.</param>
public sealed record RuleContext(ArmState Arm, bool Bypassed, TimeZoneInfo Zone, IReadOnlyDictionary<Guid, DateTimeOffset> LastRuns);

public enum SignalKind
{
    /// <summary>Lần đọc nền, đang bình thường: chỉ ghi nhận.</summary>
    NormalAtStartup,

    /// <summary>Lần đọc nền, đang bất thường: sự kiện "Bất thường khi khởi động", không báo động (KB-07).</summary>
    AbnormalAtStartup,

    BackToNormal,
    Abnormal,
}

/// <summary>Vì sao luật không chạy (chữ "RuleBlock_&lt;mã&gt;").</summary>
public enum RuleBlock
{
    /// <summary>Đầu vào không bất thường.</summary>
    InputNormal,
    Baseline,
    Bypassed,
    RuleDisabled,
    Disarmed,
    OutsideActiveTime,

    /// <summary>Chưa quá thời gian tối thiểu kể từ lần chạy trước.</summary>
    Rearm,
}

/// <summary>Kết luận cho một luật. <paramref name="Blocks"/>: <b>mọi</b> lý do không chạy, trống = chạy.</summary>
/// <param name="ArmUnknown">Luật Khi ARM chạy trong lúc chưa rõ ARM — báo kèm nhãn "ARM không rõ".</param>
public sealed record RuleVerdict(AlarmRuleRow Rule, ValueList<RuleBlock> Blocks, bool ArmUnknown)
{
    public bool Runs => Blocks.Count == 0;
}

/// <summary>Output được một luật giữ "đến khi hết tín hiệu" (nhiều luật có thể cùng giữ một output — tính theo từng luật).</summary>
public readonly record struct HeldOutput(Guid RuleId, OutputRef Output);

/// <summary>Quyết định cho một tín hiệu. So bằng nhau theo nội dung.</summary>
/// <param name="Verdicts">Mọi luật của đầu vào, theo thứ tự thực hiện: ưu tiên lớn trước, rồi tên, rồi id. Trống = đầu vào chưa có luật.</param>
/// <param name="Cleared">Đầu vào đang bình thường: các output luật của nó có tích giữ nay hết lý do giữ. Chỉ là thông báo — nhả lúc nào do nơi thực hiện quyết.</param>
public sealed record RuleDecision(InputSignal Signal, SignalKind Kind, ValueList<RuleVerdict> Verdicts, ValueList<HeldOutput> Cleared)
{
    /// <summary>Luật chạy, theo thứ tự thực hiện; mỗi luật hành động riêng (KB-27).</summary>
    public IEnumerable<RuleVerdict> Runs => Verdicts.Where(v => v.Runs);

    /// <summary>Mốc chạy mới để nơi gọi ghi vào <see cref="RuleContext.LastRuns"/>. Luật bị bỏ qua không có mốc mới.</summary>
    public IEnumerable<KeyValuePair<Guid, DateTimeOffset>> NewRuns => Runs.Select(v => KeyValuePair.Create(v.Rule.Id, Signal.At));
}
