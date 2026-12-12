using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Dashboard;
namespace CMSAlarmNext.Client.Services.Mock;

// Nguồn duy nhất của bản mẫu; không socket, HTTP hoặc driver.
// Snapshot giám sát và thống kê dùng chung một tập vụ 30 ngày (seed cố định) để số liệu khớp nhau.
public sealed class MockBackend(TimeProvider clock, int seed = 42, TimeZoneInfo? zone = null) : IMockBackend, IStatisticsService
{
    public static IReadOnlySet<string> Modules { get; } = new HashSet<string>
    { "Home", "Dashboard", "Monitoring", "CameraViewer", "Alarms", "Maps", "Organizations", "Devices", "Inputs", "Events", "Reports", "Automation", "Health", "Users", "Settings" };
    // Khoá loại báo động Mock (V2-03 Q4); nhãn hiển thị lấy từ resx "AlarmType" + khoá.
    public static IReadOnlyList<string> AlarmTypes { get; } =
        ["Intrusion", "DoorForced", "DeviceOffline", "Fire", "Tamper", "PowerLoss", "Panic", "LowBattery", "InputFault", StatisticsProjection.OtherType];
    private static readonly HashSet<string> FaultTypes = ["DeviceOffline", "PowerLoss", "LowBattery", "InputFault"];
    private static readonly string[] DeviceModels = ["ADAM-6050", "ADAM-6060", "ADAM-6052", "ADAM-6017"];
    private readonly TimeZoneInfo _zone = zone ?? TimeZoneInfo.Local;
    private readonly MonitorSnapshot _world = Create(clock.GetUtcNow(), seed, zone ?? TimeZoneInfo.Local);
    private MockAlarmWorld? _alarms;
    private MockStationWorld? _stations;
    public MockStationWorld Stations => LazyInitializer.EnsureInitialized(ref _stations, () => new MockStationWorld(clock, _world.Sites));
    // Trạng thái vụ (nhận / đóng / vụ mới) — Dashboard, thống kê và Alarm Center cùng đọc từ đây.
    public MockAlarmWorld World => LazyInitializer.EnsureInitialized(ref _alarms, () => new MockAlarmWorld(clock, _world.Sites, _world.Incidents));
    private MonitorSnapshot Current()
    {
        var stations = Stations.Snapshot().ToDictionary(s => s.Id);
        return _world with { Revision = World.Revision, UpdatedAt = clock.GetUtcNow(),
            Sites = _world.Sites.Select(s => s with { Arm = stations[s.Id].Arm, Link = stations[s.Id].Link }).ToArray(),
            Devices = _world.Devices.Select(d => d with { Link = stations[d.SiteId].Link }).ToArray(),
            Incidents = World.Snapshot().Select(a => a.ToIncident()).ToArray() };
    }
    public async Task<DemoSession> LoginAsync(string account, string password, string profile, CancellationToken cancellationToken)
    {
        await Task.Delay(200, cancellationToken);
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(password) || account == "fail")
            throw new DemoLoginException("InvalidCredentials");
        if (account == "offline") throw new DemoLoginException("ConnectionError");
        var sites = _world.Sites.Select(s => s.Id).ToHashSet();
        if (profile == "Restricted") sites = sites.Take(3).ToHashSet();
        if (profile == "NoAccess") sites.Clear();
        var modules = profile == "NoAccess" ? new HashSet<string>() : new HashSet<string>(Modules);
        if (profile == "Restricted") { modules.Remove("Users"); modules.Remove("Organizations"); modules.Remove("Automation"); }
        if (profile == "Operator") modules.Add("Arm");
        return new(account.Trim(), profile, sites, modules);
    }
    public async Task<MonitorSnapshot> QueryAsync(DemoScenario scenario, CancellationToken cancellationToken)
    {
        await Task.Delay(120, cancellationToken);
        if (scenario == DemoScenario.Error) throw new InvalidOperationException("Lỗi truy vấn mô phỏng.");
        // Snapshot giám sát chỉ gồm vụ còn mở và vụ 24 h gần nhất — như một màn giám sát thật, không kéo 30 ngày.
        var current = Current();
        var recent = current with { Incidents = current.Incidents.Where(i => i.State != IncidentState.Closed || i.RaisedAt >= current.UpdatedAt.AddHours(-24)).ToArray() };
        if (scenario == DemoScenario.Empty) return recent with { Sites = [], Devices = [], Inputs = [], Incidents = [] };
        if (scenario == DemoScenario.Unsupported) return recent with { SupportsInputs = false, SupportsStatistics = false };
        return recent;
    }
    public async Task<AlarmStatistics> QueryStatisticsAsync(StatisticsQuery query, CancellationToken cancellationToken)
    {
        await Task.Delay(120, cancellationToken);
        if (query.Scenario == DemoScenario.Error) throw new InvalidOperationException("Lỗi truy vấn thống kê mô phỏng.");
        if (query.Scenario == DemoScenario.Unsupported) return StatisticsProjection.Unsupported(query.Period, clock.GetUtcNow(), World.Revision);
        IReadOnlyList<Incident> incidents = query.Scenario == DemoScenario.Empty ? [] : Current().Incidents;
        var names = _world.Sites.ToDictionary(s => s.Id, s => s.Name);
        return StatisticsProjection.Build(incidents, names, query.SiteIds, query.Period, clock.GetUtcNow(), _zone, World.Revision);
    }
    public static MonitorSnapshot Create(DateTimeOffset now, int seed, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var random = new Random(seed);
        var sites = Enumerable.Range(0, 12).Select(n => new Site(Id(n), $"ST-{n + 1:00}",
            n == 0 ? ArmState.Armed : n == 1 ? ArmState.Disarmed : n == 3 ? ArmState.Unknown : n % 3 == 0 ? ArmState.Disarmed : ArmState.Armed,
            n == 3 ? LinkState.Offline : n == 6 ? LinkState.Offline : n == 8 ? LinkState.Degraded : LinkState.Online)).ToArray();
        var devices = Enumerable.Range(0, 48).Select(n => new Device(Id(100 + n), sites[n / 4].Id,
            sites[n / 4].Link)).ToArray();
        var inputs = Enumerable.Range(0, 288).Select(n => new Input(Id(1000 + n), devices[n / 6].Id)).ToArray();
        // 30 ngày vụ giả: nhiều hơn ban đêm (18–22 h), phân bố lệch về vài trạm / thiết bị / đầu vào như hiện trường thật.
        var incidents = new List<Incident>(12000);
        var first = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, now.Offset).AddDays(-30);
        var number = 0;
        for (var hour = first; hour < now; hour = hour.AddHours(1))
        {
            var local = TimeZoneInfo.ConvertTime(hour, zone).Hour;
            var shape = 0.55 + 0.6 * Math.Pow(Math.Sin((local - 5) / 24d * Math.PI), 2) + (local is >= 18 and <= 22 ? 0.35 : 0);
            var count = (int)Math.Round(14 * shape * (0.8 + 0.4 * random.NextDouble()));
            for (var k = 0; k < count; k++)
            {
                var raised = hour.AddSeconds(random.Next(0, 3600));
                var u = random.NextDouble();
                var priority = u < 0.13 ? 4 : u < 0.3 ? 3 : u < 0.62 ? 2 : u < 0.85 ? 1 : 0;
                var site = (int)(Math.Pow(random.NextDouble(), 1.6) * sites.Length);
                var model = DeviceModels[(int)(Math.Pow(random.NextDouble(), 2) * DeviceModels.Length)];
                var input = (int)(Math.Pow(random.NextDouble(), 2.5) * 8) + 1;
                var type = AlarmTypes[Pick(TypeWeights, random.NextDouble())];
                var v = random.NextDouble();
                var age = now - raised;
                var state = age < TimeSpan.FromHours(1) ? (v < 0.5 ? IncidentState.New : v < 0.8 ? IncidentState.Acknowledged : IncidentState.Closed)
                    : age < TimeSpan.FromHours(3) ? (v < 0.12 ? IncidentState.New : v < 0.4 ? IncidentState.Acknowledged : IncidentState.Closed)
                    : v < 0.001 ? IncidentState.New : v < 0.003 ? IncidentState.Acknowledged : IncidentState.Closed;
                if (raised > now) continue;
                incidents.Add(new Incident(Id(10000 + number++), sites[site].Id, priority,
                    FaultTypes.Contains(type) ? IncidentKind.Fault : IncidentKind.Alarm, state, raised, $"{model} · DI-{input:00}", type));
            }
        }
        // Chỉ ST-03 có vụ mở khi khởi động để bộ Mock thể hiện rõ bốn trạng thái; giữ lịch sử cho thống kê.
        for (var i = 0; i < incidents.Count; i++)
            if (incidents[i].SiteId != sites[2].Id)
                incidents[i] = incidents[i] with { State = IncidentState.Closed };
        // Bảo đảm trạm ALARM có vụ mới và vụ đã nhận, kể cả mở app đúng đầu giờ hoặc dùng seed khác.
        incidents.Add(new Incident(Id(10000 + number++), sites[2].Id, 4, IncidentKind.Alarm, IncidentState.New, now.AddMinutes(-2), "ADAM-6050 · DI-01", "Intrusion"));
        incidents.Add(new Incident(Id(10000 + number++), sites[2].Id, 3, IncidentKind.Alarm, IncidentState.Acknowledged, now.AddMinutes(-5), "ADAM-6050 · DI-02", "DoorForced"));
        return new(1, now, sites, devices, inputs, incidents);
    }
    // Tỉ trọng loại báo động Mock (tổng 100) — lệch như hiện trường nhưng loại nào cũng có mặt.
    private static readonly int[] TypeWeights = [22, 16, 14, 10, 9, 8, 7, 6, 5, 3];
    private static int Pick(int[] weights, double u)
    {
        var target = u * weights.Sum();
        for (var i = 0; i < weights.Length; i++) { target -= weights[i]; if (target < 0) return i; }
        return weights.Length - 1;
    }
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
}
