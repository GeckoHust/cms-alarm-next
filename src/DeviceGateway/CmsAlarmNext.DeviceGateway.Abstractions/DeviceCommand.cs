namespace CmsAlarmNext.DeviceGateway.Abstractions;

/// <summary>Lệnh gửi tới thiết bị. Mỗi lệnh có mã riêng để theo dõi kết quả và ghi log.</summary>
public abstract record DeviceCommand(Guid CommandId, int NodeId);

/// <summary>Bật/tắt một đầu ra (relay).</summary>
public sealed record SetOutputCommand(Guid CommandId, int NodeId, int OutputIndex, bool On)
    : DeviceCommand(CommandId, NodeId);

/// <summary>Kết quả lệnh.</summary>
public enum CommandOutcome
{
    Succeeded,
    Failed,

    /// <summary>Không biết lệnh đã có hiệu lực hay chưa (vd hết thời gian chờ). Không được coi là thất bại.</summary>
    Unknown,
}

public sealed record CommandResult(Guid CommandId, CommandOutcome Outcome, string? Detail = null);
