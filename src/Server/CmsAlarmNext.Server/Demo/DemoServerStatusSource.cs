using System.Runtime.InteropServices;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Trạng thái mẫu cho Tổng quan / dải trạng thái: số liệu giả thay đổi chậm theo thời gian để thấy màn hình "sống".
/// Tên máy và hệ điều hành là thật (đọc tại chỗ, không truy cập mạng); còn lại là số mẫu.
/// </summary>
/// <param name="database">Có ⇒ thẻ CSDL lấy trạng thái thật (kết quả đệm của <c>DatabaseStatusMonitor</c>), không phải số mẫu.</param>
/// <param name="media">Có ⇒ vai trò Media theo danh mục camera (CAM-07), không có thì Tắt.</param>
/// <param name="deviceGateway">Có ⇒ vai trò Device Gateway theo Device Gateway thật / Tắt (DG-02); không có thì số mẫu.</param>
internal sealed class DemoServerStatusSource(
    TimeProvider time, Func<DeviceSummary>? devices = null, Func<DatabaseStatus>? database = null, Func<HealthState>? media = null,
    Func<HealthState>? deviceGateway = null)
    : IServerStatusSource
{
    private readonly object _gate = new();
    private readonly DateTimeOffset _startedAt = time.GetUtcNow();
    private readonly Random _random = new(20261121);
    private double _cpu = 12;
    private double _memory = 41;

    public ServerStatusSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            var uptime = now - _startedAt;
            _cpu = Drift(_cpu, 3, 4, 65);
            _memory = Drift(_memory, 0.5, 35, 60);

            // Có danh mục thiết bị mẫu (GD-02) thì lấy số từ đó cho khớp trang Thiết bị; không thì mỗi 20 giây đổi một thiết bị
            var phase = (int)(uptime.TotalSeconds / 20) % 3;
            var deviceSummary = devices?.Invoke() ?? new DeviceSummary(128, 128 - 2 - (2 + phase), 2 + phase, 2);
            var disconnected = deviceSummary.Disconnected;

            return new ServerStatusSnapshot(
                CapturedAt: now,
                Machine: new MachineInfo(
                    Environment.MachineName,
                    RuntimeInformation.OSDescription,
                    $"{Environment.ProcessorCount} CPU",
                    16L * 1024 * 1024 * 1024,
                    "192.168.0.10"),
                Resources: new ResourceUsage(_cpu, _memory, uptime),
                Roles:
                [
                    new RoleStatus(ServerRole.Directory, HealthState.Ok),
                    new RoleStatus(ServerRole.DeviceGateway, deviceGateway?.Invoke() ?? (disconnected > 3 ? HealthState.Warning : HealthState.Ok)),
                    new RoleStatus(ServerRole.EventAlarm, HealthState.Ok),
                    new RoleStatus(ServerRole.Notification, HealthState.Ok),
                    new RoleStatus(ServerRole.Media, media?.Invoke() ?? HealthState.Off),
                    new RoleStatus(ServerRole.ClientGateway, HealthState.Ok),
                ],
                Devices: deviceSummary,
                Alarms: new AlarmSummary(Open: 3, Unacknowledged: 1, AreasArmed: 14, AreasTotal: 20),
                Database: database?.Invoke() ?? new DatabaseStatus("localhost:5432", "cmsalarm", HealthState.Ok),
                Clients: new ClientSummary(DesktopClients: 2, WebClients: 1),
                Troubles: new TroubleSummary(Open: disconnected + 1, Unacknowledged: 2),
                Bypassed: new BypassSummary(Zones: 3, ExpiringSoon: 1),
                Host: new HostStatus(Running: true, "http://0.0.0.0:5080", HostRunMode.Interactive));
        }
    }

    private double Drift(double value, double step, double min, double max) =>
        Math.Clamp(value + ((_random.NextDouble() * 2) - 1) * step, min, max);
}
