using CmsAlarmNext.DeviceGateway.Abstractions;

namespace CmsAlarmNext.DeviceGateway.Core;

/// <summary>Mức thay đổi của một định nghĩa kết nối khi áp cấu hình mới.</summary>
public enum ConnectionDefinitionChange
{
    /// <summary>Giống hệt — giữ worker đang chạy.</summary>
    None,

    /// <summary>Chỉ đổi chu kỳ đọc — khởi động lại worker, giữ trạng thái đã biết (không đọc nền lại).</summary>
    PollIntervalOnly,

    /// <summary>Đổi thiết bị / driver / node / tham số — khởi động lại worker và đọc nền lại.</summary>
    Identity,
}

/// <summary>
/// So hai định nghĩa kết nối theo nội dung. Record có <c>IReadOnlyList</c> / <c>IReadOnlyDictionary</c> so sánh theo tham chiếu,
/// nên không dùng <c>Equals</c> của record.
/// </summary>
public static class ConnectionDefinitionComparer
{
    public static ConnectionDefinitionChange Compare(ConnectionDefinition previous, ConnectionDefinition next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);

        var sameIdentity =
            previous.ConnectionId == next.ConnectionId
            && previous.Enabled == next.Enabled
            && string.Equals(previous.DriverKey, next.DriverKey, StringComparison.OrdinalIgnoreCase)
            && string.Equals(previous.Settings.Host, next.Settings.Host, StringComparison.OrdinalIgnoreCase)
            && previous.Settings.Port == next.Settings.Port
            && OptionsEqual(previous.Settings.Options, next.Settings.Options)
            && previous.Nodes.SequenceEqual(next.Nodes);

        if (!sameIdentity)
        {
            return ConnectionDefinitionChange.Identity;
        }

        return previous.Settings.PollInterval == next.Settings.PollInterval
            ? ConnectionDefinitionChange.None
            : ConnectionDefinitionChange.PollIntervalOnly;
    }

    private static bool OptionsEqual(IReadOnlyDictionary<string, string>? left, IReadOnlyDictionary<string, string>? right)
    {
        var leftCount = left?.Count ?? 0;
        var rightCount = right?.Count ?? 0;
        if (leftCount != rightCount)
        {
            return false;
        }

        if (leftCount == 0)
        {
            return true;
        }

        foreach (var (key, value) in left!)
        {
            if (!right!.TryGetValue(key, out var other) || !string.Equals(value, other, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
