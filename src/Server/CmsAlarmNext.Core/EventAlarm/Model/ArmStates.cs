using System.Collections.Immutable;
using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Trạng thái ARM của một nhóm. Mặc định là chưa rõ — không bao giờ được coi là DISARM.</summary>
public enum ArmState
{
    Unknown,
    Armed,
    Disarmed,
}

/// <summary>
/// Nhóm ARM: một Site, hoặc nhóm "Chưa có site" (<paramref name="SiteId"/> null). "Chưa có site" có trạng thái ARM xác định như mọi nhóm khác — coi là "không rõ"
/// thì luật Khi ARM báo cả giờ làm việc (kế hoạch luật cảnh báo mục 3.4).
/// </summary>
public readonly record struct ArmGroup(Guid? SiteId);

/// <summary>Trạng thái ARM của các nhóm. Nhóm chưa có trong bảng = chưa rõ.</summary>
public sealed record ArmStates(ImmutableDictionary<ArmGroup, ArmState> Groups)
{
    public static ArmStates None { get; } = new(ImmutableDictionary<ArmGroup, ArmState>.Empty);

    public ArmState Of(ArmGroup group) => Groups.GetValueOrDefault(group, ArmState.Unknown);

    /// <summary>ARM của một đầu vào = ARM của Site thiết bị. Chưa tra được thiết bị (danh mục chưa nạp, không còn) ⇒ không biết thuộc nhóm nào ⇒ chưa rõ.</summary>
    public ArmState Of(Lookup<PointInfo> input) => input.Value is { } point ? Of(new ArmGroup(point.SiteId)) : ArmState.Unknown;
}
