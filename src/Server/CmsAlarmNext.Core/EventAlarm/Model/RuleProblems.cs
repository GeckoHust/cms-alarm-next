namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Mã lỗi luật cảnh báo — giao diện đổi sang chữ "RuleIssue_&lt;mã&gt;".</summary>
public enum RuleIssue
{
    NameRequired,
    TextTooLong,

    /// <summary>Đã có luật cùng tên (không phân biệt hoa / thường), hoặc trùng trong cùng lô.</summary>
    NameDuplicate,

    InputRequired,

    /// <summary>Kênh đầu vào không có, hoặc thiết bị của nó đã xoá.</summary>
    InputNotFound,

    /// <summary>Tạo cho nhiều đầu vào / sao chép: đầu vào này đã có luật (hoặc chọn hai lần).</summary>
    InputHasRule,

    PriorityInvalid,
    RearmInvalid,

    /// <summary>Thời gian có hiệu lực thiếu một đầu hoặc Từ = Đến.</summary>
    ActiveTimeInvalid,

    ConditionInvalid,
    TooManyCameras,
    CameraNotFound,
    PresetInvalid,
    TourInvalid,

    /// <summary>Gọi preset / tour mà không chọn camera.</summary>
    CameraRequired,

    OutputNotFound,
    OutputTimeInvalid,
    RecipientNotFound,

    /// <summary>Người nhận chưa tích Email, SMS hay Zalo.</summary>
    RecipientNoChannel,

    NotFound,
    ModifiedElsewhere,
    PermissionDenied,

    /// <summary>Chưa đọc được danh mục (luật hoặc thiết bị) — chưa cho ghi.</summary>
    SourceUnavailable,
}

/// <summary>Trường để báo lỗi đúng ô (chữ "RuleField_&lt;tên&gt;").</summary>
public enum RuleField
{
    Name,
    Input,
    Priority,
    Enabled,
    Condition,
    Rearm,
    ActiveTime,
    Map,
    Sound,
    Cameras,
    Preset,
    Tour,
    Outputs,
    OutputTime,
    Recipients,
    Note,
}

public sealed record RuleProblem(RuleIssue Issue, RuleField? Field = null);
