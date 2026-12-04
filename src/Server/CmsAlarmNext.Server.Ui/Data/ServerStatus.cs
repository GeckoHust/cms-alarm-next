namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>Trạng thái dùng chung cho mọi chỉ báo (màu theo <c>UiTheme.ForHealth</c>).</summary>
public enum HealthState
{
    Unknown,
    Ok,
    Warning,
    Error,
    Off,
}

public enum HostRunMode
{
    Interactive,
    Service,
    Headless,
}

/// <summary>Mã vai trò Server (6 vai trò đã chốt) — giao diện đổi sang chữ VI / EN.</summary>
public enum ServerRole
{
    Directory,
    DeviceGateway,
    EventAlarm,
    Notification,
    Media,
    ClientGateway,
}

public sealed record MachineInfo(string MachineName, string OperatingSystem, string Processor, long MemoryBytes, string IpAddress);

/// <summary>null = chưa đọc được (vd lần đọc CPU đầu tiên) — giao diện hiện "—", không bịa số.</summary>
public sealed record ResourceUsage(double? CpuPercent, double? MemoryPercent, TimeSpan Uptime);

public sealed record RoleStatus(ServerRole Role, HealthState State);

public sealed record DeviceSummary(int Total, int Connected, int Disconnected, int Disabled);

public sealed record AlarmSummary(int Open, int Unacknowledged, int AreasArmed, int AreasTotal);

/// <param name="Source">Nguồn cấu hình — chưa cấu hình / cấu hình lỗi thì thẻ CSDL hiện chữ tương ứng thay cho tên CSDL.</param>
public sealed record DatabaseStatus(string Endpoint, string Name, HealthState State, DatabaseConfigSource Source = DatabaseConfigSource.ConfigFile);

public sealed record ClientSummary(int DesktopClients, int WebClients);

/// <summary>Sự cố (mất kết nối, lỗi cấu hình, vùng kỹ thuật) — tách khỏi báo động (kế hoạch mục 6.4).</summary>
public sealed record TroubleSummary(int Open, int Unacknowledged);

/// <summary>Vùng đang bỏ qua có thời hạn (kế hoạch mục 6.3).</summary>
public sealed record BypassSummary(int Zones, int ExpiringSoon);

public sealed record HostStatus(bool Running, string ListenAddress, HostRunMode Mode);

/// <summary>
/// Ảnh chụp trạng thái Server. <see cref="Clients"/> / <see cref="Troubles"/> null = chưa có nguồn thật (chạy với CSDL khi Client Gateway / vòng đời sự cố chưa làm) —
/// giao diện hiện "—", không hiện số mẫu như số thật.
/// </summary>
public sealed record ServerStatusSnapshot(
    DateTimeOffset CapturedAt,
    MachineInfo Machine,
    ResourceUsage Resources,
    IReadOnlyList<RoleStatus> Roles,
    DeviceSummary Devices,
    AlarmSummary Alarms,
    DatabaseStatus Database,
    ClientSummary? Clients,
    TroubleSummary? Troubles,
    BypassSummary Bypassed,
    HostStatus Host);

/// <summary>
/// Nguồn trạng thái cho Tổng quan, dải trạng thái, thanh trạng thái. Giao diện hỏi mỗi giây trên luồng giao diện →
/// cài đặt phải trả ngay từ bộ nhớ đệm, không đọc CSDL / mạng trong lời gọi.
/// </summary>
public interface IServerStatusSource
{
    ServerStatusSnapshot GetSnapshot();
}
