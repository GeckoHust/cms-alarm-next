using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>Một điểm khác đi so với lần đọc trước. <see cref="OldValue"/> <c>null</c> = lần đọc nền.</summary>
public readonly record struct DetectedChange(int NodeId, PointKind Kind, int Index, bool? OldValue, bool NewValue);

/// <summary>
/// So ảnh chụp đầu vào / đầu ra với trạng thái đã biết của từng node (ADR 0007, G1-01).
/// Giữ trạng thái qua các lần kết nối lại → thay đổi xảy ra trong lúc mất kết nối được phát như chuyển trạng thái thật (KB-08).
/// Không lọc nhiễu: mỗi lần đọc khác lần trước là một thay đổi. Không an toàn đa luồng — mỗi kết nối một đối tượng, chỉ worker gọi.
/// </summary>
public sealed class ChangeDetector
{
    private readonly Dictionary<int, NodeState> _nodes = [];

    /// <summary>So ảnh chụp với trạng thái đã biết, cập nhật trạng thái và trả các điểm khác đi.</summary>
    public IReadOnlyList<DetectedChange> Detect(PointSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var changes = new List<DetectedChange>();
        if (!_nodes.TryGetValue(snapshot.NodeId, out var state))
        {
            state = new NodeState();
            _nodes.Add(snapshot.NodeId, state);
        }

        state.Inputs = Compare(snapshot.NodeId, PointKind.Input, state.Inputs, snapshot.Inputs, changes);
        state.Outputs = Compare(snapshot.NodeId, PointKind.Output, state.Outputs, snapshot.Outputs, changes);
        return changes;
    }

    private static bool[] Compare(
        int nodeId,
        PointKind kind,
        bool[]? known,
        IReadOnlyList<bool> current,
        List<DetectedChange> changes)
    {
        var next = new bool[current.Count];
        for (var i = 0; i < current.Count; i++)
        {
            next[i] = current[i];

            // Kênh chưa từng đọc (node mới hoặc thiết bị báo thêm kênh) → lần đọc nền của kênh đó.
            if (known is null || i >= known.Length)
            {
                changes.Add(new DetectedChange(nodeId, kind, i, null, current[i]));
            }
            else if (known[i] != current[i])
            {
                changes.Add(new DetectedChange(nodeId, kind, i, known[i], current[i]));
            }
        }

        return next;
    }

    private sealed class NodeState
    {
        public bool[]? Inputs { get; set; }

        public bool[]? Outputs { get; set; }
    }
}
