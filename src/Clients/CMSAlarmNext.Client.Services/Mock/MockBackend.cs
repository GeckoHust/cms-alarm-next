using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Services.Mock;

// Nguồn duy nhất của bản mẫu; không socket, HTTP hoặc driver.
public sealed class MockBackend(TimeProvider clock, int seed = 42) : IMockBackend
{
    public static IReadOnlySet<string> Modules { get; } = new HashSet<string>
    { "Home", "Dashboard", "Monitoring", "Cameras", "CameraViewer", "Alarms", "Maps", "Organizations", "Devices", "Inputs", "Events", "Reports", "Automation", "Health", "Users", "Settings" };
    private readonly MonitorSnapshot _world = Create(clock.GetUtcNow(), seed);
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
        return new(account.Trim(), profile, sites, modules);
    }
    public async Task<MonitorSnapshot> QueryAsync(DemoScenario scenario, CancellationToken cancellationToken)
    {
        await Task.Delay(120, cancellationToken);
        if (scenario == DemoScenario.Error) throw new InvalidOperationException("Lỗi truy vấn mô phỏng.");
        if (scenario == DemoScenario.Empty) return _world with { Sites = [], Devices = [], Inputs = [], Incidents = [] };
        if (scenario == DemoScenario.Unsupported) return _world with { SupportsInputs = false, SupportsStatistics = false };
        if (scenario == DemoScenario.Stale) return _world;
        return _world;
    }
    public static MonitorSnapshot Create(DateTimeOffset now, int seed)
    {
        var random = new Random(seed);
        var sites = Enumerable.Range(0, 12).Select(n => new Site(Id(n), $"ST-{n + 1:00}",
            n == 3 ? ArmState.Unknown : n % 3 == 0 ? ArmState.Disarmed : ArmState.Armed,
            n == 3 ? LinkState.Unknown : n == 6 ? LinkState.Offline : n == 8 ? LinkState.Degraded : LinkState.Online)).ToArray();
        var devices = Enumerable.Range(0, 48).Select(n => new Device(Id(100 + n), sites[n / 4].Id,
            sites[n / 4].Link)).ToArray();
        var inputs = Enumerable.Range(0, 288).Select(n => new Input(Id(1000 + n), devices[n / 6].Id)).ToArray();
        var incidents = Enumerable.Range(0, 80).Select(n => new Incident(Id(10000 + n), sites[n % sites.Length].Id,
            n % 5, n % 9 == 0 ? IncidentKind.Fault : IncidentKind.Alarm,
            n < 9 ? (n % 3 == 0 ? IncidentState.Acknowledged : IncidentState.New) : IncidentState.Closed,
            now.AddMinutes(-random.Next(1, 1400)), $"DI-{n % 24 + 1:00}")).ToArray();
        return new(1, now, sites, devices, inputs, incidents);
    }
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
}
