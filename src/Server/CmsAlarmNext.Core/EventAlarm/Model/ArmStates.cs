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

/// <summary>
/// Trạng thái ARM đã lưu của một nhóm (GD-05b). <paramref name="State"/> chỉ là <see cref="ArmState.Armed"/> / <see cref="ArmState.Disarmed"/> — không bao giờ lưu
/// <see cref="ArmState.Unknown"/>. <paramref name="Revision"/> từ 1, tăng mỗi lần đổi; nhóm chưa có dòng coi là revision 0.
/// </summary>
/// <param name="ChangedAt">UTC.</param>
/// <param name="ChangedBy">Tên đăng nhập người đổi gần nhất.</param>
public sealed record ArmGroupState(ArmState State, long Revision, DateTimeOffset ChangedAt, string ChangedBy);

/// <summary>Trạng thái ARM đã lưu của mọi nhóm, kèm revision từng nhóm. Nhóm không có trong bảng = chưa rõ, revision 0.</summary>
public sealed record ArmCatalogState(ImmutableDictionary<ArmGroup, ArmGroupState> Groups)
{
    public static ArmCatalogState Empty { get; } = new(ImmutableDictionary<ArmGroup, ArmGroupState>.Empty);

    public ArmGroupState? Find(ArmGroup group) => Groups.GetValueOrDefault(group);

    /// <summary>Revision để gửi kèm lệnh đổi; 0 = nhóm chưa có dòng.</summary>
    public long RevisionOf(ArmGroup group) => Find(group)?.Revision ?? 0;

    public ArmState Of(ArmGroup group) => Find(group)?.State ?? ArmState.Unknown;

    /// <summary>Dạng luật dùng (<see cref="ArmStates"/>). Dòng có trạng thái lạ (không phải ARM / DISARM) bị bỏ ⇒ chưa rõ.</summary>
    public ArmStates ToArmStates() => new(Groups
        .Where(g => g.Value.State is ArmState.Armed or ArmState.Disarmed)
        .ToImmutableDictionary(g => g.Key, g => g.Value.State));
}

public enum ArmIssue
{
    PermissionDenied,

    /// <summary>Trạng thái ARM chưa nạp được (CSDL chưa sẵn sàng / đọc lỗi) — không ghi dựa trên trạng thái chưa rõ.</summary>
    SourceUnavailable,

    /// <summary>Chỉ đặt được ARM hoặc DISARM.</summary>
    InvalidTarget,

    /// <summary>Revision gửi lên đã cũ: nơi khác vừa đổi.</summary>
    ModifiedElsewhere,

    /// <summary>Site không còn.</summary>
    SiteNotFound,
}

/// <summary>Lỗi nghiệp vụ của lệnh ARM / DISARM — không lưu gì.</summary>
public sealed record ArmProblem(ArmIssue Issue);
